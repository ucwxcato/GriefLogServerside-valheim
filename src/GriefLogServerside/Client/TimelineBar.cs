using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Start handle, end handle, playhead and a strip that shows when things happened.</summary>
    internal sealed class TimelineBar
    {
        private enum Grab { Start, End, Playhead }

        private Grab _grab;
        private int[] _destroyed = new int[0], _built = new int[0];
        private int _version = -1;
        private long _from, _to;
        private ViewerData _data;

        /// <summary>Shows only the time between the handles, and hides the handles.</summary>
        internal bool Zoomed;

        /// <summary>Returns true when the admin moved something.</summary>
        internal bool Draw(Rect r, ViewerData data)
        {
            float label = Theme.S(24);
            var bar = new Rect(r.x + Theme.S(10), r.y + Theme.S(14), r.width - Theme.S(20), r.height - Theme.S(14) - label);
            long from = Zoomed ? data.Start : data.Result.From, to = Zoomed ? data.End : data.Result.To;
            float X(long time) => bar.x + (float)((time - from) / (double)(to - from)) * bar.width;

            if (Event.current.type == EventType.Repaint) Paint(bar, data, from, to, X(data.Start), X(data.End), X(data.Playhead));

            var area = new Rect(r.x, r.y, r.width, r.height - label);
            bool pressed = UI.Grab(this, area);
            if (pressed) _grab = Pick(bar, X(data.Start), X(data.End));
            if (!pressed && !UI.Dragged(this)) return false;
            Move(from + (long)(Mathf.Clamp01((UI.Mouse.x - bar.x) / bar.width) * (double)(to - from)), data);
            if (!pressed) Event.current.Use();
            return true;
        }

        private void Paint(Rect bar, ViewerData data, long from, long to, float a, float b, float p)
        {
            Theme.Fill(bar, Theme.Field);
            Theme.Fill(new Rect(a, bar.y, b - a, bar.height), Theme.Raised);
            Count(bar, data, from, to);
            float lane = bar.height / 2 - 1;
            for (int i = 0; i < _destroyed.Length; i++)
            {
                if (_destroyed[i] > 0) Tick(bar.x + i, bar.y + 1, lane, _destroyed[i], Theme.Destroyed);
                if (_built[i] > 0) Tick(bar.x + i, bar.y + lane + 1, lane, _built[i], Theme.Built);
            }
            foreach (Case c in data.Shown)
            {
                if (c.Kind != CaseKind.Chests || !c.Serious) continue;
                foreach (ChestUse u in c.Chests.Uses)
                    if (u.Suspicious && u.First >= from && u.First <= to)
                        Theme.Fill(new Rect(bar.x + (float)((u.First - from) / (double)(to - from)) * bar.width - 1, bar.y + 1, Theme.S(3), Theme.S(5)), Theme.Chest);
            }

            if (!Zoomed)
            {
                var shade = new Color(0.07f, 0.085f, 0.1f, 0.65f);
                Theme.Fill(new Rect(bar.x, bar.y, a - bar.x, bar.height), shade);
                Theme.Fill(new Rect(b, bar.y, bar.xMax - b, bar.height), shade);
                Handle(a, bar);
                Handle(b, bar);
            }
            Theme.Fill(new Rect(p - Theme.S(1), bar.y - Theme.S(8), Theme.S(3), bar.height + Theme.S(10)), Theme.Accent);
            Theme.Box(new Rect(p - Theme.S(9), bar.y - Theme.S(14), Theme.S(18), Theme.S(14)), Theme.Accent);

            var text = new Rect(bar.x, bar.yMax + Theme.S(3), bar.width, Theme.S(20));
            bool days = data.Result.To - data.Result.From > 22 * 3600000L;
            GUI.Label(text, Moment(data.Start, days), Theme.Small);
            GUI.Label(text, Moment(data.End, days), Theme.SmallRight);
            GUI.Label(new Rect(text.x, text.y - Theme.S(2), text.width, Theme.S(23)), TimeRange.Clock(data.Playhead), Theme.Clock);
        }

        internal static string Moment(long time, bool withDay) =>
            TimeRange.ToLocal(time).ToString(withDay ? "yyyy-MM-dd HH:mm" : "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        private static void Tick(float x, float y, float lane, int count, Color color)
        {
            float h = Mathf.Round(lane * Mathf.Min(1f, 0.45f + 0.18f * Mathf.Log(count, 2f)));
            Theme.Fill(new Rect(x, y + lane - h, 1, h), color);
        }

        private static void Handle(float x, Rect bar)
        {
            Theme.Box(new Rect(x - Theme.S(6), bar.y - Theme.S(2), Theme.S(12), bar.height + Theme.S(4)), Theme.Text);
            Theme.Fill(new Rect(x - Theme.S(1), bar.center.y - Theme.S(6), Theme.S(2), Theme.S(12)), Theme.Active);
        }

        private void Count(Rect bar, ViewerData data, long from, long to)
        {
            int w = Mathf.Max(1, (int)bar.width);
            if (_data == data && _version == data.Version && _destroyed.Length == w && _from == from && _to == to) return;
            _data = data;
            _version = data.Version;
            _from = from;
            _to = to;
            _destroyed = new int[w];
            _built = new int[w];
            foreach (Case c in data.Shown)
            {
                foreach (LogRecord e in c.Events)
                {
                    if (e.Time < from || e.Time > to) continue;
                    int i = Mathf.Clamp((int)((e.Time - from) / (double)(to - from) * bar.width), 0, w - 1);
                    if (e.Type == RecordType.Destroy) _destroyed[i]++; else _built[i]++;
                }
            }
        }

        private Grab Pick(Rect bar, float start, float end)
        {
            // The playhead knob sits above the bar, so it can be grabbed even on top of a handle.
            if (!Zoomed && UI.Mouse.y >= bar.y)
            {
                float a = Mathf.Abs(UI.Mouse.x - start), b = Mathf.Abs(UI.Mouse.x - end);
                if (Mathf.Min(a, b) <= Theme.S(14)) return a < b ? Grab.Start : Grab.End;
            }
            return Grab.Playhead;
        }

        private void Move(long time, ViewerData data)
        {
            long gap = System.Math.Max(1000, (data.Result.To - data.Result.From) / 1000);
            switch (_grab)
            {
                case Grab.Start: data.Start = System.Math.Max(data.Result.From, System.Math.Min(time, data.End - gap)); break;
                case Grab.End: data.End = System.Math.Min(data.Result.To, System.Math.Max(time, data.Start + gap)); break;
                case Grab.Playhead: data.Playhead = time; break;
            }
            data.Playhead = System.Math.Min(data.End, System.Math.Max(data.Start, data.Playhead));
        }
    }
}
