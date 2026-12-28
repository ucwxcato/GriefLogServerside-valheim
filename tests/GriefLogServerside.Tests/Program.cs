using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using GriefLogServerside.Logic;

internal static class Program
{
    private static int _failures;

    private static int Main()
    {
        // A comma-decimal culture catches any number formatting that isn't invariant.
        Thread.CurrentThread.CurrentCulture = new CultureInfo("fi-FI");

        Test("every record type survives a round trip", () =>
        {
            RoundTrip(new LogRecord { Type = RecordType.Join, Time = 5, Player = -7 });
            RoundTrip(new LogRecord { Type = RecordType.Leave, Time = 5, Player = 7 });
            RoundTrip(new LogRecord { Type = RecordType.Position, Time = 5, Player = 7, X = -1.5f, Y = 30, Z = 9999.9f });
            RoundTrip(new LogRecord { Type = RecordType.Build, Time = 5, Player = 7, Prefab = "wood_wall", X = 1, Y = 2, Z = 3 });
            RoundTrip(Destroyed(5, 7, 8));
            RoundTrip(Destroyed(5));
        });
        Test("damaged lines are rejected", () =>
        {
            string good = Destroyed(5, 7, 8).Format();
            foreach (string bad in new[] { "", "X\t1\t2", "P\t1\t2\t3", "P\t1\t2\ta\tb\tc", "J\t1", good.Substring(0, good.Length / 2), good + "\t1" })
                Check(!LogRecord.TryParse(bad, out _), "accepted: " + bad);
        });
        Test("names can't break the format", () =>
        {
            string line = new PlayerDirectory().Update(1, "Steam_1", "a\tb\nc");
            Check(line == "1\tSteam_1\ta b c", line);
        });
        Test("bare Steam numbers get a prefix, other IDs don't", () =>
        {
            Check(PlayerDirectory.NormalizePlatformId("7656") == "Steam_7656");
            Check(PlayerDirectory.NormalizePlatformId("Xbox_12") == "Xbox_12");
        });
        Test("player directory reloads, last name wins", () => WithFolder(dir =>
        {
            string path = Path.Combine(dir, "players.tsv");
            var a = new PlayerDirectory();
            File.WriteAllLines(path, new[] { a.Update(1, "5", "Old"), "junk", a.Update(1, "5", "New") });
            Check(a.Update(1, "5", "New") == null, "unchanged player wrote a line");
            var b = new PlayerDirectory();
            b.Load(path);
            Check(b.Get(1).Name == "New" && b.Get(1).PlatformId == "Steam_5" && b.Get(2) == null);
        }));
        Test("culprit confidence", () =>
        {
            Culprit(9, false, 1, new long[] { 1, 9 }, Confidence.Confirmed, 9);
            Culprit(0, false, 1, new long[] { 1 }, Confidence.Likely, 1);
            Culprit(0, false, 1, new long[] { 1, 2 }, Confidence.Unclear, 0);
            Culprit(0, false, 1, new long[0], Confidence.Unclear, 0);
            Culprit(0, false, 1, new long[] { 2 }, Confidence.Unclear, 0);
            Culprit(0, false, 0, new long[0], Confidence.Unclear, 0);
            Culprit(0, true, 0, new long[] { 1 }, Confidence.Server, 0);
        });
        Test("records split by UTC day and range edges are inclusive", () => WithFolder(dir =>
        {
            long midnight = LogStore.ToUnix(DateTime.UtcNow.Date);
            using (var store = NewStore(dir))
            {
                foreach (long t in new[] { midnight - 2, midnight - 1, midnight, midnight + 1 })
                    store.Add(new LogRecord { Type = RecordType.Join, Time = t, Player = 1 });
                store.Flush();
                Check(Directory.GetFiles(dir, "*.tsv").Length == 2, "expected two day files");
                Check(Times(store, midnight - 1, midnight) == (midnight - 1) + "," + midnight);
            }
        }));
        Test("dispose writes what is still queued", () => WithFolder(dir =>
        {
            long now = LogStore.ToUnix(DateTime.UtcNow);
            var store = NewStore(dir);
            store.Add(new LogRecord { Type = RecordType.Join, Time = now, Player = 1 });
            store.Dispose();
            using (var again = NewStore(dir)) Check(Times(again, now, now) == now.ToString());
        }));
        Test("a line cut by a crash doesn't damage the next one", () => WithFolder(dir =>
        {
            DateTime day = DateTime.UtcNow;
            long now = LogStore.ToUnix(day);
            File.WriteAllText(Path.Combine(dir, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".tsv"), "P\t123\t4");
            using (var store = NewStore(dir))
            {
                store.Add(new LogRecord { Type = RecordType.Join, Time = now, Player = 1 });
                store.Flush();
                Check(store.Read(now, now, _ => { }) == 1, "expected one damaged line");
                Check(Times(store, now, now) == now.ToString());
            }
        }));
        Test("a failed write is retried, not lost", () => WithFolder(dir =>
        {
            DateTime day = DateTime.UtcNow;
            long now = LogStore.ToUnix(day);
            string path = Path.Combine(dir, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".tsv");
            int errors = 0;
            using (var store = new LogStore(dir, 0, 60000, _ => errors++))
            {
                using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    store.Add(new LogRecord { Type = RecordType.Join, Time = now, Player = 1 });
                    store.Flush();
                    store.Flush();
                    Check(errors == 1, "expected one error, got " + errors);
                }
                store.Flush();
                Check(Times(store, now, now) == now.ToString());
            }
        }));
        Test("retention deletes only old day files", () => WithFolder(dir =>
        {
            foreach (string name in new[] { "2020-01-01.tsv", "2020-01-20.tsv", "players.tsv", "2020-01-01-copy.tsv", "2020-01-01.txt" })
                File.WriteAllText(Path.Combine(dir, name), "");
            // Retention off for the worker, so only the explicit call prunes.
            using (NewStore(dir)) { }
            Check(Directory.GetFiles(dir).Length == 5, "retention 0 deleted something");
            var store = new LogStore(dir, 30, 60000, _ => { });
            store.Dispose();
            Check(!File.Exists(Path.Combine(dir, "2020-01-01.tsv")) && !File.Exists(Path.Combine(dir, "2020-01-20.tsv")), "old files kept");
            Check(Directory.GetFiles(dir).Length == 3, "deleted a file that isn't a day file");
        }));

        Test("a trail splits at portals, gaps and relogs, not at fast sailing", () =>
        {
            Track t = Build(0, 1000000, 0, Pos(1000, 0, 0), Pos(5000, 100, 0), Pos(9000, 5000, 0), Pos(200000, 5000, 0),
                new LogRecord { Type = RecordType.Leave, Time = 201000, Player = 1 }, new LogRecord { Type = RecordType.Join, Time = 202000, Player = 1 }, Pos(203000, 5000, 0));
            Check(Starts(t) == "1000,9000,200000,203000", Starts(t));
        });
        Test("a player online before the range is shown from its start", () =>
        {
            Track t = Build(100000, 200000, 0, Pos(50000, 7, 0), Pos(110000, 9, 0));
            Check(t.TryPositionAt(100000, out float x, out _, out _) && x == 7, "lead missing");
            Check(t.TryPositionAt(105000, out x, out _, out _) && x == 8, "not interpolated: " + x);
        });
        Test("a player standing still stays visible until they leave", () =>
        {
            Track t = Build(0, 500000, 0, Pos(1000, 7, 0), new LogRecord { Type = RecordType.Leave, Time = 50000, Player = 1 });
            Check(t.TryPositionAt(49000, out _, out _, out _), "vanished early");
            Check(!t.TryPositionAt(51000, out _, out _, out _), "still there after leaving");
        });
        Test("standing still for the whole range is recorded", () =>
        {
            Track t = Build(100000, 110000, 0, Pos(60000, 7, 0));
            Check(t.TryPositionAt(100000, out _, out _, out _) && t.TryPositionAt(110000, out _, out _, out _));
        });
        Test("thinning keeps the first and last point of a segment", () =>
        {
            var records = new List<LogRecord>();
            for (int i = 0; i <= 100; i++) records.Add(Pos(1000 + i * 1000, i, 0));
            records.Add(Pos(500000, 0, 0));
            Track t = Build(0, 1000000, 30000, records.ToArray());
            Check(t.Points[0].X == 0 && t.Points.Count == 6, "count " + t.Points.Count);
            Check(t.Points[4].X == 100 && t.Points[5].IsStart, "end of segment lost");
        });
        Test("nearby search finds a pass between two points", () =>
        {
            Track t = Build(0, 100000, 0, Pos(0, -100, 0), Pos(20000, 100, 0));
            List<Visit> v = NearbyFinder.Find(new[] { t }, new LogRecord[0], 0, 30, 50, 0, 100000);
            Check(v.Count == 1 && v[0].First == 6000 && v[0].Last == 14000 && v[0].DurationMs == 8000 && v[0].Closest == 30, "wrong visit");
            Check(NearbyFinder.Find(new[] { t }, new LogRecord[0], 0, 51, 50, 0, 100000).Count == 0, "too far but found");
            v = NearbyFinder.Find(new[] { t }, new LogRecord[0], 0, 30, 50, 0, 10000);
            Check(v[0].Last == 10000, "time range ignored");
        });
        Test("nearby search never joins two segments", () =>
        {
            Track t = Build(0, 100000, 0, Pos(0, -1000, 0), Pos(4000, 1000, 0));
            Check(NearbyFinder.Find(new[] { t }, new LogRecord[0], 0, 0, 50, 0, 100000).Count == 0);
        });
        Test("a query survives encode, chunks in any order, and decode", () =>
        {
            var q = new QueryBuilder(0, 1000000);
            var random = new Random(1);
            for (int i = 0; i < 9000; i++) q.Add(Pos(i * 100, (float)random.NextDouble() * 50, (float)random.NextDouble() * 50));
            q.Add(Destroyed(900001, 1, 8));
            byte[] data = QueryCodec.Encode(q.Finish(3, id => id == 1 ? new PlayerInfo { Id = 1, Name = "\u00c5sa", PlatformId = "Xbox_1" } : null));
            int count = QueryCodec.ChunkCount(data);
            Check(count > 1, "test data fits in one chunk");
            var assembler = new QueryCodec.Assembler();
            byte[] whole = null;
            for (int i = count - 1; i >= 0; i--)
            {
                Check(whole == null, "finished early");
                whole = assembler.Add(i, count, QueryCodec.Chunk(data, i));
                if (i > 0) Check(assembler.Add(i, count, QueryCodec.Chunk(data, i)) == null, "duplicate finished it");
            }
            QueryResult r = QueryCodec.Decode(whole);
            Check(r.Tracks[0].Points.Count > 8000 && r.DamagedLines == 3 && r.Players.Count == 4, "content changed");
            Check(r.Players.Exists(p => p.Name == "\u00c5sa") && r.Events[0].Format() == Destroyed(900001, 1, 8).Format(), "values changed");
        });
        Test("impossible chunks are refused", () =>
        {
            foreach (int[] bad in new[] { new[] { 0, 0 }, new[] { -1, 2 }, new[] { 2, 2 }, new[] { 0, 1000000 } })
            {
                bool threw = false;
                try { new QueryCodec.Assembler().Add(bad[0], bad[1], new byte[1]); } catch (InvalidDataException) { threw = true; }
                Check(threw, "accepted " + bad[0] + "/" + bad[1]);
            }
        });
        Test("too many events are cut and reported", () =>
        {
            var q = new QueryBuilder(0, 1000000);
            for (int i = 0; i <= QueryBuilder.MaxEvents + 5; i++) q.Add(Destroyed(i));
            QueryResult r = q.Finish(0, _ => null);
            Check(r.Events.Count == QueryBuilder.MaxEvents && r.EventsCutAt == QueryBuilder.MaxEvents, "cut at " + r.EventsCutAt);
        });
        Test("command and field times", () =>
        {
            var now = new DateTime(2026, 12, 28, 12, 0, 0);
            Range("", now, now.AddHours(-2), now);
            Range("30m", now, now.AddMinutes(-30), now);
            Range("2d 6h", now, now.AddDays(-2), now.AddHours(-6));
            Range("2026-12-27T18:00 2026-12-27T22:00:30", now, new DateTime(2026, 12, 27, 18, 0, 0), new DateTime(2026, 12, 27, 22, 0, 30));
            foreach (string bad in new[] { "h", "5x", "-5h", "6h 12h", "1h 2h 3h", "2026-02-30T10:00" })
                Check(!TimeRange.TryArguments(bad.Split(' '), now, out _, out _), "accepted: " + bad);
            Check(TimeRange.TryTime("7:05", out TimeSpan t) && t == new TimeSpan(7, 5, 0) && !TimeRange.TryTime("25:00", out _) && !TimeRange.TryTime("", out _));
            Check(TimeRange.TryDate("2026-1-5", out DateTime d) && d == new DateTime(2026, 1, 5) && !TimeRange.TryDate("5.1.2026", out _));
            Check(TimeRange.ToLocal(TimeRange.ToUnix(now)) == now, "local time round trip");
        });
        Test("report names the players and explains confidence", () =>
        {
            var data = new QueryResult();
            data.Events.Add(Destroyed(5000, 7, 8));
            AreaReport report = AreaReport.Create(data, "World", -10, 20, 60, 0, 10000);
            string text = report.ToText(id => "P" + id, id => "Steam_" + id, p => p);
            Check(text.Contains("P7 (Steam_7)") && text.Contains("likely: P7, built by P99") && text.Contains("DESTROYED (1)"), text);
            Check(AreaReport.Create(data, "World", 500, 20, 60, 0, 10000).Events.Count == 0, "event outside the area");
        });
        Test("raster draws inside and survives lines far outside", () =>
        {
            var r = new TrailRaster(20, 20);
            r.Line(-1e6f, 10, 1e6f, 10, 2, 0x112233);
            int i = (10 * 20 + 5) * 4;
            Check(r.Pixels[i] == 0x11 && r.Pixels[i + 2] == 0x33 && r.Pixels[i + 3] == 255, "line missing");
            Check(r.Pixels[(2 * 20 + 5) * 4 + 3] == 0, "drew in the wrong place");
            r.Line(-50, -50, -10, -10, 2, 0xffffff);
            r.Square(19, 19, 4, 0xffffff);
            r.Disc(0, 0, 5, 0xffffff);
        });

        Console.WriteLine(_failures == 0 ? "All tests passed." : _failures + " test(s) failed.");
        return _failures == 0 ? 0 : 1;
    }

    private static LogRecord Destroyed(long time, params long[] nearby) => new LogRecord
    {
        Type = RecordType.Destroy, Time = time, Player = 7, Confidence = Confidence.Likely, Prefab = "stone_wall_4x2",
        X = -10.5f, Y = 31, Z = 20, Builder = 99, Nearby = nearby
    };

    private static LogRecord Pos(long time, float x, float z) => new LogRecord { Type = RecordType.Position, Time = time, Player = 1, X = x, Z = z };

    private static Track Build(long from, long to, long spacing, params LogRecord[] records)
    {
        var builder = new TrackBuilder(from, to, spacing);
        foreach (LogRecord r in records) builder.Add(r);
        return builder.Finish()[0];
    }

    private static string Starts(Track t) => string.Join(",", t.Points.FindAll(p => p.IsStart).ConvertAll(p => p.Time));

    private static void Range(string args, DateTime now, DateTime from, DateTime to)
    {
        bool ok = TimeRange.TryArguments(args.Length == 0 ? new string[0] : args.Split(' '), now, out DateTime f, out DateTime t);
        Check(ok && f == from && t == to, "'" + args + "' gave " + ok + " " + f + " " + t);
    }

    private static void RoundTrip(LogRecord record)
    {
        string line = record.Format();
        Check(LogRecord.TryParse(line, out LogRecord back), "did not parse: " + line);
        Check(back.Format() == line, back.Format() + " != " + line);
        Check(back.X == record.X && back.Z == record.Z && back.Nearby.Length == record.Nearby.Length, "values changed");
    }

    private static void Culprit(long attacker, bool server, long sender, long[] nearby, Confidence expected, long expectedCulprit)
    {
        Confidence got = CulpritResolver.Resolve(attacker, server, sender, nearby, out long culprit);
        Check(got == expected && culprit == expectedCulprit, "got " + got + " " + culprit + ", expected " + expected + " " + expectedCulprit);
    }

    private static LogStore NewStore(string dir) => new LogStore(dir, 0, 60000, m => throw new Exception(m));

    private static string Times(LogStore store, long from, long to)
    {
        var times = new List<long>();
        store.Read(from, to, r => times.Add(r.Time));
        return string.Join(",", times);
    }

    private static void WithFolder(Action<string> body)
    {
        string dir = Path.Combine(Path.GetTempPath(), "grieflog-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { body(dir); }
        finally { Directory.Delete(dir, true); }
    }

    private static void Test(string name, Action body)
    {
        try
        {
            body();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            _failures++;
            Console.WriteLine("FAIL " + name + ": " + e.Message);
        }
    }

    private static void Check(bool condition, string message = "check failed")
    {
        if (!condition) throw new Exception(message);
    }
}
