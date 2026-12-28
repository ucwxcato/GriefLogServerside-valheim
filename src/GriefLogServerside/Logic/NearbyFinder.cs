using System;
using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    /// <summary>One player's presence and actions around a spot.</summary>
    public sealed class Visit
    {
        public long Player;
        public bool WasThere;
        public long First, Last;
        public long DurationMs;
        public float Closest = float.MaxValue;
        public int Destroyed, Built;
        /// <summary>How many of the destroyed pieces the server saw this player hit.</summary>
        public int Confirmed;
        /// <summary>From containers of other players.</summary>
        public int ItemsTaken, ChestsTaken, ChestsEmptied, ChestsBroken;
    }

    public static class NearbyFinder
    {
        public static List<Visit> Find(IEnumerable<Track> tracks, IEnumerable<LogRecord> events, float x, float z, float radius, long from, long to,
            IEnumerable<ChestGroup> chests = null)
        {
            var visits = new Dictionary<long, Visit>();
            foreach (Track track in tracks)
            {
                Walk(track, x, z, radius, from, to, (enter, leave, closest) => AddPresence(Get(visits, track.Player), enter, leave, closest));
            }

            foreach (LogRecord e in events)
            {
                if (e.Player == 0 || e.Time < from || e.Time > to || !Within(e, x, z, radius)) continue;
                Visit v = Get(visits, e.Player);
                if (e.Type == RecordType.Destroy) v.Destroyed++; else v.Built++;
                if (e.Confidence == Confidence.Confirmed) v.Confirmed++;
            }

            if (chests != null)
            {
                foreach (ChestGroup g in chests)
                {
                    if (g.Player == 0) continue;
                    Visit v = Get(visits, g.Player);
                    v.ItemsTaken += g.Taken;
                    v.ChestsTaken += g.TakenFrom;
                    v.ChestsEmptied += g.Emptied;
                    v.ChestsBroken += g.Broken;
                }
            }

            var result = new List<Visit>(visits.Values);
            result.Sort((p, q) =>
            {
                int c = q.Destroyed.CompareTo(p.Destroyed);
                if (c == 0) c = (q.ChestsEmptied + q.ChestsBroken).CompareTo(p.ChestsEmptied + p.ChestsBroken);
                if (c == 0) c = q.DurationMs.CompareTo(p.DurationMs);
                return c != 0 ? c : p.Player.CompareTo(q.Player);
            });
            return result;
        }

        /// <summary>When the player was inside the circle. Stretches that touch are joined.</summary>
        public static List<KeyValuePair<long, long>> Spans(Track track, float x, float z, float radius, long from, long to)
        {
            var spans = new List<KeyValuePair<long, long>>();
            Walk(track, x, z, radius, from, to, (enter, leave, closest) =>
            {
                int last = spans.Count - 1;
                if (last >= 0 && enter - spans[last].Value <= 1000) spans[last] = new KeyValuePair<long, long>(spans[last].Key, Math.Max(leave, spans[last].Value));
                else spans.Add(new KeyValuePair<long, long>(enter, leave));
            });
            return spans;
        }

        private static void Walk(Track track, float x, float z, float radius, long from, long to, Action<long, long, float> inside)
        {
            List<TrackPoint> pts = track.Points;
            for (int i = 0; i < pts.Count; i++)
            {
                TrackPoint a = pts[i];
                bool joined = i + 1 < pts.Count && !pts[i + 1].IsStart;
                TrackPoint b = joined ? pts[i + 1] : a;
                if (b.Time < from || a.Time > to) continue;
                if (Clip(a, b, x, z, radius, from, to, out long enter, out long leave, out float closest)) inside(enter, leave, closest);
            }
        }

        public static bool Within(LogRecord e, float x, float z, float radius)
        {
            float dx = e.X - x, dz = e.Z - z;
            return dx * dx + dz * dz <= radius * radius;
        }

        private static Visit Get(Dictionary<long, Visit> visits, long player)
        {
            if (!visits.TryGetValue(player, out Visit v)) visits[player] = v = new Visit { Player = player };
            return v;
        }

        private static void AddPresence(Visit v, long enter, long leave, float closest)
        {
            v.First = v.WasThere ? Math.Min(v.First, enter) : enter;
            v.Last = v.WasThere ? Math.Max(v.Last, leave) : leave;
            v.WasThere = true;
            v.DurationMs += leave - enter;
            v.Closest = Math.Min(v.Closest, closest);
        }

        /// <summary>The part of the walk from a to b that lies inside the circle and the time range.</summary>
        private static bool Clip(TrackPoint a, TrackPoint b, float x, float z, float radius, long from, long to,
            out long enter, out long leave, out float closest)
        {
            enter = leave = 0;
            closest = 0;
            double span = b.Time - a.Time;
            double t0 = span > 0 ? Math.Max(0, (from - a.Time) / span) : 0;
            double t1 = span > 0 ? Math.Min(1, (to - a.Time) / span) : 0;

            double dx = b.X - a.X, dz = b.Z - a.Z, fx = a.X - x, fz = a.Z - z;
            double qa = dx * dx + dz * dz, qb = 2 * (fx * dx + fz * dz), qc = fx * fx + fz * fz - (double)radius * radius;
            if (qa < 1e-6)
            {
                if (qc > 0) return false;
            }
            else
            {
                double d = qb * qb - 4 * qa * qc;
                if (d < 0) return false;
                d = Math.Sqrt(d);
                t0 = Math.Max(t0, (-qb - d) / (2 * qa));
                t1 = Math.Min(t1, (-qb + d) / (2 * qa));
            }
            if (t0 > t1) return false;

            enter = a.Time + (long)Math.Round(t0 * span);
            leave = a.Time + (long)Math.Round(t1 * span);
            double tc = qa < 1e-6 ? t0 : Math.Min(t1, Math.Max(t0, -qb / (2 * qa)));
            double cx = fx + dx * tc, cz = fz + dz * tc;
            closest = (float)Math.Sqrt(cx * cx + cz * cz);
            return true;
        }
    }
}
