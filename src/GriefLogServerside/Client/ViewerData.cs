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
        /// <summary>When the player was online, for the lanes.</summary>
        public readonly List<KeyValuePair<long, long>> Sessions = new List<KeyValuePair<long, long>>();
        public bool Visible = true;
        public int Destroyed, Built;
    }

    /// <summary>The loaded result plus what the admin has filtered, selected and scrubbed to.</summary>
    internal sealed class ViewerData
    {
        internal const long Everyone = -1;

        // Distinct on the muted map. Red and green are left to the event markers.
        private static readonly int[] Palette =
        {
            0x4FC3F7, 0xFFB74D, 0xBA9BFF, 0xFFF176, 0xF48FB1, 0x4DD0C4, 0xD7A98C, 0x8FA8FF, 0xE0E0E0, 0xD16BE0
        };

        public readonly QueryResult Result;
        public readonly List<PlayerEntry> Players = new List<PlayerEntry>();
        private readonly Dictionary<long, PlayerEntry> _byId = new Dictionary<long, PlayerEntry>();
        private readonly Dictionary<string, string> _pieceNames = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _itemNames = new Dictionary<string, string>();

        public bool ShowDestroyed = true, ShowBuilt = true, ShowChests = true, HideOwn;
        /// <summary>Pieces the server removed by itself. Off, because mods that replace pieces cause hundreds.</summary>
        public bool ShowServer;
        public bool ShowDeposits, ShowOwnChests;
        public string ChestSearch = "";
        /// <summary>Normal chest use is only drawn when this is on. There can be a lot of it.</summary>
        public bool AllChestsOnMap;
        /// <summary>0 uses the filters above. <see cref="Everyone"/> ignores them. A player's ID shows only that player.</summary>
        public long Focus;

        public long Start, End, Playhead;
        public Case Selected;
        public LogRecord SelectedEvent;
        public ChestUse SelectedChest;
        public AreaReport Area;

        /// <summary>Goes up when a filter or the chest list changed, so lists and drawings know to refresh.</summary>
        public int Version { get; private set; }

        private readonly List<Case> _eventCases;
        private List<Case> _all, _shown, _inRange;
        private long _rangeFrom, _rangeTo;
        private float _nextRange;

        public ViewerData(QueryResult result)
        {
            Result = result;
            Start = result.From;
            End = Playhead = result.To;

            foreach (PlayerInfo p in result.Players)
                _byId[p.Id] = new PlayerEntry { Id = p.Id, Name = p.Name.Length > 0 ? p.Name : "Unknown " + p.Id, PlatformId = p.PlatformId };
            var usedChests = new HashSet<long>();
            foreach (LogRecord e in result.Containers) usedChests.Add(e.Player);
            foreach (Track t in result.Tracks)
            {
                PlayerEntry p = _byId[t.Player];
                p.Track = t;
                for (int i = 0; i < t.Points.Count; i++)
                {
                    TrackPoint at = t.Points[i];
                    if (at.IsStart || p.Sessions.Count == 0) p.Sessions.Add(new KeyValuePair<long, long>(at.Time, at.Time));
                    else p.Sessions[p.Sessions.Count - 1] = new KeyValuePair<long, long>(p.Sessions[p.Sessions.Count - 1].Key, at.Time);
                }
            }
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
            _eventCases = CaseBuilder.FromEvents(result.Events);
        }

        /// <summary>Keeps what was ticked before a new load.</summary>
        public void CopyFilters(ViewerData old)
        {
            ShowDestroyed = old.ShowDestroyed;
            ShowBuilt = old.ShowBuilt;
            ShowChests = old.ShowChests;
            HideOwn = old.HideOwn;
            ShowServer = old.ShowServer;
            ShowDeposits = old.ShowDeposits;
            ShowOwnChests = old.ShowOwnChests;
            ChestSearch = old.ChestSearch;
            AllChestsOnMap = old.AllChestsOnMap;
            foreach (PlayerEntry p in Players) p.Visible = old.Find(p.Id)?.Visible ?? true;
            Changed();
        }

        public PlayerEntry Find(long id) => _byId.TryGetValue(id, out PlayerEntry p) ? p : null;

        public string Name(long id) => id == 0 ? "Unknown" : Find(id)?.Name ?? "Unknown " + id;

        public Color ColorOf(long id)
        {
            PlayerEntry p = Find(id);
            return p != null ? Theme.Rgb(p.Rgb) : Theme.Muted;
        }

        public string Platform(long id)
        {
            string platform = Find(id)?.PlatformId;
            return string.IsNullOrEmpty(platform) ? "no platform ID" : platform;
        }

        /// <summary>Call after changing a filter.</summary>
        public void Changed()
        {
            Version++;
            _shown = _inRange = null;
        }

        /// <summary>Call after changing which chest use counts.</summary>
        public void ChestsChanged()
        {
            _all = null;
            string selected = Selected != null && Selected.Kind == CaseKind.Chests ? Selected.Id : null;
            Changed();
            if (selected == null) return;
            Selected = All.Find(c => c.Id == selected);
            SelectedChest = null;
        }

        /// <summary>Everything loaded, by time.</summary>
        public List<Case> All
        {
            get
            {
                if (_all != null) return _all;
                string search = ChestSearch.Trim();
                _all = new List<Case>(_eventCases);
                _all.AddRange(CaseBuilder.FromChests(ChestSummary.Build(Result.Containers, Result.From, Result.To, new ChestFilter
                {
                    Deposits = ShowDeposits, Own = ShowOwnChests, Matches = r => (ShowServer || !r.ByServer) && (search.Length == 0 || Matches(r, search))
                })));
                _all.Sort(CaseBuilder.ByTime);
                return _all;
            }
        }

        /// <summary>What passes the filters, whatever the time handles say.</summary>
        public List<Case> Shown => _shown ?? (_shown = All.FindAll(IsShown));

        /// <summary>What passes the filters and lies between the time handles.</summary>
        public List<Case> Cases
        {
            get
            {
                if (_inRange != null && (_rangeFrom == Start && _rangeTo == End || Time.unscaledTime < _nextRange)) return _inRange;
                // While a time handle is dragged, a few updates per second are enough.
                _nextRange = Time.unscaledTime + 0.2f;
                if (_inRange != null) Version++;
                _rangeFrom = Start;
                _rangeTo = End;
                return _inRange = Shown.FindAll(c => c.Last >= Start && c.First <= End);
            }
        }

        public bool IsVisible(long player) => Focus == 0 ? Find(player)?.Visible ?? true : Focus == Everyone || Focus == player;

        private bool IsShown(Case c)
        {
            if (!ShowServer && c.Kind == CaseKind.Destroyed && c.Confidence == Confidence.Server) return false;
            if (Focus == 0)
            {
                if (c.Kind == CaseKind.Destroyed ? !ShowDestroyed : c.Kind == CaseKind.Built ? !ShowBuilt : !ShowChests) return false;
                if (HideOwn && c.Own) return false;
            }
            if (c.Player != 0) return IsVisible(c.Player);
            // Without a known culprit it shows if anyone who was nearby is ticked.
            List<long> near = c.Nearby();
            return near.Count == 0 || near.Exists(IsVisible);
        }

        private bool Matches(LogRecord r, string search)
        {
            bool Has(string text) => text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
            if (Has(PieceName(r.Prefab)) || Has(r.Player != 0 ? Name(r.Player) : "Culprit unclear") || Has(Name(r.Builder))) return true;
            foreach (ItemChange item in r.Items)
                if (Has(ItemName(item.Name))) return true;
            return false;
        }

        public string Title(Case c) => c.Title(Name, PieceName);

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
