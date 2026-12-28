using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GriefLogServerside.Logic
{
    /// <summary>Who was at one spot and what happened there, on screen and as text to paste elsewhere.</summary>
    public sealed class AreaReport
    {
        private const int MaxListed = 200;

        public string World = "";
        public float X, Z, Radius;
        public long From, To;
        public List<Visit> Visits = new List<Visit>();
        public List<LogRecord> Events = new List<LogRecord>();
        /// <summary>Containers of other players that someone took from or broke here.</summary>
        public List<ChestUse> Chests = new List<ChestUse>();

        public static AreaReport Create(QueryResult data, string world, float x, float z, float radius, long from, long to)
        {
            var report = new AreaReport { World = world, X = x, Z = z, Radius = radius, From = from, To = to };
            List<ChestGroup> chests = ChestSummary.Build(data.Containers, from, to, new ChestFilter { Matches = r => !r.ByServer && NearbyFinder.Within(r, x, z, radius) });
            foreach (ChestGroup g in chests) report.Chests.AddRange(g.Uses);
            report.Visits = NearbyFinder.Find(data.Tracks, data.Events, x, z, radius, from, to, chests);
            foreach (LogRecord e in data.Events)
                if (e.Time >= from && e.Time <= to && NearbyFinder.Within(e, x, z, radius)) report.Events.Add(e);
            return report;
        }

        public static string Explain(Confidence c)
        {
            switch (c)
            {
                case Confidence.Confirmed: return "The server saw this player hit or remove the piece just before it was destroyed.";
                case Confidence.Likely: return "This was the only player nearby. A monster or a collapse is still possible.";
                case Confidence.Server: return "The server itself removed the piece. This is usually another mod replacing or cleaning up pieces.";
                default: return "The server could not tell who did it. Check who was nearby.";
            }
        }

        public string ToText(Func<long, string> playerName, Func<long, string> platformId, Func<string, string> pieceName, Func<string, string> itemName)
        {
            var sb = new StringBuilder();
            sb.AppendLine("GRIEF LOG REPORT");
            sb.AppendLine("World:    " + World);
            sb.AppendLine("Location: X " + Number(X) + ", Z " + Number(Z) + " (within " + Number(Radius) + " m)");
            sb.AppendLine("Period:   " + TimeRange.Stamp(From) + " to " + TimeRange.Stamp(To) + " (UTC" + TimeRange.ToLocal(From).ToString("zzz", CultureInfo.InvariantCulture) + ")");
            sb.AppendLine();

            sb.AppendLine("PLAYERS");
            if (Visits.Count == 0) sb.AppendLine("Nobody was recorded here.");
            foreach (Visit v in Visits)
            {
                sb.AppendLine(playerName(v.Player) + " (" + platformId(v.Player) + ")");
                if (v.WasThere)
                    sb.AppendLine("  Present:   " + TimeRange.Stamp(v.First) + " to " + TimeRange.Stamp(v.Last) + ", " + TimeRange.Duration(v.DurationMs)
                        + " in total, closest " + Number(v.Closest) + " m");
                sb.AppendLine("  Destroyed: " + v.Destroyed + (v.Destroyed > 0 ? " (" + v.Confirmed + " confirmed)" : "") + "   Built: " + v.Built);
                string chests = ChestLine(v);
                if (chests.Length > 0) sb.AppendLine("  Chests:    " + chests);
            }
            sb.AppendLine();

            List<Incident> incidents = IncidentBuilder.Find(Events).FindAll(i => i.Type == RecordType.Destroy && !i.Own);
            if (incidents.Count > 0)
            {
                sb.AppendLine("INCIDENTS (" + incidents.Count + ")");
                foreach (Incident i in incidents)
                {
                    sb.Append(TimeRange.Stamp(i.First)).Append(" to ").Append(TimeRange.Stamp(i.Last)).Append("  ");
                    sb.Append(i.Player != 0 ? playerName(i.Player) + " destroyed " : "Culprit unclear, destroyed ").Append(i.Describe(playerName));
                    if (i.Player != 0) sb.Append(" (").Append(i.Confidence.ToString().ToLowerInvariant()).Append(", ").Append(i.Confirmed).Append(" confirmed)");
                    else if (i.Nearby().Count > 0) sb.Append(", nearby: ").Append(string.Join(", ", i.Nearby().ConvertAll(id => playerName(id))));
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

            // Destruction first, so a cut list never hides it.
            foreach (RecordType type in new[] { RecordType.Destroy, RecordType.Build })
            {
                List<LogRecord> list = Events.FindAll(e => e.Type == type && !e.ByServer);
                sb.AppendLine((type == RecordType.Destroy ? "DESTROYED (" : "BUILT (") + list.Count + ")");
                for (int i = 0; i < list.Count && i < MaxListed; i++)
                {
                    LogRecord e = list[i];
                    sb.Append(TimeRange.Stamp(e.Time)).Append("  ").Append(pieceName(e.Prefab));
                    if (type == RecordType.Build) sb.Append(", by ").Append(playerName(e.Player));
                    else
                    {
                        sb.Append(", ").Append(e.Confidence.ToString().ToLowerInvariant());
                        if (e.Player != 0) sb.Append(": ").Append(playerName(e.Player));
                        sb.Append(", built by ").Append(playerName(e.Builder));
                        if (e.Confidence == Confidence.Unclear && e.Nearby.Length > 0)
                            sb.Append(", nearby: ").Append(string.Join(", ", Array.ConvertAll(e.Nearby, id => playerName(id))));
                    }
                    sb.AppendLine();
                }
                if (list.Count > MaxListed) sb.AppendLine("... and " + (list.Count - MaxListed) + " more");
                sb.AppendLine();
            }

            // Mods that replace pieces can cause hundreds of these. Listing them would hide what players did.
            int byServer = Events.FindAll(e => e.ByServer).Count;
            if (byServer > 0) sb.AppendLine("The server itself also removed " + byServer + (byServer == 1 ? " piece" : " pieces") + " here. " + (byServer == 1 ? "It is" : "They are") + " not listed.").AppendLine();

            if (Chests.Count > 0)
            {
                sb.AppendLine("TAKEN FROM OTHER PLAYERS' CHESTS (" + Chests.Count + ")");
                sb.AppendLine("Taking items isn't proof of theft. Friends often share chests.");
                for (int i = 0; i < Chests.Count && i < MaxListed; i++)
                {
                    ChestUse c = Chests[i];
                    sb.Append(TimeRange.Stamp(c.First)).Append("  ").Append(c.Player != 0 ? playerName(c.Player) : "Culprit unclear");
                    sb.Append(c.Broken ? " broke (" + c.Confidence.ToString().ToLowerInvariant() + ") " : " took from ").Append(playerName(c.Owner)).Append("'s ").Append(pieceName(c.Prefab));
                    if (c.Emptied) sb.Append(", emptied");
                    if (c.AlsoDeposits) sb.Append(", also stores items here");
                    sb.Append(": ").AppendLine(ItemList(c.TakenItems, itemName));
                }
                if (Chests.Count > MaxListed) sb.AppendLine("... and " + (Chests.Count - MaxListed) + " more");
                sb.AppendLine();
            }

            sb.AppendLine("CONFIDENCE");
            foreach (Confidence c in new[] { Confidence.Confirmed, Confidence.Likely, Confidence.Unclear, Confidence.Server })
                sb.AppendLine(c.ToString().ToLowerInvariant() + ": " + Explain(c));
            return sb.ToString();
        }

        /// <summary>Pieces destroyed here that the server can't pin on anyone.</summary>
        public int Unclear => Events.FindAll(e => e.Type == RecordType.Destroy && e.Confidence == Confidence.Unclear).Count;

        /// <summary>"Destroyed 62 (41 confirmed), emptied 2". What one player did here.</summary>
        public static string ActionLine(Visit v)
        {
            var parts = new List<string>();
            if (v.Destroyed > 0) parts.Add("destroyed " + v.Destroyed + (v.Confirmed == v.Destroyed ? "" : v.Confirmed > 0 ? " (" + v.Confirmed + " confirmed)" : " (likely)"));
            if (v.Built > 0) parts.Add("built " + v.Built);
            string chests = ChestLine(v);
            if (chests.Length > 0) parts.Add(chests);
            string text = string.Join(", ", parts);
            return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text.Substring(1) : "Did nothing that is recorded";
        }

        /// <summary>One line about other players' containers, or empty.</summary>
        public static string ChestLine(Visit v)
        {
            var parts = new List<string>();
            if (v.ChestsTaken > 0) parts.Add("took " + v.ItemsTaken + " items from " + v.ChestsTaken + (v.ChestsTaken == 1 ? " chest" : " chests"));
            if (v.ChestsEmptied > 0) parts.Add("emptied " + v.ChestsEmptied);
            if (v.ChestsBroken > 0) parts.Add("broke " + v.ChestsBroken);
            return string.Join(", ", parts);
        }

        /// <summary>"30 Coins, 1 Iron sword (level 3)". Takes the keys of <see cref="ItemChange"/>.</summary>
        public static string ItemList(IEnumerable<KeyValuePair<string, int>> items, Func<string, string> itemName)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> pair in items)
            {
                ItemChange item = ItemChange.FromKey(pair.Key, pair.Value);
                parts.Add(pair.Value + " " + itemName(item.Name) + (item.Quality > 1 ? " (level " + item.Quality + ")" : ""));
            }
            return string.Join(", ", parts);
        }

        private static string Number(float v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
