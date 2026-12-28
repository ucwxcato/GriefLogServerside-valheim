using System;
using System.Collections.Generic;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>The admin window. Opened with the grieflog console command.</summary>
    internal sealed class ViewerWindow : MonoBehaviour
    {
        private static readonly int[] Speeds = { 1, 10, 60, 600 };
        private const float PlaybackFps = 20f;

        internal static ViewerWindow Instance { get; private set; }
        internal static bool IsOpen { get; private set; }

        private readonly MapView _map = new MapView();
        private readonly TimelineBar _timeline = new TimelineBar();
        private readonly ChestPanel _chests = new ChestPanel();
        private ViewerData _data;
        private ZNet _world;

        private string _fromDate = "", _fromTime = "", _toDate = "", _toTime = "";
        // To follows the clock until the admin types an end time, so Load always includes the latest events.
        private bool _toIsNow;
        private string _status = "";
        private bool _statusIsError;
        private bool _playing;
        private int _speed = 60;
        private double _playTime;
        private float _nextFrame;
        private Vector2 _playerScroll, _eventScroll, _areaScroll;
        private LogRecord _scrollTo;
        private string _hint;

        private void Awake()
        {
            Instance = this;
            useGUILayout = false;
            QueryClient.Loaded += OnLoaded;
            QueryClient.Failed += OnFailed;
        }

        private void OnDestroy()
        {
            QueryClient.Loaded -= OnLoaded;
            QueryClient.Failed -= OnFailed;
            IsOpen = false;
        }

        internal void Open(DateTime from, DateTime to, bool load)
        {
            if (_world != ZNet.instance)
            {
                _world = ZNet.instance;
                _data = null;
                _map.ShowWorld();
            }
            SetFields(from, to);
            _toIsNow = Math.Abs((DateTime.Now - to).TotalSeconds) < 2;
            SetStatus("Choose a date and time range, then press Load.", false);
            WorldMapTexture.Prepare();
            if (Console.instance != null) Console.instance.m_chatWindow.gameObject.SetActive(false);
            IsOpen = true;
            if (load) Load();
        }

        private void Close()
        {
            IsOpen = false;
            _playing = false;
            GUIUtility.hotControl = 0;
            GUIUtility.keyboardControl = 0;
        }

        private void Update()
        {
            QueryClient.Tick();
            if (!IsOpen) return;
            if (!ReferenceEquals(_world, ZNet.instance) || _world == null && !ReferenceEquals(_world, null))
            {
                // Left the server.
                QueryClient.Reset();
                _data = null;
                _world = null;
                Close();
                return;
            }
            if (_toIsNow) SetTo(DateTime.Now);
            if (_playing) Play();
        }

        private void Play()
        {
            _playTime += Time.unscaledDeltaTime * 1000.0 * _speed;
            if (Time.unscaledTime < _nextFrame) return;
            _nextFrame = Time.unscaledTime + 1f / PlaybackFps;
            _data.Playhead = Math.Min(_data.End, (long)_playTime);
            if (_data.Playhead >= _data.End) _playing = false;
            _map.Dirty = true;
        }

        internal void OnLoaded(QueryResult result)
        {
            ViewerData old = _data;
            _data = new ViewerData(result);
            _playing = false;
            _timeline.StripDirty = _map.Dirty = true;
            // Loading the same start again is a refresh: keep the admin's filters and place on the map.
            if (old != null && old.Result.From == result.From) _data.CopyFilters(old);
            else
            {
                _eventScroll = _playerScroll = Vector2.zero;
                _map.Fit(result);
            }

            if (_data.Players.Count == 0 && result.Events.Count == 0 && result.Containers.Count == 0) SetStatus("Nothing was recorded in this time range.", false);
            else if (result.EventsCutAt != 0) SetStatus("Too many events. Builds and destruction after " + TimeRange.Stamp(result.EventsCutAt) + " are missing. Choose a shorter range.", true);
            else SetStatus("Loaded up to " + TimeRange.Stamp(result.To) + ": " + Plural(_data.Players.Count, "player") + ", " + Plural(result.Events.Count, "event") + "."
                + (result.DamagedLines > 0 ? " " + Plural(result.DamagedLines, "damaged log line") + " skipped." : ""), false);
        }

        private void OnFailed(string message) => SetStatus(message, true);

        private void SetStatus(string text, bool error)
        {
            _status = text;
            _statusIsError = error;
        }

        private static string Plural(int n, string word) => n.ToString("N0", CultureInfo.InvariantCulture) + " " + word + (n == 1 ? "" : "s");

        private void SetFields(DateTime from, DateTime to)
        {
            _fromDate = from.ToString(TimeRange.DateFormat, CultureInfo.InvariantCulture);
            _fromTime = from.ToString(TimeRange.TimeFormat, CultureInfo.InvariantCulture);
            SetTo(to);
        }

        private void SetTo(DateTime to)
        {
            _toDate = to.ToString(TimeRange.DateFormat, CultureInfo.InvariantCulture);
            _toTime = to.ToString(TimeRange.TimeFormat, CultureInfo.InvariantCulture);
        }

        private bool TryRange(out DateTime from, out DateTime to)
        {
            to = default;
            from = default;
            if (!TimeRange.TryDate(_fromDate, out from) || !TimeRange.TryTime(_fromTime, out TimeSpan a)
                || !TimeRange.TryDate(_toDate, out to) || !TimeRange.TryTime(_toTime, out TimeSpan b)) return false;
            from += a;
            to += b;
            return from < to;
        }

        private void Load()
        {
            if (!TryRange(out DateTime from, out DateTime to)) return;
            GUIUtility.keyboardControl = 0;
            QueryClient.Send(TimeRange.ToUnix(from), TimeRange.ToUnix(to));
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -1000;
            Theme.Prepare(Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1500f), 0.85f, 3f));
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (_data != null && _data.Area != null) CloseArea(); else Close();
                e.Use();
                return;
            }
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && !QueryClient.Busy)
            {
                Load();
                e.Use();
            }

            _hint = null;
            float w = Mathf.Min(Screen.width - Theme.S(48), Theme.S(1640)), h = Mathf.Min(Screen.height - Theme.S(48), Theme.S(1000));
            var window = new Rect(Mathf.Round((Screen.width - w) / 2), Mathf.Round((Screen.height - h) / 2), Mathf.Round(w), Mathf.Round(h));
            Theme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.45f));
            Theme.Box(new Rect(window.x - 1, window.y - 1, window.width + 2, window.height + 2), Theme.Line);
            Theme.Box(window, Theme.Window);

            float pad = Theme.S(16), gap = Theme.S(12);
            var inner = new Rect(window.x + pad, window.y, window.width - 2 * pad, window.height);
            DrawHeader(new Rect(inner.x, inner.y + Theme.S(8), inner.width, Theme.S(36)));
            DrawToolbar(new Rect(inner.x, inner.y + Theme.S(50), inner.width, Theme.S(32)));

            float top = inner.y + Theme.S(96), statusY = window.yMax - Theme.S(32), timelineY = statusY - Theme.S(74);
            float bodyH = timelineY - Theme.S(8) - top, left = Theme.S(230), right = Theme.S(340);
            var map = new Rect(inner.x + left + gap, top, inner.width - left - right - 2 * gap, bodyH);
            DrawPlayers(new Rect(inner.x, top, left, bodyH));
            _map.Draw(map, _data, Mathf.Clamp(ModConfig.NearbyRadius.Value, 5f, 1000f));
            var side = new Rect(map.xMax + gap, top, right, bodyH);
            if (_data != null && _data.Area != null) DrawArea(side); else DrawEvents(side);
            DrawPlayback(new Rect(inner.x, timelineY, inner.width, Theme.S(66)));
            DrawStatus(new Rect(inner.x, statusY, inner.width, Theme.S(26)));

            if (_hint != null && e.type == EventType.Repaint) MapView.Tooltip(window, e.mousePosition, _hint);
            // Nothing behind the window may react.
            if (e.isMouse || e.type == EventType.ScrollWheel) e.Use();
        }

        private void DrawHeader(Rect r)
        {
            float titleW = Theme.Title.CalcSize(new GUIContent("Grief Log")).x;
            GUI.Label(new Rect(r.x, r.y, titleW + 4, r.height), "Grief Log", Theme.Title);
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "";
            GUI.Label(new Rect(r.x + titleW + Theme.S(14), r.y + Theme.S(2), Theme.S(400), r.height), world, Theme.Small);
            float size = Theme.S(28);
            if (GUI.Button(new Rect(r.xMax - Theme.S(64), r.y + Theme.S(4), Theme.S(64), size), "Close", Theme.Button)) Close();
        }

        private void DrawToolbar(Rect r)
        {
            float x = r.x;
            bool dates = TimeRange.TryDate(_fromDate, out DateTime fd) & TimeRange.TryDate(_toDate, out DateTime td);
            bool times = TimeRange.TryTime(_fromTime, out TimeSpan ft) & TimeRange.TryTime(_toTime, out TimeSpan tt);
            bool reversed = dates && times && fd + ft >= td + tt;

            Caption(ref x, r, "From");
            _fromDate = Input(ref x, r, 112, _fromDate, TimeRange.TryDate(_fromDate, out _));
            _fromTime = Input(ref x, r, 92, _fromTime, TimeRange.TryTime(_fromTime, out _));
            x += Theme.S(10);
            Caption(ref x, r, "To");
            string toDate = Input(ref x, r, 112, _toDate, TimeRange.TryDate(_toDate, out _) && !reversed);
            string toTime = Input(ref x, r, 92, _toTime, TimeRange.TryTime(_toTime, out _) && !reversed);
            if (toDate != _toDate || toTime != _toTime) _toIsNow = false;
            _toDate = toDate;
            _toTime = toTime;
            var now = new Rect(x, r.y, Theme.S(52), r.height);
            if (GUI.Button(now, "Now", Theme.Button))
            {
                GUIUtility.keyboardControl = 0;
                _toIsNow = !_toIsNow;
            }
            if (_toIsNow) Theme.Fill(new Rect(now.x + Theme.S(4), now.yMax - Theme.S(3), now.width - Theme.S(8), Theme.S(2)), Theme.Accent);
            if (now.Contains(Event.current.mousePosition)) _hint = "When this is on, To follows the clock, so Load always includes the latest events.";
            x += Theme.S(52 + 6);
            x += Theme.S(6);

            GUI.enabled = dates && times && !reversed && !QueryClient.Busy;
            if (GUI.Button(new Rect(x, r.y, Theme.S(84), r.height), "Load", Theme.Primary)) Load();
            GUI.enabled = true;
            x += Theme.S(84 + 24);

            Caption(ref x, r, "Last");
            foreach (KeyValuePair<string, double> q in Quick)
            {
                float w = Theme.S(48);
                if (GUI.Button(new Rect(x, r.y, w, r.height), q.Key, Theme.Button))
                {
                    GUIUtility.keyboardControl = 0;
                    SetFields(DateTime.Now.AddHours(-q.Value), DateTime.Now);
                    _toIsNow = true;
                }
                x += w + Theme.S(6);
            }

            string problem = !dates ? "Dates look like 2026-12-28" : !times ? "Times look like 18:30:00" : reversed ? "From must be before To" : null;
            GUI.Label(new Rect(r.xMax - Theme.S(300), r.y, Theme.S(300), r.height),
                problem ?? "Your local time, UTC" + DateTime.Now.ToString("zzz", CultureInfo.InvariantCulture), problem != null ? Theme.BadRight : Theme.SmallRight);
        }

        private static readonly KeyValuePair<string, double>[] Quick =
        {
            new KeyValuePair<string, double>("1 h", 1), new KeyValuePair<string, double>("6 h", 6),
            new KeyValuePair<string, double>("24 h", 24), new KeyValuePair<string, double>("7 d", 168)
        };

        private static void Caption(ref float x, Rect r, string text)
        {
            float w = Theme.Small.CalcSize(new GUIContent(text)).x + Theme.S(8);
            GUI.Label(new Rect(x, r.y, w, r.height), text, Theme.Small);
            x += w;
        }

        private static string Input(ref float x, Rect r, float width, string value, bool valid)
        {
            var field = new Rect(x, r.y, Theme.S(width), r.height);
            x += Theme.S(width + 6);
            return GUI.TextField(field, value, 19, valid ? Theme.Input : Theme.InputBad);
        }

        private void DrawPlayers(Rect r)
        {
            Theme.Box(r, Theme.Panel);
            float row = Theme.S(28), y = r.y + Theme.S(8), x = r.x + Theme.S(6), w = r.width - Theme.S(12);
            GUI.Label(new Rect(x + Theme.S(8), y, w, row), "Show", Theme.Heading);
            y += row;
            if (_data == null)
            {
                GUI.Label(new Rect(x + Theme.S(8), y, w - Theme.S(16), row), "Nothing loaded yet", Theme.Small);
                return;
            }

            bool destroyed = Theme.Check(new Rect(x, y, w, row), _data.ShowDestroyed, "Destroyed", Theme.Destroyed);
            bool built = Theme.Check(new Rect(x, y + row, w, row), _data.ShowBuilt, "Built", Theme.Built);
            var ownRow = new Rect(x, y + 2 * row, w, row);
            bool hideOwn = Theme.Check(ownRow, _data.HideOwn, "Hide own pieces destroyed", Theme.Muted);
            if (ownRow.Contains(Event.current.mousePosition)) _hint = "Leaves out pieces destroyed by the player who built them, such as normal rebuilding.";
            if (destroyed != _data.ShowDestroyed || built != _data.ShowBuilt || hideOwn != _data.HideOwn)
            {
                _data.ShowDestroyed = destroyed;
                _data.ShowBuilt = built;
                _data.HideOwn = hideOwn;
                Refilter();
            }
            y += 3 * row + Theme.S(8);
            Theme.Fill(new Rect(r.x, y, r.width, 1), Theme.Line);
            y += Theme.S(8);

            GUI.Label(new Rect(x + Theme.S(8), y, w, row), "Players", Theme.Heading);
            float bw = Theme.S(48);
            if (GUI.Button(new Rect(r.xMax - 2 * bw - Theme.S(12), y + Theme.S(2), bw, row - Theme.S(4)), "All", Theme.Button)) SetAll(true);
            if (GUI.Button(new Rect(r.xMax - bw - Theme.S(8), y + Theme.S(2), bw, row - Theme.S(4)), "None", Theme.Button)) SetAll(false);
            y += row + Theme.S(4);

            float item = Theme.S(46);
            var view = new Rect(x, y, w, r.yMax - y - Theme.S(6));
            var content = new Rect(0, 0, w, _data.Players.Count * item);
            _playerScroll = BeginScroll(view, _playerScroll, content);
            float inner = w - (content.height > view.height ? Theme.S(10) : 0);
            for (int i = 0; i < _data.Players.Count; i++)
            {
                PlayerEntry p = _data.Players[i];
                var line = new Rect(0, i * item, inner, item);
                if (line.yMax < _playerScroll.y || line.y > _playerScroll.y + view.height) continue;
                bool visible = Theme.Check(line, p.Visible, "", Theme.Rgb(p.Rgb));
                float tx = Theme.S(30), tw = inner - tx - Theme.S(4);
                GUI.Label(new Rect(tx, line.y + Theme.S(4), tw, Theme.S(20)), Theme.Fit(p.Name, Theme.Body, tw), Theme.Body);
                GUI.Label(new Rect(tx, line.y + Theme.S(23), tw, Theme.S(18)), p.Destroyed + " destroyed, " + p.Built + " built", Theme.Small);
                if (view.Contains(GUIUtility.GUIToScreenPoint(Event.current.mousePosition) - GUIUtility.GUIToScreenPoint(Vector2.zero) + view.position - _playerScroll)
                    && line.Contains(Event.current.mousePosition)) _hint = p.Name + "\n" + _data.Platform(p.Id);
                if (visible != p.Visible)
                {
                    p.Visible = visible;
                    Refilter();
                }
            }
            GUI.EndScrollView();
        }

        private void SetAll(bool visible)
        {
            foreach (PlayerEntry p in _data.Players) p.Visible = visible;
            Refilter();
        }

        private void Refilter()
        {
            _data.Refilter();
            _map.Dirty = _timeline.StripDirty = true;
        }

        private void DrawEvents(Rect r)
        {
            Theme.Box(r, Theme.Panel);
            float x = r.x + Theme.S(14), y = r.y + Theme.S(8), w = r.width - Theme.S(28);
            bool chests = _data != null && _data.ChestsOpen;
            float tab = x;
            if (Tab(ref tab, y, "Events", !chests) && chests) ShowChests(false);
            if (_data != null && Tab(ref tab, y, "Chests", chests) && !chests) ShowChests(true);
            if (chests)
            {
                ChestUse clicked = _chests.Draw(new Rect(r.x, y + Theme.S(36), r.width, r.yMax - y - Theme.S(36)), _data, ref _hint);
                if (_chestVersion != _data.ChestVersion)
                {
                    _chestVersion = _data.ChestVersion;
                    _map.Dirty = true;
                }
                if (clicked != null) SelectChest(clicked);
                return;
            }
            if (_data == null)
            {
                GUI.Label(new Rect(x, y + Theme.S(28), w, Theme.S(28)), "Builds and destruction are listed here", Theme.Small);
                return;
            }

            var group = new Rect(r.xMax - Theme.S(100), y, Theme.S(94), Theme.S(28));
            bool grouped = Theme.Check(group, _data.Grouped, "Group", Theme.Muted);
            if (group.Contains(Event.current.mousePosition)) _hint = "Shows a burst of building or destruction by one player in one place as a single row.";
            if (grouped != _data.Grouped)
            {
                _data.Grouped = grouped;
                _data.RowsChanged();
                _eventScroll = Vector2.zero;
            }

            float item = Theme.S(48);
            float top = y + Theme.S(32);
            var view = new Rect(r.x + Theme.S(6), top, r.width - Theme.S(12), r.yMax - top - Theme.S(6));
            if (_data.Selected != _scrollTo)
            {
                _scrollTo = _data.Selected;
                int at = _scrollTo == null ? -1 : _data.Reveal(_scrollTo);
                if (at >= 0 && (at * item < _eventScroll.y || (at + 1) * item > _eventScroll.y + view.height)) _eventScroll.y = at * item - view.height / 2;
            }
            List<EventRow> rows = _data.Rows;
            if (rows.Count == 0)
            {
                GUI.Label(new Rect(x, top, w, Theme.S(28)), "No events match", Theme.Small);
                return;
            }
            GUI.Label(new Rect(x, y, group.x - x - Theme.S(6), Theme.S(28)), rows.Count.ToString("N0", CultureInfo.InvariantCulture), Theme.SmallRight);

            var content = new Rect(0, 0, view.width, rows.Count * item);
            _eventScroll = BeginScroll(view, _eventScroll, content);
            float inner = view.width - (content.height > view.height ? Theme.S(10) : 0);
            int from = Mathf.Max(0, (int)(_eventScroll.y / item)), to = Mathf.Min(rows.Count, from + (int)(view.height / item) + 2);
            for (int i = from; i < to; i++)
            {
                EventRow row = rows[i];
                float indent = row.Child ? Theme.S(18) : 0;
                var line = new Rect(indent, i * item, inner - indent, item);
                if (row.Incident != null) DrawIncident(line, row.Incident); else DrawEvent(line, row.Event);
            }
            GUI.EndScrollView();
        }

        private void DrawIncident(Rect r, Incident g)
        {
            bool destroyed = g.Type == RecordType.Destroy, open = _data.IsOpen(g), hover = r.Contains(Event.current.mousePosition);
            if (open || hover) Theme.Box(r, Theme.Hover);
            float pad = Theme.S(10), clock = Theme.S(62);
            GUI.color = g.First > _data.Playhead ? new Color(1, 1, 1, 0.45f) : Color.white;
            // A second marker behind the first shows that this row holds more.
            Marker(new Rect(r.x + pad, r.y + Theme.S(9), Theme.S(12), Theme.S(12)), destroyed);
            Marker(new Rect(r.x + pad, r.y + Theme.S(25), Theme.S(12), Theme.S(12)), destroyed);
            float tx = r.x + pad + Theme.S(22), tw = r.xMax - pad - tx;
            string who = g.Player != 0 ? _data.Name(g.Player) : "Culprit unclear";
            GUI.Label(new Rect(tx, r.y + Theme.S(5), tw - clock, Theme.S(20)), Theme.Fit(who, Theme.Heading, tw - clock), Theme.Heading);
            GUI.Label(new Rect(r.xMax - pad - clock, r.y + Theme.S(5), clock, Theme.S(20)), TimeRange.Clock(g.First), Theme.SmallRight);
            string note = destroyed && g.Player != 0 ? g.Confidence.ToString().ToLowerInvariant() : "";
            float noteW = note.Length > 0 ? Theme.Small.CalcSize(new GUIContent(note)).x + Theme.S(8) : 0;
            string what = (destroyed ? "Destroyed " : "Built ") + g.Describe(_data.Name);
            bool alarm = destroyed && !g.Own;
            GUI.Label(new Rect(tx, r.y + Theme.S(24), tw - noteW, Theme.S(18)), Theme.Fit(what, Theme.Small, tw - noteW), alarm ? Theme.Bad : Theme.Small);
            GUI.Label(new Rect(r.xMax - pad - noteW, r.y + Theme.S(24), noteW, Theme.S(18)), note, Theme.SmallRight);
            GUI.color = Color.white;
            if (hover) _hint = Explain(g, who, what);

            if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) return;
            _data.SetOpen(g, !open);
            if (open) return;
            _data.Selected = _scrollTo = null;
            _data.Playhead = g.Last;
            _playing = false;
            g.Center(out float x, out float z);
            _map.Focus(x, z);
        }

        private string Explain(Incident g, string who, string what)
        {
            string text = who + "\n" + what + "\n" + TimeRange.Stamp(g.First) + " to " + TimeRange.Clock(g.Last) + " (" + TimeRange.Duration(g.Last - g.First) + ")";
            if (g.Type != RecordType.Destroy) return text;
            if (g.Confirmed > 0) text += "\n" + g.Confirmed + " of " + g.Events.Count + " confirmed";
            if (g.Player == 0) text += "\nNearby: " + string.Join(", ", g.Nearby().ConvertAll(_data.Name));
            return text + "\n\n" + AreaReport.Explain(g.Confidence);
        }

        private int _chestVersion = -1;

        private static bool Tab(ref float x, float y, string text, bool active)
        {
            float w = Theme.Heading.CalcSize(new GUIContent(text)).x;
            var r = new Rect(x, y, w, Theme.S(28));
            x += w + Theme.S(18);
            if (!active && !r.Contains(Event.current.mousePosition)) GUI.color = new Color(1, 1, 1, 0.6f);
            GUI.Label(r, text, Theme.Heading);
            GUI.color = Color.white;
            if (active) Theme.Fill(new Rect(r.x, r.yMax - Theme.S(3), w, Theme.S(2)), Theme.Accent);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void ShowChests(bool on)
        {
            GUIUtility.keyboardControl = 0;
            _data.ChestsOpen = on;
            _map.Dirty = true;
        }

        private void SelectChest(ChestUse chest)
        {
            // A second click closes the item list again.
            bool close = _data.SelectedChest == chest;
            _data.SelectedChest = close ? null : chest;
            _data.ChestsRowsChanged();
            _map.Dirty = true;
            if (close) return;
            _data.Playhead = Math.Min(_data.End, chest.Last);
            _playing = false;
            _map.Focus(chest.X, chest.Z);
        }

        private void DrawEvent(Rect r, LogRecord e)
        {
            bool destroyed = e.Type == RecordType.Destroy;
            if (e == _data.Selected) Theme.Box(r, Theme.Active);
            else if (r.Contains(Event.current.mousePosition)) Theme.Box(r, Theme.Hover);
            float pad = Theme.S(10), clock = Theme.S(62);
            // Events the playhead hasn't reached yet are dimmed.
            GUI.color = e.Time > _data.Playhead ? new Color(1, 1, 1, 0.45f) : Color.white;
            Marker(new Rect(r.x + pad, r.y + Theme.S(9), Theme.S(12), Theme.S(12)), destroyed);
            float tx = r.x + pad + Theme.S(22), tw = r.xMax - pad - tx;
            string who = destroyed ? (e.Player != 0 ? _data.Name(e.Player) : e.Confidence == Confidence.Server ? "Server" : "Culprit unclear") : _data.Name(e.Player);
            GUI.Label(new Rect(tx, r.y + Theme.S(5), tw - clock, Theme.S(20)), Theme.Fit(who, Theme.Body, tw - clock), Theme.Body);
            GUI.Label(new Rect(r.xMax - pad - clock, r.y + Theme.S(5), clock, Theme.S(20)), TimeRange.Clock(e.Time), Theme.SmallRight);
            string what = (destroyed ? "Destroyed " : "Built ") + _data.PieceName(e.Prefab);
            string note = destroyed && e.Player != 0 ? e.Confidence.ToString().ToLowerInvariant() : "";
            float noteW = note.Length > 0 ? Theme.Small.CalcSize(new GUIContent(note)).x + Theme.S(8) : 0;
            GUI.Label(new Rect(tx, r.y + Theme.S(24), tw - noteW, Theme.S(18)), Theme.Fit(what, Theme.Small, tw - noteW), Theme.Small);
            GUI.Label(new Rect(r.xMax - pad - noteW, r.y + Theme.S(24), noteW, Theme.S(18)), note, Theme.SmallRight);
            GUI.color = Color.white;

            if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) return;
            _data.Selected = _scrollTo = e;
            _data.Playhead = e.Time;
            _playing = false;
            _map.Focus(e.X, e.Z);
        }

        private static void Marker(Rect r, bool destroyed)
        {
            if (!destroyed)
            {
                Theme.Fill(new Rect(r.x + Theme.S(2), r.y + Theme.S(2), Theme.S(8), Theme.S(8)), Theme.Built);
                return;
            }
            Matrix4x4 old = GUI.matrix;
            var bar = new Rect(r.x - Theme.S(1), r.center.y - Theme.S(1.5f), r.width + Theme.S(2), Theme.S(3));
            GUIUtility.RotateAroundPivot(45, r.center);
            Theme.Fill(bar, Theme.Destroyed);
            GUI.matrix = old;
            GUIUtility.RotateAroundPivot(-45, r.center);
            Theme.Fill(bar, Theme.Destroyed);
            GUI.matrix = old;
        }

        private void DrawArea(Rect r)
        {
            AreaReport a = _data.Area;
            Theme.Box(r, Theme.Panel);
            float x = r.x + Theme.S(14), y = r.y + Theme.S(8), w = r.width - Theme.S(28);
            GUI.Label(new Rect(x, y, w, Theme.S(28)), "Who was here", Theme.Heading);
            GUI.Label(new Rect(x, y + Theme.S(26), w, Theme.S(18)), "X " + Mathf.RoundToInt(a.X) + ", Z " + Mathf.RoundToInt(a.Z) + ", within " + Mathf.RoundToInt(a.Radius) + " m", Theme.Small);
            GUI.Label(new Rect(x, y + Theme.S(44), w, Theme.S(18)), TimeRange.Stamp(a.From) + " to " + TimeRange.Clock(a.To), Theme.Small);
            int destroyed = 0;
            foreach (LogRecord e in a.Events) if (e.Type == RecordType.Destroy) destroyed++;
            GUI.Label(new Rect(x, y + Theme.S(62), w, Theme.S(18)), destroyed + " destroyed, " + (a.Events.Count - destroyed) + " built here", Theme.Small);

            y += Theme.S(90);
            float half = (w - Theme.S(8)) / 2;
            if (GUI.Button(new Rect(x, y, half, Theme.S(30)), "Copy report", Theme.Primary))
            {
                GUIUtility.systemCopyBuffer = a.ToText(_data.Name, _data.Platform, _data.PieceName, _data.ItemName);
                SetStatus("Report copied. Paste it anywhere with Ctrl+V.", false);
            }
            if (GUI.Button(new Rect(x + half + Theme.S(8), y, half, Theme.S(30)), "Back to list", Theme.Button))
            {
                CloseArea();
                return;
            }
            y += Theme.S(42);
            Theme.Fill(new Rect(r.x, y, r.width, 1), Theme.Line);
            y += Theme.S(6);
            if (a.Visits.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, Theme.S(28)), "Nobody was recorded here", Theme.Small);
                return;
            }

            bool anyChests = a.Visits.Exists(q => AreaReport.ChestLine(q).Length > 0);
            float item = Theme.S(anyChests ? 122 : 104);
            var view = new Rect(r.x + Theme.S(6), y, r.width - Theme.S(12), r.yMax - y - Theme.S(6));
            var content = new Rect(0, 0, view.width, a.Visits.Count * item);
            _areaScroll = BeginScroll(view, _areaScroll, content);
            float tx = Theme.S(28), tw = view.width - tx - Theme.S(14);
            for (int i = 0; i < a.Visits.Count; i++)
            {
                Visit v = a.Visits[i];
                float ly = i * item + Theme.S(6);
                PlayerEntry p = _data.Find(v.Player);
                Theme.Fill(new Rect(Theme.S(8), ly + Theme.S(4), Theme.S(12), Theme.S(12)), Theme.Rgb(p != null ? p.Rgb : 0xE0E0E0));
                GUI.Label(new Rect(tx, ly, tw, Theme.S(20)), Theme.Fit(_data.Name(v.Player), Theme.Body, tw), Theme.Body);
                GUI.Label(new Rect(tx, ly + Theme.S(19), tw, Theme.S(18)), Theme.Fit(_data.Platform(v.Player), Theme.Small, tw), Theme.Small);
                string when = v.WasThere ? TimeRange.Clock(v.First) + " to " + TimeRange.Clock(v.Last) : "Not seen inside the circle";
                string stay = v.WasThere ? "Here for " + TimeRange.Duration(v.DurationMs) + ", closest " + Mathf.RoundToInt(v.Closest) + " m" : "";
                GUI.Label(new Rect(tx, ly + Theme.S(37), tw, Theme.S(18)), when, Theme.Small);
                GUI.Label(new Rect(tx, ly + Theme.S(55), tw, Theme.S(18)), stay, Theme.Small);
                GUI.Label(new Rect(tx, ly + Theme.S(v.WasThere ? 73 : 55), tw, Theme.S(18)), v.Destroyed + " destroyed, " + v.Built + " built", Theme.Body);
                string chests = AreaReport.ChestLine(v);
                if (chests.Length > 0)
                    GUI.Label(new Rect(tx, ly + Theme.S(v.WasThere ? 91 : 73), tw, Theme.S(18)), Theme.Fit(char.ToUpperInvariant(chests[0]) + chests.Substring(1), Theme.Small, tw), v.ChestsEmptied + v.ChestsBroken > 0 ? Theme.Bad : Theme.Small);
                if (i > 0) Theme.Fill(new Rect(Theme.S(8), i * item, view.width - Theme.S(24), 1), Theme.Line);
            }
            GUI.EndScrollView();
        }

        private void CloseArea()
        {
            _data.Area = null;
            _areaScroll = Vector2.zero;
            _map.Dirty = true;
        }

        private void DrawPlayback(Rect r)
        {
            float bh = Theme.S(30), by = r.y + Theme.S(14), x = r.x;
            GUI.enabled = _data != null;
            if (GUI.Button(new Rect(x, by, Theme.S(76), bh), _playing ? "Pause" : "Play", Theme.Button)) TogglePlay();
            x += Theme.S(84);
            foreach (int speed in Speeds)
            {
                float w = Theme.S(speed >= 100 ? 50 : 42);
                var button = new Rect(x, by, w, bh);
                if (GUI.Button(button, speed + "x", Theme.Button)) _speed = speed;
                if (speed == _speed) Theme.Fill(new Rect(button.x + Theme.S(4), button.yMax - Theme.S(3), w - Theme.S(8), Theme.S(2)), Theme.Accent);
                x += w + Theme.S(4);
            }
            GUI.enabled = true;

            float clockW = Theme.S(120);
            var strip = new Rect(x + Theme.S(12), r.y, r.xMax - clockW - x - Theme.S(20), r.height);
            if (_data == null)
            {
                Theme.Fill(new Rect(strip.x + Theme.S(8), strip.y + Theme.S(16), strip.width - Theme.S(16), strip.height - Theme.S(36)), Theme.Field);
                return;
            }
            if (_timeline.Draw(strip, _data))
            {
                _playTime = _data.Playhead;
                _map.Dirty = true;
            }
            var clock = new Rect(r.xMax - clockW, r.y + Theme.S(10), clockW, Theme.S(22));
            GUI.Label(clock, TimeRange.Clock(_data.Playhead), Theme.Clock);
            GUI.Label(new Rect(clock.x, clock.yMax, clockW, Theme.S(18)), TimeRange.ToLocal(_data.Playhead).ToString(TimeRange.DateFormat, CultureInfo.InvariantCulture), Theme.SmallRight);
        }

        private void TogglePlay()
        {
            _playing = !_playing;
            if (_playing && _data.Playhead >= _data.End) _data.Playhead = _data.Start;
            _playTime = _data.Playhead;
        }

        private void DrawStatus(Rect r)
        {
            string text = QueryClient.Busy ? QueryClient.Progress : _status;
            bool error = _statusIsError && !QueryClient.Busy;
            GUI.Label(new Rect(r.x, r.y, r.width * 0.6f, r.height), text, error ? Theme.Bad : Theme.Small);

            string right = _map.CursorText;
            if (_data != null)
            {
                if (_data.Result.SpacingMs > 4000) right = "Detail: one point per " + TimeRange.Duration(_data.Result.SpacingMs) + (right.Length > 0 ? "      " + right : "");
                if (right.Length == 0) right = "Scroll to zoom, drag to move, right-click a spot to see who was there";
            }
            GUI.Label(new Rect(r.xMax - r.width * 0.4f, r.y, r.width * 0.4f, r.height), right, Theme.SmallRight);
        }

        internal static Vector2 BeginScroll(Rect view, Vector2 scroll, Rect content)
        {
            // Content is as wide as the view, and rows leave room for the thin bar themselves.
            Vector2 result = GUI.BeginScrollView(view, scroll, content, false, false, GUIStyle.none, GUIStyle.none);
            if (content.height > view.height)
            {
                float h = Mathf.Max(Theme.S(24), view.height * view.height / content.height);
                float y = result.y + result.y / (content.height - view.height) * (view.height - h);
                Theme.Box(new Rect(view.width - Theme.S(6), y, Theme.S(5), h), Theme.Active);
            }
            return result;
        }
    }
}
