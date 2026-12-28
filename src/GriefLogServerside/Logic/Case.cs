using System;
using System.Collections.Generic;
using System.Globalization;

namespace GriefLogServerside.Logic
{
    public enum CaseKind { Destroyed, Built, Chests }

    /// <summary>One row for the admin: a burst, a single event, or one player's use of the chests in one base.</summary>
    public sealed class Case
    {
        public CaseKind Kind;
        /// <summary>0 when the culprit is unclear, or when the server did it.</summary>
        public long Player;
        /// <summary>The player destroyed their own pieces, such as when rebuilding.</summary>
        public bool Own;
        public List<LogRecord> Events = new List<LogRecord>();
        /// <summary>Only for chests.</summary>
        public ChestGroup Chests;
        public float X, Z;
        public long First, Last;
        /// <summary>The least certain part decides, so a case never looks surer than its parts.</summary>
        public Confidence Confidence;
        public int Confirmed;
        /// <summary>Worth looking at first.</summary>
        public bool Serious;

        public int Count => Kind == CaseKind.Chests ? Chests.Uses.Count : Events.Count;

        /// <summary>Stays the same when the same log is loaded again.</summary>
        public string Id => Kind + ":" + Player + ":" + Own + ":" + First + ":" + X.ToString(CultureInfo.InvariantCulture) + ":" + Z.ToString(CultureInfo.InvariantCulture);

        public List<long> Owners()
        {
            var ids = new List<long>();
            foreach (LogRecord e in Events) Add(ids, e.Builder);
            if (Chests != null) foreach (ChestUse u in Chests.Uses) Add(ids, u.Owner);
            return ids;
        }

        public List<long> Nearby()
        {
            var ids = new List<long>();
            foreach (LogRecord e in Events) foreach (long id in e.Nearby) Add(ids, id);
            return ids;
        }

        private static void Add(List<long> ids, long id)
        {
            if (!ids.Contains(id)) ids.Add(id);
        }

        /// <summary>A plain sentence. It says "probably" when the culprit is only likely, and names nobody when it's unclear.</summary>
        public string Title(Func<long, string> playerName, Func<string, string> pieceName)
        {
            string who = Player != 0 ? playerName(Player) : "";
            if (Kind == CaseKind.Built) return who + " built " + (Count == 1 ? pieceName(Events[0].Prefab) : Number(Count) + " pieces");

            List<long> owners = Owners();
            string whose = owners.Count == 1 ? playerName(owners[0]) + "'s" : owners.Count + " players'";
            if (Kind == CaseKind.Chests) return ChestTitle(who, whose);

            string what = Count == 1 ? whose + " " + pieceName(Events[0].Prefab) : Number(Count) + " of " + whose + " pieces";
            if (Confidence == Confidence.Server) return "The server removed " + what;
            if (Own) return who + " destroyed " + (Count == 1 ? "their own " + pieceName(Events[0].Prefab) : Number(Count) + " own pieces");
            if (Player == 0) return what + (Count == 1 ? " was" : " were") + " destroyed, culprit unclear";
            return who + (Confidence == Confidence.Likely ? " probably destroyed " : " destroyed ") + what;
        }

        private string ChestTitle(string who, string whose)
        {
            ChestGroup g = Chests;
            if (Player == 0) return Number(g.Broken) + " of " + whose + " chests " + (g.Broken == 1 ? "was" : "were") + " broken, culprit unclear";
            var parts = new List<string>();
            // Emptying is seen directly. Breaking has the same confidence levels as other destruction.
            string broke = Confidence == Confidence.Likely ? "probably broke " : "broke ";
            if (g.Emptied > 0) parts.Add("emptied " + g.Emptied + " of " + whose + " chests");
            else if (g.Taken > 0) parts.Add("took " + Plural(g.Taken, "item") + " from " + (g.TakenFrom == 1 ? whose + " chest" : g.TakenFrom + " of " + whose + " chests"));
            if (g.Broken > 0) parts.Add(broke + g.Broken + (parts.Count > 0 ? "" : " of " + whose + " chests"));
            if (parts.Count == 0) parts.Add("added " + Plural(g.Added, "item") + " to " + (g.Uses.Count == 1 ? whose + " chest" : whose + " chests"));
            return who + " " + string.Join(" and ", parts);
        }

        /// <summary>One short line about how sure it is. Empty for builds.</summary>
        public string Certainty(Func<long, string> playerName)
        {
            if (Kind == CaseKind.Built) return "";
            if (Kind == CaseKind.Chests)
            {
                if (Chests.AlsoDeposits) return "Also stores items here, so probably shared";
                return Chests.Broken > 0 && Player == 0 ? "Unclear" : "Taking items isn't proof of theft";
            }
            if (Own) return "Own pieces, probably rebuilding";
            if (Confidence == Confidence.Likely && Confirmed > 0) return "Likely. " + Confirmed + " of " + Count + " confirmed";
            if (Confidence == Confidence.Unclear)
            {
                List<long> near = Nearby();
                return near.Count == 0 ? "Unclear. Nobody was nearby" : "Unclear. Nearby: " + string.Join(", ", near.ConvertAll(id => playerName(id)));
            }
            return Confidence.ToString();
        }

        /// <summary>What that certainty means, in full sentences.</summary>
        public string Explanation()
        {
            if (Kind == CaseKind.Built || Own) return "";
            if (Kind == CaseKind.Chests)
                return Chests.AlsoDeposits ? "This player also puts items into the same chests." : "Friends often share chests, so ask before you act.";
            if (Confidence == Confidence.Likely && Confirmed > 0)
                return "The server saw the hit for " + Confirmed + " of them. For the rest, this was the only player nearby.";
            return AreaReport.Explain(Confidence);
        }

        private static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

        private static string Plural(int n, string word) => Number(n) + " " + word + (n == 1 ? "" : "s");
    }

    public static class CaseBuilder
    {
        /// <summary>Bursts become one case each. Every other event is a case of its own. Sorted by time.</summary>
        public static List<Case> FromEvents(List<LogRecord> events)
        {
            var cases = new List<Case>();
            var grouped = new HashSet<LogRecord>();
            foreach (Incident i in IncidentBuilder.Find(events))
            {
                i.Center(out float x, out float z);
                foreach (LogRecord e in i.Events) grouped.Add(e);
                cases.Add(new Case
                {
                    Kind = i.Type == RecordType.Destroy ? CaseKind.Destroyed : CaseKind.Built, Player = i.Player, Own = i.Own, Events = i.Events,
                    X = x, Z = z, First = i.First, Last = i.Last, Confidence = i.Confidence, Confirmed = i.Confirmed,
                    Serious = i.Type == RecordType.Destroy && !i.Own
                });
            }
            foreach (LogRecord e in events)
            {
                if (grouped.Contains(e)) continue;
                bool destroyed = e.Type == RecordType.Destroy;
                cases.Add(new Case
                {
                    Kind = destroyed ? CaseKind.Destroyed : CaseKind.Built, Player = e.Player, Own = destroyed && e.Player != 0 && e.Player == e.Builder,
                    Events = new List<LogRecord> { e }, X = e.X, Z = e.Z, First = e.Time, Last = e.Time,
                    Confidence = e.Confidence, Confirmed = e.Confidence == Confidence.Confirmed ? 1 : 0
                });
            }
            cases.Sort(ByTime);
            return cases;
        }

        public static List<Case> FromChests(List<ChestGroup> groups)
        {
            var cases = new List<Case>();
            foreach (ChestGroup g in groups)
            {
                var c = new Case { Kind = CaseKind.Chests, Player = g.Player, Chests = g, First = g.First, Last = g.Last, Serious = g.Suspicious > 0 };
                foreach (ChestUse u in g.Uses)
                {
                    c.X += u.X / g.Uses.Count;
                    c.Z += u.Z / g.Uses.Count;
                    if (u.Broken && u.Confidence > c.Confidence) c.Confidence = u.Confidence;
                }
                cases.Add(c);
            }
            return cases;
        }

        public static int ByTime(Case a, Case b)
        {
            int c = a.First.CompareTo(b.First);
            return c != 0 ? c : a.Kind.CompareTo(b.Kind);
        }

        /// <summary>Serious first, normal chest use last, otherwise by time.</summary>
        public static int ByImportance(Case a, Case b)
        {
            int c = Rank(a).CompareTo(Rank(b));
            return c != 0 ? c : ByTime(a, b);
        }

        private static int Rank(Case c) => c.Serious ? 0 : c.Kind == CaseKind.Chests ? 2 : 1;
    }
}
