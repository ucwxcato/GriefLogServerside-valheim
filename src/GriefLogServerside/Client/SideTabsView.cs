using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Map on the left, one panel with tabs on the right. Clicking the map opens a small menu on that spot.</summary>
    internal sealed class SideTabsView : View
    {
        private enum Tab { Events, Chests, Players, Place }

        private readonly ScrollList _cases = new ScrollList(), _players = new ScrollList();
        private readonly List<Case> _rows = new List<Case>();
        private Tab _tab;
        private MapClick _menu;
        private Rect _menuRect;
        private object _rowsKey;

        internal SideTabsView(ViewerWindow window) : base(window) { }

        internal override void Enter()
        {
            _menu = null;
            _tab = Data?.Area != null ? Tab.Place : Data?.Selected != null && Data.Selected.Kind == CaseKind.Chests ? Tab.Chests : Tab.Events;
            Sync();
        }

        internal override void Leave()
        {
            if (Data != null) Data.AllChestsOnMap = false;
        }

        internal override void Loaded()
        {
            _menu = null;
            if (_tab == Tab.Place) _tab = Tab.Events;
            Sync();
        }

        private void Sync()
        {
            if (Data == null) return;
            Data.AllChestsOnMap = _tab == Tab.Chests;
            // This view has a tab for chests instead of a filter.
            if (Data.ShowChests) return;
            Data.ShowChests = true;
            Data.Changed();
        }

        internal override bool Back()
        {
            if (_menu != null) _menu = null;
            else if (Data?.Area != null || Data?.Selected != null) Close();
            else return false;
            return true;
        }

        private void Close()
        {
            Window.Deselect();
            if (_tab == Tab.Place) Show(Tab.Events);
        }

        private void Show(Tab tab)
        {
            _tab = tab;
            Sync();
        }

        internal override void Header(Rect r)
        {
            float x = r.x;
            if (UI.Button(ref x, r, "Time: " + Window.RangeName, false, false, r.width - Theme.S(120))) Window.OpenPicker();
            if (UI.Button(ref x, r, "Refresh")) Window.Refresh();
        }

        internal override void Draw(Rect r)
        {
            float side = Mathf.Min(Theme.S(456), r.width * 0.42f), gap = Theme.S(12), bottom = Theme.S(84);
            var map = new Rect(r.x, r.y, r.width - side - gap, r.height - bottom);
            MapClick click = Window.Map.Draw(map, Data, true, _menu != null ? _menuRect : default);
            if (click != null)
            {
                Window.Pause();
                // Right-click is a shortcut for those who have one.
                if (click.Right) Ask(click); else _menu = click;
            }
            var panel = new Rect(map.xMax + gap, r.y, side, map.height);
            Theme.Fill(panel, Theme.Panel);
            if (Data == null) Window.NothingYet(panel);
            else
            {
                Tabs(new Rect(panel.x, panel.y, panel.width, Theme.S(52)));
                var body = new Rect(panel.x, panel.y + Theme.S(52), panel.width, panel.height - Theme.S(52));
                if (_tab == Tab.Players) Players(body);
                else if (_tab == Tab.Place) Place(body);
                else if (Data.Selected != null) Open(body);
                else Cases(body);
                if (_menu != null) Menu(map);
            }
            Window.Playback(new Rect(r.x, map.yMax + Theme.S(8), r.width, bottom - Theme.S(8)), true);
        }

        private void Tabs(Rect r)
        {
            float w = r.width / 4;
            for (int i = 0; i < 4; i++)
            {
                var tab = (Tab)i;
                var at = new Rect(r.x + i * w, r.y, w, r.height);
                bool active = tab == _tab;
                if (UI.Over(at)) Theme.Fill(at, Theme.Hover);
                GUI.Label(at, tab.ToString(), active ? Theme.Label : Theme.SmallCenter);
                if (active) Theme.Fill(new Rect(at.x, at.yMax - Theme.S(3), at.width, Theme.S(3)), Theme.Accent);
                if (!UI.Click(at)) continue;
                _menu = null;
                Window.Deselect();
                Show(tab);
            }
            Theme.Fill(new Rect(r.x, r.yMax - 1, r.width, 1), Theme.Line);
        }

        private void Cases(Rect r)
        {
            bool chests = _tab == Tab.Chests;
            float y = r.y + Theme.S(6), row = Theme.S(44), half = r.width / 2;
            if (chests)
            {
                var field = new Rect(r.x + Theme.S(10), y, r.width - Theme.S(20), row);
                string search = GUI.TextField(field, Data.ChestSearch, 40, Theme.Search);
                if (search.Length == 0) GUI.Label(new Rect(field.x + Theme.S(10), y, field.width, row), "Search item, player or chest", Theme.BodyMuted);
                y += row + Theme.S(4);
                bool deposits = UI.Check(new Rect(r.x, y, half, row), Data.ShowDeposits, "Deposits", Theme.Text);
                bool own = UI.Check(new Rect(r.x + half, y, half, row), Data.ShowOwnChests, "Own chests", Theme.Text);
                if (search != Data.ChestSearch || deposits != Data.ShowDeposits || own != Data.ShowOwnChests)
                {
                    Data.ChestSearch = search;
                    Data.ShowDeposits = deposits;
                    Data.ShowOwnChests = own;
                    Data.ChestsChanged();
                }
            }
            else
            {
                float x = r.x + Theme.S(2);
                bool destroyed = Kind(ref x, y, row, Data.ShowDestroyed, "Destroyed", Theme.Destroyed), built = Kind(ref x, y, row, Data.ShowBuilt, "Built", Theme.Built);
                bool own = Kind(ref x, y, row, !Data.HideOwn, "Rebuilding", Theme.Muted), server = Kind(ref x, y, row, Data.ShowServer, "Server", Theme.Muted);
                if (server != Data.ShowServer)
                {
                    Data.ShowServer = server;
                    Data.ChestsChanged();
                }
                if (destroyed != Data.ShowDestroyed || built != Data.ShowBuilt || own == Data.HideOwn)
                {
                    Data.ShowDestroyed = destroyed;
                    Data.ShowBuilt = built;
                    Data.HideOwn = !own;
                    Data.Changed();
                }
            }
            y += row + Theme.S(6);

            List<Case> all = Data.Cases;
            object key = (Data, Data.Version, chests);
            if (!key.Equals(_rowsKey))
            {
                _rowsKey = key;
                _rows.Clear();
                _rows.AddRange(all.FindAll(c => c.Kind == CaseKind.Chests == chests));
                if (chests) _rows.Sort(CaseBuilder.ByImportance);
            }
            var list = new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4));
            if (_rows.Count == 0)
            {
                if (chests) GUI.Label(new Rect(list.x + Theme.S(12), list.y, list.width - Theme.S(24), Theme.S(60)), Data.ChestSearch.Length > 0 ? "Nothing matches" : "Nobody took from others' chests in this time.", Theme.Small);
                else Empty(list);
                return;
            }
            _cases.Draw(list, _tab.ToString(), _rowsKey, _rows.Count, (i, w) => CaseHeight(_rows[i], w), (i, at) =>
            {
                if (CaseRow(at, _rows[i])) Window.Select(_rows[i]);
            });
        }

        private void Open(Rect r)
        {
            Case c = Data.Selected;
            float pad = Theme.S(10), y = r.y + pad, button = Theme.S(46), half = (r.width - 2 * pad - Theme.S(8)) / 2;
            bool back = UI.Button(new Rect(r.x + pad, y, half, button), "Back to list");
            bool ask = UI.Button(new Rect(r.x + pad + half + Theme.S(8), y, half, button), "Who was here?", false, true);
            y += button + Theme.S(10);
            CaseHeader(new Rect(r.x + pad, y, r.width - 2 * pad, 0), ref y, c, Theme.Heading);
            y += Theme.S(6);
            Parts(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), c);
            if (back) Close();
            else if (ask) Ask(new MapClick { X = c.X, Z = c.Z });
        }

        private void Place(Rect r)
        {
            if (Data.Area == null) GUI.Label(new Rect(r.x + Theme.S(12), r.y + Theme.S(14), r.width - Theme.S(24), Theme.S(70)), "Click a spot on the map, then choose \"Who was here?\".", Theme.Small);
            else if (PlacePanel(r, "Back to events")) Close();
        }

        private void Players(Rect r)
        {
            var all = new Rect(r.x + Theme.S(10), r.y + Theme.S(8), r.width - Theme.S(20), Theme.S(46));
            if (UI.Button(all, "Show everyone")) Window.ShowOnly(null);
            float y = all.yMax + Theme.S(8), only = Theme.S(76);
            _players.Draw(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), "players", Data, Data.Players.Count, (i, w) => Theme.S(82), (i, at) =>
            {
                PlayerEntry p = Data.Players[i];
                Theme.Fill(new Rect(at.x, at.y, at.width, 1), Theme.Line);
                var button = new Rect(at.xMax - only - Theme.S(6), at.center.y - Theme.S(23), only, Theme.S(46));
                var row = new Rect(at.x, at.y + 1, at.width - only - Theme.S(12), at.height - 1);
                bool visible = UI.Check(row, p.Visible, "", Theme.Rgb(p.Rgb));
                float x = row.x + Theme.S(44), w = row.xMax - x;
                GUI.Label(new Rect(x, row.y + Theme.S(8), w, Theme.S(24)), Theme.Fit(p.Name, Theme.Body, w), Theme.Body);
                GUI.Label(new Rect(x, row.y + Theme.S(32), w, Theme.S(22)), p.Destroyed + " destroyed, " + p.Built + " built", Theme.Small);
                GUI.Label(new Rect(x, row.y + Theme.S(53), w, Theme.S(22)), Data.Platform(p.Id), Theme.Small);
                if (UI.Button(button, "Only")) Window.ShowOnly(p);
                if (visible == p.Visible) return;
                p.Visible = visible;
                Data.Changed();
            });
        }

        /// <summary>The menu that takes the place of a right-click.</summary>
        private void Menu(Rect map)
        {
            Vector2 at = map.position + Window.Map.ToScreen(map, _menu.X, _menu.Z);
            if (!map.Contains(at))
            {
                _menu = null;
                return;
            }
            Case c = _menu.Case;
            float w = Theme.S(290), pad = Theme.S(10), button = Theme.S(46), gap = Theme.S(8), inner = w - 2 * pad;
            string title = c == null ? "" : _menu.Event != null ? Data.PieceName(_menu.Event.Prefab) + (_menu.Event.Type == RecordType.Destroy ? " destroyed at " : " built at ") + TimeRange.Clock(_menu.Event.Time) : Data.Title(c);
            float titleH = UI.Height(title, Theme.Bold, inner), h = 2 * pad + (c != null ? titleH + gap + button + gap : 0) + 3 * button + 2 * gap;
            float x = at.x + Theme.S(18) + w > map.xMax - Theme.S(76) ? at.x - w - Theme.S(18) : at.x + Theme.S(18);
            _menuRect = new Rect(Mathf.Max(map.x + Theme.S(6), x), Mathf.Clamp(at.y - Theme.S(30), map.y + Theme.S(6), Mathf.Max(map.y + Theme.S(6), map.yMax - h - Theme.S(6))), w, h);

            float dot = Theme.S(8);
            Theme.Shape(new Rect(at.x - dot - 2, at.y - dot - 2, 2 * dot + 4, 2 * dot + 4), Theme.Disc, Theme.Ink);
            Theme.Shape(new Rect(at.x - dot, at.y - dot, 2 * dot, 2 * dot), Theme.Disc, Theme.Text);
            Theme.Box(new Rect(_menuRect.x - 1, _menuRect.y - 1, w + 2, h + 2), Theme.Accent);
            Theme.Box(_menuRect, Theme.Panel);

            var row = new Rect(_menuRect.x + pad, _menuRect.y + pad, inner, button);
            bool open = false;
            if (c != null)
            {
                float y = row.y;
                UI.Text(row, ref y, title, Theme.Bold);
                row.y = y + gap;
                open = UI.Button(row, "Open this event");
                row.y += button + gap;
            }
            bool ask = UI.Button(row, "Who was here?", false, true);
            row.y += button + gap;
            bool zoom = UI.Button(row, "Zoom to this spot");
            row.y += button + gap;
            bool cancel = UI.Button(row, "Cancel");
            if (!open && !ask && !zoom && !cancel) return;

            MapClick menu = _menu;
            _menu = null;
            if (ask) Ask(menu);
            else if (zoom) Window.Map.Focus(menu.X, menu.Z);
            else if (open)
            {
                Show(c.Kind == CaseKind.Chests ? Tab.Chests : Tab.Events);
                Window.Select(c);
                if (menu.Event != null) Window.PickEvent(menu.Event);
                if (menu.Chest != null) Window.PickChest(menu.Chest);
            }
        }

        private void Ask(MapClick at)
        {
            _menu = null;
            _tab = Tab.Place;
            Sync();
            Window.Ask(at.X, at.Z);
        }
    }
}
