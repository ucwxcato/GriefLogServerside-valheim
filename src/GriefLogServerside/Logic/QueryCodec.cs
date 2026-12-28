using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace GriefLogServerside.Logic
{
    public enum QueryStatus { Ok, NotAdmin, WrongProtocol, NotRecording, BadRange, RangeTooLong, Failed }

    public sealed class QueryResult
    {
        public long From, To;
        /// <summary>Set when there were too many events. Events after this time are missing.</summary>
        public long EventsCutAt;
        public int DamagedLines;
        /// <summary>Trails keep at most one point per this many milliseconds.</summary>
        public long SpacingMs;
        public List<PlayerInfo> Players = new List<PlayerInfo>();
        public List<Track> Tracks = new List<Track>();
        public List<LogRecord> Events = new List<LogRecord>();
        /// <summary>Container use, in time order. It has its own limit, so it can never push out destruction.</summary>
        public List<LogRecord> Containers = new List<LogRecord>();
        public long ContainersCutAt;
    }

    public static class QueryCodec
    {
        public const int Protocol = 2;
        public const int ChunkSize = 32 * 1024;
        private const int MaxChunks = 4096;

        public static byte[] Encode(QueryResult r)
        {
            using (var memory = new MemoryStream())
            {
                using (var deflate = new DeflateStream(memory, CompressionMode.Compress, true))
                using (var w = new BinaryWriter(deflate, Encoding.UTF8))
                {
                    w.Write(r.From);
                    w.Write(r.To);
                    w.Write(r.EventsCutAt);
                    w.Write(r.DamagedLines);
                    w.Write(r.SpacingMs);

                    w.Write(r.Players.Count);
                    foreach (PlayerInfo p in r.Players)
                    {
                        w.Write(p.Id);
                        w.Write(p.PlatformId);
                        w.Write(p.Name);
                    }

                    w.Write(r.Tracks.Count);
                    foreach (Track t in r.Tracks)
                    {
                        w.Write(t.Player);
                        w.Write(t.Points.Count);
                        foreach (TrackPoint p in t.Points)
                        {
                            w.Write(p.Time);
                            w.Write(p.X);
                            w.Write(p.Z);
                            w.Write((byte)p.Flags);
                        }
                    }

                    w.Write(r.Events.Count);
                    foreach (LogRecord e in r.Events)
                    {
                        w.Write((byte)e.Type);
                        w.Write((byte)e.Confidence);
                        w.Write(e.Time);
                        w.Write(e.Player);
                        w.Write(e.Prefab);
                        w.Write(e.X);
                        w.Write(e.Y);
                        w.Write(e.Z);
                        w.Write(e.Builder);
                        w.Write((ushort)e.Nearby.Length);
                        foreach (long id in e.Nearby) w.Write(id);
                    }

                    w.Write(r.ContainersCutAt);
                    w.Write(r.Containers.Count);
                    foreach (LogRecord e in r.Containers)
                    {
                        w.Write((byte)e.Confidence);
                        w.Write(e.Time);
                        w.Write(e.Player);
                        w.Write(e.Prefab);
                        w.Write(e.X);
                        w.Write(e.Y);
                        w.Write(e.Z);
                        w.Write(e.Builder);
                        w.Write(e.Held);
                        w.Write((ushort)e.Items.Length);
                        foreach (ItemChange item in e.Items)
                        {
                            w.Write(item.Name);
                            w.Write(item.Quality);
                            w.Write(item.Delta);
                        }
                    }
                }
                return memory.ToArray();
            }
        }

        /// <summary>Throws on damaged data.</summary>
        public static QueryResult Decode(byte[] data)
        {
            using (var memory = new MemoryStream(data))
            using (var deflate = new DeflateStream(memory, CompressionMode.Decompress))
            using (var r = new BinaryReader(deflate, Encoding.UTF8))
            {
                var result = new QueryResult
                {
                    From = r.ReadInt64(), To = r.ReadInt64(), EventsCutAt = r.ReadInt64(), DamagedLines = r.ReadInt32(), SpacingMs = r.ReadInt64()
                };
                for (int n = r.ReadInt32(); n > 0; n--)
                    result.Players.Add(new PlayerInfo { Id = r.ReadInt64(), PlatformId = r.ReadString(), Name = r.ReadString() });
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var track = new Track { Player = r.ReadInt64() };
                    for (int m = r.ReadInt32(); m > 0; m--)
                        track.Points.Add(new TrackPoint { Time = r.ReadInt64(), X = r.ReadSingle(), Z = r.ReadSingle(), Flags = (PointFlags)r.ReadByte() });
                    result.Tracks.Add(track);
                }
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var e = new LogRecord
                    {
                        Type = (RecordType)r.ReadByte(), Confidence = (Confidence)r.ReadByte(), Time = r.ReadInt64(), Player = r.ReadInt64(),
                        Prefab = r.ReadString(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Builder = r.ReadInt64()
                    };
                    e.Nearby = new long[r.ReadUInt16()];
                    for (int i = 0; i < e.Nearby.Length; i++) e.Nearby[i] = r.ReadInt64();
                    result.Events.Add(e);
                }
                result.ContainersCutAt = r.ReadInt64();
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var e = new LogRecord
                    {
                        Type = RecordType.Container, Confidence = (Confidence)r.ReadByte(), Time = r.ReadInt64(), Player = r.ReadInt64(),
                        Prefab = r.ReadString(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Builder = r.ReadInt64(), Held = r.ReadInt32()
                    };
                    e.Items = new ItemChange[r.ReadUInt16()];
                    for (int i = 0; i < e.Items.Length; i++)
                        e.Items[i] = new ItemChange { Name = r.ReadString(), Quality = r.ReadInt32(), Delta = r.ReadInt32() };
                    result.Containers.Add(e);
                }
                return result;
            }
        }

        public static int ChunkCount(byte[] data) => Math.Max(1, (data.Length + ChunkSize - 1) / ChunkSize);

        public static byte[] Chunk(byte[] data, int index)
        {
            int start = index * ChunkSize;
            var chunk = new byte[Math.Min(ChunkSize, data.Length - start)];
            Buffer.BlockCopy(data, start, chunk, 0, chunk.Length);
            return chunk;
        }

        /// <summary>Puts one reply back together. Chunks may arrive in any order or twice.</summary>
        public sealed class Assembler
        {
            private byte[][] _chunks;
            public int Received { get; private set; }
            public int Total => _chunks == null ? 0 : _chunks.Length;

            /// <summary>Returns the whole message once complete, otherwise null. Throws on impossible values.</summary>
            public byte[] Add(int index, int count, byte[] data)
            {
                if (count < 1 || count > MaxChunks || index < 0 || index >= count || data.Length > ChunkSize || (_chunks != null && _chunks.Length != count))
                    throw new InvalidDataException("Damaged reply");
                if (_chunks == null) _chunks = new byte[count][];
                if (_chunks[index] != null) return null;
                _chunks[index] = data;
                if (++Received < count) return null;

                var all = new MemoryStream();
                foreach (byte[] c in _chunks) all.Write(c, 0, c.Length);
                return all.ToArray();
            }
        }
    }

    /// <summary>Collects one query while the log files are read.</summary>
    public sealed class QueryBuilder
    {
        public const int MaxEvents = 50000;
        public const int MaxContainers = 50000;
        private const int PointsPerPlayer = 10000;

        private readonly QueryResult _result;
        private readonly TrackBuilder _tracks;

        public QueryBuilder(long from, long to)
        {
            long spacing = (to - from) / PointsPerPlayer;
            _result = new QueryResult { From = from, To = to, SpacingMs = spacing };
            _tracks = new TrackBuilder(from, to, spacing);
        }

        public void Add(LogRecord r)
        {
            if (r.Type == RecordType.Container)
            {
                if (r.Time < _result.From || _result.ContainersCutAt != 0) return;
                if (_result.Containers.Count < MaxContainers) _result.Containers.Add(r);
                else _result.ContainersCutAt = r.Time;
            }
            else if (r.Type != RecordType.Build && r.Type != RecordType.Destroy) _tracks.Add(r);
            else if (r.Time < _result.From || _result.EventsCutAt != 0) return;
            else if (_result.Events.Count < MaxEvents) _result.Events.Add(r);
            else _result.EventsCutAt = r.Time;
        }

        public QueryResult Finish(int damagedLines, Func<long, PlayerInfo> findPlayer)
        {
            _result.DamagedLines = damagedLines;
            _result.Tracks = _tracks.Finish();
            // A visit is written when it ends, so records of two overlapping visits can be swapped.
            _result.Containers.Sort((a, b) => a.Time.CompareTo(b.Time));
            var ids = new HashSet<long>();
            foreach (Track t in _result.Tracks) ids.Add(t.Player);
            foreach (LogRecord e in _result.Events)
            {
                ids.Add(e.Player);
                ids.Add(e.Builder);
                foreach (long id in e.Nearby) ids.Add(id);
            }
            foreach (LogRecord e in _result.Containers)
            {
                ids.Add(e.Player);
                ids.Add(e.Builder);
            }
            ids.Remove(0);
            foreach (long id in ids) _result.Players.Add(findPlayer(id) ?? new PlayerInfo { Id = id });
            return _result;
        }
    }
}
