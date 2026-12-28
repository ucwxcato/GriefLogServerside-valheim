using System;
using System.Collections.Generic;
using System.Globalization;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>The admin window. Opened with the grieflog console command. Asks which view to use, and shares everything between them.</summary>
    internal sealed class ViewerWindow : MonoBehaviour
    {
        private static readonly int[] Speeds = { 1, 10, 60, 600 };
        private static readonly string[] ViewNames = { "Side tabs", "Guided", "Player lanes" };
        private const int LanesIndex = 2;
        private const int DefaultHours = 6;
        private const float PlaybackFps = 20f;
        private const float ToastSeconds = 3f;

        internal static ViewerWindow Instance { get; private set; }
        internal static bool IsOpen { get; private set; }

        internal readonly MapView Map = new MapView();
        internal readonly TimelineBar Timeline = new TimelineBar();
        private readonly TimePicker _picker = new TimePicker();
        private View[] _views;
        /// <summary>Null while the admin is choosing.</summary>
        private View _view;

        internal ViewerData Data { get; private set; }
        internal bool Playing { get; private set; }
        /// <summary>Shown beside the pointer. Never the only place where something is explained.</summary>
        internal string Hint;

        private ZNet _world;
        private DateTime _from, _to;
        private bool _toIsNow, _loadWhenChosen, _keepPlace;
        private float _radius;
        private int _speed = 60;
        private double _playTime;
        private float _nextFrame;
        private string _notice = "", _toast = "";
        private bool _noticeIsError;
        private float _toastUntil;

        /// <summary>Hours of the quick range in use, or 0 for exact times.</summary>
        internal int Preset { get; private set; }

        // The lanes need a wheel, right-click and hovering.
        private static bool LanesAllowed => !Settings.IsSteamRunningOnSteamDeck();

        private void Awake()
        {
            Instance = this;
            useGUILayout = false;
            _views = new View[] { new SideTabsView(this), new GuidedView(this), new LanesView(this) };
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
                Data = null;
                Map.ShowWorld();
            }
            _radius = Mathf.Clamp(ModConfig.NearbyRadius.Value, 5f, 1000f);
            _picker.IsOpen = false;
            _notice = "";
            if (_view != null) _view.Leave();
            _view = null;
            _loadWhenChosen = !load && Data == null;
            WorldMapTexture.Prepare();
            if (Console.instance != null) Console.instance.m_chatWindow.gameObject.SetActive(false);
            IsOpen = true;
            if (load) Load(from, to, Math.Abs((DateTime.Now - to).TotalSeconds) < 2, 0);
        }

        private void Close()
        {
            IsOpen = false;
            Playing = false;
            UI.Release();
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
                if (_view != null) _view.Leave();
                _view = null;
                Data = null;
                _world = null;
                Close();
                return;
            }
            if (Playing) Play();
        }

        // ---- Loading ----

        private void Load(DateTime from, DateTime to, bool toIsNow, int preset)
        {
            _from = from;
            _to = to;
            _toIsNow = toIsNow;
            Preset = preset;
            _loadWhenChosen = false;
            _notice = "";
            Playing = false;
            GUIUtility.keyboardControl = 0;
            QueryClient.Send(TimeRange.ToUnix(from), TimeRange.ToUnix(to));
        }

        internal void LoadPreset(int hours) => Load(DateTime.Now.AddHours(-hours), DateTime.Now, true, hours);

        /// <summary>Loads the same time again, with anything that happened since. Keeps the place on the map.</summary>
        internal void Refresh()
        {
            _keepPlace = Data != null;
            if (Preset != 0) LoadPreset(Preset);
            else if (_from == default) LoadPreset(DefaultHours);
            else Load(_from, _toIsNow ? DateTime.Now : _to, _toIsNow, 0);
        }

        internal void OnLoaded(QueryResult result)
        {
            ViewerData old = Data;
            Data = new ViewerData(result);
            Playing = false;
            Timeline.Zoomed = false;
            if (old != null) Data.CopyFilters(old);
            if (old == null || !_keepPlace) Map.Fit(result);
            _keepPlace = false;
            if (_view != null) _view.Loaded();

            var notes = new List<string>();
            if (result.EventsCutAt != 0) notes.Add("Too many events. Builds and destruction after " + TimeRange.Stamp(result.EventsCutAt) + " are missing. Choose a shorter time.");
            if (result.ContainersCutAt != 0) notes.Add("Too many chest visits. Those after " + TimeRange.Stamp(result.ContainersCutAt) + " are missing.");
            _noticeIsError = notes.Count > 0;
            if (result.DamagedLines > 0) notes.Add(result.DamagedLines + " damaged log lines were skipped.");
            if (result.SpacingMs > 4000) notes.Add("Trails have one point per " + TimeRange.Duration(result.SpacingMs) + ". A shorter time shows more detail.");
            _notice = string.Join(" ", notes);
        }

        private void OnFailed(string message)
        {
            _keepPlace = false;
            _notice = message;
            _noticeIsError = true;
        }

        internal string RangeName
        {
            get
            {
                if (Preset != 0) return TimePicker.PresetName(Preset);
                if (_from == default) return "choose";
                string Short(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                return Short(_from) + " to " + (_toIsNow ? "now" : _to.Date == _from.Date ? _to.ToString("HH:mm", CultureInfo.InvariantCulture) : Short(_to));
            }
        }

        internal void OpenPicker()
        {
            bool known = _from != default;
            _picker.Open(known ? _from : DateTime.Now.AddHours(-DefaultHours), known && !_toIsNow ? _to : DateTime.Now, !known || _toIsNow);
        }

        // ---- What the views share ----

        internal void Select(Case c)
        {
            Pause();
            Data.Selected = c;
            Data.SelectedEvent = null;
            Data.SelectedChest = null;
            Data.Area = null;
            Data.Playhead = Math.Max(Data.Start, Math.Min(Data.End, c.Last));
            Map.Focus(c.X, c.Z);
        }

        internal void Deselect()
        {
            if (Data == null) return;
            Data.Selected = null;
            Data.SelectedEvent = null;
            Data.SelectedChest = null;
            Data.Area = null;
        }

        internal void PickEvent(LogRecord e)
        {
            Pause();
            Data.SelectedEvent = e;
            Data.Playhead = Math.Max(Data.Start, Math.Min(Data.End, e.Time));
            Map.Focus(e.X, e.Z);
        }

        internal void PickChest(ChestUse u)
        {
            Pause();
            Data.SelectedChest = u;
            Data.Playhead = Math.Max(Data.Start, Math.Min(Data.End, u.Last));
            Map.Focus(u.X, u.Z);
        }

        /// <summary>Who was here?</summary>
        internal void Ask(float x, float z)
        {
            Pause();
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "";
            Data.Area = AreaReport.Create(Data.Result, world, x, z, _radius, Data.Start, Data.End);
            Map.Reveal(Data.Area);
        }

        internal void ChangeRadius(float by)
        {
            _radius = Mathf.Clamp(Mathf.Round((_radius + by) / 10f) * 10f, 10f, 1000f);
            Ask(Data.Area.X, Data.Area.Z);
        }

        internal void CopyReport()
        {
            GUIUtility.systemCopyBuffer = Data.Area.ToText(Data.Name, Data.Platform, Data.PieceName, Data.ItemName);
            Toast("Report copied. You can paste it anywhere.");
        }

        /// <summary>Null shows everyone.</summary>
        internal void ShowOnly(PlayerEntry only)
        {
            foreach (PlayerEntry p in Data.Players) p.Visible = only == null || p == only;
            Data.Changed();
        }

        internal void ShowEverything()
        {
            Data.ShowDestroyed = Data.ShowBuilt = Data.ShowChests = true;
            Data.HideOwn = false;
            Data.Start = Data.Result.From;
            Data.End = Data.Result.To;
            ShowOnly(null);
            // Server removals stay hidden, unless there is nothing else to show.
            if (Data.Shown.Count > 0) return;
            Data.ShowServer = true;
            Data.ChestsChanged();
        }

        private void Toast(string text)
        {
            _toast = text;
            _toastUntil = Time.unscaledTime + ToastSeconds;
        }

        // ---- Playback ----

        private void Play()
        {
            _playTime += Time.unscaledDeltaTime * 1000.0 * _speed;
            if (Time.unscaledTime < _nextFrame) return;
            _nextFrame = Time.unscaledTime + 1f / PlaybackFps;
            Data.Playhead = Math.Min(Data.End, (long)_playTime);
            if (Data.Playhead >= Data.End) Playing = false;
        }

        internal void Pause() => Playing = false;

        internal void TogglePlay()
        {
            Playing = !Playing;
            if (Playing && Data.Playhead >= Data.End) Data.Playhead = Data.Start;
            _playTime = Data.Playhead;
        }

        /// <summary>Opens the event before or after the playhead.</summary>
        internal void Step(int direction)
        {
            Case found = null;
            foreach (Case c in Data.Cases)
            {
                if (direction > 0 ? c.Last <= Data.Playhead : c.Last >= Data.Playhead) continue;
                if (found == null || (direction > 0 ? c.Last < found.Last : c.Last > found.Last)) found = c;
            }
            if (found != null) Select(found);
            else Toast(direction > 0 ? "That was the last event" : "That was the first event");
        }

        internal void PlayButtons(ref float x, Rect row, bool steps)
        {
            float play = UI.ButtonWidth("Pause"), speed = UI.ButtonWidth("Speed 600x"), gap = Theme.S(6);
            if (UI.Button(new Rect(x, row.y, play, row.height), Playing ? "Pause" : "Play")) TogglePlay();
            x += play + gap;
            if (UI.Button(new Rect(x, row.y, speed, row.height), "Speed " + _speed + "x")) _speed = Speeds[(Array.IndexOf(Speeds, _speed) + 1) % Speeds.Length];
            x += speed + gap;
            if (!steps) return;
            if (UI.Button(ref x, row, "Previous")) Step(-1);
            if (UI.Button(ref x, row, "Next")) Step(1);
        }

        internal void Playback(Rect r, bool steps)
        {
            if (Data == null) return;
            float x = r.x;
            PlayButtons(ref x, new Rect(r.x, r.y + Theme.S(8), r.width, Theme.S(46)), steps);
            if (Timeline.Draw(new Rect(x, r.y, r.xMax - x, r.height), Data)) Pause();
        }

        internal void NothingYet(Rect r)
        {
            float y = r.y + Theme.S(16), h = Theme.S(Theme.Large ? 46 : 32);
            var at = new Rect(r.x + Theme.S(14), y, r.width - Theme.S(28), 0);
            if (QueryClient.Busy) return;
            UI.Text(at, ref y, "Nothing loaded yet", Theme.Heading, 10);
            if (UI.Button(new Rect(at.x, y, at.width, h), "Choose a time", false, true)) OpenPicker();
        }

        // ---- Drawing ----

        private void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -1000;
            Event e = Event.current;
            bool lanes = _view == _views[LanesIndex];
            Theme.Prepare(ScaleFor(lanes), !lanes);
            UI.Begin();
            Hint = null;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (_picker.IsOpen) _picker.IsOpen = false;
                else if (_view == null || !_view.Back()) Close();
                e.Use();
                return;
            }

            // A small screen has no room to spare around the window.
            bool full = Screen.height <= 800 || Screen.width <= 1280;
            float margin = full ? 0 : Theme.S(24);
            float w = Mathf.Min(Screen.width - 2 * margin, Theme.S(lanes ? 1840 : 1600)), h = Mathf.Min(Screen.height - 2 * margin, Theme.S(lanes ? 1030 : 900));
            var window = new Rect(Mathf.Round((Screen.width - w) / 2), Mathf.Round((Screen.height - h) / 2), Mathf.Round(w), Mathf.Round(h));
            Theme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.45f));
            Theme.Box(new Rect(window.x - 1, window.y - 1, window.width + 2, window.height + 2), Theme.Line);
            Theme.Box(window, Theme.Window);

            UI.Enabled = !_picker.IsOpen;
            GUI.enabled = UI.Enabled;
            if (_view == null) Chooser(window); else Main(window);
            UI.Enabled = GUI.enabled = true;

            if (_picker.IsOpen) Pick(window);
            if (Time.unscaledTime < _toastUntil) DrawToast(window);
            if (Hint != null && !_picker.IsOpen && e.type == EventType.Repaint) MapView.Tooltip(window, e.mousePosition, Hint);
            UI.End();
            // Nothing behind the window may react.
            if (e.isMouse || e.type == EventType.ScrollWheel) e.Use();
        }

        private static float ScaleFor(bool lanes)
        {
            if (lanes) return Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1700f), 0.8f, 3f);
            // Full size text from the Steam Deck's 1280x800 and up, growing slowly on bigger screens.
            float small = Mathf.Min(1f, Mathf.Min(Screen.width / 1280f, Screen.height / 720f));
            return Mathf.Max(small, Mathf.Min(Screen.height / 900f, Screen.width / 1600f));
        }

        private void Main(Rect window)
        {
            float pad = Theme.S(14), top = Theme.S(Theme.Large ? 62 : 48), button = Theme.S(Theme.Large ? 46 : 32), gap = Theme.S(8);
            var inner = new Rect(window.x + pad, window.y, window.width - 2 * pad, window.height - pad);
            var row = new Rect(inner.x, inner.y + (top - button) / 2, inner.width, button);

            float x = row.xMax - UI.ButtonWidth("Close");
            bool close = UI.Button(new Rect(x, row.y, row.xMax - x, button), "Close");
            x -= gap;
            int go = -1;
            for (int i = ViewNames.Length - 1; i >= 0; i--)
            {
                if (i == LanesIndex && !LanesAllowed) continue;
                float w = UI.ButtonWidth(ViewNames[i]);
                x -= w + 1;
                if (UI.Button(new Rect(x, row.y, w, button), ViewNames[i], _view == _views[i]) && _view != _views[i]) go = i;
            }
            _view.Header(new Rect(row.x, row.y, x - row.x - Theme.S(12), button));

            float y = inner.y + top;
            if (_notice.Length > 0)
            {
                GUIStyle style = _noticeIsError ? Theme.Bad : Theme.Small;
                float dismiss = UI.ButtonWidth("OK");
                float h = Mathf.Max(button, UI.Height(_notice, style, inner.width - dismiss - Theme.S(30))) + Theme.S(8);
                var bar = new Rect(inner.x, y, inner.width, h);
                Theme.Fill(bar, Theme.Panel);
                float ty = y + Theme.S(12);
                UI.Text(new Rect(bar.x + Theme.S(12), 0, bar.width - dismiss - Theme.S(30), 0), ref ty, _notice, style);
                if (UI.Button(new Rect(bar.xMax - dismiss - Theme.S(4), y + Theme.S(4), dismiss, button), "OK")) _notice = "";
                y += h + Theme.S(8);
            }
            var body = new Rect(inner.x, y, inner.width, inner.yMax - y);
            bool ready = UI.Enabled;
            if (QueryClient.Busy) UI.Enabled = false;
            _view.Draw(body);
            UI.Enabled = ready;
            if (QueryClient.Busy) Loading(body);

            if (close) Close();
            else if (go >= 0) Switch(go);
        }

        private static void Loading(Rect r)
        {
            string text = "Loading. " + QueryClient.Progress;
            float w = Theme.Title.CalcSize(new GUIContent(text)).x + Theme.S(60), h = Theme.S(70);
            var box = new Rect(Mathf.Round(r.center.x - w / 2), Mathf.Round(r.center.y - h / 2), w, h);
            Theme.Fill(r, new Color(0, 0, 0, 0.35f));
            Theme.Box(new Rect(box.x - 1, box.y - 1, box.width + 2, box.height + 2), Theme.Line);
            Theme.Box(box, Theme.Panel);
            GUI.Label(new Rect(box.x + Theme.S(30), box.y, w, h), text, Theme.Title);
        }

        /// <summary>Changes the view. The loaded time, an open event and a picked place come along.</summary>
        private void Switch(int index)
        {
            Playing = false;
            if (_view != null) _view.Leave();
            _view = _views[index];
            _view.Enter();
            // The guided view asks for the time itself.
            if (_loadWhenChosen && index != 1) LoadPreset(DefaultHours);
        }

        private void Pick(Rect window)
        {
            int? picked = _picker.Draw(window);
            Event e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                picked = 0;
                e.Use();
            }
            if (picked == null) return;
            if (picked > 0) LoadPreset(picked.Value);
            else if (_picker.TryRange(out DateTime from, out DateTime to, out bool toIsNow)) Load(from, to, toIsNow, 0);
            else return;
            _picker.IsOpen = false;
        }

        private void DrawToast(Rect window)
        {
            float w = Theme.Badge.CalcSize(new GUIContent(_toast)).x + Theme.S(40), h = Theme.S(44);
            var r = new Rect(Mathf.Round(window.center.x - w / 2), window.y + Theme.S(74), w, h);
            Theme.Box(r, Theme.Text);
            GUI.Label(r, _toast, Theme.Badge);
        }

        // ---- Which view do you want? ----

        private void Chooser(Rect window)
        {
            float pad = Theme.S(48), gap = Theme.S(16), h = Theme.S(330), y = window.center.y - h / 2;
            var r = new Rect(window.x + pad, y, window.width - 2 * pad, h);
            GUI.Label(new Rect(r.x, y - Theme.S(66), r.width - Theme.S(120), Theme.S(50)), "Which view do you want?", Theme.Huge);
            float cw = UI.ButtonWidth("Close");
            bool close = UI.Button(new Rect(r.xMax - cw, y - Theme.S(68), cw, Theme.S(46)), "Close");
            string[] notes =
            {
                "Map and event list next to each other.",
                "Answer a few questions and get to the right event. Good if you are new to this.",
                LanesAllowed ? "Everything on one screen, with a timeline for each player. PC only." : "PC only. It needs a scroll wheel and right-click."
            };
            float w = (r.width - 2 * gap) / 3;
            int go = -1;
            for (int i = 0; i < 3; i++)
            {
                bool allowed = i != LanesIndex || LanesAllowed;
                if (Choice(new Rect(Mathf.Round(r.x + i * (w + gap)), r.y, Mathf.Round(w), h), i, notes[i], allowed)) go = i;
            }
            GUI.Label(new Rect(r.x, r.yMax + Theme.S(16), r.width, Theme.S(26)), "You can change the view at any time, with the buttons at the top.", Theme.BodyMuted);
            if (close) Close();
            else if (go >= 0) Switch(go);
        }

        private static bool Choice(Rect r, int index, string note, bool allowed)
        {
            Color old = GUI.color;
            if (!allowed) GUI.color = new Color(1, 1, 1, 0.45f);
            bool over = allowed && UI.Over(r);
            Theme.Box(r, over ? Theme.Accent : Theme.Line);
            Theme.Box(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), over ? Theme.Raised : Theme.Panel);
            float pad = Theme.S(18);
            var pic = new Rect(r.x + pad, r.y + pad, r.width - 2 * pad, Theme.S(170));
            Theme.Fill(pic, Theme.Field);
            Sketch(pic, index);
            float y = pic.yMax + Theme.S(14);
            GUI.Label(new Rect(pic.x, y, pic.width, Theme.S(32)), ViewNames[index], Theme.Title);
            y += Theme.S(36);
            UI.Text(new Rect(pic.x, y, pic.width, 0), ref y, note, Theme.Small);
            GUI.color = old;
            return allowed && UI.Click(r);
        }

        /// <summary>A rough drawing of each layout.</summary>
        private static void Sketch(Rect r, int index)
        {
            void Part(float x, float y, float w, float h, Color color) =>
                Theme.Fill(new Rect(r.x + r.width * x + Theme.S(3), r.y + r.height * y + Theme.S(3), r.width * w - Theme.S(6), r.height * h - Theme.S(6)), color);
            Color map = Theme.Rgb(0x46604A);
            if (index == 0)
            {
                Part(0, 0, 0.63f, 0.82f, map);
                Part(0.63f, 0, 0.37f, 0.82f, Theme.Line);
                Part(0, 0.82f, 1, 0.18f, Theme.Line);
            }
            else if (index == 1)
            {
                Part(0, 0, 0.6f, 0.24f, Theme.Accent);
                for (int i = 0; i < 4; i++) Part(i % 2 * 0.5f, 0.24f + i / 2 * 0.38f, 0.5f, 0.38f, Theme.Line);
            }
            else
            {
                Part(0, 0, 0.22f, 0.48f, Theme.Line);
                Part(0.22f, 0, 0.54f, 0.48f, map);
                Part(0.76f, 0, 0.24f, 0.48f, Theme.Line);
                Part(0.3f, 0.5f, 0.5f, 0.12f, Theme.Rgb(0x4FC3F7));
                Part(0.08f, 0.62f, 0.46f, 0.12f, Theme.Rgb(0xFFB74D));
                Part(0.4f, 0.74f, 0.5f, 0.12f, Theme.Rgb(0xBA9BFF));
                Part(0.2f, 0.86f, 0.75f, 0.12f, Theme.Rgb(0xF48FB1));
            }
        }
    }
}
