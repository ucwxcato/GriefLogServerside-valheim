using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Start handle, end handle, playhead and a strip that shows when things happened.</summary>
    internal sealed class TimelineBar
    {
        private enum Grab { None, Start, End, Playhead }

        private static readonly int ControlHint = "GriefLogTimeline".GetHashCode();
        private Grab _grab;
        private int[] _destroyed, _built;

        internal bool StripDirty = true;

        /// <summary>Returns true when the admin moved something.</summary>
        internal bool Draw(Rect r, ViewerData data)
        {
            var bar = new Rect(r.x + Theme.S(8), r.y + Theme.S(16), r.width - Theme.S(16), r.height - Theme.S(36));
            if (Event.current.type == EventType.Repaint) Paint(bar, data);
            return HandleInput(r, bar, data);
        }

        private static float ToX(Rect bar, ViewerData d, long time) =>
            bar.x + (float)((time - d.Result.From) / (double)(d.Result.To - d.Result.From)) * bar.width;

        private static long ToTime(Rect bar, ViewerData d, float x) =>
            d.Result.From + (long)(Mathf.Clamp01((x - bar.x) / bar.width) * (double)(d.Result.To - d.Result.From));

        private void Paint(Rect bar, ViewerData data)
        {
            float a = ToX(bar, data, data.Start), b = ToX(bar, data, data.End), p = ToX(bar, data, data.Playhead);
            Theme.Fill(bar, Theme.Field);
            Theme.Fill(new Rect(a, bar.y, b - a, bar.height), Theme.Active);

            CountStrip(bar, data);
            float lane = bar.height / 2 - 1;
            for (int i = 0; i < _destroyed.Length; i++)
            {
                if (_destroyed[i] > 0) Tick(bar.x + i, bar.y + 1, lane, _destroyed[i], Theme.Destroyed);
                if (_built[i] > 0) Tick(bar.x + i, bar.y + lane + 1, lane, _built[i], Theme.Built);
            }

            var shade = new Color(0.07f, 0.085f, 0.1f, 0.65f);
            Theme.Fill(new Rect(bar.x, bar.y, a - bar.x, bar.height), shade);
            Theme.Fill(new Rect(b, bar.y, bar.xMax - b, bar.height), shade);
            Handle(a, bar);
            Handle(b, bar);
            Theme.Fill(new Rect(p - Theme.S(1), bar.y - Theme.S(6), Theme.S(2), bar.height + Theme.S(12)), Theme.Accent);
            Theme.Box(new Rect(p - Theme.S(6), bar.y - Theme.S(12), Theme.S(12), Theme.S(12)), Theme.Accent);

            float y = bar.yMax + Theme.S(3), w = Theme.S(150), h = Theme.S(17);
            GUI.Label(new Rect(bar.x, y, w, h), TimeRange.Stamp(data.Start), Theme.Small);
            GUI.Label(new Rect(bar.xMax - w, y, w, h), TimeRange.Stamp(data.End), Theme.SmallRight);
        }

        private static void Tick(float x, float y, float lane, int count, Color color)
        {
            float h = Mathf.Round(lane * Mathf.Min(1f, 0.45f + 0.18f * Mathf.Log(count, 2f)));
            Theme.Fill(new Rect(x, y + lane - h, 1, h), color);
        }

        private static void Handle(float x, Rect bar)
        {
            Theme.Box(new Rect(x - Theme.S(4), bar.y - Theme.S(2), Theme.S(8), bar.height + Theme.S(4)), Theme.Text);
            Theme.Fill(new Rect(x - Theme.S(1), bar.center.y - Theme.S(6), Theme.S(2), Theme.S(12)), Theme.Active);
        }

        private void CountStrip(Rect bar, ViewerData data)
        {
            int w = Mathf.Max(1, (int)bar.width);
            if (!StripDirty && _destroyed.Length == w) return;
            StripDirty = false;
            _destroyed = new int[w];
            _built = new int[w];
            foreach (LogRecord e in data.Events)
            {
                int i = Mathf.Clamp((int)(ToX(bar, data, e.Time) - bar.x), 0, w - 1);
                if (e.Type == RecordType.Destroy) _destroyed[i]++; else _built[i]++;
            }
        }

        private bool HandleInput(Rect area, Rect bar, ViewerData data)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(ControlHint, FocusType.Passive, area);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && area.Contains(e.mousePosition) && GUIUtility.hotControl == 0:
                    GUI.FocusControl(null);
                    _grab = Pick(e.mousePosition, bar, data);
                    GUIUtility.hotControl = id;
                    Move(ToTime(bar, data, e.mousePosition.x), data);
                    e.Use();
                    return true;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    Move(ToTime(bar, data, e.mousePosition.x), data);
                    e.Use();
                    return true;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _grab = Grab.None;
                    e.Use();
                    break;
            }
            return false;
        }

        private static Grab Pick(Vector2 mouse, Rect bar, ViewerData data)
        {
            // The playhead knob sits above the bar, so it can be grabbed even on top of a handle.
            if (mouse.y >= bar.y)
            {
                float a = Mathf.Abs(mouse.x - ToX(bar, data, data.Start)), b = Mathf.Abs(mouse.x - ToX(bar, data, data.End));
                if (Mathf.Min(a, b) <= Theme.S(7)) return a < b ? Grab.Start : Grab.End;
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
