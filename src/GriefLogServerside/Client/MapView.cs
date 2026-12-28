using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>The map panel: world image, trails, markers, pan, zoom, hover and picking.</summary>
    internal sealed class MapView
    {
        private const float MinMetersPerPixel = 0.05f;
        private const float ClickSlop = 4f;

        private static readonly int ControlHint = "GriefLogMap".GetHashCode();

        private TrailRaster _raster;
        private Texture2D _overlay;
        private Vector2 _center;
        private float _metersPerPixel = 20f;
        private Vector2 _pressedAt;
        private bool _dragged;
        private bool _fitWorld = true;
        private QueryResult _fitTo;

        internal bool Dirty = true;
        internal string CursorText { get; private set; } = "";

        internal void ShowWorld()
        {
            _fitWorld = true;
            Dirty = true;
        }

        /// <summary>Frames everything in the result the next time it is drawn.</summary>
        internal void Fit(QueryResult result)
        {
            _fitTo = result;
            Dirty = true;
        }

        internal void Focus(float x, float z)
        {
            _center = new Vector2(x, z);
            _metersPerPixel = Mathf.Min(_metersPerPixel, 0.5f / Theme.Scale);
            Dirty = true;
        }

        internal void Draw(Rect area, ViewerData data, float nearbyRadius)
        {
            ApplyFit(area);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.BeginGroup(area);
                DrawWorld(area);
                DrawOverlay(area, data);
                if (data != null) DrawNames(area, data);
                DrawScaleBar(area);
                GUI.EndGroup();
            }
            HandleInput(area, data, nearbyRadius);
            if (data != null) DrawTooltip(area, data);
        }

        private void ApplyFit(Rect area)
        {
            float shortSide = Mathf.Min(area.width, area.height);
            if (_fitTo != null)
            {
                float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
                void Include(float x, float z)
                {
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
                }
                foreach (Track t in _fitTo.Tracks) foreach (TrackPoint p in t.Points) Include(p.X, p.Z);
                foreach (LogRecord e in _fitTo.Events) Include(e.X, e.Z);
                _fitTo = null;
                if (minX <= maxX)
                {
                    _fitWorld = false;
                    _center = new Vector2((minX + maxX) / 2, (minZ + maxZ) / 2);
                    _metersPerPixel = Mathf.Max(Mathf.Max((maxX - minX) / area.width, (maxZ - minZ) / area.height) * 1.2f, 200f / shortSide);
                }
            }
            if (!_fitWorld) return;
            _fitWorld = false;
            _center = Vector2.zero;
            _metersPerPixel = 21500f / shortSide;
        }

        // Screen space has y down, the raster and the world have it up.
        private Vector2 ToScreen(Rect area, float x, float z) =>
            new Vector2(area.width / 2 + (x - _center.x) / _metersPerPixel, area.height / 2 - (z - _center.y) / _metersPerPixel);

        private Vector2 ToWorld(Rect area, Vector2 mouse) =>
            _center + new Vector2(mouse.x - area.center.x, area.center.y - mouse.y) * _metersPerPixel;

        private void DrawWorld(Rect area)
        {
            var full = new Rect(0, 0, area.width, area.height);
            Theme.Fill(full, WorldMapTexture.Outside);
            if (WorldMapTexture.Texture == null) return;
            float size = WorldMapTexture.Size, w = area.width * _metersPerPixel / size, h = area.height * _metersPerPixel / size;
            GUI.DrawTextureWithTexCoords(full, WorldMapTexture.Texture, new Rect(0.5f + _center.x / size - w / 2, 0.5f + _center.y / size - h / 2, w, h));
        }

        private void DrawOverlay(Rect area, ViewerData data)
        {
            int w = Mathf.Max(1, (int)area.width), h = Mathf.Max(1, (int)area.height);
            if (_overlay == null || _overlay.width != w || _overlay.height != h)
            {
                if (_overlay != null) Object.Destroy(_overlay);
                _overlay = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                _raster = new TrailRaster(w, h);
                Dirty = true;
            }
            if (Dirty)
            {
                Dirty = false;
                _raster.Clear();
                if (data != null) Paint(data);
                _overlay.LoadRawTextureData(_raster.Pixels);
                _overlay.Apply(false);
            }
            GUI.DrawTexture(new Rect(0, 0, w, h), _overlay);
        }

        private float Rx(float x) => _raster.Width / 2f + (x - _center.x) / _metersPerPixel;
        private float Ry(float z) => _raster.Height / 2f + (z - _center.y) / _metersPerPixel;

        private void Paint(ViewerData data)
        {
            float s = Theme.Scale;
            foreach (PlayerEntry p in data.Players)
            {
                if (!p.Visible || p.Track == null) continue;
                // What is still to come is thin and dim, what already happened is solid.
                PaintTrail(p.Track, data.Playhead, data.End, 1.2f * s, Dim(p.Rgb));
                PaintTrail(p.Track, data.Start, data.Playhead, 4.6f * s, Theme.HaloRgb);
                PaintTrail(p.Track, data.Start, data.Playhead, 2.4f * s, p.Rgb);
            }

            foreach (LogRecord e in data.Events)
            {
                if (e.Time < data.Start || e.Time > data.Playhead) continue;
                float x = Rx(e.X), y = Ry(e.Z);
                if (x < -20 || y < -20 || x > _raster.Width + 20 || y > _raster.Height + 20) continue;
                if (e.Type == RecordType.Destroy)
                {
                    _raster.Cross(x, y, 4.5f * s, 4.8f * s, Theme.HaloRgb);
                    _raster.Cross(x, y, 4.5f * s, 2.4f * s, Theme.DestroyedRgb);
                }
                else
                {
                    _raster.Square(x, y, 4.5f * s, Theme.HaloRgb);
                    _raster.Square(x, y, 3f * s, Theme.BuiltRgb);
                }
            }

            if (data.ChestsOpen && data.Chests.Count > 0)
            {
                foreach (ChestMarker m in data.ChestMarkers)
                {
                    if (m.First > data.Playhead) continue;
                    float x = Rx(m.X), y = Ry(m.Z);
                    if (x < -20 || y < -20 || x > _raster.Width + 20 || y > _raster.Height + 20) continue;
                    _raster.Diamond(x, y, 9.5f * s, Theme.HaloRgb);
                    _raster.Diamond(x, y, 7.5f * s, Theme.ChestRgb);
                    if (m.Uses[0].Suspicious) _raster.Diamond(x, y, 5f * s, Theme.DestroyedRgb);
                }
            }

            if (data.Area != null)
            {
                float r = data.Area.Radius / _metersPerPixel;
                _raster.Ring(Rx(data.Area.X), Ry(data.Area.Z), r, 4f * s, Theme.HaloRgb);
                _raster.Ring(Rx(data.Area.X), Ry(data.Area.Z), r, 2f * s, 0xFFFFFF);
            }
            if (data.ChestsOpen)
            {
                if (data.SelectedChest != null) PaintSelection(data.SelectedChest.X, data.SelectedChest.Z);
            }
            else if (data.Selected != null) PaintSelection(data.Selected.X, data.Selected.Z);

            foreach (PlayerEntry p in data.Players)
            {
                if (!p.Visible || p.Track == null || !p.Track.TryPositionAt(data.Playhead, out float x, out float z, out _)) continue;
                _raster.Disc(Rx(x), Ry(z), 8f * s, Theme.HaloRgb);
                _raster.Disc(Rx(x), Ry(z), 6.5f * s, 0xFFFFFF);
                _raster.Disc(Rx(x), Ry(z), 4.8f * s, p.Rgb);
            }
        }

        private void PaintSelection(float x, float z)
        {
            _raster.Ring(Rx(x), Ry(z), 13f * Theme.Scale, 4.5f * Theme.Scale, Theme.HaloRgb);
            _raster.Ring(Rx(x), Ry(z), 13f * Theme.Scale, 2.2f * Theme.Scale, 0xE0AE4F);
        }

        private void PaintTrail(Track track, long from, long to, float thickness, int rgb)
        {
            if (from >= to) return;
            List<TrackPoint> pts = track.Points;
            int i = Mathf.Max(0, track.IndexAt(from));
            bool pen = false;
            float px = 0, py = 0;
            if (track.TryPositionAt(from, out float sx, out float sz, out _))
            {
                px = Rx(sx);
                py = Ry(sz);
                pen = true;
                i++;
            }
            for (; i < pts.Count && pts[i].Time <= to; i++)
            {
                if (pts[i].Time < from) continue;
                float x = Rx(pts[i].X), y = Ry(pts[i].Z);
                if (pen && !pts[i].IsStart)
                {
                    // Steps smaller than a pixel add nothing, except at the end of a segment.
                    bool last = i + 1 >= pts.Count || pts[i + 1].IsStart || pts[i + 1].Time > to;
                    if (!last && Mathf.Abs(x - px) < 1f && Mathf.Abs(y - py) < 1f) continue;
                    _raster.Line(px, py, x, y, thickness, rgb);
                }
                px = x;
                py = y;
                pen = true;
            }
            if (pen && track.TryPositionAt(to, out sx, out sz, out _)) _raster.Line(px, py, Rx(sx), Ry(sz), thickness, rgb);
        }

        private static int Dim(int rgb)
        {
            int Mix(int shift, int under) => (int)(((rgb >> shift) & 255) * 0.55f + under * 0.45f) << shift;
            return Mix(16, 0x30) | Mix(8, 0x38) | Mix(0, 0x3C);
        }

        private void DrawNames(Rect area, ViewerData data)
        {
            foreach (PlayerEntry p in data.Players)
            {
                if (!p.Visible || p.Track == null || !p.Track.TryPositionAt(data.Playhead, out float x, out float z, out bool inside)) continue;
                Vector2 at = ToScreen(area, x, z);
                string text = inside ? p.Name + " (inside)" : p.Name;
                float w = Theme.Label.CalcSize(new GUIContent(text)).x + Theme.S(12), h = Theme.S(20);
                if (at.x < 0 || at.y < 0 || at.x > area.width || at.y > area.height) continue;
                var r = new Rect(Mathf.Round(Mathf.Clamp(at.x - w / 2, 0, Mathf.Max(0, area.width - w))), Mathf.Round(Mathf.Max(0, at.y - h - Theme.S(11))), w, h);
                Theme.Box(r, new Color(0.08f, 0.09f, 0.11f, 0.88f));
                GUI.Label(r, text, Theme.Label);
            }
        }

        private void DrawScaleBar(Rect area)
        {
            float meters = 1f;
            float target = Theme.S(120) * _metersPerPixel;
            foreach (float step in new[] { 5000f, 2000f, 1000f, 500f, 200f, 100f, 50f, 20f, 10f, 5f, 2f })
                if (step <= target) { meters = step; break; }
            float w = meters / _metersPerPixel, x = Theme.S(16), y = area.height - Theme.S(16);
            Theme.Box(new Rect(x - Theme.S(8), y - Theme.S(26), w + Theme.S(16), Theme.S(34)), new Color(0.08f, 0.09f, 0.11f, 0.8f));
            Theme.Fill(new Rect(x, y - Theme.S(2), w, Theme.S(2)), Theme.Text);
            Theme.Fill(new Rect(x, y - Theme.S(6), Theme.S(2), Theme.S(6)), Theme.Text);
            Theme.Fill(new Rect(x + w - Theme.S(2), y - Theme.S(6), Theme.S(2), Theme.S(6)), Theme.Text);
            GUI.Label(new Rect(x, y - Theme.S(24), Mathf.Max(w, Theme.S(60)), Theme.S(18)), meters >= 1000 ? meters / 1000 + " km" : meters + " m", Theme.Small);
        }

        private void HandleInput(Rect area, ViewerData data, float nearbyRadius)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(ControlHint, FocusType.Passive, area);
            bool over = area.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                Vector2 at = ToWorld(area, e.mousePosition);
                CursorText = over ? "X " + Mathf.RoundToInt(at.x) + "   Z " + Mathf.RoundToInt(at.y) : "";
            }
            switch (e.GetTypeForControl(id))
            {
                case EventType.ScrollWheel when over:
                    Vector2 before = ToWorld(area, e.mousePosition);
                    float widest = 26000f / Mathf.Min(area.width, area.height);
                    _metersPerPixel = Mathf.Clamp(_metersPerPixel * Mathf.Pow(1.12f, Mathf.Clamp(e.delta.y, -6f, 6f)), MinMetersPerPixel, widest);
                    _center += before - ToWorld(area, e.mousePosition);
                    Dirty = true;
                    e.Use();
                    break;
                case EventType.MouseDown when over && GUIUtility.hotControl == 0:
                    GUI.FocusControl(null);
                    _pressedAt = e.mousePosition;
                    _dragged = false;
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if ((e.mousePosition - _pressedAt).magnitude > ClickSlop) _dragged = true;
                    if (_dragged)
                    {
                        _center += new Vector2(-e.delta.x, e.delta.y) * _metersPerPixel;
                        Dirty = true;
                    }
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (!_dragged && data != null) Click(area, data, e, nearbyRadius);
                    e.Use();
                    break;
            }
        }

        private void Click(Rect area, ViewerData data, Event e, float nearbyRadius)
        {
            if (e.button == 1)
            {
                Vector2 at = ToWorld(area, e.mousePosition);
                string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "";
                data.Area = AreaReport.Create(data.Result, world, at.x, at.y, nearbyRadius, data.Start, data.End);
            }
            else if (e.button == 0)
            {
                ChestMarker chest = PickChest(area, data, e.mousePosition);
                if (chest != null) data.SelectedChest = chest.Uses[0];
                else if (data.ChestsOpen) data.SelectedChest = null;
                else data.Selected = Pick(area, data, e.mousePosition);
            }
            Dirty = true;
        }

        private ChestMarker PickChest(Rect area, ViewerData data, Vector2 mouse)
        {
            if (!data.ChestsOpen || data.Chests.Count == 0) return null;
            Vector2 at = ToWorld(area, mouse);
            float best = Theme.S(10) * _metersPerPixel;
            ChestMarker found = null;
            foreach (ChestMarker m in data.ChestMarkers)
            {
                float d = Mathf.Abs(m.X - at.x) + Mathf.Abs(m.Z - at.y);
                // A suspicious chest wins over an ordinary one in the same spot.
                if (m.First <= data.Playhead && (d < best || found != null && d <= best && m.Uses[0].Suspicious)) { best = d; found = m; }
            }
            return found;
        }

        private LogRecord Pick(Rect area, ViewerData data, Vector2 mouse)
        {
            Vector2 at = ToWorld(area, mouse);
            float best = Theme.S(9) * _metersPerPixel;
            LogRecord found = null;
            foreach (LogRecord e in data.Events)
            {
                if (e.Time < data.Start || e.Time > data.Playhead) continue;
                float d = Mathf.Max(Mathf.Abs(e.X - at.x), Mathf.Abs(e.Z - at.y));
                // Destruction wins over the build underneath it.
                if (d < best || (found != null && d <= best && e.Type == RecordType.Destroy)) { best = d; found = e; }
            }
            return found;
        }

        private void DrawTooltip(Rect area, ViewerData data)
        {
            if (Event.current.type != EventType.Repaint || GUIUtility.hotControl != 0 || !area.Contains(Event.current.mousePosition)) return;
            ChestMarker chest = PickChest(area, data, Event.current.mousePosition);
            if (chest != null)
            {
                Tooltip(area, Event.current.mousePosition, Describe(data, chest));
                return;
            }
            LogRecord e = Pick(area, data, Event.current.mousePosition);
            if (e != null) Tooltip(area, Event.current.mousePosition, Describe(data, e));
        }

        private static string Describe(ViewerData data, ChestMarker chest)
        {
            const int listed = 6;
            string text = data.Name(chest.Uses[0].Owner) + "'s " + data.PieceName(chest.Uses[0].Prefab);
            for (int i = 0; i < chest.Uses.Count && i < listed; i++)
            {
                ChestUse u = chest.Uses[i];
                text += "\n" + (u.Player != 0 ? data.Name(u.Player) : "Culprit unclear")
                    + (u.Broken ? " broke it with " + u.Taken + " items inside (" + u.Confidence.ToString().ToLowerInvariant() + ")"
                        : u.Taken > 0 ? " took " + u.Taken + (u.Emptied ? " items and emptied it" : " items") : " added " + u.Added + " items");
            }
            if (chest.Uses.Count > listed) text += "\nand " + (chest.Uses.Count - listed) + " more";
            return text;
        }

        internal static string Describe(ViewerData data, LogRecord e)
        {
            string text = data.PieceName(e.Prefab) + "\n" + TimeRange.Stamp(e.Time) + "\n";
            if (e.Type == RecordType.Build) return text + "Built by " + data.Name(e.Player);
            text += e.Player != 0 ? "Destroyed by " + data.Name(e.Player) + " (" + e.Confidence.ToString().ToLowerInvariant() + ")" : "Destroyed, culprit " + (e.Confidence == Confidence.Server ? "is the server" : "unclear");
            text += "\nBuilt by " + data.Name(e.Builder);
            if (e.Nearby.Length > 0) text += "\nNearby: " + string.Join(", ", System.Array.ConvertAll(e.Nearby, data.Name));
            return text + "\n\n" + AreaReport.Explain(e.Confidence);
        }

        internal static void Tooltip(Rect bounds, Vector2 mouse, string text)
        {
            float w = Theme.S(290), pad = Theme.S(10);
            float h = Theme.Tip.CalcHeight(new GUIContent(text), w - 2 * pad) + 2 * pad;
            float x = Mathf.Min(mouse.x + Theme.S(16), bounds.xMax - w), y = Mathf.Min(mouse.y + Theme.S(16), bounds.yMax - h);
            var r = new Rect(Mathf.Max(bounds.x, x), Mathf.Max(bounds.y, y), w, h);
            Theme.Box(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), Theme.Line);
            Theme.Box(r, Theme.Field);
            GUI.Label(new Rect(r.x + pad, r.y + pad, w - 2 * pad, h - 2 * pad), text, Theme.Tip);
        }
    }
}
