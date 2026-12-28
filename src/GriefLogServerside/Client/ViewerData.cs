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
            foreach (Track t in result.Tracks) _byId[t.Player].Track = t;
            foreach (LogRecord e in result.Events)
            {
                if (!_byId.TryGetValue(e.Player, out PlayerEntry p)) continue;
                if (e.Type == RecordType.Destroy) p.Destroyed++; else p.Built++;
            }
            // Players who only built something long ago have no trail and no actions here, so they aren't listed.
            foreach (PlayerEntry p in _byId.Values)
                if (p.Track != null || p.Destroyed + p.Built > 0) Players.Add(p);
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

        public void Refilter()
        {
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
            name = piece != null && Localization.instance != null ? Localization.instance.Localize(piece.m_name) : prefab;
            _pieceNames[prefab] = name;
            return name;
        }
    }
}
