using System;
using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Asks one question at a time, then shows the answer. For admins who don't do this every day.</summary>
    internal sealed class GuidedView : View
    {
        private enum Step { Time, Goal, Who, Answer }
        private enum Goal { None, Destroyed, Chests, Place, Player }

        private sealed class Tile
        {
            public string Title, Note;
            public Color? Color;
            public Action Pick;
        }

        private const long Around = 5 * 60000;

        private readonly ScrollList _tileList = new ScrollList(), _events = new ScrollList();
        private readonly List<Tile> _tiles = new List<Tile>();
        private List<Case> _matches = new List<Case>();
        private Step _step;
        private Goal _goal;
        private long _who;

        internal GuidedView(ViewerWindow window) : base(window) { }

        internal override void Enter()
        {
            _goal = Goal.None;
            _who = 0;
            if (Data == null)
            {
                _step = Step.Time;
                return;
            }
            AreaReport area = Data.Area;
            Case c = Data.Selected;
            Data.Focus = ViewerData.Everyone;
            Data.Changed();
            _step = Step.Goal;
            // Go straight to what was open in the other view.
            if (area != null)
            {
                _goal = Goal.Place;
                _step = Step.Answer;
                return;
            }
            if (c == null) return;
            if (c.Kind == CaseKind.Chests) _goal = Goal.Chests;
            else if (IsDamage(c)) _goal = Goal.Destroyed;
            else if (c.Player != 0)
            {
                _goal = Goal.Player;
                _who = c.Player;
            }
            if (_goal == Goal.None)
            {
                Window.Deselect();
                return;
            }
            Answer();
            Pick(c);
        }

        internal override void Leave()
        {
            Window.Timeline.Zoomed = false;
            if (Data == null) return;
            Data.Focus = 0;
            Whole();
            Data.Changed();
            // This view ignores the filters. An open event must not vanish from the map in the next one.
            if (Data.Selected != null && !Data.Shown.Contains(Data.Selected)) Window.ShowEverything();
        }

        internal override void Loaded()
        {
            _goal = Goal.None;
            _who = 0;
            Data.Focus = ViewerData.Everyone;
            Data.Changed();
            _step = Step.Goal;
        }

        internal override bool Back()
        {
            if (_step == Step.Time) return false;
            if (_step == Step.Goal) Go(Step.Time);
            else if (_step == Step.Who) Go(Step.Goal);
            else if (_goal == Goal.Place) Go(Step.Goal);
            else if (Data.Area != null) ClosePlace();
            else if (_goal == Goal.Player && Data.Selected != null) CloseCase();
            else Go(Step.Who);
            return true;
        }

        private void Go(Step step)
        {
            _step = step;
            Window.Timeline.Zoomed = false;
            if (Data == null) return;
            Window.Deselect();
            Whole();
            Data.Focus = ViewerData.Everyone;
            Data.Changed();
        }

        private void Whole()
        {
            Data.Start = Data.Result.From;
            Data.End = Data.Result.To;
            Data.Playhead = Math.Min(Data.End, Math.Max(Data.Start, Data.Playhead));
        }

        private static bool IsDamage(Case c) => c.Kind == CaseKind.Destroyed && !c.Own && c.Confidence != Confidence.Server;

        private List<Case> Find(Goal goal, long who)
        {
            List<Case> found = Data.All.FindAll(c => goal == Goal.Player ? c.Player == who || c.Player == 0 && c.Confidence != Confidence.Server && c.Nearby().Contains(who)
                : (goal == Goal.Chests ? c.Kind == CaseKind.Chests : IsDamage(c)) && (who == 0 || c.Owners().Contains(who)));
            if (goal != Goal.Player) found.Sort((a, b) => a.Serious != b.Serious ? b.Serious.CompareTo(a.Serious) : b.First.CompareTo(a.First));
            return found;
        }

        private void Choose(Goal goal)
        {
            _goal = goal;
            _who = 0;
            if (goal != Goal.Place)
            {
                Go(Step.Who);
                return;
            }
            Go(Step.Answer);
            Data.Playhead = Data.End;
            Window.Map.Fit(Data.Result);
        }

        private void ChooseWho(long who)
        {
            _who = who;
            Answer();
            if (_goal == Goal.Player)
            {
                Data.Playhead = Data.End;
                Window.Map.Fit(Data.Result);
            }
            else if (_matches.Count > 0) Pick(_matches[0]);
        }

        private void Answer()
        {
            _step = Step.Answer;
            _matches = Find(_goal, _who);
            Data.Focus = _goal == Goal.Player ? _who : ViewerData.Everyone;
            Data.Changed();
        }

        /// <summary>Opens a case and narrows the timeline to it.</summary>
        private void Pick(Case c)
        {
            if (_goal != Goal.Player)
            {
                Data.Start = Math.Max(Data.Result.From, c.First - Around);
                Data.End = Math.Min(Data.Result.To, Math.Max(c.Last + Around, Data.Start + 1000));
                Window.Timeline.Zoomed = true;
            }
            Window.Select(c);
        }

        private void ClosePlace()
        {
            Case c = Data.Selected;
            Data.Area = null;
            if (c == null && _matches.Count > 0 && _goal != Goal.Player) Pick(_matches[0]);
        }

        private void CloseCase()
        {
            Window.Deselect();
            Window.Map.Fit(Data.Result);
        }

        internal override void Header(Rect r)
        {
            // The answers so far. Click one to change it.
            float x = r.x, most = (r.width - Theme.S(16)) / 3;
            if (_step == Step.Time && Data == null)
            {
                GUI.Label(r, "Grief Log", Theme.Title);
                return;
            }
            if (UI.Button(ref x, r, "When: " + Window.RangeName, _step == Step.Time, false, most)) Go(Step.Time);
            if (_step == Step.Time) return;
            if (UI.Button(ref x, r, "What: " + (_step == Step.Goal ? "choose" : Name(_goal)), _step == Step.Goal, false, most)) Go(Step.Goal);
            if (_step == Step.Goal || _goal == Goal.Place) return;
            if (UI.Button(ref x, r, "Who: " + (_step == Step.Who ? "choose" : _who == 0 ? "anyone" : Data.Name(_who)), _step == Step.Who, false, most)) Go(Step.Who);
        }

        private static string Name(Goal goal)
        {
            switch (goal)
            {
                case Goal.Destroyed: return "something was destroyed";
                case Goal.Chests: return "items are missing";
                case Goal.Place: return "check a place";
                default: return "follow a player";
            }
        }

        internal override void Draw(Rect r)
        {
            if (Data == null && _step != Step.Time) _step = Step.Time;
            if (_step == Step.Answer) Result(r); else Ask(r);
        }

        private void Ask(Rect r)
        {
            string title, note;
            _tiles.Clear();
            if (_step == Step.Time)
            {
                title = "When did it happen?";
                note = "Not sure? Choose a longer time. You can change it later.";
                foreach (int hours in TimePicker.Presets)
                    Add(hours == 1 ? "In the last hour" : hours < 168 ? "In the last " + hours + " hours" : "In the last 7 days",
                        "Since " + DateTime.Now.AddHours(-hours).ToString(hours < 24 ? "HH:mm" : "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), () => Window.LoadPreset(hours));
                Add("I know the exact time", "Set a start and an end", Window.OpenPicker);
                if (Data != null) Add("Keep this time", Window.RangeName, () => Go(Step.Goal));
            }
            else if (_step == Step.Goal)
            {
                title = "What do you want to find out?";
                note = Window.RangeName;
                Add("Something was destroyed", Count(Find(Goal.Destroyed, 0).Count, "case"), () => Choose(Goal.Destroyed));
                Add("Items are missing", "See who took from other players' chests", () => Choose(Goal.Chests));
                Add("Check a place", "See everyone who was there", () => Choose(Goal.Place));
                Add("Follow a player", "See where they went and what they did", () => Choose(Goal.Player));
            }
            else
            {
                bool player = _goal == Goal.Player;
                title = player ? "Which player?" : _goal == Goal.Chests ? "Whose chests?" : "Whose building?";
                note = player ? "You will see their path on the map and everything they did." : "Choose the player who lost something.";
                List<Case> all = player ? null : Find(_goal, 0);
                if (!player) Add("Anyone", Count(all.Count, "case"), () => ChooseWho(0));
                if (player)
                {
                    foreach (PlayerEntry p in Data.Players) Add(p.Name, p.Destroyed + " destroyed, " + p.Built + " built", () => ChooseWho(p.Id), Theme.Rgb(p.Rgb));
                }
                else
                {
                    // Owners may have been offline the whole time, so they come from the cases, not from the player list.
                    var owners = new List<long>();
                    foreach (Case c in all) foreach (long id in c.Owners()) if (!owners.Contains(id)) owners.Add(id);
                    foreach (long id in owners) Add(Data.Name(id), Count(all.FindAll(c => c.Owners().Contains(id)).Count, "case"), () => ChooseWho(id));
                }
            }

            float side = Mathf.Max(Theme.S(24), (r.width - Theme.S(1100)) / 2), y = r.y + Theme.S(24);
            var at = new Rect(r.x + side, y, r.width - 2 * side, 0);
            UI.Text(at, ref y, title, Theme.Huge, 6);
            UI.Text(at, ref y, note, Theme.Body, 0);
            y += Theme.S(20);
            float gap = Theme.S(14);
            _tileList.Draw(new Rect(at.x, y, at.width, r.yMax - y), _step.ToString() + _goal, _tiles.Count, (_tiles.Count + 1) / 2, (i, w) => Theme.S(96) + gap, (i, row) =>
            {
                float w = (row.width - gap) / 2;
                for (int k = 2 * i; k < Math.Min(_tiles.Count, 2 * i + 2); k++) TileButton(new Rect(row.x + (k % 2) * (w + gap), row.y, w, Theme.S(96)), _tiles[k]);
            });
        }

        private void Add(string title, string note, Action pick, Color? color = null) => _tiles.Add(new Tile { Title = title, Note = note, Pick = pick, Color = color });

        private static string Count(int n, string word) => n == 0 ? "Nothing found" : n + " " + word + (n == 1 ? "" : "s");

        private static void TileButton(Rect r, Tile t)
        {
            bool over = UI.Over(r);
            Theme.Box(r, over ? Theme.Accent : Theme.Line);
            Theme.Box(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), over ? Theme.Hover : Theme.Panel);
            float x = r.x + Theme.S(20), w = r.width - Theme.S(40);
            if (t.Color != null)
            {
                Theme.Fill(new Rect(x, r.y + Theme.S(24), Theme.S(20), Theme.S(20)), t.Color.Value);
                x += Theme.S(32);
                w -= Theme.S(32);
            }
            GUI.Label(new Rect(x, r.y + Theme.S(18), w, Theme.S(32)), Theme.Fit(t.Title, Theme.Title, w), Theme.Title);
            GUI.Label(new Rect(x, r.y + Theme.S(52), w, Theme.S(26)), Theme.Fit(t.Note, Theme.BodyMuted, w), Theme.BodyMuted);
            if (UI.Click(r)) t.Pick();
        }

        private void Result(Rect r)
        {
            float side = Mathf.Min(Theme.S(470), r.width * 0.42f), gap = Theme.S(12), bottom = Theme.S(84);
            var map = new Rect(r.x + side + gap, r.y, r.width - side - gap, r.height - bottom);
            bool asking = _goal == Goal.Place && Data.Area == null;
            var banner = new Rect(map.x + Theme.S(10), map.y + Theme.S(10), UI.ButtonWidth("Click the place you want to check"), Theme.S(44));
            MapClick click = Window.Map.Draw(map, Data, true, asking ? banner : default);
            if (asking)
            {
                Theme.Box(banner, Theme.Accent);
                GUI.Label(banner, "Click the place you want to check", Theme.Badge);
            }
            Window.Playback(new Rect(map.x, map.yMax + Theme.S(8), map.width, bottom - Theme.S(8)), false);

            var panel = new Rect(r.x, r.y, side, r.height);
            Theme.Fill(panel, Theme.Panel);
            if (Data.Area != null)
            {
                if (PlacePanel(panel, _goal == Goal.Place ? "Start over" : "Back"))
                {
                    if (_goal == Goal.Place) Go(Step.Goal); else ClosePlace();
                }
            }
            else if (_goal == Goal.Place)
            {
                float y = panel.y + Theme.S(14);
                var at = new Rect(panel.x + Theme.S(14), y, panel.width - Theme.S(28), 0);
                UI.Text(at, ref y, "Click the place on the map", Theme.Heading, 8);
                UI.Text(at, ref y, "Drag to move the map. Use + and - to zoom. You will see everyone who was there.", Theme.Small);
            }
            else if (_goal == Goal.Player && Data.Selected == null) Player(panel);
            else Match(panel);

            if (click == null || _step != Step.Answer) return;
            if (!click.Right && _goal != Goal.Place && click.Case != null && _matches.Contains(click.Case))
            {
                if (click.Case != Data.Selected) Pick(click.Case);
                else if (click.Event != null)
                {
                    Window.PickEvent(click.Event);
                    ShowPart(click.Case, click.Event);
                }
                else if (click.Chest != null) Window.PickChest(click.Chest);
            }
            else Window.Ask(click.X, click.Z);
        }

        private void Match(Rect r)
        {
            float pad = Theme.S(14), y = r.y + pad, button = Theme.S(46);
            var at = new Rect(r.x + pad, y, r.width - 2 * pad, 0);
            Case c = Data.Selected;
            if (c == null)
            {
                UI.Text(at, ref y, _goal == Goal.Chests ? "Nobody took from others' chests" : "Nothing was destroyed", Theme.Heading, 8);
                UI.Text(at, ref y, "Try a longer time, or choose someone else.", Theme.Small, 12);
                if (UI.Button(new Rect(at.x, y, at.width, button), "Change the time", false, true)) Go(Step.Time);
                return;
            }
            Case next = null;
            bool back = false;
            if (_goal == Goal.Player) back = UI.Button(new Rect(at.x, y, at.width, button), "All of their events");
            else
            {
                int i = Math.Max(0, _matches.IndexOf(c)), n = Math.Max(1, _matches.Count);
                float w = Theme.S(100);
                if (UI.Button(new Rect(at.x, y, w, button), "Previous", false, false, n > 1)) next = _matches[(i + n - 1) % n];
                GUI.Label(new Rect(at.x + w, y, at.width - 2 * w, button), "Case " + (i + 1) + " of " + n, Theme.Label);
                if (UI.Button(new Rect(at.xMax - w, y, w, button), "Next", false, false, n > 1)) next = _matches[(i + 1) % n];
            }
            y += button + Theme.S(12);
            CaseHeader(at, ref y, c, Theme.Heading);
            y += Theme.S(6);
            bool ask = UI.Button(new Rect(at.x, y, at.width, button), "Who was here?", false, true);
            y += button + Theme.S(10);
            Parts(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), c);
            if (next != null) Pick(next);
            else if (back) CloseCase();
            else if (ask) Window.Ask(c.X, c.Z);
        }

        private void Player(Rect r)
        {
            float pad = Theme.S(14), y = r.y + pad;
            var at = new Rect(r.x + pad, y, r.width - 2 * pad, 0);
            UI.Text(at, ref y, Data.Name(_who), Theme.Heading, 4);
            UI.Text(at, ref y, Data.Platform(_who), Theme.Small, 2);
            UI.Text(at, ref y, _matches.Count == 0 ? "Did nothing that is recorded. Press Play to see where they went." : "Oldest first. Press Play to follow them on the map.", Theme.Small, 8);
            _events.Draw(new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4)), "player" + _who, (Data, Data.Version), _matches.Count, (i, w) => CaseHeight(_matches[i], w), (i, row) =>
            {
                if (CaseRow(row, _matches[i])) Pick(_matches[i]);
            });
        }
    }
}
