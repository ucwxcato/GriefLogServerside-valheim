using System;
using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    /// <summary>Everything one player did with one container in the chosen time.</summary>
    public sealed class ChestUse
    {
        public long Player, Owner;
        public string Prefab;
        public float X, Y, Z;
        public long First, Last;
        public int Visits, Taken, Added;
        /// <summary>A single visit took nearly everything.</summary>
        public bool Emptied;
        /// <summary>The container was destroyed with items in it. Taken then counts what spilled out.</summary>
        public bool Broken;
        public Confidence Confidence;
        /// <summary>This player also stores items here, so taking some is probably normal.</summary>
        public bool AlsoDeposits;
        public readonly SortedDictionary<string, int> TakenItems = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public readonly SortedDictionary<string, int> AddedItems = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public bool Suspicious => (Emptied || Broken) && !AlsoDeposits;
    }

    /// <summary>One player's container use in one base.</summary>
    public sealed class ChestGroup
    {
        public long Player;
        public float X, Z;
        public long First = long.MaxValue, Last;
        public readonly List<ChestUse> Uses = new List<ChestUse>();
        public int Taken, Added, TakenFrom, Emptied, Broken, Spilled, Suspicious;
        public bool AlsoDeposits;
    }

    public sealed class ChestFilter
    {
        public bool Deposits, Own;
        public Func<long, bool> Player = id => true;
        public Func<LogRecord, bool> Matches = r => true;
    }

    /// <summary>Turns thousands of container visits into a short list with the suspicious ones first.</summary>
    public static class ChestSummary
    {
        private const float AreaRadius = 30f;
        private const int EmptiedMinimum = 10;
        private const float EmptiedShare = 0.8f;

        public static List<ChestGroup> Build(List<LogRecord> records, long from, long to, ChestFilter filter)
        {
            // Who stores things where is judged on everything loaded, not only on what is shown.
            var depositors = new HashSet<(long, string, float, float, float)>();
            foreach (LogRecord r in records)
            {
                Count(r, out int taken, out int added);
                if (!r.IsBroken && added > taken) depositors.Add(Key(r));
            }

            var uses = new Dictionary<(long, string, float, float, float), ChestUse>();
            var order = new List<ChestUse>();
            foreach (LogRecord r in records)
            {
                if (r.Time < from || r.Time > to || !filter.Player(r.Player)) continue;
                if (!filter.Own && r.Player != 0 && r.Player == r.Builder) continue;
                Count(r, out int taken, out int added);
                if (taken == 0 && !filter.Deposits || !filter.Matches(r)) continue;

                if (!uses.TryGetValue(Key(r), out ChestUse use))
                {
                    use = new ChestUse
                    {
                        Player = r.Player, Owner = r.Builder, Prefab = r.Prefab, X = r.X, Y = r.Y, Z = r.Z, First = r.Time, Last = r.Time,
                        AlsoDeposits = depositors.Contains(Key(r))
                    };
                    uses[Key(r)] = use;
                    order.Add(use);
                }
                use.First = Math.Min(use.First, r.Time);
                use.Last = Math.Max(use.Last, r.Time);
                use.Taken += taken;
                if (r.IsBroken)
                {
                    use.Broken = true;
                    use.Confidence = r.Confidence;
                }
                else
                {
                    use.Visits++;
                    if (taken >= EmptiedMinimum && taken >= r.Held * EmptiedShare) use.Emptied = true;
                }
                if (filter.Deposits) use.Added += added;
                foreach (ItemChange item in r.Items)
                {
                    if (item.Delta > 0 && !filter.Deposits) continue;
                    SortedDictionary<string, int> list = item.Delta < 0 ? use.TakenItems : use.AddedItems;
                    list.TryGetValue(item.Key, out int n);
                    list[item.Key] = n + Math.Abs(item.Delta);
                }
            }
            return Group(order);
        }

        private static List<ChestGroup> Group(List<ChestUse> uses)
        {
            var groups = new List<ChestGroup>();
            var byPlayer = new Dictionary<long, List<ChestGroup>>();
            foreach (ChestUse use in uses)
            {
                if (!byPlayer.TryGetValue(use.Player, out List<ChestGroup> mine)) byPlayer[use.Player] = mine = new List<ChestGroup>();
                ChestGroup group = mine.Find(g => (g.X - use.X) * (g.X - use.X) + (g.Z - use.Z) * (g.Z - use.Z) <= AreaRadius * AreaRadius);
                if (group == null)
                {
                    group = new ChestGroup { Player = use.Player, X = use.X, Z = use.Z, AlsoDeposits = true };
                    mine.Add(group);
                    groups.Add(group);
                }
                group.Uses.Add(use);
                group.First = Math.Min(group.First, use.First);
                group.Last = Math.Max(group.Last, use.Last);
                group.Added += use.Added;
                if (use.Broken)
                {
                    group.Broken++;
                    group.Spilled += use.Taken;
                }
                else
                {
                    group.Taken += use.Taken;
                    if (use.Taken > 0) group.TakenFrom++;
                    if (use.Emptied) group.Emptied++;
                }
                if (use.Suspicious) group.Suspicious++;
                group.AlsoDeposits &= use.AlsoDeposits;
            }
            foreach (ChestGroup g in groups)
                g.Uses.Sort((a, b) => a.Suspicious != b.Suspicious ? b.Suspicious.CompareTo(a.Suspicious) : a.First.CompareTo(b.First));
            groups.Sort((a, b) =>
            {
                int c = b.Suspicious.CompareTo(a.Suspicious);
                if (c == 0) c = a.AlsoDeposits.CompareTo(b.AlsoDeposits);
                if (c == 0) c = (b.Taken + b.Spilled).CompareTo(a.Taken + a.Spilled);
                return c != 0 ? c : b.Last.CompareTo(a.Last);
            });
            return groups;
        }

        private static (long, string, float, float, float) Key(LogRecord r) => (r.Player, r.Prefab, r.X, r.Y, r.Z);

        private static void Count(LogRecord r, out int taken, out int added)
        {
            taken = added = 0;
            foreach (ItemChange item in r.Items)
                if (item.Delta < 0) taken -= item.Delta; else added += item.Delta;
        }
    }
}
