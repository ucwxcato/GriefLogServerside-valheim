using System;

namespace GriefLogServerside.Logic
{
    /// <summary>Draws smooth lines and shapes into an RGBA buffer. Row 0 is the bottom, like a Unity texture.</summary>
    public sealed class TrailRaster
    {
        // Long lines are drawn in short pieces, so a diagonal doesn't scan a huge box.
        private const float PieceLength = 32f;

        public readonly int Width, Height;
        public readonly byte[] Pixels;

        public TrailRaster(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[width * height * 4];
        }

        public void Clear() => Array.Clear(Pixels, 0, Pixels.Length);

        /// <param name="rgb">0xRRGGBB</param>
        public void Line(float x0, float y0, float x1, float y1, float thickness, int rgb)
        {
            float r = thickness / 2f;
            if (!ClipToView(ref x0, ref y0, ref x1, ref y1, r + 1f)) return;
            float dx = x1 - x0, dy = y1 - y0;
            int pieces = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / PieceLength));
            for (int i = 0; i < pieces; i++)
            {
                float a = i / (float)pieces, b = (i + 1) / (float)pieces;
                Capsule(x0 + dx * a, y0 + dy * a, x0 + dx * b, y0 + dy * b, r, rgb);
            }
        }

        public void Disc(float x, float y, float radius, int rgb) => Capsule(x, y, x, y, radius, rgb);

        public void Ring(float x, float y, float radius, float thickness, int rgb)
        {
            int steps = Math.Max(24, (int)(radius * 0.8f));
            for (int i = 0; i < steps; i++)
            {
                double a = i * 2 * Math.PI / steps, b = (i + 1) * 2 * Math.PI / steps;
                Line(x + (float)Math.Cos(a) * radius, y + (float)Math.Sin(a) * radius,
                    x + (float)Math.Cos(b) * radius, y + (float)Math.Sin(b) * radius, thickness, rgb);
            }
        }

        public void Cross(float x, float y, float size, float thickness, int rgb)
        {
            Line(x - size, y - size, x + size, y + size, thickness, rgb);
            Line(x - size, y + size, x + size, y - size, thickness, rgb);
        }

        public void Square(float x, float y, float half, int rgb)
        {
            for (int py = Math.Max(0, (int)Math.Round(y - half)); py < Math.Min(Height, (int)Math.Round(y + half)); py++)
                for (int px = Math.Max(0, (int)Math.Round(x - half)); px < Math.Min(Width, (int)Math.Round(x + half)); px++)
                    Blend(px, py, 1f, rgb);
        }

        public void Diamond(float x, float y, float half, int rgb)
        {
            for (int py = Math.Max(0, (int)(y - half) - 1); py <= Math.Min(Height - 1, (int)(y + half) + 1); py++)
                for (int px = Math.Max(0, (int)(x - half) - 1); px <= Math.Min(Width - 1, (int)(x + half) + 1); px++)
                {
                    float cover = half + 0.5f - Math.Abs(px + 0.5f - x) - Math.Abs(py + 0.5f - y);
                    if (cover > 0f) Blend(px, py, Math.Min(1f, cover), rgb);
                }
        }

        private void Capsule(float x0, float y0, float x1, float y1, float r, int rgb)
        {
            float pad = r + 1f;
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - pad)), maxX = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(x0, x1) + pad));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - pad)), maxY = Math.Min(Height - 1, (int)Math.Ceiling(Math.Max(y0, y1) + pad));
            float dx = x1 - x0, dy = y1 - y0, length = dx * dx + dy * dy;
            for (int py = minY; py <= maxY; py++)
            {
                for (int px = minX; px <= maxX; px++)
                {
                    float fx = px + 0.5f - x0, fy = py + 0.5f - y0;
                    float t = length > 0 ? Math.Min(1f, Math.Max(0f, (fx * dx + fy * dy) / length)) : 0f;
                    fx -= dx * t;
                    fy -= dy * t;
                    float cover = r + 0.5f - (float)Math.Sqrt(fx * fx + fy * fy);
                    if (cover > 0f) Blend(px, py, Math.Min(1f, cover), rgb);
                }
            }
        }

        private void Blend(int x, int y, float a, int rgb)
        {
            int i = (y * Width + x) * 4;
            float under = Pixels[i + 3] / 255f * (1f - a), alpha = a + under;
            Pixels[i] = Mix((rgb >> 16) & 255, Pixels[i], a, under, alpha);
            Pixels[i + 1] = Mix((rgb >> 8) & 255, Pixels[i + 1], a, under, alpha);
            Pixels[i + 2] = Mix(rgb & 255, Pixels[i + 2], a, under, alpha);
            Pixels[i + 3] = (byte)(alpha * 255f + 0.5f);
        }

        private static byte Mix(int over, int below, float a, float under, float alpha) => (byte)((over * a + below * under) / alpha + 0.5f);

        /// <summary>Liang-Barsky clipping against the view plus a margin.</summary>
        private bool ClipToView(ref float x0, ref float y0, ref float x1, ref float y1, float margin)
        {
            float t0 = 0f, t1 = 1f, dx = x1 - x0, dy = y1 - y0;
            if (!Edge(-dx, x0 + margin, ref t0, ref t1) || !Edge(dx, Width + margin - x0, ref t0, ref t1)
                || !Edge(-dy, y0 + margin, ref t0, ref t1) || !Edge(dy, Height + margin - y0, ref t0, ref t1)) return false;
            float ox = x0, oy = y0;
            x0 = ox + dx * t0;
            y0 = oy + dy * t0;
            x1 = ox + dx * t1;
            y1 = oy + dy * t1;
            return true;
        }

        private static bool Edge(float p, float q, ref float t0, ref float t1)
        {
            if (p == 0f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
    }
}
