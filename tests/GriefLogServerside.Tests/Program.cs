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
            RoundTrip(Took(5, 7, 1, "Coins:1:-30", "SwordIron:3:-1"));
            LogRecord broken = Took(5, 0, 1, "Coins:1:-30");
            broken.Confidence = Confidence.Unclear;
            RoundTrip(broken);
            LogRecord.TryParse(broken.Format(), out LogRecord back);
            Check(back.IsBroken && back.Held == 100 && back.Items[0].Name == "Coins" && back.Items[0].Delta == -30, broken.Format());
        });
        Test("damaged chest lines are rejected", () =>
        {
            string good = Took(5, 7, 1, "Coins:1:-30").Format();
            foreach (string bad in new[] { good.Substring(0, good.Length - 4), good + "\t1", good + ",", good.Replace("moved", "x"), good.Replace("Coins", "") })
                Check(!LogRecord.TryParse(bad, out _), "accepted: " + bad);
        });
        Test("one visit to a chest becomes one record", () =>
        {
            var written = new List<LogRecord>();
            var v = new ContainerVisits<int>(written.Add);
            v.Change(1, Took(1000, 7, 1), Items("Coins:1", 100), Items("Coins:1", 70));
            v.Change(1, Took(9000, 7, 1), Items("Coins:1", 70), Items("Coins:1", 20, "Wood:1", 5));
            v.Tick(18000);
            Check(written.Count == 0, "written too early");
            v.Tick(19000);
            Check(written.Count == 1 && Changes(written[0]) == "Coins:1:-80 Wood:1:5" && written[0].Held == 100, Changes(written[0]));
            v.Tick(99000);
            Check(written.Count == 1, "written twice");
        });
        Test("taking something and putting it back is no record", () =>
        {
            var written = new List<LogRecord>();
            var v = new ContainerVisits<int>(written.Add);
            v.Change(1, Took(1000, 7, 1), Items("Coins:1", 100), Items());
            v.Change(1, Took(2000, 7, 1), Items(), Items("Coins:1", 100));
            v.CloseAll();
            Check(written.Count == 0, "wrote " + written.Count);
        });
        Test("two players at one chest stay apart", () =>
        {
            var written = new List<LogRecord>();
            var v = new ContainerVisits<int>(written.Add);
            v.Change(1, Took(1000, 7, 1), Items("Coins:1", 100), Items("Coins:1", 90));
            v.Change(1, Took(2000, 8, 1), Items("Coins:1", 90), Items("Coins:1", 50));
            v.CloseAll();
            Check(written.Count == 2 && written[0].Player == 7 && Changes(written[0]) == "Coins:1:-10" && written[1].Player == 8 && Changes(written[1]) == "Coins:1:-40");
        });
        Test("a raid becomes one incident", () =>
        {
            var list = new List<LogRecord>();
            for (int i = 0; i < 60; i++) list.Add(Hit(i * 8000, 7, i, i % 4 == 0 ? Confidence.Confirmed : Confidence.Likely));
            List<Incident> found = IncidentBuilder.Find(list);
            Check(found.Count == 1 && found[0].Events.Count == 60 && found[0].Confirmed == 15 && found[0].Confidence == Confidence.Likely, "found " + found.Count);
            Check(found[0].Describe(id => "P" + id) == "60 of P99's pieces" && found[0].Last == 59 * 8000);
        });
        Test("incidents split at a gap, a jump, another player and own pieces", () =>
        {
            var list = new List<LogRecord>();
            for (int i = 0; i < 5; i++) list.Add(Hit(i * 1000, 7, 0));
            for (int i = 0; i < 5; i++) list.Add(Hit(64001 + i * 1000, 7, 0));
            for (int i = 0; i < 5; i++) list.Add(Hit(70000 + i * 1000, 7, 61));
            for (int i = 0; i < 5; i++) list.Add(Hit(80000 + i, 8, 61));
            for (int i = 0; i < 5; i++) list.Add(Hit(90000 + i, 99, 61));
            List<Incident> found = IncidentBuilder.Find(list);
            Check(found.Count == 5 && found[4].Own && !found[3].Own && found.TrueForAll(i => i.Events.Count == 5), "found " + found.Count);
        });
        Test("a few events, or the server's own, are no incident", () =>
        {
            var list = new List<LogRecord>();
            for (int i = 0; i < 4; i++) list.Add(Hit(i, 7, 0));
            for (int i = 0; i < 9; i++) list.Add(Hit(10 + i, 0, 0, Confidence.Server));
            Check(IncidentBuilder.Find(list).Count == 0);
        });
        Test("unclear destruction is never folded into a named player's incident", () =>
        {
            var list = new List<LogRecord>();
            for (int i = 0; i < 20; i++) list.Add(i % 2 == 0 ? Hit(i, 7, 0) : Hit(i, 0, 0, Confidence.Unclear));
            List<Incident> found = IncidentBuilder.Find(list);
            Check(found.Count == 2 && found[0].Events.Count == 10 && found[1].Player == 0 && string.Join(",", found[1].Nearby()) == "7,8", "found " + found.Count);
        });
        Test("chests: only taking from others shows by default", () =>
        {
            var list = new List<LogRecord> { Took(1, 7, 1, "Wood:1:-5"), Took(2, 99, 1, "Wood:1:-5"), Took(3, 8, 1, "Wood:1:50") };
            List<ChestGroup> g = ChestSummary.Build(list, 0, 10, new ChestFilter());
            Check(g.Count == 1 && g[0].Player == 7 && g[0].Taken == 5 && g[0].Emptied == 0, "groups " + g.Count);
            Check(ChestSummary.Build(list, 0, 10, new ChestFilter { Deposits = true, Own = true }).Count == 3);
        });
        Test("chests: one row per player and base, emptied and broken counted", () =>
        {
            LogRecord broken = Took(9, 7, 2, "Coins:1:-100");
            broken.Confidence = Confidence.Likely;
            var list = new List<LogRecord> { Took(5, 7, 0, "Coins:1:-80"), Took(6, 7, 1, "Coins:1:-79"), broken, Took(7, 7, 500, "Coins:1:-1") };
            List<ChestGroup> g = ChestSummary.Build(list, 0, 10, new ChestFilter());
            Check(g.Count == 2 && g[0].Uses.Count == 3 && g[0].Emptied == 1 && g[0].Broken == 1 && g[0].Taken == 159 && g[0].Spilled == 100, "wrong group");
            Check(g[0].TakenFrom == 2 && g[0].First == 5 && g[0].Last == 9 && g[1].Uses.Count == 1);
        });
        Test("chests: a theft tops the list among 10,000 normal visits", () =>
        {
            var random = new Random(3);
            var q = new QueryBuilder(0, 1000000000);
            for (int i = 0; i < 10000; i++)
            {
                int chest = random.Next(60), n = random.Next(1, 100);
                q.Add(Took(i * 1000, random.Next(1, 9), chest, "Wood:1:" + (random.Next(2) == 0 ? n : -n)));
            }
            q.Add(Took(5000500, 50, 3, "IronScrap:1:-85"));
            QueryResult r = QueryCodec.Decode(QueryCodec.Encode(q.Finish(0, _ => null)));
            Check(r.Containers.Count == 10001 && r.Players.Exists(p => p.Id == 50), "lost records");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<ChestGroup> g = ChestSummary.Build(r.Containers, 0, 1000000000, new ChestFilter());
            Check(g[0].Player == 50 && !g[0].AlsoDeposits, "top is " + g[0].Player);
            Check(g.Count < 60, "rows " + g.Count);
            Console.WriteLine("     10,001 visits became " + g.Count + " rows in " + clock.ElapsedMilliseconds + " ms");
        });
        Test("chest records can't push out destruction", () =>
        {
            var q = new QueryBuilder(0, 1000000);
            for (int i = 0; i <= QueryBuilder.MaxContainers + 5; i++) q.Add(Took(i, 7, 1, "Wood:1:-1"));
            q.Add(Destroyed(900000));
            QueryResult r = q.Finish(0, _ => null);
            Check(r.Events.Count == 1 && r.EventsCutAt == 0 && r.Containers.Count == QueryBuilder.MaxContainers && r.ContainersCutAt == QueryBuilder.MaxContainers);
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
            string text = report.ToText(id => "P" + id, id => "Steam_" + id, p => p, i => i);
            Check(text.Contains("P7 (Steam_7)") && text.Contains("likely: P7, built by P99") && text.Contains("DESTROYED (1)"), text);
            Check(!text.Contains("INCIDENTS"), "one event is no incident");
            var raid = new QueryResult();
            for (int i = 0; i < 6; i++) raid.Events.Add(Hit(5000 + i, 7, 0));
            string raidText = AreaReport.Create(raid, "World", 0, 0, 60, 0, 10000).ToText(id => "P" + id, id => "Steam_" + id, p => p, i => i);
            Check(raidText.Contains("INCIDENTS (1)") && raidText.Contains("P7 destroyed 6 of P99's pieces (likely, 0 confirmed)"), raidText);
            Check(!text.Contains("Chests"), "chest lines without chest data");
            data.Containers.Add(Took(6000, 7, 0, "Coins:1:-90", "SwordIron:3:-1"));
            text = AreaReport.Create(data, "World", 0, 0, 60, 0, 10000).ToText(id => "P" + id, id => "Steam_" + id, p => p, i => i);
            Check(text.Contains("took 91 items from 1 chest, emptied 1") && text.Contains("P7 took from P99's piece_chest, emptied: 90 Coins, 1 SwordIron (level 3)"), text);
            Check(AreaReport.Create(data, "World", 500, 20, 60, 0, 10000).Events.Count == 0, "event outside the area");
        });
        Test("server removals are counted in a report, but never listed or called theft", () =>
        {
            var data = new QueryResult();
            for (int i = 0; i < 300; i++) data.Events.Add(Hit(1000 + i, 0, 0, Confidence.Server));
            data.Events.Add(Hit(5000, 7, 0));
            LogRecord chest = Took(3000, 0, 0, "Wood:1:-50");
            chest.Confidence = Confidence.Server;
            data.Containers.Add(chest);
            AreaReport report = AreaReport.Create(data, "World", 0, 0, 60, 0, 10000);
            string text = report.ToText(id => "P" + id, id => "Steam_" + id, p => p, i => i);
            Check(text.Contains("DESTROYED (1)") && text.Contains("likely: P7, built by P99") && text.Contains("also removed 300 pieces here"), text);
            Check(report.Chests.Count == 0 && !text.Contains("TAKEN FROM"), "a chest replaced by the server is not theft");
        });
        Test("every event ends up in exactly one case, with a careful sentence", () =>
        {
            string Name(long id) => "P" + id;
            string Title(Case c) => c.Title(Name, p => p);
            var events = new List<LogRecord>();
            for (int i = 0; i < 6; i++) events.Add(Hit(1000 + i, 7, i, i < 4 ? Confidence.Confirmed : Confidence.Likely));
            for (int i = 0; i < 5; i++) events.Add(Hit(2000 + i, 0, 500 + i, Confidence.Unclear));
            events.Add(Hit(900000, 8, 0));
            events.Add(Hit(900001, 0, 0, Confidence.Server));
            events.Add(new LogRecord { Type = RecordType.Build, Time = 900002, Player = 8, Prefab = "bed", Builder = 8 });
            List<Case> cases = CaseBuilder.FromEvents(events);
            Check(cases.Count == 5, "cases: " + cases.Count);
            int covered = 0;
            foreach (Case c in cases) covered += c.Events.Count;
            Check(covered == events.Count, "covered " + covered);
            Check(Title(cases[0]) == "P7 probably destroyed 6 of P99's pieces" && cases[0].Certainty(Name) == "Likely. 4 of 6 confirmed" && cases[0].Serious, Title(cases[0]));
            Check(Title(cases[1]) == "5 of P99's pieces were destroyed, culprit unclear" && cases[1].Certainty(Name) == "Unclear. Nearby: P7, P8", Title(cases[1]));
            Check(Title(cases[2]) == "P8 probably destroyed P99's wood_wall" && !cases[2].Serious, Title(cases[2]));
            Check(Title(cases[3]) == "The server removed P99's wood_wall", Title(cases[3]));
            Check(Title(cases[4]) == "P8 built bed" && cases[4].Certainty(Name) == "", Title(cases[4]));
        });
        Test("chest cases never call a likely break certain", () =>
        {
            LogRecord broken = Took(3000, 7, 2, "Wood:1:-50");
            broken.Confidence = Confidence.Likely;
            LogRecord unknown = Took(4000, 0, 3, "Wood:1:-50");
            unknown.Confidence = Confidence.Unclear;
            var records = new List<LogRecord> { Took(1000, 7, 1, "Coins:1:-95"), broken, unknown, Took(5000, 8, 1, "Coins:1:-2") };
            List<Case> cases = CaseBuilder.FromChests(ChestSummary.Build(records, 0, 10000, new ChestFilter()));
            string Title(long player) => cases.Find(c => c.Player == player).Title(id => "P" + id, p => p);
            Check(Title(7) == "P7 emptied 1 of P99's chests and probably broke 1", Title(7));
            Check(Title(0) == "1 of P99's chests was broken, culprit unclear", Title(0));
            Check(Title(8) == "P8 took 2 items from P99's chest", Title(8));
            cases.Sort(CaseBuilder.ByImportance);
            Check(cases[2].Player == 8, "normal use must come last");
        });
        Test("time inside the circle is split when the player leaves and returns", () =>
        {
            Track t = Build(0, 100000, 0, Pos(1000, 0, 0), Pos(11000, 100, 0), Pos(21000, 0, 0), Pos(31000, 0, 0));
            List<KeyValuePair<long, long>> spans = NearbyFinder.Spans(t, 0, 0, 50, 0, 31000);
            Check(spans.Count == 2 && spans[0].Key == 1000 && spans[0].Value == 6000 && spans[1].Key == 16000 && spans[1].Value == 31000,
                string.Join(" ", spans));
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

    /// <summary>A visit to chest number n, built by player 99, that held 100 items.</summary>
    private static LogRecord Took(long time, long player, int n, params string[] items) => new LogRecord
    {
        Type = RecordType.Container, Time = time, Player = player, Prefab = "piece_chest", X = n, Y = 30, Z = 0, Builder = 99, Held = 100,
        Items = Array.ConvertAll(items, i => ItemChange.FromKey(i.Substring(0, i.LastIndexOf(':')), int.Parse(i.Substring(i.LastIndexOf(':') + 1), CultureInfo.InvariantCulture)))
    };

    private static Dictionary<string, int> Items(params object[] pairs)
    {
        var d = new Dictionary<string, int>();
        for (int i = 0; i < pairs.Length; i += 2) d[(string)pairs[i]] = (int)pairs[i + 1];
        return d;
    }

    private static string Changes(LogRecord r) => string.Join(" ", Array.ConvertAll(r.Items, i => i.Key + ":" + i.Delta));

    private static LogRecord Hit(long time, long player, float x, Confidence confidence = Confidence.Likely) => new LogRecord
    {
        Type = RecordType.Destroy, Time = time, Player = player, Confidence = confidence, Prefab = "wood_wall", X = x, Builder = 99, Nearby = new long[] { 7, 8 }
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
