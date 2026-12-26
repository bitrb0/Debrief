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
        private GUIStyle text, small, right, title, button, row;
        private Texture2D white;
        private Vector2 fileScroll, unitScroll, shotScroll;
        private Rect mapWorld; private int unitFilter, listTab;
        private bool scrubbing, setup;
        private readonly List<Rect> covered = new List<Rect>(), coveredNext = new List<Rect>();
        private static readonly string[] unitFilters = { "Air", "Ground", "All" };
        private static readonly Color panelColor = new Color(0.05f, 0.07f, 0.09f, 0.82f), accent = new Color(0.55f, 0.85f, 1f);

        private Vector2 Mouse => new Vector2(Input.mousePosition.x * W / Screen.width, (Screen.height - Input.mousePosition.y) * W / Screen.width);
        private bool MouseOnPanel { get { var m = Mouse; foreach (var r in covered) if (r.Contains(m)) return true; return false; } }

        private void OnGUI()
        {
            if (!picker && !Active) return;
            Styles();
            viewH = W * Screen.height / Screen.width;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / W, Screen.width / W, 1));
            coveredNext.Clear();
            try
            {
                if (picker) DrawPicker();
                else if (panels)
                {
                    if (Film)
                    {
                        // A clean picture: the controls only show while the mouse moves.
                        if (map) DrawMap();
                        if (setup || map || scrubbing || Time.unscaledTime - mouseMovedAt < 2.5f) { DrawModes(); if (setup) DrawSetup(); DrawBar(); }
                    }
                    else
                    {
                        if (labels) DrawLabels();
                        if (map) DrawMap();
                        DrawUnits(); DrawReadout(); DrawLists(); DrawModes(); if (setup) DrawSetup(); DrawBar();
                    }
                    if (message != "") GUI.Label(new Rect(420, 70, 1080, 30), message, title);
                }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { Plugin.Log.LogError("Screen problem: " + e); panels = false; }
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

        // ---- mode, camera and director ----

        private void DrawModes()
        {
            var r = new Rect(W / 2 - 250, 12, 500, 48); Panel(r);
            if (Button(new Rect(r.x + 6, r.y + 6, 130, 36), "Cinematic", Film)) Settings.Cinematic.Value = true;
            if (Button(new Rect(r.x + 142, r.y + 6, 130, 36), "Tactical", !Film)) Settings.Cinematic.Value = false;
            if (Button(new Rect(r.x + 290, r.y + 6, 204, 36), "Camera and director", setup)) setup = !setup;
        }

        private void DrawSetup()
        {
            var r = new Rect(W / 2 - 480, 72, 960, 520); Panel(r);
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
            y += 10; Head("Look (Cinematic only)");
            Slide("Shake", Settings.Shake, 0f, 1f, Percent(Settings.Shake.Value));
            Slide("Motion blur", Settings.MotionBlur, 0f, 1f, Percent(Settings.MotionBlur.Value));
            Slide("Background blur", Settings.Focus, 0f, 1f, Percent(Settings.Focus.Value));
            Slide("Sharpness (costs FPS)", Settings.Sharpness, 1f, 2f, Settings.Sharpness.Value.ToString("0.0") + "x");
            if (Button(new Rect(x, r.yMax - 48, 200, 34), "Reset sliders")) Settings.ResetCamera();

            x = r.x + 500; y = r.y + 16; bool changed = false;
            Head("Director may use these angles");
            int n = 0;
            foreach (var a in Settings.Angles) { changed |= Tick(a.Key.ToString(), a.Value, n % 2 * 215); if (n++ % 2 == 1) y += 38; }
            y += 10; Head("Director shows");
            changed |= Tick("Launches", Settings.Launches, 0); changed |= Tick("Missile rides", Settings.Missiles, 215); y += 38;
            changed |= Tick("Hits", Settings.Kills, 0); changed |= Tick("Flying", Settings.Flying, 215); y += 38;
            changed |= Tick("Only players' fights", Settings.PlayersOnly, 0); Tick("Slow motion on hits", Settings.SlowHits, 215); y += 48;
            float before = Settings.ShotLength.Value;
            Slide("Shot length", Settings.ShotLength, 3f, 25f, Settings.ShotLength.Value.ToString("0") + " s");
            changed |= before != Settings.ShotLength.Value;
            if (changed) Replan();
        }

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
            var area = new Rect(r.x + 24, r.y + 104, r.width - 48, r.height - 190);
            if (files.Count == 0) GUI.Label(area, "No finished recordings yet.", text);
            fileScroll = GUI.BeginScrollView(area, fileScroll, new Rect(0, 0, area.width - 20, files.Count * 58));
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i]; float y = i * 58;
                Fill(new Rect(0, y, area.width - 20, 54), new Color(1, 1, 1, 0.06f));
                GUI.Label(new Rect(12, y + 6, 600, 24), f.Title, text); GUI.Label(new Rect(12, y + 30, 600, 20), f.Detail, small);
                if (f.Map == null) continue;
                if (Button(new Rect(area.width - 270, y + 11, 90, 32), "Watch")) Watch(f);
                if (Button(new Rect(area.width - 170, y + 11, 140, 32), "Tacview file")) Export(f);
            }
            GUI.EndScrollView();
            var wrap = new GUIStyle(text) { wordWrap = true };
            GUI.Label(new Rect(r.x + 24, r.yMax - 74, r.width - 48, 60), message, wrap);
        }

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
            if (Next(playing ? "Pause" : "Play", 78, playing)) TogglePlay();
            if (Next("+10 s", 64)) Jump(time + 10);
            if (Next("Reverse", 82, reverse)) { reverse = !reverse; playing = true; }
            if (Next("Slower", 74)) speed = Mathf.Max(0, speed - 1);
            GUI.Label(new Rect(x + 4, y + 7, 60, 26), speeds[speed].ToString("0.##") + "x", text); x += 58;
            if (Next("Faster", 74)) speed = Mathf.Min(speeds.Length - 1, speed + 1);
            if (Next("Next kill", 92)) NextEvent();
            GUI.Label(new Rect(x + 8, y + 7, 160, 26), Clock(time) + " / " + Clock(rec.Duration), text); x += 150;
            if (Next("Director", 92, director)) director = !director;
            foreach (CameraKind k in Enum.GetValues(typeof(CameraKind))) if (Next(k.ToString(), 64, !director && rig.Kind == k)) Use(k);
            x += 14;
            if (Next("Map", 60, map)) map = !map;
            if (!Film && Next("Labels", 72, labels)) labels = !labels;
            if (!Film && Next("Trails", 72, effects.Trails)) effects.Trails = !effects.Trails;
            if (Next("Hide (H)", 90)) panels = false;
            if (Button(new Rect(W - 124, y, 100, 36), "Exit")) { Close(); GUIUtility.ExitGUI(); }
        }

        // ---- left: units ----

        private bool Wanted(Track k) => unitFilter == 0 ? k.IsFlyer : unitFilter == 1 ? k.Kind == UnitKind.Ship || k.Kind == UnitKind.Vehicle : k.Kind != UnitKind.Building && k.Kind != UnitKind.Other;

        private void DrawUnits()
        {
            var r = new Rect(16, 16, 330, viewH - 150);
            Panel(r);
            unitFilter = GUI.Toolbar(new Rect(r.x + 10, r.y + 10, r.width - 20, 30), unitFilter, unitFilters, button);
            var list = rec.Tracks.Where(k => Wanted(k) && k.ExistsAt(time)).OrderBy(k => !k.AliveAt(time)).ThenBy(k => k.Side).ThenByDescending(k => k.Player != "").ThenBy(k => k.Index).ToList();
            var area = new Rect(r.x + 10, r.y + 50, r.width - 20, r.height - 60);
            unitScroll = GUI.BeginScrollView(area, unitScroll, new Rect(0, 0, area.width - 18, list.Count * 30));
            int from = Mathf.Max(0, (int)(unitScroll.y / 30)), to = Mathf.Min(list.Count, from + (int)(area.height / 30) + 2);
            for (int i = from; i < to; i++)
            {
                var k = list[i]; var at = new Rect(0, i * 30, area.width - 18, 28);
                if (k == rig.Subject) Fill(at, new Color(accent.r, accent.g, accent.b, 0.25f));
                Fill(new Rect(at.x, at.y, 4, at.height), Palette.Of(k.Side));
                var old = GUI.color; if (!k.AliveAt(time)) GUI.color = new Color(1, 1, 1, 0.45f);
                if (GUI.Button(at, k.Label, row)) Follow(k);
                GUI.color = old;
            }
            GUI.EndScrollView();
        }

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
                string result = s.Result == ShotResult.Kill ? "KILL" : s.Result == ShotResult.NearMiss ? "close" : s.Result == ShotResult.Miss ? "miss" : "flying";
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
                if (GUI.Button(at, GUIContent.none, GUIStyle.none)) { Follow(e.Subject); rig.Kind = CameraKind.Orbit; Jump(e.T - 5); playing = true; reverse = false; }
            }
            GUI.EndScrollView();
        }

        // ---- names in the world ----

        private void DrawLabels()
        {
            if (Event.current.type != EventType.Repaint || stage.Camera == null) return;
            var origin = GameBridge.Origin; float k = W / Screen.width;
            foreach (var u in rec.Tracks)
            {
                if (!u.IsFlyer && u.Kind != UnitKind.Missile && u.Kind != UnitKind.Ship || !u.AliveAt(time)) continue;
                var pos = u.At(time).Pos; var s = stage.Camera.WorldToScreenPoint(U.V(pos) + origin);
                if (s.z < 1 || s.x < 0 || s.y < 0 || s.x > Screen.width || s.y > Screen.height) continue;
                if (u.Kind == UnitKind.Missile && s.z > 20000 || u == rig.Subject && s.z < 200) continue;
                float x = s.x * k, y = (Screen.height - s.y) * k; var c = Palette.Of(u.Side); c.a = Mathf.Lerp(1f, 0.45f, s.z / 40000f);
                Fill(new Rect(x - 3, y - 3, 6, 6), c);
                Write(new Rect(x + 9, y - 10, 340, 20), (u.Kind == UnitKind.Missile ? u.TypeLabel : u.Label) + "  " + Range(s.z), small, c);
            }
        }

        // ---- map from above ----

        private void FitMap()
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var k in rec.Tracks)
                if (k.IsFlyer || k.Kind == UnitKind.Ship)
                    for (int i = 0; i < k.Samples.Count; i += 20) { var p = k.Samples[i].Pos; x0 = Mathf.Min(x0, p.X); x1 = Mathf.Max(x1, p.X); z0 = Mathf.Min(z0, p.Z); z1 = Mathf.Max(z1, p.Z); }
            if (x1 < x0) { x0 = z0 = -5000; x1 = z1 = 5000; }
            float side = Mathf.Max(x1 - x0, z1 - z0, 4000f) * 1.1f;
            mapWorld = new Rect((x0 + x1 - side) / 2, (z0 + z1 - side) / 2, side, side);
        }

        private void DrawMap()
        {
            float size = Mathf.Min(900, viewH - 180); var r = new Rect(362 + (W - 376 - 362 - size) / 2, 24, size, size);
            Panel(r);
            Vector2 At(Vec3 p) => new Vector2(r.x + (p.X - mapWorld.x) / mapWorld.width * size, r.yMax - (p.Z - mapWorld.y) / mapWorld.height * size);
            float grid = mapWorld.width > 60000 ? 20000 : mapWorld.width > 15000 ? 5000 : 1000;
            for (float g = Mathf.Ceil(mapWorld.x / grid) * grid; g < mapWorld.xMax; g += grid) Fill(new Rect(At(new Vec3(g, 0, 0)).x, r.y, 1, size), new Color(1, 1, 1, 0.08f));
            for (float g = Mathf.Ceil(mapWorld.y / grid) * grid; g < mapWorld.yMax; g += grid) Fill(new Rect(r.x, At(new Vec3(0, 0, g)).y, size, 1), new Color(1, 1, 1, 0.08f));
            GUI.Label(new Rect(r.x + 10, r.y + 6, 500, 22), "North is up. One square is " + Range(grid) + ". Click a unit to follow it.", small);
            Track nearest = null; float reach = 18f; var ev = Event.current;
            foreach (var k in rec.Tracks)
            {
                if (k.Kind == UnitKind.Building || k.Kind == UnitKind.Other || !k.AliveAt(time)) continue;
                var c = Palette.Of(k.Side); var p = At(k.At(time).Pos);
                if (!r.Contains(p)) continue;
                if (k.IsFlyer && ev.type == EventType.Repaint)
                    for (int i = 1; i <= 30; i++) { float t = time - i * 2f; if (t < k.Start) break; var q = At(k.At(t).Pos); c.a = 0.6f * (1 - i / 31f); if (r.Contains(q)) Fill(new Rect(q.x - 1, q.y - 1, 2, 2), c); }
                c.a = 1; float s = k.IsFlyer ? 9 : k.Kind == UnitKind.Ship ? 8 : k.Kind == UnitKind.Missile ? 3 : 4;
                if (k == rig.Subject) Fill(new Rect(p.x - s / 2 - 3, p.y - s / 2 - 3, s + 6, s + 6), Color.white);
                Fill(new Rect(p.x - s / 2, p.y - s / 2, s, s), c);
                if (k.IsFlyer) Write(new Rect(p.x + 9, p.y - 9, 200, 18), k.Player != "" ? k.Player : k.TypeLabel, small, c);
                float d = Vector2.Distance(p, ev.mousePosition); if (d < reach) { reach = d; nearest = k; }
            }
            if (nearest != null && ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition)) { Follow(nearest); ev.Use(); }
        }
    }

    internal static class TrackExtras
    {
        public static SampleFlags Flags(this Track k, float t) => k.At(t).Flags;
    }
}
