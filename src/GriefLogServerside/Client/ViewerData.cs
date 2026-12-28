using System;
using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    internal sealed class PlayerEntry
    {
        public long Id;
        public string Name;
        public string PlatformId;
        public int Rgb;
        public Track Track;
        public bool Visible = true;
        public int Destroyed, Built;
    }

    /// <summary>One line in the event list: a whole burst, or a single event.</summary>
    internal sealed class EventRow
    {
        public Incident Incident;
        public LogRecord Event;
        /// <summary>Set on events listed under their opened burst.</summary>
        public bool Child;
    }

    /// <summary>One chest on the map, with everyone who used it. The most suspicious use comes first.</summary>
    internal sealed class ChestMarker
    {
        public float X, Z;
        public long First = long.MaxValue;
        public readonly List<ChestUse> Uses = new List<ChestUse>();
    }

    /// <summary>The loaded result plus what the admin has filtered, selected and scrubbed to.</summary>
    internal sealed class ViewerData
    {
        // Distinct on the muted map. Red and green are left to the event markers.
        private static readonly int[] Palette =
        {
            0x4FC3F7, 0xFFB74D, 0xBA9BFF, 0xFFF176, 0xF48FB1, 0x4DD0C4, 0xD7A98C, 0x8FA8FF, 0xE0E0E0, 0xD16BE0
        };

        public readonly QueryResult Result;
        public readonly List<PlayerEntry> Players = new List<PlayerEntry>();
        public readonly List<LogRecord> Events = new List<LogRecord>();
        private readonly Dictionary<long, PlayerEntry> _byId = new Dictionary<long, PlayerEntry>();
        private readonly Dictionary<string, string> _pieceNames = new Dictionary<string, string>();

        public bool ShowDestroyed = true, ShowBuilt = true, HideOwn;
        public long Start, End, Playhead;
        public LogRecord Selected;

        public bool Grouped = true;
        private readonly HashSet<LogRecord> _opened = new HashSet<LogRecord>();
        private List<EventRow> _rows;
        private long _rowsFrom, _rowsTo;

        public bool ChestsOpen, ShowDeposits, ShowOwnChests;
        public string ChestSearch = "";
        public ChestUse SelectedChest;
        public readonly List<ChestMarker> ChestMarkers = new List<ChestMarker>();
        /// <summary>Goes up whenever the chest list was rebuilt.</summary>
        public int ChestVersion { get; private set; }
        private List<ChestGroup> _chests;
        private long _chestsFrom, _chestsTo;
        private float _nextRebuild;
        private readonly Dictionary<string, string> _itemNames = new Dictionary<string, string>();

        public AreaReport Area;

        public ViewerData(QueryResult result)
        {
            Result = result;
            Start = result.From;
            End = Playhead = result.To;

            foreach (PlayerInfo p in result.Players)
            {
                var entry = new PlayerEntry { Id = p.Id, Name = p.Name.Length > 0 ? p.Name : "Unknown " + p.Id, PlatformId = p.PlatformId };
                _byId[p.Id] = entry;
            }
            var usedChests = new HashSet<long>();
            foreach (LogRecord e in result.Containers) usedChests.Add(e.Player);
            foreach (Track t in result.Tracks) _byId[t.Player].Track = t;
            foreach (LogRecord e in result.Events)
            {
                if (!_byId.TryGetValue(e.Player, out PlayerEntry p)) continue;
                if (e.Type == RecordType.Destroy) p.Destroyed++; else p.Built++;
            }
            // Players who only built something long ago have no trail and no actions here, so they aren't listed.
            foreach (PlayerEntry p in _byId.Values)
                if (p.Track != null || p.Destroyed + p.Built > 0 || usedChests.Contains(p.Id)) Players.Add(p);
            Players.Sort((a, b) =>
            {
                int c = b.Destroyed.CompareTo(a.Destroyed);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            for (int i = 0; i < Players.Count; i++) Players[i].Rgb = Palette[i % Palette.Length];
            Refilter();
        }

        /// <summary>Keeps what was ticked before a refresh.</summary>
        public void CopyFilters(ViewerData old)
        {
            ShowDestroyed = old.ShowDestroyed;
            ShowBuilt = old.ShowBuilt;
            HideOwn = old.HideOwn;
            Grouped = old.Grouped;
            ChestsOpen = old.ChestsOpen;
            ShowDeposits = old.ShowDeposits;
            ShowOwnChests = old.ShowOwnChests;
            ChestSearch = old.ChestSearch;
            foreach (PlayerEntry p in Players) p.Visible = old.Find(p.Id)?.Visible ?? true;
            Refilter();
        }

        public PlayerEntry Find(long id) => _byId.TryGetValue(id, out PlayerEntry p) ? p : null;

        public string Name(long id) => id == 0 ? "Unknown" : Find(id)?.Name ?? "Unknown " + id;

        public string Platform(long id)
        {
            string platform = Find(id)?.PlatformId;
            return string.IsNullOrEmpty(platform) ? "no platform ID" : platform;
        }

        /// <summary>The event list for the current time range, with bursts folded into one row.</summary>
        public List<EventRow> Rows
        {
            get
            {
                if (_rows != null && _rowsFrom == Start && _rowsTo == End) return _rows;
                _rowsFrom = Start;
                _rowsTo = End;
                _rows = new List<EventRow>();
                List<LogRecord> shown = Events.FindAll(e => e.Time >= Start && e.Time <= End);
                var member = new Dictionary<LogRecord, Incident>();
                if (Grouped)
                    foreach (Incident i in IncidentBuilder.Find(shown))
                        foreach (LogRecord e in i.Events) member[e] = i;
                foreach (LogRecord e in shown)
                {
                    if (!member.TryGetValue(e, out Incident incident)) _rows.Add(new EventRow { Event = e });
                    else if (incident.Events[0] == e)
                    {
                        _rows.Add(new EventRow { Incident = incident });
                        if (!_opened.Contains(e)) continue;
                        foreach (LogRecord child in incident.Events) _rows.Add(new EventRow { Event = child, Child = true });
                    }
                }
                return _rows;
            }
        }

        public void RowsChanged() => _rows = null;

        public bool IsOpen(Incident incident) => _opened.Contains(incident.Events[0]);

        public void SetOpen(Incident incident, bool open)
        {
            if (open ? _opened.Add(incident.Events[0]) : _opened.Remove(incident.Events[0])) RowsChanged();
        }

        /// <summary>Opens the burst an event is folded into, and returns the event's place in the list or -1.</summary>
        public int Reveal(LogRecord e)
        {
            EventRow folded = Rows.Find(r => r.Incident != null && !IsOpen(r.Incident) && r.Incident.Events.Contains(e));
            if (folded != null) SetOpen(folded.Incident, true);
            return Rows.FindIndex(r => r.Event == e);
        }

        public void ChestsChanged() => _chests = null;

        /// <summary>The same chests, but a different one is open.</summary>
        public void ChestsRowsChanged() => ChestVersion++;

        /// <summary>The grouped chest list for the current time range and filters. Rebuilt only when one of them changed.</summary>
        public List<ChestGroup> Chests
        {
            get
            {
                if (_chests != null && (_chestsFrom == Start && _chestsTo == End || Time.unscaledTime < _nextRebuild)) return _chests;
                // While a time handle is dragged, a few updates per second are enough.
                _nextRebuild = Time.unscaledTime + 0.2f;
                _chestsFrom = Start;
                _chestsTo = End;
                ChestVersion++;
                string search = ChestSearch.Trim();
                _chests = ChestSummary.Build(Result.Containers, Start, End, new ChestFilter
                {
                    Deposits = ShowDeposits, Own = ShowOwnChests, Player = id => id == 0 || (Find(id)?.Visible ?? true),
                    Matches = r => search.Length == 0 || Matches(r, search)
                });

                ChestUse old = SelectedChest;
                SelectedChest = null;
                ChestMarkers.Clear();
                var byPlace = new Dictionary<(string, float, float, float), ChestMarker>();
                foreach (ChestGroup g in _chests)
                {
                    foreach (ChestUse u in g.Uses)
                    {
                        if (old != null && u.Player == old.Player && u.Prefab == old.Prefab && u.X == old.X && u.Y == old.Y && u.Z == old.Z) SelectedChest = u;
                        if (!byPlace.TryGetValue((u.Prefab, u.X, u.Y, u.Z), out ChestMarker m))
                        {
                            byPlace[(u.Prefab, u.X, u.Y, u.Z)] = m = new ChestMarker { X = u.X, Z = u.Z };
                            ChestMarkers.Add(m);
                        }
                        m.First = Math.Min(m.First, u.First);
                        m.Uses.Add(u);
                    }
                }
                foreach (ChestMarker m in ChestMarkers) m.Uses.Sort((a, b) => b.Suspicious.CompareTo(a.Suspicious));
                // Drawn in this order, so ordinary chests never cover a suspicious one.
                ChestMarkers.Sort((a, b) => a.Uses[0].Suspicious.CompareTo(b.Uses[0].Suspicious));
                return _chests;
            }
        }

        private bool Matches(LogRecord r, string search)
        {
            bool Has(string text) => text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
            if (Has(PieceName(r.Prefab)) || Has(r.Player != 0 ? Name(r.Player) : "Culprit unclear") || Has(Name(r.Builder))) return true;
            foreach (ItemChange item in r.Items)
                if (Has(ItemName(item.Name))) return true;
            return false;
        }

        public string ChestName(ChestUse u) => (u.Owner == u.Player ? "Own " : Name(u.Owner) + "'s ") + PieceName(u.Prefab);

        public string ItemName(string prefab)
        {
            if (_itemNames.TryGetValue(prefab, out string name)) return name;
            GameObject go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop item = go != null ? go.GetComponent<ItemDrop>() : null;
            name = item != null && Localization.instance != null ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : prefab;
            _itemNames[prefab] = name;
            return name;
        }

        public void Refilter()
        {
            ChestsChanged();
            RowsChanged();
            Events.Clear();
            foreach (LogRecord e in Result.Events)
            {
                bool destroyed = e.Type == RecordType.Destroy;
                if (destroyed ? !ShowDestroyed : !ShowBuilt) continue;
                if (destroyed && HideOwn && e.Player != 0 && e.Player == e.Builder) continue;
                if (IsPlayerVisible(e)) Events.Add(e);
            }
        }

        /// <summary>An event without a known culprit shows if anyone who was nearby is ticked.</summary>
        private bool IsPlayerVisible(LogRecord e)
        {
            if (e.Player != 0) return Find(e.Player)?.Visible ?? true;
            if (e.Nearby.Length == 0) return true;
            foreach (long id in e.Nearby)
                if (Find(id)?.Visible ?? true) return true;
            return false;
        }

        public string PieceName(string prefab)
        {
            if (_pieceNames.TryGetValue(prefab, out string name)) return name;
            GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
            Piece piece = go != null ? go.GetComponent<Piece>() : null;
            if (go != null && go.GetComponent<TombStone>() != null) name = "grave";
            else name = piece != null && Localization.instance != null ? Localization.instance.Localize(piece.m_name) : prefab;
            _pieceNames[prefab] = name;
            return name;
        }
    }
}
