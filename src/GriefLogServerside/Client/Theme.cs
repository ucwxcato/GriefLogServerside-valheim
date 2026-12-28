using System;
using System.Collections.Generic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Colors, text styles and small drawing helpers. Rebuilt when the screen scale or text size changes.</summary>
    internal static class Theme
    {
        internal const int DestroyedRgb = 0xF0625A, BuiltRgb = 0x63C98B, HaloRgb = 0x14181C, ChestRgb = 0xF4F6F8;

        internal static readonly Color Window = Rgb(0x171B20), Panel = Rgb(0x1E2329), Raised = Rgb(0x2C343D), Field = Rgb(0x12161A), Line = Rgb(0x3D4752);
        internal static readonly Color Text = Rgb(0xE8EBEE), Muted = Rgb(0xAAB4BF), Accent = Rgb(0xE0AE4F), Hover = Rgb(0x36404B), Active = Rgb(0x3A434E), Thumb = Rgb(0x7C8894);
        internal static readonly Color Error = Rgb(0xFF8A80), Destroyed = Rgb(DestroyedRgb), DestroyedMinor = Rgb(0xC98D88), Built = Rgb(BuiltRgb), Chest = Rgb(ChestRgb), Ink = Rgb(HaloRgb);

        internal static float Scale { get; private set; }
        /// <summary>Big text and buttons, for the views that must work on a Steam Deck.</summary>
        internal static bool Large { get; private set; }

        internal static GUIStyle Title, Huge, Heading, Bold, Body, BodyMuted, Small, SmallRight, SmallCenter, Clock, Button, Primary, Input, InputBad, Search, Label, Badge, Center, Tip, Bad;
        internal static Texture2D Cross, Diamond, Disc, Circle, Up, Down;
        private static GUIStyle _box;
        private static readonly List<Texture2D> Skin = new List<Texture2D>();

        internal static void Prepare(float scale, bool large)
        {
            if (Mathf.Approximately(scale, Scale) && large == Large && Title != null && _box.normal.background != null && Cross != null) return;
            Scale = scale;
            Large = large;
            foreach (Texture2D old in Skin) if (old != null) UnityEngine.Object.Destroy(old);
            Skin.Clear();

            int body = large ? 17 : 14, small = large ? 15 : 13;
            Title = Make(large ? 23 : 19, Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            Huge = Wrapped(Make(32, Text, TextAnchor.UpperLeft, FontStyle.Bold));
            Heading = Wrapped(Make(large ? 21 : 16, Text, TextAnchor.UpperLeft, FontStyle.Bold));
            Bold = Wrapped(Make(body, Text, TextAnchor.UpperLeft, large ? FontStyle.Bold : FontStyle.Normal));
            Body = Make(body, Text, TextAnchor.MiddleLeft);
            BodyMuted = Make(body, Muted, TextAnchor.MiddleLeft);
            Small = Wrapped(Make(small, Muted, TextAnchor.UpperLeft));
            SmallRight = Make(small, Muted, TextAnchor.UpperRight);
            SmallCenter = Make(small, Muted, TextAnchor.MiddleCenter);
            Bad = Wrapped(Make(body, Error, TextAnchor.UpperLeft));
            Clock = Make(large ? 19 : 18, Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Label = Make(large ? 15 : 13, Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Badge = Make(large ? 15 : 13, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Badge.clipping = TextClipping.Overflow;
            Center = Wrapped(Make(body, Muted, TextAnchor.MiddleCenter));
            Tip = Wrapped(Make(small, Text, TextAnchor.UpperLeft));

            _box = new GUIStyle { border = new RectOffset(5, 5, 5, 5), normal = { background = Rounded(Color.white, Color.white) } };
            Button = Boxed(body, Text, Raised, Line, Hover, Active);
            Primary = Boxed(body, Rgb(0x1B1608), Accent, Accent, Rgb(0xEDBF69), Rgb(0xC9963A));
            Primary.fontStyle = FontStyle.Bold;
            Input = TextField(body + 1, Line);
            InputBad = TextField(body + 1, Error);
            Search = TextField(body, Line);
            Search.alignment = TextAnchor.MiddleLeft;
            Search.padding = new RectOffset((int)S(10), (int)S(10), 0, 0);

            // Shapes in a -1 to 1 square with y up. Positive is inside.
            Cross = Drawn((x, y) => 0.24f - Mathf.Min(Mathf.Abs(x - y), Mathf.Abs(x + y)) * 0.7071f);
            Diamond = Drawn((x, y) => (0.97f - Mathf.Abs(x) - Mathf.Abs(y)) * 0.7071f);
            Disc = Drawn((x, y) => 0.97f - Mathf.Sqrt(x * x + y * y));
            Circle = Drawn((x, y) => 0.09f - Mathf.Abs(0.88f - Mathf.Sqrt(x * x + y * y)));
            Up = Drawn((x, y) => Mathf.Min(y + 0.5f, (0.6f - y - Mathf.Abs(x)) * 0.7071f));
            Down = Drawn((x, y) => Mathf.Min(0.5f - y, (0.6f + y - Mathf.Abs(x)) * 0.7071f));
        }

        internal static float S(float value) => Mathf.Round(value * Scale);

        internal static void Fill(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color * GUI.color, 0f, 0f);
        }

        internal static void Box(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = color * old;
            _box.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        internal static void Outline(Rect r, float width, Color color)
        {
            Fill(new Rect(r.x, r.y, r.width, width), color);
            Fill(new Rect(r.x, r.yMax - width, r.width, width), color);
            Fill(new Rect(r.x, r.y + width, width, r.height - 2 * width), color);
            Fill(new Rect(r.xMax - width, r.y + width, width, r.height - 2 * width), color);
        }

        internal static void Shape(Rect r, Texture2D shape, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, shape, ScaleMode.StretchToFill, true, 0f, color * GUI.color, 0f, 0f);
        }

        internal static void CheckBox(Rect box, bool on, Color color)
        {
            Fill(box, on ? color : Muted);
            float edge = Mathf.Max(1f, S(2)), size = box.width;
            if (!on)
            {
                Fill(new Rect(box.x + edge, box.y + edge, size - 2 * edge, size - 2 * edge), Panel);
                return;
            }
            Tick(new Vector2(box.x + size * 0.22f, box.y + size * 0.52f), new Vector2(box.x + size * 0.43f, box.y + size * 0.74f));
            Tick(new Vector2(box.x + size * 0.43f, box.y + size * 0.74f), new Vector2(box.x + size * 0.80f, box.y + size * 0.28f));
        }

        private static void Tick(Vector2 a, Vector2 b)
        {
            Matrix4x4 old = GUI.matrix;
            Vector2 d = b - a;
            float width = Mathf.Max(1.5f, (Large ? 3f : 2f) * Scale);
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - width / 2, d.magnitude + width / 3, width), Ink);
            GUI.matrix = old;
        }

        /// <summary>Shortens text with an ellipsis so it never runs under its neighbor.</summary>
        internal static string Fit(string text, GUIStyle style, float width)
        {
            if (style.CalcSize(new GUIContent(text)).x <= width) return text;
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (style.CalcSize(new GUIContent(text.Substring(0, mid) + "...")).x <= width) lo = mid; else hi = mid - 1;
            }
            return text.Substring(0, lo) + "...";
        }

        internal static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        // The game renders in linear space, where Unity draws text colors too dark but textures correctly.
        private static Color TextColor(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.gamma : c;

        private static GUIStyle Make(int size, Color color, TextAnchor anchor, FontStyle font = FontStyle.Normal)
        {
            return new GUIStyle
            {
                font = GUI.skin.font, fontSize = Mathf.RoundToInt(size * Scale), fontStyle = font, alignment = anchor,
                clipping = TextClipping.Clip, richText = false, normal = { textColor = TextColor(color) }
            };
        }

        private static GUIStyle Wrapped(GUIStyle style)
        {
            style.wordWrap = true;
            return style;
        }

        private static GUIStyle Boxed(int size, Color text, Color fill, Color border, Color hover, Color active)
        {
            GUIStyle s = Make(size, text, TextAnchor.MiddleCenter);
            s.border = new RectOffset(5, 5, 5, 5);
            s.normal.background = Rounded(fill, border);
            s.hover = new GUIStyleState { textColor = TextColor(text), background = Rounded(hover, border) };
            s.active = new GUIStyleState { textColor = TextColor(text), background = Rounded(active, border) };
            return s;
        }

        private static GUIStyle TextField(int size, Color border)
        {
            GUIStyle s = Make(size, Text, TextAnchor.MiddleCenter);
            s.border = new RectOffset(5, 5, 5, 5);
            s.normal.background = s.hover.background = Rounded(Field, border);
            s.hover.textColor = TextColor(Text);
            s.focused = new GUIStyleState { textColor = TextColor(Text), background = Rounded(Field, border == Line ? Accent : border) };
            return s;
        }

        /// <summary>A white shape on a transparent square. The function gives the distance to the edge.</summary>
        private static Texture2D Drawn(Func<float, float, float> inside)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(inside((x + 0.5f) / size * 2 - 1, (y + 0.5f) / size * 2 - 1) * size / 2 + 0.5f)));
            tex.Apply(true);
            Skin.Add(tex);
            return tex;
        }

        /// <summary>A 12 pixel rounded square with a one pixel border, stretched by its edges.</summary>
        private static Texture2D Rounded(Color fill, Color border)
        {
            const int size = 12;
            const float radius = 4f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
                    float edge = radius - Mathf.Sqrt(dx * dx + dy * dy);
                    Color c = Color.Lerp(border, fill, Mathf.Clamp01(edge - 0.5f));
                    c.a = Mathf.Clamp01(edge + 0.5f);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            Skin.Add(tex);
            return tex;
        }
    }
}
