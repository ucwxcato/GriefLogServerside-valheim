using System;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>The "which time" dialog. Everything can be done with buttons. Typing works too.</summary>
    internal sealed class TimePicker
    {
        internal static readonly int[] Presets = { 1, 6, 24, 168 };

        private string _fromDate = "", _fromTime = "", _toDate = "", _toTime = "";
        // To follows the clock until the admin sets an end time, so loading includes the latest events.
        private bool _toIsNow;

        internal bool IsOpen;

        internal static string PresetName(int hours) => hours == 1 ? "Last hour" : hours < 168 ? "Last " + hours + " hours" : "Last 7 days";

        internal void Open(DateTime from, DateTime to, bool toIsNow)
        {
            Write(from, ref _fromDate, ref _fromTime);
            Write(to, ref _toDate, ref _toTime);
            _toIsNow = toIsNow;
            IsOpen = true;
        }

        internal bool TryRange(out DateTime from, out DateTime to, out bool toIsNow)
        {
            toIsNow = _toIsNow;
            to = default;
            return TryRead(_fromDate, _fromTime, out from) && TryRead(_toDate, _toTime, out to) && from < to;
        }

        /// <summary>Returns hours for a preset, 0 to load the exact range, or null.</summary>
        internal int? Draw(Rect window)
        {
            if (_toIsNow) Write(DateTime.Now, ref _toDate, ref _toTime);
            Theme.Fill(window, new Color(0, 0, 0, 0.62f));
            bool large = Theme.Large;
            float button = Theme.S(large ? 48 : 34), pad = Theme.S(24), w = Mathf.Min(window.width - Theme.S(32), Theme.S(large ? 1080 : 900)), h = 2 * pad + 5.4f * button + Theme.S(130);
            var box = new Rect(Mathf.Round(window.center.x - w / 2), Mathf.Round(window.center.y - h / 2), w, h);
            Theme.Box(new Rect(box.x - 1, box.y - 1, box.width + 2, box.height + 2), Theme.Line);
            Theme.Box(box, Theme.Panel);
            var r = new Rect(box.x + pad, box.y + pad, box.width - 2 * pad, button);
            int? result = null;

            GUI.Label(r, "Which time do you want to see?", Theme.Title);
            float cancel = UI.ButtonWidth("Cancel");
            if (UI.Button(new Rect(r.xMax - cancel, r.y, cancel, button), "Cancel")) IsOpen = false;
            r.y += button + Theme.S(16);
            float each = (r.width - 3 * Theme.S(10)) / 4;
            for (int i = 0; i < Presets.Length; i++)
                if (UI.Button(new Rect(r.x + i * (each + Theme.S(10)), r.y, each, button * 1.2f), PresetName(Presets[i]))) result = Presets[i];
            r.y += button * 1.2f + Theme.S(18);
            GUI.Label(new Rect(r.x, r.y, r.width, Theme.S(26)), "Or set an exact time. Times are your own, UTC" + DateTime.Now.ToString("zzz", CultureInfo.InvariantCulture) + ".", Theme.Body);
            r.y += Theme.S(34);

            Moment(r, "From", ref _fromDate, ref _fromTime);
            r.y += button + Theme.S(10);
            if (Moment(r, "To", ref _toDate, ref _toTime)) _toIsNow = false;
            r.y += button + Theme.S(16);

            bool ok = TryRange(out DateTime from, out DateTime to, out _);
            string problem = ok ? null : !TryRead(_fromDate, _fromTime, out from) || !TryRead(_toDate, _toTime, out to) ? "Dates look like 2026-12-28 and times like 18:30:00." : "From must be before To.";
            float load = Theme.S(large ? 190 : 150);
            if (UI.Button(new Rect(r.xMax - load, r.y, load, button), "Load this time", false, true, ok)) result = 0;
            float now = UI.ButtonWidth("To: now");
            if (UI.Button(new Rect(r.xMax - load - now - Theme.S(10), r.y, now, button), "To: now", _toIsNow)) _toIsNow = !_toIsNow;
            if (problem != null) GUI.Label(new Rect(r.x, r.y + Theme.S(8), r.width - load - now - Theme.S(24), button), problem, Theme.Bad);
            return result;
        }

        /// <summary>One row of steps and fields. Returns true when it changed.</summary>
        private static bool Moment(Rect r, string label, ref string date, ref string time)
        {
            float gap = Theme.S(6), caption = Theme.S(54), dateW = Theme.S(Theme.Large ? 128 : 112), timeW = Theme.S(Theme.Large ? 104 : 92);
            float step = (r.width - caption - dateW - timeW - 7 * gap) / 6, x = r.x + caption;
            GUI.Label(new Rect(r.x, r.y, caption, r.height), label, Theme.Body);
            bool valid = TryRead(date, time, out DateTime at), changed = false;
            for (int i = 0; i < Steps.Length; i++)
            {
                if (i == 3)
                {
                    string d = GUI.TextField(new Rect(x, r.y, dateW, r.height), date, 10, TimeRange.TryDate(date, out _) ? Theme.Input : Theme.InputBad);
                    x += dateW + gap;
                    string t = GUI.TextField(new Rect(x, r.y, timeW, r.height), time, 8, TimeRange.TryTime(time, out _) ? Theme.Input : Theme.InputBad);
                    x += timeW + gap;
                    if (d != date || t != time) changed = true;
                    date = d;
                    time = t;
                }
                if (UI.Button(new Rect(x, r.y, step, r.height), StepNames[i], false, false, valid))
                {
                    Write(at.AddMinutes(Steps[i]), ref date, ref time);
                    GUIUtility.keyboardControl = 0;
                    changed = true;
                }
                x += step + gap;
            }
            return changed;
        }

        private static readonly int[] Steps = { -1440, -60, -10, 10, 60, 1440 };
        private static readonly string[] StepNames = { "- day", "- 1 h", "- 10 min", "+ 10 min", "+ 1 h", "+ day" };

        private static bool TryRead(string date, string time, out DateTime at)
        {
            bool ok = TimeRange.TryDate(date, out at) & TimeRange.TryTime(time, out TimeSpan t);
            if (ok) at += t;
            return ok;
        }

        private static void Write(DateTime at, ref string date, ref string time)
        {
            date = at.ToString(TimeRange.DateFormat, CultureInfo.InvariantCulture);
            time = at.ToString(TimeRange.TimeFormat, CultureInfo.InvariantCulture);
        }
    }
}
