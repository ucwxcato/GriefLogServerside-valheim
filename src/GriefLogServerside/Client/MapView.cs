using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>What the admin clicked on the map.</summary>
    internal sealed class MapClick
    {
        public bool Right;
        public float X, Z;
        public Case Case;
        /// <summary>Set when one piece or one chest was hit, not a whole case.</summary>
        public LogRecord Event;
        public ChestUse Chest;
    }

    /// <summary>The map panel: world image, trails, markers, pan, zoom, hover and picking.</summary>
    internal sealed class MapView
    {
        private const float MinMetersPerPixel = 0.05f;
        private const float ClickSlop = 6f;
        // Farther out than this, a case is one numbered badge. Closer in, every piece is drawn.
        private const float BadgeMetersPerPixel = 0.55f;
        private const int BadgeMinimum = 5;

        private sealed class Badge
        {
            public Vector2 At;
            public Case Case;
        }

        private readonly List<Badge> _badges = new List<Badge>();
        private TrailRaster _raster;
        private Texture2D _overlay;
        private Vector2 _center;
        private float _metersPerPixel = 20f;
        private Vector2 _pressedAt, _lastMouse;
        private bool _dragged, _rightPressed;
        private bool _fitWorld = true;
        private QueryResult _fitTo;
        private object _painted;

        internal void ShowWorld()
        {
            _fitWorld = true;
        }

        /// <summary>Frames everything in the result the next time it is drawn.</summary>
        internal void Fit(QueryResult result)
        {
            _fitTo = result;
        }

        internal void Focus(float x, float z)
        {
            _fitWorld = false;
            _fitTo = null;
            _center = new Vector2(x, z);
            _metersPerPixel = Mathf.Min(_metersPerPixel, 0.3f / Theme.Scale);
        }

        /// <summary>Moves or zooms out only if the circle would not fit.</summary>
        internal void Reveal(AreaReport a)
        {
            if (_raster == null) return;
            float need = a.Radius * 2.4f / Mathf.Min(_raster.Width, _raster.Height), margin = Theme.S(60);
            float x = Rx(a.X), y = Ry(a.Z);
            if (_metersPerPixel >= need && x > margin && y > margin && x < _raster.Width - margin && y < _raster.Height - margin) return;
            _center = new Vector2(a.X, a.Z);
            _metersPerPixel = Mathf.Max(_metersPerPixel, need);
        }

        private bool ShowsBadges => _metersPerPixel * Theme.Scale > BadgeMetersPerPixel;

        /// <summary>Draws the map and returns a click on it, or null.</summary>
        /// <param name="buttons">Zoom buttons, for admins without a wheel.</param>
        /// <param name="cover">An area where something lies on top of the map.</param>
        internal MapClick Draw(Rect area, ViewerData data, bool buttons, Rect cover = default)
        {
            ApplyFit(area);
            var size = new Vector2(Theme.S(56), Theme.S(50));
            var zoom = new Rect(area.xMax - size.x - Theme.S(10), area.y + Theme.S(10), size.x, 3 * size.y + 2 * Theme.S(6));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.BeginGroup(area);
                DrawWorld(area);
                DrawOverlay(area, data);
                if (data != null)
                {
                    DrawNames(area, data);
                    DrawChests(area, data);
                    DrawBadges(area, data);
                }
                DrawScaleBar(area);
                GUI.EndGroup();
            }
            if (buttons)
            {
                var b = new Rect(zoom.x, zoom.y, size.x, size.y);
                if (UI.Button(b, "+")) ZoomBy(1 / 1.6f, area);
                b.y += size.y + Theme.S(6);
                if (UI.Button(b, "-")) ZoomBy(1.6f, area);
                b.y += size.y + Theme.S(6);
                if (UI.Button(b, "All") && data != null) Fit(data.Result);
            }
            bool over = UI.Over(area) && !cover.Contains(UI.Mouse) && !(buttons && zoom.Contains(UI.Mouse));
            MapClick click = HandleInput(area, data, over);
            if (data != null && over && Event.current.type == EventType.Repaint)
            {
                MapClick at = Hit(area, data, UI.Mouse);
                if (at.Case != null) Tooltip(area, UI.Mouse, at.Event != null ? Describe(data, at.Event) : at.Chest != null ? Describe(data, at.Chest) : Describe(data, at.Case));
            }
            return click;
        }

        private void ZoomBy(float factor, Rect area)
        {
            float widest = 26000f / Mathf.Min(area.width, area.height);
            _metersPerPixel = Mathf.Clamp(_metersPerPixel * factor, MinMetersPerPixel, widest);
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
        internal Vector2 ToScreen(Rect area, float x, float z) =>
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
                _painted = null;
            }
            // Repainting the trails is the expensive part, so it only happens when something moved.
            object state = data == null ? (object)0 : (data, data.Version, data.Start, data.End, data.Playhead, data.SelectedEvent, data.Area, (_center, _metersPerPixel, Theme.Scale));
            if (!state.Equals(_painted))
            {
                _painted = state;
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
                if (!data.IsVisible(p.Id) || p.Track == null) continue;
                // What is still to come is thin and dim, what already happened is solid.
                PaintTrail(p.Track, data.Playhead, data.End, 1.2f * s, Dim(p.Rgb));
                PaintTrail(p.Track, data.Start, data.Playhead, 4.6f * s, Theme.HaloRgb);
                PaintTrail(p.Track, data.Start, data.Playhead, 2.4f * s, p.Rgb);
            }

            foreach (Case c in data.Shown) if (c.Kind == CaseKind.Built) PaintEvents(c, data, s);
            foreach (Case c in data.Shown) if (c.Kind == CaseKind.Destroyed && !HasBadge(c, data)) PaintEvents(c, data, s);

            if (data.Area != null)
            {
                float r = data.Area.Radius / _metersPerPixel;
                _raster.Ring(Rx(data.Area.X), Ry(data.Area.Z), r, 5f * s, Theme.HaloRgb);
                _raster.Ring(Rx(data.Area.X), Ry(data.Area.Z), r, 2.5f * s, 0xFFFFFF);
            }
            if (data.SelectedEvent != null)
            {
                float x = Rx(data.SelectedEvent.X), y = Ry(data.SelectedEvent.Z);
                _raster.Ring(x, y, 14f * s, 5f * s, Theme.HaloRgb);
                _raster.Ring(x, y, 14f * s, 2.5f * s, 0xE0AE4F);
            }

            foreach (PlayerEntry p in data.Players)
            {
                if (!data.IsVisible(p.Id) || p.Track == null || !p.Track.TryPositionAt(data.Playhead, out float x, out float z, out _)) continue;
                _raster.Disc(Rx(x), Ry(z), 8f * s, Theme.HaloRgb);
                _raster.Disc(Rx(x), Ry(z), 6.5f * s, 0xFFFFFF);
                _raster.Disc(Rx(x), Ry(z), 4.8f * s, p.Rgb);
            }
        }

        private bool HasBadge(Case c, ViewerData data) => ShowsBadges && (c.Kind == CaseKind.Chests ? ShowsChests(c, data) : c.Kind == CaseKind.Destroyed && c.Count >= BadgeMinimum);

        private static bool ShowsChests(Case c, ViewerData data) => c.Serious || data.AllChestsOnMap || c == data.Selected;

        private void PaintEvents(Case c, ViewerData data, float s)
        {
            // Pieces grow a little when the map is close, so they stay easy to point at.
            float half = Mathf.Clamp(0.8f / _metersPerPixel, 4.5f * s, 8f * s);
            foreach (LogRecord e in c.Events)
            {
                if (e.Time < data.Start || e.Time > data.Playhead) continue;
                float x = Rx(e.X), y = Ry(e.Z);
                if (x < -20 || y < -20 || x > _raster.Width + 20 || y > _raster.Height + 20) continue;
                if (e.Type == RecordType.Destroy)
                {
                    _raster.Cross(x, y, half, half * 1.07f, Theme.HaloRgb);
                    _raster.Cross(x, y, half, half * 0.53f, Theme.DestroyedRgb);
                }
                else
                {
                    _raster.Square(x, y, half, Theme.HaloRgb);
                    _raster.Square(x, y, half * 0.67f, Theme.BuiltRgb);
                }
            }
        }

        private void DrawChests(Rect area, ViewerData data)
        {
            if (ShowsBadges) return;
            foreach (Case c in data.Shown)
            {
                if (c.Kind != CaseKind.Chests || !ShowsChests(c, data)) continue;
                foreach (ChestUse u in c.Chests.Uses)
                {
                    if (u.Last < data.Start || u.First > data.Playhead) continue;
                    Vector2 at = ToScreen(area, u.X, u.Z);
                    if (at.x < -20 || at.y < -20 || at.x > area.width + 20 || at.y > area.height + 20) continue;
                    if (u == data.SelectedChest) Centered(at, Theme.S(20), Theme.Circle, Theme.Accent);
                    DrawDiamond(at, Theme.S(11), u.Suspicious);
                }
            }
        }

        private static void DrawDiamond(Vector2 at, float half, bool bad)
        {
            Centered(at, half + Theme.S(3), Theme.Diamond, Theme.Ink);
            Centered(at, half, Theme.Diamond, Theme.Chest);
            if (bad) Centered(at, half - Theme.S(3), Theme.Diamond, Theme.Destroyed);
        }

        private static void Centered(Vector2 at, float half, Texture2D shape, Color color) => Theme.Shape(new Rect(at.x - half, at.y - half, 2 * half, 2 * half), shape, color);

        /// <summary>One numbered badge per big case. Badges that would overlap move aside, so each can be clicked.</summary>
        private void DrawBadges(Rect area, ViewerData data)
        {
            _badges.Clear();
            if (!ShowsBadges) return;
            var cases = data.Shown.FindAll(c => HasBadge(c, data) && c.First <= data.Playhead && c.Last >= data.Start);
            cases.Sort((a, b) => a.Serious != b.Serious ? b.Serious.CompareTo(a.Serious) : b.Count.CompareTo(a.Count));
            foreach (Case c in cases)
            {
                Vector2 at = ToScreen(area, c.X, c.Z);
                if (at.x < -40 || at.y < -40 || at.x > area.width + 40 || at.y > area.height + 40) continue;
                for (int i = 0; i < 8; i++)
                {
                    Badge near = _badges.Find(b => (b.At - at).magnitude < Theme.S(37));
                    if (near == null) break;
                    at = near.At + new Vector2(Theme.S(38), 0);
                }
                _badges.Add(new Badge { At = at, Case = c });
                float half = Theme.S(c.Serious ? 17 : 14);
                if (c == data.Selected) Centered(at, half + Theme.S(9), Theme.Circle, Theme.Text);
                if (c.Kind == CaseKind.Chests)
                {
                    Centered(at, half + Theme.S(7), Theme.Diamond, Theme.Ink);
                    Centered(at, half + Theme.S(4), Theme.Diamond, Theme.Chest);
                    if (c.Serious) Centered(at, half, Theme.Diamond, Theme.Destroyed);
                }
                else
                {
                    Centered(at, half + Theme.S(3), Theme.Disc, Theme.Ink);
                    Centered(at, half, Theme.Disc, c.Serious ? Theme.Destroyed : Theme.Muted);
                }
                GUI.Label(new Rect(at.x - Theme.S(20), at.y - Theme.S(12), Theme.S(40), Theme.S(24)), c.Count.ToString(), Theme.Badge);
            }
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
                if (!data.IsVisible(p.Id) || p.Track == null || !p.Track.TryPositionAt(data.Playhead, out float x, out float z, out bool inside)) continue;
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

        private MapClick HandleInput(Rect area, ViewerData data, bool over)
        {
            Event e = Event.current;
            if (over && UI.Wheel(area, out float delta))
            {
                Vector2 before = ToWorld(area, UI.Mouse);
                ZoomBy(Mathf.Pow(1.12f, delta), area);
                _center += before - ToWorld(area, UI.Mouse);
            }
            if (e.type == EventType.MouseDown) _rightPressed = over && e.button == 1;
            if (over && UI.Grab(this, area))
            {
                _pressedAt = _lastMouse = UI.Mouse;
                _dragged = false;
            }
            else if (UI.Dragged(this))
            {
                if ((UI.Mouse - _pressedAt).magnitude > Theme.S(ClickSlop)) _dragged = true;
                if (_dragged)
                {
                    Vector2 d = UI.Mouse - _lastMouse;
                    _center += new Vector2(-d.x, d.y) * _metersPerPixel;
                    _lastMouse = UI.Mouse;
                }
                e.Use();
            }
            else if (UI.Dropped(this))
            {
                e.Use();
                if (!_dragged && data != null) return Hit(area, data, _pressedAt);
            }
            else if (e.type == EventType.MouseUp && e.button == 1 && over && _rightPressed && data != null)
            {
                e.Use();
                MapClick hit = Hit(area, data, UI.Mouse);
                hit.Right = true;
                return hit;
            }
            return null;
        }

        /// <summary>The spot under the pointer, and what lies there.</summary>
        private MapClick Hit(Rect area, ViewerData data, Vector2 mouse)
        {
            Vector2 at = ToWorld(area, mouse), local = mouse - area.position;
            var found = new MapClick { X = at.x, Z = at.y };
            if (ShowsBadges)
            {
                float near = Theme.S(24);
                foreach (Badge b in _badges)
                {
                    float d = (b.At - local).magnitude;
                    if (d >= near) continue;
                    near = d;
                    found.Case = b.Case;
                }
                if (found.Case != null) return found;
            }
            float best = Theme.S(Theme.Large ? 14 : 10) * _metersPerPixel;
            foreach (Case c in data.Shown)
            {
                if (HasBadge(c, data)) continue;
                if (c.Kind == CaseKind.Chests)
                {
                    if (ShowsBadges || !ShowsChests(c, data)) continue;
                    foreach (ChestUse u in c.Chests.Uses)
                    {
                        if (u.Last < data.Start || u.First > data.Playhead) continue;
                        float d = Mathf.Max(Mathf.Abs(u.X - at.x), Mathf.Abs(u.Z - at.y));
                        if (d > best) continue;
                        best = d;
                        found.Case = c;
                        found.Chest = u;
                        found.Event = null;
                    }
                    continue;
                }
                foreach (LogRecord e in c.Events)
                {
                    if (e.Time < data.Start || e.Time > data.Playhead) continue;
                    float d = Mathf.Max(Mathf.Abs(e.X - at.x), Mathf.Abs(e.Z - at.y));
                    // Destruction wins over the build underneath it.
                    if (d > best || d == best && e.Type != RecordType.Destroy) continue;
                    best = d;
                    found.Case = c;
                    found.Event = e;
                    found.Chest = null;
                }
            }
            return found;
        }

        internal static string Describe(ViewerData data, Case c)
        {
            string text = data.Title(c) + "\n" + TimeRange.Stamp(c.First) + (c.Last > c.First ? " to " + TimeRange.Clock(c.Last) : ""), sure = c.Certainty(data.Name);
            return sure.Length > 0 ? text + "\n" + sure : text;
        }

        private static string Describe(ViewerData data, ChestUse u)
        {
            string text = data.ChestName(u) + "\n" + TimeRange.Stamp(u.First) + "\n" + (u.Player != 0 ? data.Name(u.Player) : "Culprit unclear");
            return text + (u.Broken ? " broke it (" + u.Confidence.ToString().ToLowerInvariant() + "). It held " : u.Emptied ? " emptied it: " : u.Taken > 0 ? " took " : " added ")
                + AreaReport.ItemList(u.TakenItems.Count > 0 ? u.TakenItems : u.AddedItems, data.ItemName);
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
