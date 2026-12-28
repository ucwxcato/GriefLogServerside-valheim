using System;
using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>
    /// Buttons, checkboxes and pointer tracking. A click is a left press and release on the same control,
    /// so nothing here needs a right button, a wheel or hovering. That keeps the window usable on a Steam Deck.
    /// </summary>
    internal static class UI
    {
        private static readonly Stack<KeyValuePair<Vector2, Rect>> Groups = new Stack<KeyValuePair<Vector2, Rect>>();
        private static Vector2 _mouse, _press, _offset;
        private static Rect _clip;
        private static object _hot;

        /// <summary>False while a dialog lies on top.</summary>
        internal static bool Enabled = true;

        internal static void Begin()
        {
            Event e = Event.current;
            Groups.Clear();
            _offset = Vector2.zero;
            _clip = new Rect(0, 0, Screen.width, Screen.height);
            _mouse = e.mousePosition;
            Enabled = true;
            if (e.rawType != EventType.MouseDown) return;
            _press = _mouse;
            _hot = null;
        }

        internal static void End()
        {
            if (Event.current.rawType == EventType.MouseUp) Release();
        }

        internal static void Release()
        {
            _hot = null;
            _press = new Vector2(-1e6f, -1e6f);
        }

        /// <summary>Clips drawing and clicks to a rectangle. Positions inside start at its corner.</summary>
        internal static void Push(Rect view)
        {
            Groups.Push(new KeyValuePair<Vector2, Rect>(_offset, _clip));
            GUI.BeginGroup(view);
            _offset += view.position;
            var here = new Rect(_offset, view.size);
            _clip = Rect.MinMaxRect(Mathf.Max(_clip.xMin, here.xMin), Mathf.Max(_clip.yMin, here.yMin), Mathf.Min(_clip.xMax, here.xMax), Mathf.Min(_clip.yMax, here.yMax));
        }

        internal static void Pop()
        {
            GUI.EndGroup();
            KeyValuePair<Vector2, Rect> old = Groups.Pop();
            _offset = old.Key;
            _clip = old.Value;
        }

        internal static Vector2 Mouse => _mouse - _offset;

        internal static bool Over(Rect r) => Enabled && _hot == null && _clip.Contains(_mouse) && r.Contains(Mouse);

        internal static bool Click(Rect r)
        {
            Event e = Event.current;
            if (e.type != EventType.MouseUp || e.button != 0 || !Over(r) || !_clip.Contains(_press) || !r.Contains(_press - _offset)) return false;
            e.Use();
            return true;
        }

        /// <summary>Starts a drag. The owner then gets every move until the button is released.</summary>
        internal static bool Grab(object owner, Rect r)
        {
            Event e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !Over(r)) return false;
            _hot = owner;
            GUIUtility.keyboardControl = 0;
            e.Use();
            return true;
        }

        internal static bool Holds(object owner) => _hot == owner;
        internal static bool Dragged(object owner) => _hot == owner && Event.current.type == EventType.MouseDrag;
        internal static bool Dropped(object owner) => _hot == owner && Event.current.type == EventType.MouseUp;
        internal static bool Busy => _hot != null;

        internal static bool Wheel(Rect r, out float delta)
        {
            Event e = Event.current;
            delta = 0;
            if (e.type != EventType.ScrollWheel || !Over(r)) return false;
            delta = Mathf.Clamp(Mathf.Abs(e.delta.y) >= Mathf.Abs(e.delta.x) ? e.delta.y : e.delta.x, -6f, 6f);
            e.Use();
            return true;
        }

        internal static bool Button(Rect r, string text, bool on = false, bool primary = false, bool enabled = true)
        {
            bool over = enabled && Over(r);
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                if (!enabled) GUI.color = new Color(1, 1, 1, 0.45f);
                GUIStyle style = primary ? Theme.Primary : Theme.Button;
                style.Draw(r, Theme.Fit(text, style, r.width - Theme.S(8)), over, over && r.Contains(_press - _offset), false, false);
                if (on) Theme.Fill(new Rect(r.x + Theme.S(2), r.yMax - Theme.S(4), r.width - Theme.S(4), Theme.S(3)), Theme.Accent);
                GUI.color = old;
            }
            return enabled && Click(r);
        }

        /// <summary>A button as wide as its text. Moves x past it.</summary>
        internal static bool Button(ref float x, Rect row, string text, bool on = false, bool primary = false, float max = 9999f)
        {
            float w = Mathf.Min(max, ButtonWidth(text));
            var r = new Rect(x, row.y, w, row.height);
            x += w + Theme.S(8);
            return Button(r, text, on, primary);
        }

        internal static float ButtonWidth(string text) => Mathf.Ceil(Theme.Primary.CalcSize(new GUIContent(text)).x) + Theme.S(Theme.Large ? 30 : 22);

        /// <summary>A checkbox that also acts as the color key. Returns the new value.</summary>
        internal static bool Check(Rect r, bool on, string text, Color color)
        {
            if (Over(r)) Theme.Box(r, Theme.Hover);
            float size = Theme.S(Theme.Large ? 24 : 16);
            var box = new Rect(r.x + Theme.S(8), Mathf.Round(r.center.y - size / 2), size, size);
            Theme.CheckBox(box, on, color);
            if (text.Length > 0)
            {
                float x = box.xMax + Theme.S(10);
                GUIStyle style = on ? Theme.Body : Theme.BodyMuted;
                GUI.Label(new Rect(x, r.y, r.xMax - x, r.height), Theme.Fit(text, style, r.xMax - x), style);
            }
            return Click(r) ? !on : on;
        }

        /// <summary>Wrapped text. Moves y below it.</summary>
        internal static void Text(Rect at, ref float y, string text, GUIStyle style, float gap = 0)
        {
            if (string.IsNullOrEmpty(text)) return;
            float h = style.CalcHeight(new GUIContent(text), at.width);
            GUI.Label(new Rect(at.x, y, at.width, h), text, style);
            y += h + Theme.S(gap);
        }

        internal static float Height(string text, GUIStyle style, float width) =>
            string.IsNullOrEmpty(text) ? 0 : style.CalcHeight(new GUIContent(text), width);

        internal static void Mark(Rect r, Case c) => Mark(r, c.Kind, c.Kind == CaseKind.Chests && c.Serious);

        internal static void Mark(Rect r, CaseKind kind, bool bad)
        {
            if (kind == CaseKind.Built) Theme.Fill(new Rect(r.x + r.width * 0.1f, r.y + r.height * 0.1f, r.width * 0.8f, r.height * 0.8f), Theme.Built);
            else if (kind == CaseKind.Destroyed) Theme.Shape(r, Theme.Cross, Theme.Destroyed);
            else
            {
                Theme.Shape(new Rect(r.x - r.width * 0.1f, r.y - r.height * 0.1f, r.width * 1.2f, r.height * 1.2f), Theme.Diamond, Theme.Chest);
                if (bad) Theme.Shape(new Rect(r.x + r.width * 0.15f, r.y + r.height * 0.15f, r.width * 0.7f, r.height * 0.7f), Theme.Diamond, Theme.Destroyed);
            }
        }
    }

    /// <summary>A list that only draws what is visible. Scrolls with big buttons, a bar that can be dragged, and the wheel.</summary>
    internal sealed class ScrollList
    {
        private float[] _tops = { 0 };
        private object _version;
        private string _page;
        private int _count;
        private float _width, _height, _scale, _grabbedAt;
        private bool _large;

        internal float Scroll;

        /// <param name="page">Starts at the top again when this changes.</param>
        /// <param name="version">Row heights are measured again when this changes.</param>
        internal void Draw(Rect r, string page, object version, int count, Func<int, float, float> height, Action<int, Rect> draw)
        {
            if (page != _page)
            {
                _page = page;
                Scroll = 0;
                _version = null;
            }
            float bar = Theme.S(Theme.Large ? 44 : 8), gap = Theme.S(Theme.Large ? 6 : 4);
            if (_version == null || !_version.Equals(version) || _count != count || _width != r.width || _height != r.height || _scale != Theme.Scale || _large != Theme.Large)
            {
                _version = version;
                _count = count;
                _width = r.width;
                _height = r.height;
                _scale = Theme.Scale;
                _large = Theme.Large;
                Measure(r.width, height);
                if (_tops[count] > r.height) Measure(r.width - bar - gap, height);
            }
            float total = _tops[count], most = Mathf.Max(0, total - r.height);
            bool scrolls = most > 0;
            if (scrolls) Bar(new Rect(r.xMax - bar, r.y, bar, r.height), total, most);
            var view = new Rect(r.x, r.y, r.width - (scrolls ? bar + gap : 0), r.height);
            if (scrolls && UI.Wheel(r, out float delta)) Scroll += delta * Theme.S(24);
            Scroll = Mathf.Clamp(Scroll, 0, most);

            UI.Push(view);
            for (int i = First(); i < count && _tops[i] < Scroll + r.height; i++)
                draw(i, new Rect(0, Mathf.Round(_tops[i] - Scroll), view.width, _tops[i + 1] - _tops[i]));
            UI.Pop();
        }

        /// <summary>Scrolls just far enough to show a row.</summary>
        internal void Show(int row)
        {
            if (row < 0 || row >= _count) return;
            if (_tops[row] < Scroll || _tops[row + 1] > Scroll + _height) Scroll = _tops[row] - _height / 3;
        }

        private void Measure(float width, Func<int, float, float> height)
        {
            if (_tops.Length < _count + 1) _tops = new float[_count + 1];
            for (int i = 0; i < _count; i++) _tops[i + 1] = _tops[i] + Mathf.Ceil(height(i, width));
        }

        private int First()
        {
            int lo = 0, hi = _count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_tops[mid + 1] <= Scroll) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        private void Bar(Rect r, float total, float most)
        {
            Rect track = r;
            if (Theme.Large)
            {
                float step = r.height * 0.8f, h = Theme.S(44);
                if (Arrow(new Rect(r.x, r.y, r.width, h), true)) Scroll -= step;
                if (Arrow(new Rect(r.x, r.yMax - h, r.width, h), false)) Scroll += step;
                track = new Rect(r.x, r.y + h + Theme.S(4), r.width, r.height - 2 * (h + Theme.S(4)));
            }
            float size = Mathf.Max(Theme.S(Theme.Large ? 44 : 24), track.height * r.height / total), room = Mathf.Max(1, track.height - size);
            float y = track.y + Mathf.Clamp01(Scroll / most) * room;
            if (UI.Grab(this, track))
            {
                // Pressing beside the thumb brings it to the pointer.
                _grabbedAt = UI.Mouse.y >= y && UI.Mouse.y <= y + size ? UI.Mouse.y - y : size / 2;
                Scroll = (UI.Mouse.y - _grabbedAt - track.y) / room * most;
            }
            else if (UI.Dragged(this))
            {
                Scroll = (UI.Mouse.y - _grabbedAt - track.y) / room * most;
                Event.current.Use();
            }
            Theme.Fill(track, Theme.Field);
            float inset = Theme.S(Theme.Large ? 4 : 1);
            Theme.Box(new Rect(track.x + inset, y, track.width - 2 * inset, size), UI.Holds(this) ? Theme.Text : Theme.Thumb);
        }

        private static bool Arrow(Rect r, bool up)
        {
            bool clicked = UI.Button(r, "");
            float s = Theme.S(18);
            Theme.Shape(new Rect(r.center.x - s / 2, r.center.y - s / 2, s, s), up ? Theme.Up : Theme.Down, Theme.Text);
            return clicked;
        }
    }
}
