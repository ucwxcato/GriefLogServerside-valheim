using System;
using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    /// <summary>A burst of building or destruction by one player in one place, shown as a single row.</summary>
    public sealed class Incident
    {
        public RecordType Type;
        /// <summary>0 when the culprit is unclear.</summary>
        public long Player;
        /// <summary>The player destroyed their own pieces, such as when rebuilding.</summary>
        public bool Own;
        public readonly List<LogRecord> Events = new List<LogRecord>();
        /// <summary>The least certain event decides, so a group never looks surer than its parts.</summary>
        public Confidence Confidence;
        public int Confirmed;

        public long First => Events[0].Time;
        public long Last => Events[Events.Count - 1].Time;

        public void Center(out float x, out float z)
        {
            double sx = 0, sz = 0;
            foreach (LogRecord e in Events)
            {
                sx += e.X;
                sz += e.Z;
            }
            x = (float)(sx / Events.Count);
            z = (float)(sz / Events.Count);
        }

        /// <summary>"62 of Astrid's pieces", "62 pieces of 3 players" or "160 pieces".</summary>
        public string Describe(Func<long, string> playerName)
        {
            string count = Events.Count + " ";
            if (Type == RecordType.Build) return count + "pieces";
            if (Own) return count + "own pieces";
            List<long> builders = Distinct(e => new[] { e.Builder });
            return builders.Count == 1 ? count + "of " + playerName(builders[0]) + "'s pieces" : count + "pieces of " + builders.Count + " players";
        }

        /// <summary>Everyone who was near at least one of the events.</summary>
        public List<long> Nearby() => Distinct(e => e.Nearby);

        private List<long> Distinct(Func<LogRecord, long[]> pick)
        {
            var ids = new List<long>();
            foreach (LogRecord e in Events)
                foreach (long id in pick(e))
                    if (!ids.Contains(id)) ids.Add(id);
            return ids;
        }
    }

    public static class IncidentBuilder
    {
        public const int MinimumEvents = 5;
        private const long MaxGapMs = 60000;
        private const float MaxJump = 60f;

        /// <summary>Finds the bursts in time-ordered events. Events that belong to none are left out.</summary>
        public static List<Incident> Find(IEnumerable<LogRecord> events)
        {
            // One player can work in two places at once only by standing between them, so one open burst per kind is enough.
            var open = new Dictionary<(RecordType, long, bool), Incident>();
            var all = new List<Incident>();
            foreach (LogRecord e in events)
            {
                if (e.Type == RecordType.Destroy && e.Confidence == Confidence.Server) continue;
                bool own = e.Type == RecordType.Destroy && e.Player != 0 && e.Player == e.Builder;
                var key = (e.Type, e.Player, own);
                if (!open.TryGetValue(key, out Incident incident) || !Continues(incident.Events[incident.Events.Count - 1], e))
                {
                    open[key] = incident = new Incident { Type = e.Type, Player = e.Player, Own = own, Confidence = e.Confidence };
                    all.Add(incident);
                }
                incident.Events.Add(e);
                if (e.Confidence > incident.Confidence) incident.Confidence = e.Confidence;
                if (e.Confidence == Confidence.Confirmed) incident.Confirmed++;
            }
            all.RemoveAll(i => i.Events.Count < MinimumEvents);
            return all;
        }

        private static bool Continues(LogRecord a, LogRecord b)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            return b.Time - a.Time <= MaxGapMs && dx * dx + dz * dz <= MaxJump * MaxJump;
        }
    }
}
