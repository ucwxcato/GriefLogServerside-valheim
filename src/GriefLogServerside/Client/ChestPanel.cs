using System;
using System.Collections.Generic;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>The Chests tab: one row per player and base, which opens into chests and then items.</summary>
    internal sealed class ChestPanel
    {
        private sealed class Row
        {
            public ChestGroup Group;
            public ChestUse Use;
            public string Item;
            public float Y, Height;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly HashSet<(long, float, float)> _openGroups = new HashSet<(long, float, float)>();
        private ViewerData _data;
        private int _version = -1;
        private float _scale, _total;
        private ChestUse _shown;
        private Vector2 _scroll;

        /// <summary>Returns the chest that was clicked, or null.</summary>
        internal ChestUse Draw(Rect r, ViewerData data, ref string hint)
        {
            float x = r.x + Theme.S(14), y = r.y, w = r.width - Theme.S(28), row = Theme.S(28);
            var field = new Rect(x, y, w, row);
            string search = GUI.TextField(field, data.ChestSearch, 40, Theme.Search);
            if (search.Length == 0) GUI.Label(new Rect(field.x + Theme.S(10), y, w, row), "Search item, player or chest", Theme.Small);
            y += row + Theme.S(4);

            var deposits = new Rect(r.x + Theme.S(6), y, r.width / 2 - Theme.S(6), row);
            var own = new Rect(r.x + r.width / 2, y, r.width / 2 - Theme.S(6), row);
            bool showDeposits = Theme.Check(deposits, data.ShowDeposits, "Deposits", Theme.Muted);
            bool showOwn = Theme.Check(own, data.ShowOwnChests, "Own chests", Theme.Muted);
            if (deposits.Contains(Event.current.mousePosition)) hint = "Also shows items that players put into chests.";
            if (own.Contains(Event.current.mousePosition)) hint = "Also shows players using chests they built, and emptying their own graves.";
            if (search != data.ChestSearch || showDeposits != data.ShowDeposits || showOwn != data.ShowOwnChests)
            {
                data.ChestSearch = search;
                data.ShowDeposits = showDeposits;
                data.ShowOwnChests = showOwn;
                data.ChestsChanged();
                _scroll = Vector2.zero;
            }
            y += row + Theme.S(4);
            if (data.Result.ContainersCutAt != 0)
            {
                GUI.Label(new Rect(x, y, w, Theme.S(20)), "Too many. Cut after " + TimeRange.Stamp(data.Result.ContainersCutAt), Theme.Bad);
                y += Theme.S(24);
            }

            List<ChestGroup> groups = data.Chests;
            if (groups.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, row), data.ChestSearch.Length > 0 ? "Nothing matches" : "Nobody took from others' chests", Theme.Small);
                return null;
            }

            var view = new Rect(r.x + Theme.S(6), y, r.width - Theme.S(12), r.yMax - y - Theme.S(6));
            bool changed = data.SelectedChest != _shown, reveal = changed && data.SelectedChest != null;
            _shown = data.SelectedChest;
            if (reveal)
                foreach (ChestGroup g in groups)
                    if (g.Uses.Contains(_shown) && _openGroups.Add(Key(g))) _version = -1;
            if (_data != data || _version != data.ChestVersion || _scale != Theme.Scale || changed) Layout(data, groups);
            if (reveal)
            {
                Row at = _rows.Find(q => q.Use == _shown && q.Item == null);
                if (at != null && (at.Y < _scroll.y || at.Y + at.Height > _scroll.y + view.height)) _scroll.y = at.Y - view.height / 3;
            }

            ChestUse clicked = null;
            ChestGroup toggled = null;
            var content = new Rect(0, 0, view.width, _total);
            _scroll = ViewerWindow.BeginScroll(view, _scroll, content);
            float inner = view.width - (_total > view.height ? Theme.S(10) : 0);
            foreach (Row line in _rows)
            {
                if (line.Y + line.Height < _scroll.y) continue;
                if (line.Y > _scroll.y + view.height) break;
                var at = new Rect(0, line.Y, inner, line.Height);
                if (line.Item != null) GUI.Label(new Rect(Theme.S(42), at.y, inner - Theme.S(48), at.height), Theme.Fit(line.Item, Theme.Small, inner - Theme.S(48)), Theme.Small);
                else if (line.Use != null) { if (DrawUse(at, data, line.Use)) clicked = line.Use; }
                else if (DrawGroup(at, data, line.Group)) toggled = line.Group;
            }
            GUI.EndScrollView();

            if (toggled != null)
            {
                if (!_openGroups.Remove(Key(toggled))) _openGroups.Add(Key(toggled));
                _version = -1;
            }
            return clicked;
        }

        // The first chest stays first through a refresh, so an open row stays open.
        private static (long, float, float) Key(ChestGroup g) => (g.Player, g.X, g.Z);

        private void Layout(ViewerData data, List<ChestGroup> groups)
        {
            _data = data;
            _version = data.ChestVersion;
            _scale = Theme.Scale;
            _rows.Clear();
            _total = 0;
            foreach (ChestGroup g in groups)
            {
                Add(new Row { Group = g }, 66);
                if (!_openGroups.Contains(Key(g))) continue;
                foreach (ChestUse u in g.Uses)
                {
                    Add(new Row { Group = g, Use = u }, 44);
                    if (u != data.SelectedChest) continue;
                    foreach (KeyValuePair<string, int> item in u.TakenItems) Add(new Row { Use = u, Item = "-  " + One(data, item) }, 19);
                    foreach (KeyValuePair<string, int> item in u.AddedItems) Add(new Row { Use = u, Item = "+  " + One(data, item) }, 19);
                    _total += Theme.S(6);
                }
            }
        }

        private void Add(Row row, float height)
        {
            row.Y = _total;
            row.Height = Theme.S(height);
            _total += row.Height;
            _rows.Add(row);
        }

        private static string One(ViewerData data, KeyValuePair<string, int> item) => AreaReport.ItemList(new[] { item }, data.ItemName);

        private bool DrawGroup(Rect r, ViewerData data, ChestGroup g)
        {
            if (r.Contains(Event.current.mousePosition)) Theme.Box(r, Theme.Hover);
            Theme.Fill(new Rect(r.x + Theme.S(8), r.y, r.width - Theme.S(16), 1), Theme.Line);
            GUI.color = g.First > data.Playhead ? new Color(1, 1, 1, 0.45f) : Color.white;
            PlayerEntry p = data.Find(g.Player);
            Theme.Fill(new Rect(r.x + Theme.S(10), r.y + Theme.S(12), Theme.S(12), Theme.S(12)), p != null ? Theme.Rgb(p.Rgb) : Theme.Muted);
            float tx = r.x + Theme.S(32), right = r.xMax - Theme.S(8), tw = right - tx;

            string alarm = g.Suspicious == 0 ? "" : g.Emptied > 0 && g.Broken > 0 ? "emptied " + g.Emptied + ", broke " + g.Broken : g.Emptied > 0 ? "emptied " + g.Emptied : "broke " + g.Broken;
            float aw = alarm.Length > 0 ? Theme.Bad.CalcSize(new GUIContent(alarm)).x + Theme.S(6) : 0;
            GUI.Label(new Rect(tx, r.y + Theme.S(7), tw - aw, Theme.S(20)), Theme.Fit(Who(data, g.Player), Theme.Body, tw - aw), Theme.Body);
            GUI.Label(new Rect(right - aw, r.y + Theme.S(7), aw, Theme.S(20)), alarm, Theme.BadRight);
            GUI.Label(new Rect(tx, r.y + Theme.S(26), tw, Theme.S(18)), Theme.Fit(Summary(g), Theme.Small, tw), Theme.Small);

            string note = g.AlsoDeposits ? "also deposits here" : "";
            float nw = note.Length > 0 ? Theme.Small.CalcSize(new GUIContent(note)).x + Theme.S(6) : 0;
            GUI.Label(new Rect(tx, r.y + Theme.S(43), tw - nw, Theme.S(18)), Theme.Fit(Period(g.First, g.Last), Theme.Small, tw - nw), Theme.Small);
            GUI.Label(new Rect(right - nw, r.y + Theme.S(43), nw, Theme.S(18)), note, Theme.SmallRight);
            GUI.color = Color.white;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private static bool DrawUse(Rect r, ViewerData data, ChestUse u)
        {
            if (u == data.SelectedChest) Theme.Box(new Rect(r.x + Theme.S(22), r.y, r.width - Theme.S(22), r.height), Theme.Active);
            else if (r.Contains(Event.current.mousePosition)) Theme.Box(new Rect(r.x + Theme.S(22), r.y, r.width - Theme.S(22), r.height), Theme.Hover);
            GUI.color = u.First > data.Playhead ? new Color(1, 1, 1, 0.45f) : Color.white;
            float tx = r.x + Theme.S(32), right = r.xMax - Theme.S(8), tw = right - tx;
            string tag = u.Broken ? "broken, " + u.Confidence.ToString().ToLowerInvariant() : u.Emptied ? "emptied" : "";
            GUIStyle style = u.Suspicious ? Theme.BadRight : Theme.SmallRight;
            float gw = tag.Length > 0 ? style.CalcSize(new GUIContent(tag)).x + Theme.S(6) : 0;
            GUI.Label(new Rect(tx, r.y + Theme.S(4), tw - gw, Theme.S(18)), Theme.Fit(data.ChestName(u), Theme.Body, tw - gw), Theme.Body);
            GUI.Label(new Rect(right - gw, r.y + Theme.S(4), gw, Theme.S(18)), tag, style);
            string items = (u.TakenItems.Count > 0 ? (u.Broken ? "Held " : "Took ") + AreaReport.ItemList(u.TakenItems, data.ItemName) : "")
                + (u.TakenItems.Count > 0 && u.AddedItems.Count > 0 ? "; added " : u.AddedItems.Count > 0 ? "Added " : "") + AreaReport.ItemList(u.AddedItems, data.ItemName);
            float cw = Theme.S(56);
            GUI.Label(new Rect(tx, r.y + Theme.S(22), tw - cw, Theme.S(18)), Theme.Fit(items, Theme.Small, tw - cw), Theme.Small);
            GUI.Label(new Rect(right - cw, r.y + Theme.S(22), cw, Theme.S(18)), TimeRange.Clock(u.First), Theme.SmallRight);
            GUI.color = Color.white;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private static string Who(ViewerData data, long player) => player != 0 ? data.Name(player) : "Culprit unclear";

        private static string Summary(ChestGroup g)
        {
            var parts = new List<string>();
            if (g.Taken > 0) parts.Add("took " + Count(g.Taken, "item") + " from " + Count(g.TakenFrom, "chest"));
            if (g.Broken > 0) parts.Add("broke " + Count(g.Broken, "chest") + " holding " + Count(g.Spilled, "item"));
            if (g.Added > 0) parts.Add("added " + Count(g.Added, "item"));
            string text = string.Join(", ", parts);
            return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text.Substring(1) : text;
        }

        private static string Count(int n, string word) => n.ToString("N0", CultureInfo.InvariantCulture) + " " + word + (n == 1 ? "" : "s");

        private static string Period(long first, long last)
        {
            DateTime a = TimeRange.ToLocal(first), b = TimeRange.ToLocal(last);
            if (a.Date == b.Date && a.Date == DateTime.Now.Date) return TimeRange.Clock(first) + " to " + TimeRange.Clock(last);
            string day = a.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return day + " to " + b.ToString(a.Date == b.Date ? "HH:mm" : "MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
