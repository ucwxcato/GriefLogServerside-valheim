using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Colors, text styles and small drawing helpers. Rebuilt when the screen scale changes.</summary>
    internal static class Theme
    {
        internal const int DestroyedRgb = 0xF0625A, BuiltRgb = 0x63C98B, HaloRgb = 0x14181C, ChestRgb = 0xF4F6F8;

        internal static readonly Color Window = Rgb(0x171B20), Panel = Rgb(0x1E2329), Field = Rgb(0x12161A), Line = Rgb(0x323A43);
        internal static readonly Color Text = Rgb(0xE8EBEE), Muted = Rgb(0xA3ADB8), Accent = Rgb(0xE0AE4F), Hover = Rgb(0x2A313A), Active = Rgb(0x3A434E);
        internal static readonly Color Error = Rgb(0xFF8A80), Destroyed = Rgb(DestroyedRgb), Built = Rgb(BuiltRgb);

        internal static float Scale { get; private set; }
        internal static GUIStyle Title, Heading, Body, BodyRight, Small, SmallRight, Clock, Button, Primary, Input, InputBad, Search, Label, Center, Tip, Bad, BadRight;
        private static GUIStyle _box;

        internal static void Prepare(float scale)
        {
            if (Mathf.Approximately(scale, Scale) && Title != null && _box.normal.background != null) return;
            Scale = scale;
            Title = Make(18, Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            Heading = Make(13, Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            Body = Make(13, Text, TextAnchor.MiddleLeft);
            BodyRight = Make(13, Text, TextAnchor.MiddleRight);
            Small = Make(12, Muted, TextAnchor.MiddleLeft);
            SmallRight = Make(12, Muted, TextAnchor.MiddleRight);
            Bad = Make(12, Error, TextAnchor.MiddleLeft);
            BadRight = Make(12, Error, TextAnchor.MiddleRight);
            Clock = Make(17, Text, TextAnchor.MiddleRight, FontStyle.Bold);
            Label = Make(12, Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Center = Make(14, Muted, TextAnchor.MiddleCenter);
            Center.wordWrap = true;
            Center.clipping = TextClipping.Overflow;
            Tip = Make(12, Text, TextAnchor.UpperLeft);
            Tip.wordWrap = true;

            _box = new GUIStyle { border = new RectOffset(5, 5, 5, 5), normal = { background = Rounded(Color.white, Color.white) } };
            Button = Boxed(Text, Panel, Line, Hover, Active);
            Primary = Boxed(Rgb(0x1B1608), Accent, Accent, Rgb(0xEDBF69), Rgb(0xC9963A));
            Primary.fontStyle = FontStyle.Bold;
            Input = TextField(Line);
            InputBad = TextField(Error);
            Search = TextField(Line);
            Search.alignment = TextAnchor.MiddleLeft;
            Search.fontSize = Body.fontSize;
            Search.padding = new RectOffset((int)S(10), (int)S(10), 0, 0);
        }

        internal static float S(float value) => Mathf.Round(value * Scale);

        internal static void Fill(Rect r, Color color)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        }

        internal static void Box(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = color;
            _box.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        /// <summary>A checkbox that also acts as the color key.</summary>
        internal static bool Check(Rect row, bool on, string text, Color color)
        {
            bool hover = row.Contains(Event.current.mousePosition);
            if (hover) Box(row, Hover);
            float size = S(14);
            var box = new Rect(row.x + S(8), Mathf.Round(row.y + (row.height - size) / 2), size, size);
            Fill(box, on ? color : Muted);
            if (!on) Fill(new Rect(box.x + S(1.5f), box.y + S(1.5f), size - 2 * S(1.5f), size - 2 * S(1.5f)), hover ? Hover : Panel);
            else
            {
                Matrix4x4 old = GUI.matrix;
                Color ink = Rgb(HaloRgb);
                Tick(new Vector2(box.x + size * 0.22f, box.y + size * 0.52f), new Vector2(box.x + size * 0.43f, box.y + size * 0.74f), ink);
                Tick(new Vector2(box.x + size * 0.43f, box.y + size * 0.74f), new Vector2(box.x + size * 0.80f, box.y + size * 0.28f), ink);
                GUI.matrix = old;
            }
            if (text.Length > 0) GUI.Label(new Rect(box.xMax + S(8), row.y, row.xMax - box.xMax - S(12), row.height), text, on ? Body : Small);
            return GUI.Button(row, GUIContent.none, GUIStyle.none) ? !on : on;
        }

        private static void Tick(Vector2 a, Vector2 b, Color color)
        {
            Matrix4x4 old = GUI.matrix;
            Vector2 d = b - a;
            float width = Mathf.Max(1.5f, 2f * Scale);
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - width / 2, d.magnitude + width / 3, width), color);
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

        private static GUIStyle Boxed(Color text, Color fill, Color border, Color hover, Color active)
        {
            GUIStyle s = Make(13, text, TextAnchor.MiddleCenter);
            s.border = new RectOffset(5, 5, 5, 5);
            s.normal.background = Rounded(fill, border);
            s.hover = new GUIStyleState { textColor = TextColor(text), background = Rounded(hover, border) };
            s.active = new GUIStyleState { textColor = TextColor(text), background = Rounded(active, border) };
            return s;
        }

        private static GUIStyle TextField(Color border)
        {
            GUIStyle s = Make(14, Text, TextAnchor.MiddleCenter);
            s.border = new RectOffset(5, 5, 5, 5);
            s.normal.background = s.hover.background = Rounded(Field, border);
            s.hover.textColor = TextColor(Text);
            s.focused = new GUIStyleState { textColor = TextColor(Text), background = Rounded(Field, border == Line ? Accent : border) };
            return s;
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
            return tex;
        }
    }
}
