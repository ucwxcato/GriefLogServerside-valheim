using System;
using System.Collections.Generic;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>For PC: events, map and details side by side, with one lane of time per player below. Uses the wheel, right-click and hovering.</summary>
    internal sealed class LanesView : View
    {
        private const float LaneHeight = 34f;
        private const long MinuteMs = 60000, ShortestMs = 3 * MinuteMs;

        private readonly ScrollList _cases = new ScrollList(), _players = new ScrollList(), _lanes = new ScrollList();
        private readonly List<Case> _rows = new List<Case>();
        private readonly Dictionary<long, List<KeyValuePair<long, long>>> _spans = new Dictionary<long, List<KeyValuePair<long, long>>>();
        private readonly Dictionary<long, List<Case>> _byPlayer = new Dictionary<long, List<Case>>();
        private static readonly List<Case> None = new List<Case>();
        private AreaReport _spansFor;
        private object _rowsKey, _byPlayerKey;
        private long _from, _to;
        private bool _seeking;

        internal LanesView(ViewerWindow window) : base(window) { }

        internal override void Enter() => Loaded();

        internal override void Leave()
        {
            if (Data != null) Data.AllChestsOnMap = false;
        }

        internal override void Loaded()
        {
            if (Data == null) return;
            Data.AllChestsOnMap = true;
            WholeTime();
        }

        internal override bool Back()
        {
            if (Data == null || Data.Area == null && Data.Selected == null) return false;
            Window.Deselect();
            return true;
        }

        private void WholeTime()
        {
            _from = Data.Result.From;
            _to = Data.Result.To;
        }

        private bool IsZoomed => _to - _from < Data.Result.To - Data.Result.From;

        internal override void Header(Rect r)
        {
            float x = r.x;
            foreach (int hours in TimePicker.Presets)
                if (UI.Button(ref x, r, hours < 168 ? hours + " h" : "7 d", Window.Preset == hours)) Window.LoadPreset(hours);
            if (UI.Button(ref x, r, Window.Preset != 0 || Data == null ? "Exact time" : Window.RangeName, Window.Preset == 0 && Data != null)) Window.OpenPicker();
            if (UI.Button(ref x, r, "Refresh")) Window.Refresh();
        }

        internal override void Draw(Rect r)
        {
            float gap = Theme.S(10), left = Theme.S(340), right = Theme.S(380), control = Theme.S(44);
            int lanes = Data != null ? Mathf.Clamp(Data.Players.Count, 3, 8) : 5;
            float bottom = Mathf.Min(r.height * 0.42f, Theme.S(26 + (lanes + 1) * LaneHeight));
            var map = new Rect(r.x + left + gap, r.y, r.width - left - right - 2 * gap, r.height - bottom - control);
            var events = new Rect(r.x, r.y, left, map.height);
            var details = new Rect(map.xMax + gap, r.y, right, map.height);
            Theme.Fill(events, Theme.Panel);
            Theme.Fill(details, Theme.Panel);
            MapClick click = Window.Map.Draw(map, Data, false);
            if (Data == null)
            {
                Window.NothingYet(events);
                return;
            }
            Keys();
            Events(events);
            Details(details);
            Controls(new Rect(r.x, map.yMax + Theme.S(6), r.width, control - Theme.S(12)));
            Lanes(new Rect(r.x, r.yMax - bottom, r.width, bottom), left + gap);

            if (click == null) return;
            if (click.Right) Window.Ask(click.X, click.Z);
            else if (click.Case == null) Window.Deselect();
            else
            {
                if (click.Case != Data.Selected) Open(click.Case);
                if (click.Event != null)
                {
                    Window.PickEvent(click.Event);
                    ShowPart(click.Case, click.Event);
                }
                if (click.Chest != null) Window.PickChest(click.Chest);
            }
        }

        private void Open(Case c)
        {
            Window.Select(c);
            if (c.Last < _from || c.First > _to) WholeTime();
            _cases.Show(_rows.IndexOf(c));
        }

        private void Keys()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown || GUIUtility.keyboardControl != 0 || !UI.Enabled) return;
            if (e.keyCode == KeyCode.Space) Window.TogglePlay();
            else if (e.keyCode == KeyCode.LeftArrow) Window.Step(-1);
            else if (e.keyCode == KeyCode.RightArrow) Window.Step(1);
            else return;
            e.Use();
        }

        private void Events(Rect r)
        {
            List<Case> all = Data.Cases;
            object key = (Data, Data.Version);
            if (!key.Equals(_rowsKey))
            {
                _rowsKey = key;
                _rows.Clear();
                _rows.AddRange(all);
                _rows.Sort(CaseBuilder.ByImportance);
            }
            float pad = Theme.S(12), y = r.y + Theme.S(8), row = Theme.S(28);
            GUI.Label(new Rect(r.x + pad, y, r.width, row), "Events", Theme.Heading);
            GUI.Label(new Rect(r.x, y + Theme.S(2), r.width - pad, row), _rows.Count.ToString("N0", CultureInfo.InvariantCulture), Theme.SmallRight);
            y += row;
            float x = r.x + Theme.S(4);
            bool destroyed = Kind(ref x, y, row, Data.ShowDestroyed, "Destroyed", Theme.Destroyed), built = Kind(ref x, y, row, Data.ShowBuilt, "Built", Theme.Built), chests = Kind(ref x, y, row, Data.ShowChests, "Chests", Theme.Chest);
            y += row;
            x = r.x + Theme.S(4);
            bool own = Kind(ref x, y, row, !Data.HideOwn, "Players destroying their own pieces", Theme.Muted);
            y += row;
            x = r.x + Theme.S(4);
            bool server = Kind(ref x, y, row, Data.ShowServer, "Pieces removed by the server", Theme.Muted);
            y += row + Theme.S(6);
            if (server != Data.ShowServer)
            {
                Data.ShowServer = server;
                Data.ChestsChanged();
            }
            if (destroyed != Data.ShowDestroyed || built != Data.ShowBuilt || chests != Data.ShowChests || own == Data.HideOwn)
            {
                Data.ShowDestroyed = destroyed;
                Data.ShowBuilt = built;
                Data.ShowChests = chests;
                Data.HideOwn = !own;
                Data.Changed();
            }
            var list = new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4));
            if (_rows.Count == 0)
            {
                Empty(list);
                return;
            }
            _cases.Draw(list, "events", _rowsKey, _rows.Count, (i, w) => CaseHeight(_rows[i], w), (i, at) =>
            {
                Case c = _rows[i];
                if (!CaseRow(at, c)) return;
                if (c == Data.Selected && Data.Area == null) Window.Deselect(); else Open(c);
            });
        }

        private void Details(Rect r)
        {
            float pad = Theme.S(12), y = r.y + Theme.S(10), button = Theme.S(32);
            var at = new Rect(r.x + pad, y, r.width - 2 * pad, 0);
            if (Data.Area != null)
            {
                if (PlacePanel(r, "Close")) Data.Area = null;
                return;
            }
            Case c = Data.Selected;
            if (c != null)
            {
                CaseHeader(at, ref y, c, Theme.Heading);
                y += Theme.S(4);
                float half = (at.width - Theme.S(8)) / 2;
                bool ask = UI.Button(new Rect(at.x, y, half, button), "Who was here?", false, true), close = UI.Button(new Rect(at.x + half + Theme.S(8), y, half, button), "Close");
                y += button + Theme.S(8);
                Parts(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), c);
                if (ask) Window.Ask(c.X, c.Z);
                else if (close) Window.Deselect();
                return;
            }
            UI.Text(at, ref y, "Players", Theme.Heading, 2);
            UI.Text(at, ref y, "Click an event for details, or right-click the map to see who was there.", Theme.Small, 8);
            _players.Draw(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), "players", Data, Data.Players.Count, (i, w) => Theme.S(66), (i, row) =>
            {
                PlayerEntry p = Data.Players[i];
                Theme.Fill(new Rect(row.x, row.y, row.width, 1), Theme.Line);
                Theme.Fill(new Rect(row.x + pad, row.y + Theme.S(10), Theme.S(14), Theme.S(14)), Theme.Rgb(p.Rgb));
                float x = row.x + pad + Theme.S(24), w = row.xMax - pad - x;
                GUI.Label(new Rect(x, row.y + Theme.S(6), w, Theme.S(20)), Theme.Fit(p.Name, Theme.Body, w), Theme.Body);
                GUI.Label(new Rect(x, row.y + Theme.S(26), w, Theme.S(18)), p.Destroyed + " destroyed, " + p.Built + " built", Theme.Small);
                GUI.Label(new Rect(x, row.y + Theme.S(43), w, Theme.S(18)), Data.Platform(p.Id), Theme.Small);
            });
        }

        private void Controls(Rect r)
        {
            float x = r.x;
            Window.PlayButtons(ref x, r, true);
            GUI.Label(new Rect(x, r.y, Theme.S(110), r.height), TimeRange.Clock(Data.Playhead), Theme.Clock);
            x += Theme.S(120);
            GUI.Label(new Rect(x, r.y, Theme.S(110), r.height), TimeRange.ToLocal(Data.Playhead).ToString(TimeRange.DateFormat, CultureInfo.InvariantCulture), Theme.BodyMuted);
            string help = IsZoomed ? "Hold Shift and scroll to move in time" : "Scroll on the lanes to zoom in on a moment";
            float button = IsZoomed ? UI.ButtonWidth("Show the whole time") : 0, w = Theme.Body.CalcSize(new GUIContent(help)).x;
            GUI.Label(new Rect(r.xMax - button - w - Theme.S(10), r.y, w + 4, r.height), help, Theme.BodyMuted);
            if (IsZoomed && UI.Button(new Rect(r.xMax - button, r.y, button, r.height), "Show the whole time")) WholeTime();
        }

        // ---- Lanes ----

        private void Lanes(Rect r, float names)
        {
            // While playing, the view follows the playhead.
            if (Window.Playing && Data.Playhead > _to) Look(Data.Playhead, _to - _from);
            Prepare();
            Theme.Fill(r, Theme.Field);
            float axis = Theme.S(26), row = Theme.S(LaneHeight);
            // The list may need a scrollbar, so time ends a little before the edge.
            var time = new Rect(r.x + names, r.y, r.width - names - Theme.S(18), r.height);
            float X(long t) => time.x + (float)((t - _from) / (double)(_to - _from)) * time.width;
            long T(float x) => _from + (long)(Mathf.Clamp01((x - time.x) / time.width) * (double)(_to - _from));

            if (UI.Over(time) && UI.Wheel(time, out float delta)) Zoom(T(UI.Mouse.x), delta, Event.current.shift);
            Axis(time, axis, X);

            Case hit = null;
            float bottom = r.yMax - row;
            var list = new Rect(r.x, r.y + axis, r.width, bottom - r.y - axis);
            _lanes.Draw(list, "lanes", Data, Data.Players.Count, (i, w) => row, (i, at) =>
            {
                PlayerEntry p = Data.Players[i];
                if (i % 2 == 0) Theme.Fill(new Rect(names, at.y, at.width - names, at.height), Theme.Panel);
                float only = Theme.S(54);
                bool visible = UI.Check(new Rect(at.x, at.y, names - only - Theme.S(16), at.height), p.Visible, p.Name, Theme.Rgb(p.Rgb));
                if (UI.Button(new Rect(names - only - Theme.S(12), at.y + Theme.S(3), only, at.height - Theme.S(6)), "Only")) Window.ShowOnly(p);
                else if (visible != p.Visible)
                {
                    p.Visible = visible;
                    Data.Changed();
                }
                hit = Lane(new Rect(names, at.y, time.width, at.height), p, t => X(t) - r.x) ?? hit;
            });
            var unclear = new Rect(r.x, bottom, r.width, row);
            Theme.Fill(new Rect(r.x, bottom, r.width, 1), Theme.Line);
            GUI.Label(new Rect(r.x + Theme.S(34), bottom, Theme.S(200), row), Data.ShowServer ? "Unclear or server" : "Culprit unclear", Theme.BodyMuted);
            if (Data.Players.Exists(p => !p.Visible) && UI.Button(new Rect(r.x + names - Theme.S(142), bottom + Theme.S(3), Theme.S(130), row - Theme.S(6)), "Show everyone")) Window.ShowOnly(null);
            UI.Push(unclear);
            hit = Lane(new Rect(names, 0, time.width, row), null, t => X(t) - r.x) ?? hit;
            UI.Pop();

            float head = X(Data.Playhead);
            if (Data.Playhead >= _from && Data.Playhead <= _to)
            {
                Theme.Fill(new Rect(head - Theme.S(1), r.y + Theme.S(6), Theme.S(2), r.height - Theme.S(6)), Theme.Accent);
                Theme.Box(new Rect(head - Theme.S(6), r.y + Theme.S(2), Theme.S(12), Theme.S(12)), Theme.Accent);
            }

            if (UI.Over(time)) Window.Hint = hit != null ? MapView.Describe(Data, hit) : TimeRange.Stamp(T(UI.Mouse.x));
            // Clicking a block opens it. Anywhere else moves the playhead.
            if (UI.Grab(this, time))
            {
                _seeking = hit == null;
                if (hit != null) Open(hit);
            }
            else if (!UI.Dragged(this)) return;
            else Event.current.Use();
            if (!_seeking) return;
            Window.Pause();
            Data.Playhead = Math.Max(Data.Start, Math.Min(Data.End, T(UI.Mouse.x)));
        }

        /// <summary>Groups what the lanes show, so each frame only draws.</summary>
        private void Prepare()
        {
            object key = (Data, Data.Version);
            if (!key.Equals(_byPlayerKey))
            {
                _byPlayerKey = key;
                _byPlayer.Clear();
                foreach (Case c in Data.Shown)
                {
                    if (!_byPlayer.TryGetValue(c.Player, out List<Case> list)) _byPlayer[c.Player] = list = new List<Case>();
                    list.Add(c);
                }
                // Drawn in this order, so nothing covers a serious one.
                foreach (List<Case> list in _byPlayer.Values) list.Sort((a, b) => a.Serious != b.Serious ? a.Serious.CompareTo(b.Serious) : a.First.CompareTo(b.First));
            }
            if (_spansFor == Data.Area) return;
            _spansFor = Data.Area;
            _spans.Clear();
            if (Data.Area == null) return;
            foreach (PlayerEntry p in Data.Players)
                if (p.Track != null) _spans[p.Id] = NearbyFinder.Spans(p.Track, Data.Area.X, Data.Area.Z, Data.Area.Radius, Data.Area.From, Data.Area.To);
        }

        private Case Lane(Rect r, PlayerEntry p, Func<long, float> x)
        {
            Case hit = null;
            Rect Span(long a, long b, float y, float h, float least)
            {
                float left = Mathf.Max(r.x, x(a)), right = Mathf.Min(r.xMax, x(b));
                return new Rect(left, r.y + Theme.S(y), Mathf.Max(least, right - left), Theme.S(h));
            }
            if (p != null)
            {
                Color color = Theme.Rgb(p.Rgb);
                float dim = p.Visible ? 1f : 0.3f;
                foreach (KeyValuePair<long, long> s in p.Sessions)
                    if (s.Value >= _from && s.Key <= _to) Theme.Fill(Span(s.Key, s.Value, 15, 4, 2), new Color(color.r, color.g, color.b, dim * (Data.Area != null ? 0.35f : 0.6f)));
                // Lights up while the player was inside the circle.
                if (_spans.TryGetValue(p.Id, out List<KeyValuePair<long, long>> spans))
                    foreach (KeyValuePair<long, long> s in spans)
                        if (s.Value >= _from && s.Key <= _to) Theme.Fill(Span(s.Key, s.Value, 2, 30, 3), new Color(color.r, color.g, color.b, dim * 0.8f));
            }
            float lastChest = float.MinValue, lastPiece = float.MinValue;
            foreach (Case c in _byPlayer.TryGetValue(p?.Id ?? 0, out List<Case> cases) ? cases : None)
            {
                if (c.Last < _from || c.First > _to) continue;
                bool chests = c.Kind == CaseKind.Chests;
                Rect b = Span(c.First, c.Last, chests ? 20 : 3, chests ? 12 : 15, Theme.S(c.Serious ? 24 : 6));
                b.x = Mathf.Min(b.x, r.xMax - b.width);
                // A long busy time has thousands of small ones. Those right on top of each other are drawn once.
                float last = chests ? lastChest : lastPiece;
                if (!c.Serious && c != Data.Selected && b.width <= Theme.S(6) && b.x >= last && b.x - last < Theme.S(4)) continue;
                if (chests) lastChest = b.x; else lastPiece = b.x;
                Theme.Fill(new Rect(b.x - 1, b.y - 1, b.width + 2, b.height + 2), Theme.Field);
                Theme.Fill(b, c.Kind == CaseKind.Built ? Theme.Built : chests ? Theme.Chest : c.Serious ? Theme.Destroyed : Theme.DestroyedMinor);
                if (chests && c.Serious) Theme.Fill(new Rect(b.x, b.yMax - Theme.S(3), b.width, Theme.S(3)), Theme.Destroyed);
                if (c == Data.Selected) Theme.Outline(new Rect(b.x - Theme.S(2), b.y - Theme.S(2), b.width + 2 * Theme.S(2), b.height + 2 * Theme.S(2)), Theme.S(2), Color.white);
                if (b.width >= Theme.S(22)) GUI.Label(b, c.Count.ToString(CultureInfo.InvariantCulture), Theme.Badge);
                if (UI.Over(new Rect(b.x - Theme.S(3), b.y - Theme.S(2), b.width + Theme.S(6), b.height + Theme.S(4)))) hit = c;
            }
            return hit;
        }

        private void Axis(Rect time, float height, Func<long, float> x)
        {
            if (Event.current.type != EventType.Repaint) return;
            long span = _to - _from, step = 86400000;
            foreach (int minutes in new[] { 1, 5, 10, 30, 60, 120, 360, 720 })
                if (span / (minutes * MinuteMs) <= time.width / Theme.S(74)) { step = minutes * MinuteMs; break; }
            // Lines fall on round local times.
            long offset = (long)TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds(_from)).TotalMilliseconds;
            for (long t = ((_from + offset) / step + 1) * step - offset; t < _to; t += step)
            {
                float at = Mathf.Round(x(t));
                Theme.Fill(new Rect(at, time.y + height - Theme.S(5), 1, time.height - height + Theme.S(5)), Theme.Line);
                string text = TimeRange.ToLocal(t).ToString(step >= 86400000 || span > 86400000L && step >= 6 * 3600000L ? "MM-dd HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
                GUI.Label(new Rect(Mathf.Clamp(at - Theme.S(45), time.x, time.xMax - Theme.S(90)), time.y, Theme.S(90), height - Theme.S(4)), text, Theme.SmallCenter);
            }
        }

        private void Zoom(long at, float delta, bool move)
        {
            long span = _to - _from;
            if (move)
            {
                Look(_from + (long)(delta / 3f * 0.12f * span), span);
                return;
            }
            long wide = Math.Max(ShortestMs, (long)(span * Math.Pow(1.08, delta)));
            Look(at - (long)((at - _from) / (double)span * wide), wide);
        }

        private void Look(long from, long span)
        {
            long all = Data.Result.To - Data.Result.From;
            span = Math.Min(span, all);
            _from = Math.Max(Data.Result.From, Math.Min(Data.Result.To - span, from));
            _to = _from + span;
        }
    }
}
