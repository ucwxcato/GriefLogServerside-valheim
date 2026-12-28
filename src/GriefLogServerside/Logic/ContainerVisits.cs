using System;
using System.Collections.Generic;

namespace GriefLogServerside.Logic
{
    /// <summary>
    /// Merges everything one player changes in one container into a single record. Contents are counts keyed by
    /// <see cref="ItemChange.Key"/>, so moving a stack inside the container changes nothing.
    /// </summary>
    public sealed class ContainerVisits<TKey>
    {
        public const long IdleMs = 10000;
        private const long LongestMs = 300000;

        private sealed class Visit
        {
            public LogRecord Record;
            public Dictionary<string, int> Before, After;
            public long Started;
        }

        private readonly Dictionary<TKey, Visit> _open = new Dictionary<TKey, Visit>();
        private readonly List<TKey> _done = new List<TKey>();
        private readonly Action<LogRecord> _write;

        public ContainerVisits(Action<LogRecord> write) => _write = write;

        /// <param name="record">Who, when and which container. The item changes are filled in when the visit ends.</param>
        public void Change(TKey container, LogRecord record, Dictionary<string, int> before, Dictionary<string, int> after)
        {
            if (_open.TryGetValue(container, out Visit visit) && visit.Record.Player != record.Player)
            {
                Close(container);
                visit = null;
            }
            if (visit == null) _open[container] = visit = new Visit { Before = before, Started = record.Time };
            visit.Record = record;
            visit.After = after;
        }

        /// <summary>Writes visits that have gone quiet, and splits very long ones.</summary>
        public void Tick(long now)
        {
            _done.Clear();
            foreach (KeyValuePair<TKey, Visit> pair in _open)
                if (now - pair.Value.Record.Time >= IdleMs || now - pair.Value.Started >= LongestMs) _done.Add(pair.Key);
            foreach (TKey key in _done) Close(key);
        }

        public void Close(TKey container)
        {
            if (!_open.TryGetValue(container, out Visit visit)) return;
            _open.Remove(container);
            visit.Record.Items = Difference(visit.Before, visit.After);
            visit.Record.Held = Total(visit.Before);
            if (visit.Record.Items.Length > 0) _write(visit.Record);
        }

        public void CloseAll()
        {
            foreach (TKey key in new List<TKey>(_open.Keys)) Close(key);
        }

        public static int Total(Dictionary<string, int> contents)
        {
            int total = 0;
            foreach (int n in contents.Values) total += n;
            return total;
        }

        public static ItemChange[] Difference(Dictionary<string, int> before, Dictionary<string, int> after)
        {
            var changes = new List<ItemChange>();
            foreach (KeyValuePair<string, int> pair in before)
            {
                after.TryGetValue(pair.Key, out int now);
                if (now != pair.Value) changes.Add(ItemChange.FromKey(pair.Key, now - pair.Value));
            }
            foreach (KeyValuePair<string, int> pair in after)
                if (!before.ContainsKey(pair.Key)) changes.Add(ItemChange.FromKey(pair.Key, pair.Value));
            return changes.ToArray();
        }
    }
}
