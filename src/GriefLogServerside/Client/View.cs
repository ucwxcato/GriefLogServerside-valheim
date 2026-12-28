using System;
using System.Collections.Generic;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>One of the ways to look at the log. All views share the window's data, map and selection.</summary>
    internal abstract class View
    {
        protected readonly ViewerWindow Window;
        private readonly ScrollList _parts = new ScrollList(), _visits = new ScrollList();

        protected View(ViewerWindow window) => Window = window;

        protected ViewerData Data => Window.Data;

        /// <summary>The admin switched to this view. An open case or place came along.</summary>
        internal virtual void Enter() { }
        /// <summary>The admin switched away. Undo anything the other views don't expect.</summary>
        internal virtual void Leave() { }
        internal virtual void Loaded() { }
        /// <summary>Escape was pressed. False closes the window.</summary>
        internal virtual bool Back() => false;
        /// <summary>The left part of the top bar.</summary>
        internal abstract void Header(Rect r);
        internal abstract void Draw(Rect r);

        protected static string When(ViewerData data, Case c)
        {
            bool days = data.Result.To - data.Result.From > 22 * 3600000L;
            string a = TimelineBar.Moment(c.First, days), b = TimelineBar.Moment(c.Last, false);
            return a.EndsWith(b, StringComparison.Ordinal) ? a : a + " to " + b;
        }

        // ---- Case rows ----

        private static float TimeWidth(ViewerData data) =>
            Theme.S(data.Result.To - data.Result.From > 22 * 3600000L ? (Theme.Large ? 92 : 80) : Theme.Large ? 50 : 44);

        protected float CaseHeight(Case c, float width)
        {
            float w = width - Theme.S(52) - TimeWidth(Data);
            return Mathf.Max(Theme.S(Theme.Large ? 60 : 42), UI.Height(Data.Title(c), Theme.Bold, w) + UI.Height(c.Certainty(Data.Name), Theme.Small, w) + Theme.S(Theme.Large ? 20 : 13));
        }

        /// <summary>Returns true when clicked.</summary>
        protected bool CaseRow(Rect r, Case c)
        {
            RowBack(r, c == Data.Selected);
            float time = TimeWidth(Data), pad = Theme.S(Theme.Large ? 10 : 6);
            Color old = GUI.color;
            // What the playhead hasn't reached yet is dimmed.
            if (c.First > Data.Playhead) GUI.color = new Color(1, 1, 1, 0.5f);
            UI.Mark(new Rect(r.x + Theme.S(12), r.y + pad + Theme.S(2), Theme.S(16), Theme.S(16)), c);
            var text = new Rect(r.x + Theme.S(40), r.y, r.width - Theme.S(52) - time, r.height);
            float y = r.y + pad;
            UI.Text(text, ref y, Data.Title(c), Theme.Bold);
            UI.Text(text, ref y, c.Certainty(Data.Name), Theme.Small);
            bool days = Data.Result.To - Data.Result.From > 22 * 3600000L;
            string at = TimeRange.ToLocal(c.First).ToString(days ? "MM-dd HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
            GUI.Label(new Rect(r.xMax - time - Theme.S(8), r.y + pad + Theme.S(1), time, Theme.S(22)), at, Theme.SmallRight);
            GUI.color = old;
            return UI.Click(r);
        }

        protected static void RowBack(Rect r, bool active)
        {
            if (active) Theme.Fill(r, Theme.Active);
            else if (UI.Over(r)) Theme.Fill(r, Theme.Hover);
            Theme.Fill(new Rect(r.x, r.y, r.width, 1), Theme.Line);
        }

        /// <summary>A checkbox as wide as its text. Moves x past it.</summary>
        protected static bool Kind(ref float x, float y, float h, bool on, string text, Color color)
        {
            float w = Theme.Body.CalcSize(new GUIContent(text)).x + Theme.S(Theme.Large ? 48 : 44);
            bool result = UI.Check(new Rect(x, y, w, h), on, text, color);
            x += w;
            return result;
        }

        // ---- One open case ----

        protected void CaseHeader(Rect r, ref float y, Case c, GUIStyle title)
        {
            UI.Text(r, ref y, Data.Title(c), title, 4);
            string sure = c.Certainty(Data.Name);
            UI.Text(r, ref y, When(Data, c) + (sure.Length > 0 ? ". " + sure : "") + ".", Theme.Small, 2);
            UI.Text(r, ref y, c.Explanation(), Theme.Small, 2);
        }

        /// <summary>The pieces or chests of the open case.</summary>
        protected void Parts(Rect r, Case c)
        {
            bool chests = c.Kind == CaseKind.Chests;
            _parts.Draw(r, c.Id, Data.Version, c.Count, (i, w) => chests ? ChestHeight(c.Chests.Uses[i], w) : Theme.S(Theme.Large ? 48 : 30), (i, row) =>
            {
                if (chests) ChestRow(row, c.Chests.Uses[i]); else PieceRow(row, c.Events[i]);
            });
        }

        /// <summary>Scrolls the list of pieces to the one picked on the map.</summary>
        protected void ShowPart(Case c, LogRecord e) => _parts.Show(c.Events.IndexOf(e));

        private void PieceRow(Rect r, LogRecord e)
        {
            RowBack(r, e == Data.SelectedEvent);
            Color old = GUI.color;
            if (e.Time > Data.Playhead) GUI.color = new Color(1, 1, 1, 0.5f);
            float mark = Theme.S(14), time = Theme.S(Theme.Large ? 72 : 62), sure = Theme.S(Theme.Large ? 84 : 72);
            UI.Mark(new Rect(r.x + Theme.S(12), r.center.y - mark / 2, mark, mark), e.Type == RecordType.Destroy ? CaseKind.Destroyed : CaseKind.Built, false);
            float x = r.x + Theme.S(38), w = r.xMax - Theme.S(8) - time - sure - x;
            GUI.Label(new Rect(x, r.y, w, r.height), Theme.Fit(Data.PieceName(e.Prefab), Theme.Body, w), Theme.Body);
            if (e.Type == RecordType.Destroy) GUI.Label(new Rect(x + w, r.y, sure, r.height), e.Confidence.ToString(), Theme.SmallCenter);
            GUI.Label(new Rect(x + w + sure, r.y, time, r.height), TimeRange.Clock(e.Time), Theme.SmallCenter);
            GUI.color = old;
            if (UI.Click(r)) Window.PickEvent(e);
        }

        private string ChestText(ChestUse u)
        {
            string text = u.Broken ? "Broken, " + u.Confidence.ToString().ToLowerInvariant() + ". It held " : u.Emptied ? "Emptied. Took " : u.TakenItems.Count > 0 ? "Took " : "";
            text += AreaReport.ItemList(u.TakenItems, Data.ItemName);
            if (u.AddedItems.Count > 0) text += (text.Length > 0 ? ". Added " : "Added ") + AreaReport.ItemList(u.AddedItems, Data.ItemName);
            return text;
        }

        private float ChestHeight(ChestUse u, float width) =>
            UI.Height(Data.ChestName(u), Theme.Bold, width - Theme.S(120)) + UI.Height(ChestText(u), Theme.Small, width - Theme.S(52)) + Theme.S(Theme.Large ? 18 : 12);

        private void ChestRow(Rect r, ChestUse u)
        {
            RowBack(r, u == Data.SelectedChest);
            Color old = GUI.color;
            if (u.First > Data.Playhead) GUI.color = new Color(1, 1, 1, 0.5f);
            float y = r.y + Theme.S(Theme.Large ? 8 : 5);
            UI.Mark(new Rect(r.x + Theme.S(12), y + Theme.S(3), Theme.S(15), Theme.S(15)), CaseKind.Chests, u.Suspicious);
            GUI.Label(new Rect(r.xMax - Theme.S(80), y + Theme.S(1), Theme.S(72), Theme.S(22)), TimeRange.Clock(u.First), Theme.SmallRight);
            UI.Text(new Rect(r.x + Theme.S(40), 0, r.width - Theme.S(120), 0), ref y, Data.ChestName(u), Theme.Bold);
            UI.Text(new Rect(r.x + Theme.S(40), 0, r.width - Theme.S(52), 0), ref y, ChestText(u), Theme.Small);
            GUI.color = old;
            if (UI.Click(r)) Window.PickChest(u);
        }

        // ---- Who was here ----

        /// <summary>The answer for the picked place. Returns true when the admin wants to leave it.</summary>
        protected bool PlacePanel(Rect r, string back)
        {
            AreaReport a = Data.Area;
            float pad = Theme.S(12), y = r.y + pad, button = Theme.S(Theme.Large ? 46 : 32);
            var at = new Rect(r.x + pad, y, r.width - 2 * pad, 0);
            UI.Text(at, ref y, "Who was here?", Theme.Heading, 2);
            bool days = a.To - a.From > 22 * 3600000L;
            UI.Text(at, ref y, "X " + Mathf.RoundToInt(a.X) + ", Z " + Mathf.RoundToInt(a.Z) + ", " + TimelineBar.Moment(a.From, days) + " to " + TimelineBar.Moment(a.To, days), Theme.Small, 6);

            float label = Theme.S(56), size = Theme.S(70);
            GUI.Label(new Rect(at.x, y, label, button), "Circle", Theme.Body);
            if (UI.Button(new Rect(at.x + label, y, button, button), "-")) Window.ChangeRadius(-20);
            GUI.Label(new Rect(at.x + label + button, y, size, button), Mathf.RoundToInt(a.Radius) + " m", Theme.Label);
            if (UI.Button(new Rect(at.x + label + button + size, y, button, button), "+")) Window.ChangeRadius(20);
            y += button + Theme.S(8);

            float half = (at.width - Theme.S(8)) / 2;
            if (UI.Button(new Rect(at.x, y, half, button), "Copy report", false, true)) Window.CopyReport();
            bool leave = UI.Button(new Rect(at.x + half + Theme.S(8), y, half, button), back);
            y += button + Theme.S(10);

            a = Data.Area;
            int unclear = a.Unclear;
            if (unclear > 0) UI.Text(at, ref y, unclear + (unclear == 1 ? " piece was" : " pieces were") + " destroyed here with an unclear culprit. Compare the times below.", Theme.Bad, 8);
            var list = new Rect(r.x, y, r.width - Theme.S(4), r.yMax - y - Theme.S(4));
            if (a.Visits.Count == 0) UI.Text(at, ref y, "Nobody was recorded here. Try a bigger circle or a longer time.", Theme.Small);
            else _visits.Draw(list, "place" + a.X + a.Z, a, a.Visits.Count, (i, w) => VisitHeight(a.Visits[i], w), (i, row) => VisitRow(row, a.Visits[i]));
            return leave;
        }

        private static string Presence(Visit v) => v.WasThere
            ? "Here " + TimeRange.Clock(v.First) + " to " + TimeRange.Clock(v.Last) + ", " + TimeRange.Duration(v.DurationMs) + " in total, closest " + Mathf.RoundToInt(v.Closest) + " m"
            : "Not seen inside the circle";

        private float VisitHeight(Visit v, float width)
        {
            float w = width - Theme.S(52);
            return UI.Height(Data.Name(v.Player), Theme.Bold, w) + UI.Height(AreaReport.ActionLine(v), Theme.Bad, w) + UI.Height(Presence(v), Theme.Small, w)
                + UI.Height(Data.Platform(v.Player), Theme.Small, w) + Theme.S(Theme.Large ? 22 : 16);
        }

        private void VisitRow(Rect r, Visit v)
        {
            Theme.Fill(new Rect(r.x, r.y, r.width, 1), Theme.Line);
            float y = r.y + Theme.S(Theme.Large ? 11 : 8);
            Theme.Fill(new Rect(r.x + Theme.S(12), y + Theme.S(2), Theme.S(16), Theme.S(16)), Data.ColorOf(v.Player));
            var at = new Rect(r.x + Theme.S(40), 0, r.width - Theme.S(52), 0);
            UI.Text(at, ref y, Data.Name(v.Player), Theme.Bold);
            UI.Text(at, ref y, AreaReport.ActionLine(v), v.Destroyed + v.ChestsEmptied + v.ChestsBroken > 0 ? Theme.Bad : Theme.Small);
            UI.Text(at, ref y, Presence(v), Theme.Small);
            UI.Text(at, ref y, Data.Platform(v.Player), Theme.Small);
        }

        /// <summary>Says why a list is empty, and offers the way out.</summary>
        protected void Empty(Rect r, string nothing = "Nothing was recorded in this time.")
        {
            float y = r.y + Theme.S(10), button = Theme.S(Theme.Large ? 46 : 32);
            var at = new Rect(r.x + Theme.S(12), y, r.width - Theme.S(24), 0);
            bool hidden = Data.All.Count > 0;
            UI.Text(at, ref y, hidden ? "Everything is hidden by your filters or the time handles." : nothing, Theme.Small, 10);
            string text = hidden ? "Show everything" : "Choose another time";
            if (!UI.Button(new Rect(at.x, y, UI.ButtonWidth(text), button), text)) return;
            if (hidden) Window.ShowEverything(); else Window.OpenPicker();
        }
    }
}
