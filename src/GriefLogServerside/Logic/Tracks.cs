using System;
using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    [Flags]
    public enum PointFlags : byte { None = 0, Start = 1, Inside = 2 }

    public struct TrackPoint
    {
        public long Time;
        public float X, Z;
        public PointFlags Flags;

        /// <summary>First point after a join, portal or gap. Never connect it to the point before.</summary>
        public bool IsStart => (Flags & PointFlags.Start) != 0;
        public bool IsInside => (Flags & PointFlags.Inside) != 0;
    }

    public sealed class Track
    {
        public long Player;
        public List<TrackPoint> Points = new List<TrackPoint>();

        /// <summary>Index of the last point at or before the time, or -1.</summary>
        public int IndexAt(long time)
        {
            int lo = 0, hi = Points.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Points[mid].Time <= time) lo = mid + 1; else hi = mid;
            }
            return lo - 1;
        }

        /// <summary>Where the player was. False when they were offline or not recorded.</summary>
        public bool TryPositionAt(long time, out float x, out float z, out bool inside)
        {
            x = z = 0;
            inside = false;
            int i = IndexAt(time);
            if (i < 0) return false;
            TrackPoint a = Points[i];
            x = a.X;
            z = a.Z;
            inside = a.IsInside;
            if (a.Time == time) return true;
            if (i + 1 >= Points.Count || Points[i + 1].IsStart) return false;
            TrackPoint b = Points[i + 1];
            float t = (time - a.Time) / (float)(b.Time - a.Time);
            x += (b.X - a.X) * t;
            z += (b.Z - a.Z) * t;
            return true;
        }
    }

    /// <summary>Turns records, in time order, into thinned trails that are split where a line would lie.</summary>
    public sealed class TrackBuilder
    {
        /// <summary>How far before the range to start reading, to know where players already were.</summary>
        public const long LeadMs = GapMs;
        // A player who stands still is recorded once a minute.
        private const long GapMs = 90000;
        private const float JumpMeters = 80f;
        private const float JumpSpeed = 40f;
        private const float InsideHeight = 3000f;

        private sealed class State
        {
            public Track Track;
            public bool Open;       // online, with a last position
            public bool Emitted;    // this segment already has a point
            public TrackPoint Last;
            public bool HasPending; // Last was skipped by thinning
        }

        private readonly long _from, _to, _spacing;
        private readonly Dictionary<long, State> _states = new Dictionary<long, State>();

        public TrackBuilder(long from, long to, long spacingMs)
        {
            _from = from;
            _to = to;
            _spacing = spacingMs;
        }

        public void Add(LogRecord r)
        {
            if (!_states.TryGetValue(r.Player, out State s))
            {
                if (r.Type != RecordType.Position) return;
                _states[r.Player] = s = new State { Track = new Track { Player = r.Player } };
            }

            switch (r.Type)
            {
                case RecordType.Join:
                    Close(s);
                    break;
                case RecordType.Leave:
                    if (s.Open && r.Time - s.Last.Time <= GapMs) Extend(s, r.Time);
                    Close(s);
                    break;
                case RecordType.Position:
                    var p = new TrackPoint { Time = r.Time, X = r.X, Z = r.Z, Flags = r.Y > InsideHeight ? PointFlags.Inside : PointFlags.None };
                    if (s.Open && IsBreak(s.Last, p)) Close(s);
                    AddPoint(s, p);
                    break;
            }
        }

        public List<Track> Finish()
        {
            var tracks = new List<Track>();
            foreach (State s in _states.Values)
            {
                // No leave was recorded, so the player was still there at the end.
                if (s.Open && _to - s.Last.Time <= GapMs) Extend(s, _to);
                Close(s);
                if (s.Track.Points.Count > 0) tracks.Add(s.Track);
            }
            return tracks;
        }

        private static bool IsBreak(TrackPoint a, TrackPoint b)
        {
            long ms = b.Time - a.Time;
            if (ms > GapMs || ms < 0) return true;
            float dx = b.X - a.X, dz = b.Z - a.Z;
            double distance = Math.Sqrt(dx * dx + dz * dz);
            return distance > JumpMeters && distance > JumpSpeed * ms / 1000.0;
        }

        private void AddPoint(State s, TrackPoint p)
        {
            if (p.Time < _from)
            {
                s.Last = p;
                s.Open = true;
                return;
            }
            EmitLead(s);
            bool keep = !s.Emitted || p.IsInside != s.Last.IsInside
                || p.Time - s.Track.Points[s.Track.Points.Count - 1].Time >= _spacing;
            if (keep) Emit(s, p);
            s.HasPending = !keep;
            s.Last = p;
            s.Open = true;
        }

        /// <summary>The player was already online when the range starts: place them there from the first moment.</summary>
        private void EmitLead(State s)
        {
            if (!s.Open || s.Emitted || s.Last.Time >= _from) return;
            TrackPoint lead = s.Last;
            lead.Time = _from;
            Emit(s, lead);
        }

        private static void Emit(State s, TrackPoint p)
        {
            if (!s.Emitted) p.Flags |= PointFlags.Start;
            s.Track.Points.Add(p);
            s.Emitted = true;
        }

        /// <summary>Keeps the player at the last position until the given time.</summary>
        private void Extend(State s, long time)
        {
            if (time < _from || time <= s.Last.Time) return;
            TrackPoint p = s.Last;
            p.Time = time;
            p.Flags &= ~PointFlags.Start;
            EmitLead(s);
            if (s.HasPending) Emit(s, s.Last);
            Emit(s, p);
            s.HasPending = false;
        }

        private static void Close(State s)
        {
            if (s.Open && s.HasPending) Emit(s, s.Last);
            s.Open = s.Emitted = s.HasPending = false;
        }
    }
}
