using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Everything drawn on top of the picture: file list, timeline, unit list, readouts, shot list, labels and map.</summary>
    internal sealed partial class Theater
    {
        private const float W = 1920f;
        private float viewH = 1080f;
        private GUIStyle text, small, right, title, button, row, field;
        private Texture2D white;
        private Vector2 fileScroll, unitScroll, shotScroll;
        private int unitFilter, listTab;
        private bool scrubbing, setup; private static readonly Rect setupArea = new Rect(W / 2 - 480, 72, 960, 640);
        private bool lookOpen; private Rect lookArea; private Vector2 lookScroll; private int lookFilter; private readonly List<Track> lookRows = new List<Track>(); private float lookAtRows = -1f;
        private readonly List<Rect> covered = new List<Rect>(), coveredNext = new List<Rect>();
        private static readonly string[] unitFilters = { "All", "Enemies", "Friendly", "Air", "Ground" };
        private static readonly Color panelColor = new Color(0.05f, 0.07f, 0.09f, 0.82f), accent = new Color(0.55f, 0.85f, 1f);

        private Vector2 Mouse => new Vector2(Input.mousePosition.x * W / Screen.width, (Screen.height - Input.mousePosition.y) * W / Screen.width);
        private bool MouseOnPanel { get { var m = Mouse; foreach (var r in covered) if (r.Contains(m)) return true; return false; } }

        private void OnGUI()
        {
            if (!picker && !Active && !Covered) return;
            Styles();
            viewH = W * Screen.height / Screen.width;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / W, Screen.width / W, 1));
            // Reading the mouse and keys does not need a picture, so only do the work for events that matter here.
            var kind = Event.current.type;
            if (kind == EventType.Layout || (kind == EventType.KeyDown || kind == EventType.KeyUp) && !(picker && renaming != null)) return;
            if (Active) watch.Restart();
            coveredNext.Clear();
            try
            {
                if (Covered) DrawCover();
                else if (picker) DrawPicker();
                else if (panels)
                {
                    if (Film)
                    {
                        // A clean picture: the controls only show while the mouse moves.
                        if (map) DrawMap();
                        if (setup || lookOpen || map || following || scrubbing || Time.unscaledTime - mouseMovedAt < 2.5f) { if (following) DrawUnits(); DrawModes(); if (setup) DrawSetup(); if (lookOpen) DrawLook(); DrawZoom(); DrawBar(); }
                    }
                    else
                    {
                        if (labels > 0) DrawLabels();
                        if (map) DrawMap();
                        DrawUnits(); DrawReadout(); DrawLists(); DrawModes(); if (setup) DrawSetup(); if (lookOpen) DrawLook(); DrawZoom(); DrawBar();
                    }
                    if (message != "") GUI.Label(new Rect(420, 70, 1080, 30), message, title);
                }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { Plugin.Log.LogError("Screen problem: " + e); panels = false; }
            if (Active) Spent(4);
            if (Event.current.type == EventType.Repaint) { covered.Clear(); covered.AddRange(coveredNext); }
        }

        private void Styles()
        {
            if (text != null && white != null) return;
            white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; white.SetPixel(0, 0, Color.white); white.Apply();
            text = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0) };
            small = new GUIStyle(text) { fontSize = 14 };
            right = new GUIStyle(text) { alignment = TextAnchor.UpperRight };
            title = new GUIStyle(text) { fontSize = 20, fontStyle = FontStyle.Bold };
            field = new GUIStyle(GUI.skin.textField) { fontSize = 17, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 2, 2) };
            button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            row = new GUIStyle(text) { padding = new RectOffset(8, 4, 4, 4), fontSize = 16 };
        }

        private void Panel(Rect r) { Fill(r, panelColor); coveredNext.Add(r); }
        private void Fill(Rect r, Color c) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old; }
        private void Write(Rect r, string s, GUIStyle style, Color c) { var old = GUI.color; GUI.color = c; GUI.Label(r, s, style); GUI.color = old; }
        private bool Button(Rect r, string s, bool lit = false)
        {
            var old = GUI.backgroundColor; if (lit) GUI.backgroundColor = accent;
            bool hit = GUI.Button(r, s, button); GUI.backgroundColor = old;
            // Otherwise Space would press the last clicked button again.
            if (hit) GUIUtility.keyboardControl = 0;
            return hit;
        }
        private static string Clock(float t) => (int)t / 60 + ":" + ((int)t % 60).ToString("00");
        private static string Speed(float ms) => float.IsNaN(ms) ? "?" : Plugin.Imperial.Value ? (ms * 1.94384f).ToString("0") + " kt" : (ms * 3.6f).ToString("0") + " km/h";
        private static string Height(float m) => float.IsNaN(m) ? "?" : Plugin.Imperial.Value ? (m * 3.28084f).ToString("#,0") + " ft" : m.ToString("#,0") + " m";
        private static string Range(float m) => float.IsNaN(m) ? "?" : Plugin.Imperial.Value ? (m / 1852f).ToString("0.0") + " nm" : m < 1000 ? m.ToString("0") + " m" : (m / 1000).ToString("0.0") + " km";

        /// <summary>For enemies and other things to fly to: nautical miles, and metres when it is close.</summary>
        private static string Far(float m) => m < 500f ? m.ToString("0") + " m" : (m / 1852f).ToString("0.0") + " nm";

        private void DrawCover()
        {
            Fill(new Rect(0, 0, W, viewH), new Color(0.05f, 0.07f, 0.09f, 1f));
            float waited = Time.unscaledTime - launchAt, y = viewH / 2;
            GUI.Label(new Rect(W / 2 - 300, y - 46, 600, 30), launch != null ? "Loading the map for this replay" : "Opening the replay", new GUIStyle(title) { alignment = TextAnchor.UpperCenter });
            string name = launch != null ? launch.Title : loadingRow?.Title ?? "";
            GUI.Label(new Rect(W / 2 - 300, y - 14, 600, 24), name, new GUIStyle(text) { alignment = TextAnchor.UpperCenter });
            // How long it takes is not known, so the light only runs to and fro.
            var bar = new Rect(W / 2 - 200, y + 26, 400, 4); Fill(bar, new Color(1, 1, 1, 0.12f));
            Fill(new Rect(bar.x + (bar.width - 90) * (0.5f - 0.5f * Mathf.Cos(waited * 2.2f)), bar.y, 90, bar.height), accent);
            if (launch != null && waited > PatienceS) GUI.Label(new Rect(W / 2 - 300, y + 50, 600, 24), "This takes unusually long. " + Plugin.OpenKey.Value + " stops waiting.", new GUIStyle(text) { alignment = TextAnchor.UpperCenter });
        }

        /// <summary>A slim slider between the picture and the numbers. Up is closer.</summary>
        private void DrawZoom()
        {
            if (map || setup) return;
            var r = new Rect(Film ? W - 50 : 1498, viewH / 2 - 170, 34, 340); Panel(r);
            float near = Mathf.Log(rig.Closest, 2f), far = Mathf.Log(rig.Widest, 2f), now = Mathf.Log(rig.Zoom, 2f);
            if (Button(new Rect(r.x + 3, r.y + 3, 28, 28), "+")) rig.Zoom /= 1.5f;
            if (Button(new Rect(r.x + 3, r.yMax - 31, 28, 28), "-")) rig.Zoom *= 1.5f;
            var track = new Rect(r.x + 11, r.y + 38, 14, r.height - 76);
            // A mark at the normal view.
            Fill(new Rect(r.x + 4, track.y + 6 + (track.height - 12) * (0f - near) / (far - near), 5, 2), accent);
            float to = GUI.VerticalSlider(track, now, near, far);
            if (Mathf.Abs(to - now) > 0.002f) rig.Zoom = Mathf.Pow(2f, Mathf.Abs(to) < 0.15f ? 0f : to);
        }

        // ---- mode, camera and director ----

        private void DrawModes()
        {
            float wide = Film ? 1442 : 1092; var r = new Rect(Mathf.Max(W / 2 - wide / 2, 424), 12, wide, 48); Panel(r);
            if (Button(new Rect(r.x + 6, r.y + 6, 130, 36), "Cinematic", Film)) Settings.Cinematic.Value = true;
            if (Button(new Rect(r.x + 142, r.y + 6, 130, 36), "Tactical", !Film)) Settings.Cinematic.Value = false;
            if (Button(new Rect(r.x + 290, r.y + 6, 204, 36), "Camera and director", setup)) { setup = !setup; lookOpen = false; }
            var at = new Rect(r.x + 500, r.y + 6, 250, 36); var seen = looking == 1 ? LookedAt : chosen;
            if (Button(at, "Look at: " + (looking == 0 ? "ahead" : (looking == 1 ? "target, " + (seen == null ? "none now" : "") : "") + (seen != null ? seen.TypeLabel : "")), looking > 0 || lookOpen)) { lookOpen = !lookOpen; setup = false; lookAtRows = -1f; }
            lookArea = new Rect(at.x, r.yMax + 4, 420, 560);
            if (Button(new Rect(r.x + 756, r.y + 6, 162, 36), "Ride missiles (B)", !director && Settings.RideMissiles.Value)) Along(Settings.RideMissiles);
            if (Button(new Rect(r.x + 924, r.y + 6, 162, 36), "Follow target (J)", !director && Settings.FollowTarget.Value)) Along(Settings.FollowTarget);
            if (Film && Button(new Rect(r.x + 1092, r.y + 6, 344, 36), "Following: " + (rig.Subject != null ? rig.Subject.Label : "nothing"), following)) following = !following;
        }

        /// <summary>What the chase camera should keep in sight.</summary>
        private void DrawLook()
        {
            var r = lookArea; Panel(r); Fill(r, panelColor);
            if (Button(new Rect(r.x + 10, r.y + 10, 196, 32), "Straight ahead", looking == 0)) { LookAt(0, null); lookOpen = false; return; }
            if (Button(new Rect(r.x + 214, r.y + 10, 196, 32), "Current target (G)", looking == 1)) { LookAt(1, null); lookOpen = false; return; }
            int filter = GUI.Toolbar(new Rect(r.x + 10, r.y + 50, r.width - 20, 30), lookFilter, lookFilters, button);
            if (filter != lookFilter || Time.unscaledTime - lookAtRows > 1f)
            {
                lookFilter = filter; lookAtRows = Time.unscaledTime; lookRows.Clear(); var from = MeasuredFrom;
                lookRows.AddRange(rec.Tracks.Where(k => k != rig.Subject && k.AliveAt(time) && k.Kind != UnitKind.Building && k.Kind != UnitKind.Other && (filter == 0 ? Enemy(k) && k.Kind != UnitKind.Missile : filter == 1 ? k.IsFlyer : filter == 2 ? k.Kind == UnitKind.Missile : filter == 3 ? k.Kind == UnitKind.Ship || k.Kind == UnitKind.Vehicle : true)).OrderBy(k => Vec3.Distance(k.At(time).Pos, from)));
            }
            var area = new Rect(r.x + 10, r.y + 90, r.width - 20, r.height - 100);
            if (lookRows.Count == 0) { GUI.Label(area, "Nothing of this kind right now.", text); return; }
            lookScroll = GUI.BeginScrollView(area, lookScroll, new Rect(0, 0, area.width - 18, lookRows.Count * 30));
            Track pick = null; int first = Mathf.Max(0, (int)(lookScroll.y / 30)), end = Mathf.Min(lookRows.Count, first + (int)(area.height / 30) + 2);
            for (int i = first; i < end; i++)
            {
                var k = lookRows[i]; var at = new Rect(0, i * 30, area.width - 18, 28);
                if (looking == 2 && k == chosen) Fill(at, new Color(accent.r, accent.g, accent.b, 0.25f));
                Fill(new Rect(at.x, at.y, 4, at.height), Palette.Of(k.Side));
                if (GUI.Button(new Rect(at.x, at.y, at.width - 82, at.height), k.Label, row)) pick = k;
                GUI.Label(new Rect(at.xMax - 80, at.y + 4, 76, 22), Miles(k), right);
            }
            GUI.EndScrollView();
            if (pick != null) { LookAt(2, pick); lookOpen = false; }
        }

        private static readonly string[] lookFilters = { "Enemies", "Air", "Missiles", "Ground", "All" };

        /// <summary>Distances in the lists are from the followed unit, or from the camera when that flies free.</summary>
        private Vec3 MeasuredFrom => rig.Kind != CameraKind.Free && rig.Subject != null && rig.Subject.Samples.Count > 0 ? rig.Subject.At(time).Pos : U.V(rig.Position);
        private string Miles(Track k) => k == rig.Subject && rig.Kind != CameraKind.Free || !k.ExistsAt(time) ? "" : (Vec3.Distance(k.At(time).Pos, MeasuredFrom) / 1852f).ToString("0.0") + " nm";

        private void DrawSetup()
        {
            var r = setupArea; Panel(r);
            // Mostly solid, so that the numbers stay readable over a bright sky.
            Fill(r, panelColor);
            float x = r.x + 24, y = r.y + 16;
            void Head(string s) { GUI.Label(new Rect(x, y, 420, 28), s, title); y += 36; }
            void Slide(string name, BepInEx.Configuration.ConfigEntry<float> e, float from, float to, string shown)
            {
                GUI.Label(new Rect(x, y, 170, 24), name, text);
                float v = GUI.HorizontalSlider(new Rect(x + 175, y + 6, 180, 20), e.Value, from, to);
                if (Mathf.Abs(v - e.Value) > (to - from) * 0.001f) e.Value = v;
                GUI.Label(new Rect(x + 366, y, 80, 24), shown, text); y += 34;
            }
            bool Tick(string name, BepInEx.Configuration.ConfigEntry<bool> e, float dx)
            {
                if (!Button(new Rect(x + dx, y, 205, 32), (e.Value ? "\u2713  " : "      ") + name, e.Value)) return false;
                e.Value = !e.Value; return true;
            }
            string Percent(float v) => (v * 100f).ToString("0") + "%";

            Head("Camera");
            Slide("Distance", Settings.Distance, 0.4f, 4f, Settings.Distance.Value.ToString("0.0") + "x");
            Slide("Height", Settings.Height, -1f, 1f, Settings.Height.Value.ToString("+0.0;-0.0;0"));
            Slide("Turn around", Settings.Side, -180f, 180f, Settings.Side.Value.ToString("0") + "\u00b0");
            Slide("Field of view", Settings.Lens, 12f, 100f, Settings.Lens.Value.ToString("0") + "\u00b0");
            Slide("Follow delay", Settings.Delay, 0f, 1.5f, Settings.Delay.Value.ToString("0.0") + " s");
            GUI.Label(new Rect(x, y + 4, 170, 24), "Chase camera", text);
            for (int i = 0; i < 3; i++) if (Button(new Rect(x + 130 + i * 106, y, 102, 30), chaseNames[i], (int)Settings.Chase.Value == i)) { Settings.Chase.Value = (ChaseStyle)i; rig.ResetView(); }
            y += 38;
            y += 10; Head("Look (Cinematic only)");
            Slide("Shake", Settings.Shake, 0f, 1f, Percent(Settings.Shake.Value));
            Slide("Motion blur", Settings.MotionBlur, 0f, 1f, Percent(Settings.MotionBlur.Value));
            Slide("Background blur", Settings.Focus, 0f, 1f, Percent(Settings.Focus.Value));
            Slide("Far detail (costs FPS)", Settings.Detail, 1f, 4f, Settings.Detail.Value.ToString("0.0") + "x");
            Slide("Engine glow", Settings.EngineGlow, 0f, 1.5f, Percent(Settings.EngineGlow.Value));
            Slide("Sound volume", Settings.Volume, 0f, 1f, Percent(Settings.Volume.Value));
            Slide("Trail width (Tactical)", Settings.TrailWidth, 0.3f, 4f, Settings.TrailWidth.Value.ToString("0.0") + "x");
            if (Button(new Rect(x, r.yMax - 48, 200, 34), "Reset sliders")) Settings.ResetCamera();

            x = r.x + 500; y = r.y + 16; bool changed = false;
            Head("Director may use these angles");
            int n = 0;
            foreach (var a in Settings.Angles) { changed |= Tick(a.Key.ToString(), a.Value, n % 2 * 215); if (n++ % 2 == 1) y += 38; }
            if (n % 2 == 1) y += 38;
            y += 10; Head("Director shows");
            changed |= Tick("Launches", Settings.Launches, 0); changed |= Tick("Missile rides", Settings.Missiles, 215); y += 38;
            changed |= Tick("Hits", Settings.Kills, 0); changed |= Tick("Flying", Settings.Flying, 215); y += 38;
            changed |= Tick("Only players' fights", Settings.PlayersOnly, 0); Tick("Slow motion on hits", Settings.SlowHits, 215); y += 48;
            float before = Settings.ShotLength.Value;
            Slide("Shot length", Settings.ShotLength, 3f, 25f, Settings.ShotLength.Value.ToString("0") + " s");
            changed |= before != Settings.ShotLength.Value;
            if (changed) Replan();
        }

        private static readonly string[] chaseNames = { "With aircraft", "Level", "Unlocked" };

        // ---- file list ----

        private void DrawPicker()
        {
            var r = new Rect(W / 2 - 480, viewH / 2 - 340, 960, 680);
            Panel(r);
            GUI.Label(new Rect(r.x + 24, r.y + 18, 500, 30), "Debrief replays", title);
            if (Button(new Rect(r.xMax - 104, r.y + 16, 80, 32), "Close")) { picker = false; GameBridge.RefreshCursor(); return; }
            string state = !GameBridge.CanRecord ? "Recording is unavailable: this game version hides something Debrief needs. See BepInEx/LogOutput.log."
                : Recorder.Recording ? "Recording now: " + Clock(Recorder.Clock) + ", " + Recorder.UnitCount + " units" : "Not recording. It starts by itself when a mission does.";
            GUI.Label(new Rect(r.x + 24, r.y + 56, 700, 26), state, text);
            if (Recorder.Recording && Button(new Rect(r.xMax - 254, r.y + 56, 230, 32), "Watch this match so far")) WatchCurrent();
            if (launched && Button(new Rect(r.xMax - 254, r.y + 56, 230, 32), "Back to main menu")) { ToMenu(); return; }
            var area = new Rect(r.x + 24, r.y + 104, r.width - 48, r.height - 190);
            if (files.Count == 0) GUI.Label(area, "No finished recordings yet.", text);
            float wide = area.width - 20;
            fileScroll = GUI.BeginScrollView(area, fileScroll, new Rect(0, 0, wide, shelfHeight));
            string toggle = null; FileRow flip = null, named = null; float y = 0;
            foreach (var l in shelf)
            {
                float high = l.File != null ? 58 : 40; var at = new Rect(l.Indent, y, wide - l.Indent, high - 4); y += high;
                if (at.yMax < fileScroll.y || at.y > fileScroll.y + area.height) continue;
                if (l.File == null)
                {
                    Fill(at, l.Indent == 0 ? new Color(accent.r, accent.g, accent.b, 0.16f) : new Color(1, 1, 1, 0.1f));
                    if (GUI.Button(at, (openGroups.Contains(l.Key) ? "-   " : "+   ") + l.Text, l.Indent == 0 ? title : row)) toggle = l.Key;
                    continue;
                }
                var f = l.File;
                Fill(at, new Color(1, 1, 1, 0.06f));
                // The lock is a checkbox: ticked recordings are never deleted.
                if (Button(new Rect(at.x + 8, at.y + 11, 84, 32), (f.Saved ? "\u2713  " : "      ") + "Lock", f.Saved)) flip = f;
                if (renaming == f)
                {
                    var ev = Event.current;
                    if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); named = f; }
                    else if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); renaming = null; continue; }
                    GUI.SetNextControlName("Debrief name");
                    newName = GUI.TextField(new Rect(at.x + 104, at.y + 11, at.width - 320, 32), newName, 60, field);
                    if (focusName) { GUI.FocusControl("Debrief name"); if (ev.type == EventType.Repaint) focusName = false; }
                    if (Button(new Rect(at.xMax - 206, at.y + 11, 96, 32), "Save name")) named = f;
                    if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Cancel")) renaming = null;
                    continue;
                }
                GUI.Label(new Rect(at.x + 104, at.y + 6, at.width - 450, 24), l.Text, text); GUI.Label(new Rect(at.x + 104, at.y + 30, at.width - 450, 20), f.Detail, small);
                if (doomed == f)
                {
                    GUI.Label(new Rect(at.xMax - 390, at.y + 16, 180, 24), "Delete it for good?", text);
                    if (Button(new Rect(at.xMax - 196, at.y + 11, 90, 32), "Delete")) { doomed = null; GUI.EndScrollView(); Delete(f); return; }
                    if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Keep")) doomed = null;
                    continue;
                }
                if (!f.Saved && Button(new Rect(at.xMax - 86, at.y + 11, 78, 32), "Delete")) doomed = f;
                if (Button(new Rect(at.xMax - 170, at.y + 11, 80, 32), "Rename")) { renaming = f; newName = NameOf(f); focusName = true; doomed = null; }
                if (f.Map == null) continue;
                if (Button(new Rect(at.xMax - 336, at.y + 11, 78, 32), "Watch")) Watch(f);
                if (Button(new Rect(at.xMax - 254, at.y + 11, 80, 32), "Tacview")) Export(f);
            }
            GUI.EndScrollView();
            if (flip != null) { Lock(flip); return; }
            if (named != null) { Rename(named, newName); return; }
            if (toggle != null) { if (!openGroups.Remove(toggle)) openGroups.Add(toggle); Arrange(); }
            var wrap = new GUIStyle(text) { wordWrap = true };
            GUI.Label(new Rect(r.x + 24, r.yMax - 76, r.width - 340, 66), message, wrap);
            int days = Settings.KeepDays.Value;
            if (Button(new Rect(r.xMax - 304, r.yMax - 48, 280, 32), days > 0 ? "Delete unlocked after: " + days + " days" : "Delete unlocked after: never")) { Settings.KeepDays.Value = keepChoices[(Array.IndexOf(keepChoices, days) + 1) % keepChoices.Length]; ListFiles(); }
        }

        // Days, sessions within a day, and the recordings of a session, each foldable.
        private struct Shelved { public string Key, Text; public float Indent; public FileRow File; }
        private readonly List<Shelved> shelf = new List<Shelved>(); private float shelfHeight;
        private readonly HashSet<string> openGroups = new HashSet<string>(); private bool everArranged;
        private FileRow doomed;

        private void Arrange()
        {
            shelf.Clear();
            var english = System.Globalization.CultureInfo.InvariantCulture;
            var saved = files.Where(f => f.Saved).ToList();
            if (saved.Count > 0)
            {
                shelf.Add(new Shelved { Key = "saved", Text = "Saved Recordings   (" + saved.Count + ")" });
                if (openGroups.Contains("saved")) foreach (var f in saved) shelf.Add(new Shelved { File = f, Text = NameOf(f) + "   " + f.From.ToString("d MMM yyyy, HH:mm", english), Indent = 20 });
            }
            foreach (var day in files.Where(f => !f.Saved).GroupBy(f => f.From.Date))
            {
                string key = day.Key.ToString("yyyy-MM-dd"); int age = (DateTime.Today - day.Key).Days, count = day.Count();
                if (!everArranged) { everArranged = true; openGroups.Add(key); }
                shelf.Add(new Shelved { Key = key, Text = (age == 0 ? "Today, " : age == 1 ? "Yesterday, " : "") + day.Key.ToString("dddd d MMMM yyyy", english) + "   (" + count + ")" });
                if (!openGroups.Contains(key)) continue;
                // The same mission again within half an hour counts as one session.
                var sessions = new List<List<FileRow>>();
                foreach (var f in day)
                {
                    var last = sessions.Count > 0 ? sessions[sessions.Count - 1] : null; var next = last?[last.Count - 1];
                    if (next != null && next.Mission == f.Mission && next.Map == f.Map && (next.From - f.To).TotalMinutes < 30) last.Add(f); else sessions.Add(new List<FileRow> { f });
                }
                foreach (var s in sessions)
                {
                    if (s.Count == 1) { shelf.Add(new Shelved { File = s[0], Text = NameOf(s[0]) + "   " + Hours(s[0].From, s[0].To), Indent = 20 }); continue; }
                    string own = s[s.Count - 1].Path;
                    shelf.Add(new Shelved { Key = own, Text = (s[0].Mission != "" ? s[0].Mission : NameOf(s[0])) + "   " + Hours(s[s.Count - 1].From, s[0].To) + "   (" + s.Count + " recordings)", Indent = 20 });
                    if (openGroups.Contains(own)) foreach (var f in s) shelf.Add(new Shelved { File = f, Text = NameOf(f) + "   " + Hours(f.From, f.To), Indent = 44 });
                }
            }
            shelfHeight = shelf.Sum(l => l.File != null ? 58f : 40f);
        }

        private static string Hours(DateTime from, DateTime to) => from.ToString("HH:mm") + " to " + to.ToString("HH:mm");

        // ---- bottom bar ----

        private void DrawBar()
        {
            var bar = new Rect(0, viewH - 112, W, 112);
            Panel(bar);
            var line = new Rect(24, bar.y + 18, W - 48, 18);
            Fill(line, new Color(1, 1, 1, 0.12f));
            Fill(new Rect(line.x, line.y, line.width * time / rec.Duration, line.height), new Color(accent.r, accent.g, accent.b, 0.35f));
            foreach (var e in analysis.Events)
            {
                if (e.Kind == EventKind.Launch) Fill(new Rect(line.x + line.width * e.T / rec.Duration, line.y + 11, 1.5f, 7), new Color(1, 0.85f, 0.4f, 0.8f));
                else if (e.Subject.IsFlyer) Fill(new Rect(line.x + line.width * e.T / rec.Duration - 1.5f, line.y - 5, 3, 23), Palette.Of(e.Subject.Side));
            }
            Fill(new Rect(line.x + line.width * time / rec.Duration - 1.5f, line.y - 6, 3, 30), Color.white);
            var grab = new Rect(line.x, line.y - 10, line.width, 38); var ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0 && grab.Contains(ev.mousePosition)) { scrubbing = true; ev.Use(); }
            if (scrubbing) { Jump((Mouse.x - line.x) / line.width * rec.Duration); if (!Input.GetMouseButton(0)) scrubbing = false; }
            else if (grab.Contains(ev.mousePosition))
            {
                float at = (ev.mousePosition.x - line.x) / line.width * rec.Duration, reach = rec.Duration * 6f / line.width;
                var near = analysis.Events.Where(e => Mathf.Abs(e.T - at) < reach && (e.Kind == EventKind.Launch || e.Subject.IsFlyer)).OrderBy(e => e.Kind == EventKind.Launch).ThenBy(e => Mathf.Abs(e.T - at)).FirstOrDefault();
                string tip = Clock(at) + (near != null ? "   " + near.Text : ""); float w = text.CalcSize(new GUIContent(tip)).x + 20;
                var box = new Rect(Mathf.Clamp(ev.mousePosition.x - w / 2, 8, W - w - 8), bar.y - 36, w, 30);
                Fill(box, panelColor); GUI.Label(new Rect(box.x + 10, box.y + 4, w, 24), tip, text);
            }

            float x = 24, y = bar.y + 56;
            bool Next(string s, float w, bool lit = false) { bool hit = Button(new Rect(x, y, w, 36), s, lit); x += w + 6; return hit; }
            if (Next("-10 s", 64)) Jump(time - 10);
            void Step(string s, int way)
            {
                if (GUI.RepeatButton(new Rect(x, y, 44, 36), s, button)) { heldWay = way; heldOn = Time.frameCount; GUIUtility.keyboardControl = 0; }
                x += 50;
            }
            Step("|<", -1);
            if (Next(playing ? "Pause" : "Play", 78, playing)) TogglePlay();
            Step(">|", 1);
            if (Next("+10 s", 64)) Jump(time + 10);
            if (Next("Reverse", 82, reverse)) { reverse = !reverse; playing = true; }
            if (Next("Slower", 74)) speed = Mathf.Max(0, speed - 1);
            GUI.Label(new Rect(x + 4, y + 7, 60, 26), speeds[speed].ToString("0.##") + "x", text); x += 58;
            if (Next("Faster", 74)) speed = Mathf.Min(speeds.Length - 1, speed + 1);
            if (Next("Next kill", 92)) NextEvent();
            GUI.Label(new Rect(x + 8, y + 7, 160, 26), Clock(time) + (playing ? "" : (Mathf.Floor(time % 1f * 100f) / 100f).ToString(".00", System.Globalization.CultureInfo.InvariantCulture)) + " / " + Clock(rec.Duration), text); x += 150;
            if (Next("Director", 92, director)) director = !director;
            foreach (CameraKind k in Enum.GetValues(typeof(CameraKind))) if (Next(k.ToString(), 64, !director && rig.Kind == k)) Use(k);
            x += 14;
            if (Next("Map", 60, map)) map = !map;
            if (!Film && Next(labels == 0 ? "Labels: off" : labels == 1 ? "Labels: air" : "Labels: all", 112, labels > 0)) labels = (labels + 2) % 3;
            if (!Film && Next("Trails", 72, effects.Trails)) effects.Trails = !effects.Trails;
            if (Next("Hide (H)", 90)) panels = false;
            if (Button(new Rect(W - 124, y, 100, 36), "Exit")) { Leave(); GUIUtility.ExitGUI(); }
        }

        // ---- left: units ----

        private bool Wanted(Track k)
        {
            if (k.Kind == UnitKind.Building || k.Kind == UnitKind.Other) return false;
            switch (unitFilter)
            {
                case 1: return Enemy(k);
                case 2: return !Enemy(k);
                case 3: return k.IsFlyer;
                case 4: return k.Kind == UnitKind.Ship || k.Kind == UnitKind.Vehicle;
                default: return true;
            }
        }

        private void DrawUnits()
        {
            var r = new Rect(16, 16, 400, viewH - 150);
            Panel(r);
            unitFilter = GUI.Toolbar(new Rect(r.x + 10, r.y + 10, r.width - 20, 30), unitFilter, unitFilters, button);
            if (Time.unscaledTime - rowsAt > 1f || rowsFor != unitFilter) ListRows();
            var area = new Rect(r.x + 10, r.y + 50, r.width - 20, r.height - 60);
            unitScroll = GUI.BeginScrollView(area, unitScroll, new Rect(0, 0, area.width - 18, rows.Count * 30));
            int from = Mathf.Max(0, (int)(unitScroll.y / 30)), to = Mathf.Min(rows.Count, from + (int)(area.height / 30) + 2);
            Track open = null, pick = null;
            for (int i = from; i < to; i++)
            {
                var (k, shot, shots) = rows[i]; float indent = shot != null ? 24 : 0; var at = new Rect(indent, i * 30, area.width - 18 - indent, 28);
                if (k == rig.Subject) Fill(at, new Color(accent.r, accent.g, accent.b, 0.25f));
                Fill(new Rect(at.x, at.y, 4, at.height), Palette.Of(k.Side));
                // Missiles this aircraft fired fold out below it.
                if (shots > 0 && Button(new Rect(at.xMax - 134, at.y + 1, 56, 26), (opened.Contains(k) ? "-  " : "+  ") + shots, opened.Contains(k))) open = k;
                var name = shots > 0 ? new Rect(at.x, at.y, at.width - 138, at.height) : new Rect(at.x, at.y, at.width - 78, at.height);
                var old = GUI.color; if (!k.AliveAt(time)) GUI.color = new Color(1, 1, 1, 0.5f);
                if (GUI.Button(name, shot != null ? Clock(shot.Launch) + "  " + k.TypeLabel + "  " + ResultOf(shot) : k.Label, row)) pick = k;
                GUI.Label(new Rect(at.xMax - 76, at.y + 5, 74, 22), Miles(k), right);
                GUI.color = old;
            }
            GUI.EndScrollView();
            if (open != null) { if (!opened.Remove(open)) opened.Add(open); rowsAt = -1f; }
            if (pick == null) return;
            Follow(pick);
            // A missile that is not in the air right now is shown from its launch.
            if (pick.Kind == UnitKind.Missile && !pick.ExistsAt(time)) { rig.Kind = CameraKind.Chase; Jump(pick.Start); playing = true; reverse = false; }
        }

        private readonly List<(Track, Shot, int)> rows = new List<(Track, Shot, int)>();
        private readonly HashSet<Track> opened = new HashSet<Track>();
        private float rowsAt = -1f; private int rowsFor;

        private void ListRows()
        {
            rowsAt = Time.unscaledTime; rowsFor = unitFilter; rows.Clear(); var here = MeasuredFrom;
            var fired = analysis.Shots.Where(s => s.Shooter != null).ToLookup(s => s.Shooter);
            foreach (var k in rec.Tracks.Where(k => Wanted(k) && k.ExistsAt(time) && !(k.Kind == UnitKind.Missile && k.Owner >= 0))
                         .OrderBy(k => k != (anchor ?? rig.Subject)).ThenBy(k => !k.AliveAt(time)).ThenBy(k => !k.IsFlyer).ThenBy(k => Vec3.Distance(k.At(time).Pos, here)))
            {
                int n = fired[k].Count();
                rows.Add((k, null, n));
                if (n > 0 && opened.Contains(k)) foreach (var s in fired[k].OrderBy(s => s.Launch)) rows.Add((s.Weapon, s, 0));
            }
        }

        private static string ResultOf(Shot s) => s.Result == ShotResult.Kill ? "KILL" : s.Result == ShotResult.NearMiss ? "close" : s.Result == ShotResult.Miss ? "miss" : "flying";

        // ---- right: numbers for the followed unit ----

        private void DrawReadout()
        {
            var k = rig.Subject;
            if (k == null) return;
            var r = new Rect(W - 376, 16, 360, 300);
            Panel(r);
            Write(new Rect(r.x + 14, r.y + 10, r.width - 28, 28), k.Label, title, Palette.Of(k.Side));
            if (!k.ExistsAt(time)) { GUI.Label(new Rect(r.x + 14, r.y + 44, 330, 26), time < k.Start ? "Not here yet" : "Gone", text); return; }
            var p = k.At(time); p.Rot.ToAttitude(out float pitch, out float roll, out float heading);
            float y = r.y + 46;
            void Line(string name, string value) { GUI.Label(new Rect(r.x + 14, y, 180, 24), name, text); GUI.Label(new Rect(r.x + 150, y, r.width - 164, 24), value, right); y += 25; }
            Line("Speed", Speed(p.Vel.Length));
            Line("Altitude", Height(p.Pos.Y));
            Line("Climb", (p.Vel.Y >= 0 ? "+" : "") + p.Vel.Y.ToString("0") + " m/s");
            Line("Heading", heading.ToString("000") + "\u00b0");
            Line("Pitch / roll", pitch.ToString("0") + "\u00b0 / " + roll.ToString("0") + "\u00b0");
            if (k.IsFlyer) Line("Load (estimate)", k.LoadFactor(time).ToString("0.0") + " G");
            if (k.Flags(time).HasFlag(SampleFlags.GearDown)) Line("Gear", "down");
            var foe = k.Kind == UnitKind.Missile && k.Target >= 0 ? rec.Tracks[k.Target] : NearestFoe(k, p.Pos);
            if (foe == null || !foe.ExistsAt(time)) return;
            var q = foe.At(time); Vec3 between = q.Pos - p.Pos;
            Write(new Rect(r.x + 14, y, r.width - 28, 24), (k.Kind == UnitKind.Missile ? "Target: " : "Nearest enemy: ") + foe.Label, small, Palette.Of(foe.Side)); y += 22;
            Line("Range / closing", Range(between.Length) + " / " + Speed(-Vec3.Dot(q.Vel - p.Vel, between.Normalized)));
        }

        private Track NearestFoe(Track me, Vec3 from)
        {
            Track best = null; float bestD = float.MaxValue;
            foreach (var k in rec.Tracks)
            {
                if (!k.IsFlyer || k.Side == me.Side || k.Side == "" || !k.AliveAt(time)) continue;
                float d = Vec3.Distance(k.At(time).Pos, from);
                if (d < bestD) { bestD = d; best = k; }
            }
            return best;
        }

        // ---- right: shots and kills ----

        private void DrawLists()
        {
            var r = new Rect(W - 376, 326, 360, viewH - 326 - 134);
            Panel(r);
            listTab = GUI.Toolbar(new Rect(r.x + 10, r.y + 10, r.width - 20, 30), listTab, new[] { "Shots", "Kills" }, button);
            var area = new Rect(r.x + 10, r.y + 48, r.width - 20, r.height - 58);
            if (listTab == 0) DrawShots(area); else DrawKills(area);
        }

        private void DrawShots(Rect area)
        {
            var shots = analysis.Shots;
            if (shots.Count == 0) { GUI.Label(area, "No missiles or bombs in this recording.", text); return; }
            shotScroll = GUI.BeginScrollView(area, shotScroll, new Rect(0, 0, area.width - 18, shots.Count * 76));
            int from = Mathf.Max(0, (int)(shotScroll.y / 76)), to = Mathf.Min(shots.Count, from + (int)(area.height / 76) + 2);
            for (int i = from; i < to; i++)
            {
                var s = shots[i]; var at = new Rect(0, i * 76, area.width - 18, 72);
                Fill(at, new Color(1, 1, 1, time >= s.Launch && time <= s.End ? 0.16f : 0.05f));
                Write(new Rect(8, at.y + 4, at.width - 100, 22), Clock(s.Launch) + "  " + s.Weapon.TypeLabel, text, Palette.Of(s.Weapon.Side != "" ? s.Weapon.Side : s.Shooter?.Side));
                string result = ResultOf(s);
                Write(new Rect(at.width - 90, at.y + 4, 82, 22), result, right, s.Result == ShotResult.Kill ? new Color(1f, 0.6f, 0.4f) : Color.white);
                GUI.Label(new Rect(8, at.y + 26, at.width - 16, 20), (s.Shooter?.Label ?? "?") + "  >  " + (s.Target?.Label ?? "no target"), small);
                GUI.Label(new Rect(8, at.y + 47, at.width - 16, 20), "Range " + Range(s.RangeAtLaunch) + "   from " + Height(s.ShooterAltitude) + "   closest " + Range(s.ClosestApproach), small);
                if (GUI.Button(at, GUIContent.none, GUIStyle.none)) { Follow(s.Weapon); rig.Kind = CameraKind.Chase; Jump(s.Launch); playing = true; reverse = false; }
            }
            GUI.EndScrollView();
        }

        private void DrawKills(Rect area)
        {
            var list = analysis.Events.Where(e => e.Kind != EventKind.Launch).ToList();
            if (list.Count == 0) { GUI.Label(area, "Nothing was destroyed.", text); return; }
            var wrap = new GUIStyle(small) { wordWrap = true };
            shotScroll = GUI.BeginScrollView(area, shotScroll, new Rect(0, 0, area.width - 18, list.Count * 50));
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i]; var at = new Rect(0, i * 50, area.width - 18, 46);
                if (at.yMax < shotScroll.y || at.y > shotScroll.y + area.height) continue;
                Fill(at, new Color(1, 1, 1, 0.05f)); Fill(new Rect(at.x, at.y, 4, at.height), Palette.Of(e.Subject.Side));
                GUI.Label(new Rect(10, at.y + 4, at.width - 14, 40), Clock(e.T) + "  " + e.Text, wrap);
                if (GUI.Button(at, GUIContent.none, GUIStyle.none)) { Follow(e.Subject); rig.Kind = CameraKind.Chase; Jump(e.T - 5); playing = true; reverse = false; }
            }
            GUI.EndScrollView();
        }

        // ---- names in the world ----

        private void DrawLabels()
        {
            if (Event.current.type != EventType.Repaint || stage.Camera == null) return;
            var origin = GameBridge.Origin; float k = W / Screen.width;
            onGround.Clear();
            foreach (var u in rec.Tracks)
            {
                bool vehicle = u.Kind == UnitKind.Vehicle;
                if (!u.IsFlyer && u.Kind != UnitKind.Missile && (labels < 2 || !vehicle && u.Kind != UnitKind.Ship) || !u.AliveAt(time)) continue;
                var pos = u.At(time).Pos; var s = stage.Camera.WorldToScreenPoint(U.V(pos) + origin);
                if (s.z < 1 || s.x < 0 || s.y < 0 || s.x > Screen.width || s.y > Screen.height) continue;
                if (vehicle) { if (s.z < 25000f) onGround.Add(new KeyValuePair<float, (Track, Vector3)>(s.z, (u, s))); continue; }
                if (u.Kind == UnitKind.Missile && s.z > 20000 || u == rig.Subject && s.z < 200) continue;
                Label(u, s, k, true);
            }
            // The closest vehicles get their names, the rest of a big convoy only a dot.
            onGround.Sort((a, b) => a.Key.CompareTo(b.Key)); taken.Clear();
            for (int i = 0; i < onGround.Count && i < 150; i++)
            {
                var (u, s) = onGround[i].Value; var at = new Vector2(s.x * k, s.y * k);
                bool room = taken.Count < 40 && !taken.Exists(o => Mathf.Abs(o.x - at.x) < 170f && Mathf.Abs(o.y - at.y) < 17f);
                if (room) taken.Add(at);
                Label(u, s, k, room);
            }
        }

        private readonly List<KeyValuePair<float, (Track, Vector3)>> onGround = new List<KeyValuePair<float, (Track, Vector3)>>(); private readonly List<Vector2> taken = new List<Vector2>();

        private void Label(Track u, Vector3 s, float k, bool named)
        {
            float x = s.x * k, y = (Screen.height - s.y) * k; var c = Palette.Of(u.Side); c.a = Mathf.Lerp(1f, 0.45f, s.z / 40000f);
            Fill(new Rect(x - 3, y - 3, 6, 6), c);
            if (named) Write(new Rect(x + 9, y - 10, 340, 20), (u.Kind == UnitKind.Missile ? u.TypeLabel : u.Label) + "  " + Far(s.z), small, c);
        }
    }

    internal static class TrackExtras
    {
        public static SampleFlags Flags(this Track k, float t) => k.At(t).Flags;
    }
}
