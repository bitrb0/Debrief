using System;
using System.Collections.Generic;
using System.IO;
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
        private static GUIStyle text => Skin.Text; private static GUIStyle small => Skin.Small; private static GUIStyle right => Skin.Right; private static GUIStyle title => Skin.Title;
        private Vector2 fileScroll, unitScroll, shotScroll;
        private int unitFilter, listTab;
        private bool scrubbing, setup; private static readonly Rect setupArea = new Rect(W / 2 - 480, 76, 960, 788);
        private bool lookOpen; private Rect lookArea; private Vector2 lookScroll; private int lookFilter; private readonly List<Track> lookRows = new List<Track>(); private float lookAtRows = -1f;
        private readonly List<Rect> covered = new List<Rect>(), coveredNext = new List<Rect>();
        private static readonly string[] unitFilters = { "All", "Enemies", "Friendly", "Air", "Ground" };
        private static Color accent => Skin.Accent;

        private Vector2 Mouse => new Vector2(Input.mousePosition.x * W / Screen.width, (Screen.height - Input.mousePosition.y) * W / Screen.width);
        private bool MouseOnPanel { get { var m = Mouse; foreach (var r in covered) if (r.Contains(m)) return true; return false; } }

        /// <summary>Whether the controls and the cursor show. In a clean picture both are only there while they are used.</summary>
        private bool Stirred => panels && (!Film || Typing || setup || lookOpen || skyOpen || map || following || scrubbing || stripping || ends != 0 || hauled >= 0 || editing && !(rolling && playing) || Finished) || Active && !begun || Pulse.Now - mouseMovedAt < 2.5f || PaceFresh;

        private void OnGUI()
        {
            bool menu = !picker && !Active && !Covered && AtMenu, noted = !Active && !Covered && Pulse.Now - markedAt < 2.5f;
            if (!picker && !Active && !Covered && !menu && !noted) return;
            if (!Skin.Ready) Skin.Make();
            viewH = W * Screen.height / Screen.width;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / W, Screen.width / W, 1));
            // Reading the mouse and keys does not need a picture, so only do the work for events that matter here.
            var kind = Event.current.type;
            if (kind == EventType.Layout || (kind == EventType.KeyDown || kind == EventType.KeyUp) && !(picker && (renaming != null || editRenaming != null || Rendering) || Active && Typing)) return;
            if (Active) watch.Restart(); if (Active && Painting && run == null && !Covered) Develops();
            coveredNext.Clear(); var skin = GUI.skin; GUI.skin = Skin.Own;
            try
            {
                if (Active && run != null) { if (run.Step == Phase.Sound && run.Glass) DrawHud(); Glaze(); DrawRun(); return; }
                if (Active && !picker && !photographing) DrawHud();
                if (noted) { float wide = text.CalcSize(new GUIContent(marked)).x + 60; var r = new Rect(W / 2 - wide / 2, viewH * 0.16f, wide, 34); Shape(r, Skin.Panel); Sign(new Rect(r.x + 14, r.y + 9, 16, 16), "flag", 16, Skin.Accent); Write(new Rect(r.x + 40, r.y + 6, wide - 44, 24), marked, text, Color.white); }
                if (menu) DrawMenuButton(); else if (Covered) DrawCover();
                else if (picker) DrawPicker();
                else if (Rendering) { var r = RenderArea; Panel(r, true); DrawRenderSetup(r); }
                else if (panels && Active)
                {
                    if (Film)
                    {
                        // A clean picture: the controls only show while the mouse moves.
                        if (map && !Viewing) DrawMap();
                        if (Viewing) { if (Stirred || Finished) { DrawEnd(); DrawStrip(); } }
                        else if (Stirred) { if (following) DrawUnits(); DrawModes(); DrawMounts(); if (setup) DrawSetup(); if (lookOpen) DrawLook(); DrawZoom(); DrawBar(); DrawDock(); if (skyOpen) DrawSky(); }
                    }
                    else
                    {
                        if (labels > 0) DrawLabels();
                        if (map) DrawMap();
                        DrawUnits(); DrawReadout(); DrawLists(); DrawModes(); DrawTacticText(); if (setup) DrawSetup(); if (lookOpen) DrawLook(); DrawZoom(); DrawBar(); if (skyOpen) DrawSky();
                    }
                    if (message != "")
                    {
                        float wide = text.CalcSize(new GUIContent(message)).x + 32; var note = new Rect(W / 2 - wide / 2, viewH - 64 - (Viewing ? 0f : barHigh) - (Film && Stirred ? StripHigh + (editing ? sheetHigh + (seeking == 1 ? 58f : 0f) : 0f) : 0f), wide, 34);
                        Shape(note, Skin.Panel); GUI.Label(note, message, Skin.Middle);
                    }
                }
                if (Active && !picker && !Covered && !Rendering && !photographing && PaceFresh) DrawPaceNote();
                if (Active && !panels && !Covered && Pulse.Now - hidAt < 3f) { var note = new Rect(W / 2 - 190, viewH - 70, 380, 34); Shape(note, Skin.Panel); GUI.Label(note, "The buttons are hidden. H brings them back.", Skin.Middle); }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { Plugin.Log.LogError("Screen problem: " + e); panels = false; }
            finally { GUI.skin = skin; }
            if (Active) Spent(4);
            if (Event.current.type == EventType.Repaint) { covered.Clear(); covered.AddRange(coveredNext); }
        }

        // ---- building blocks ----

        private static bool Painting => Event.current.type == EventType.Repaint;
        private void Panel(Rect r, bool solid = false) { Shape(r, solid ? Skin.Sheet : Skin.Panel); coveredNext.Add(r); }
        private static void Shape(Rect r, GUIStyle s) { if (Painting) s.Draw(r, false, false, false, false); }
        private static void Shape(Rect r, GUIStyle s, Color c) { if (!Painting) return; var old = GUI.color; GUI.color = Skin.True(c); s.Draw(r, false, false, false, false); GUI.color = old; }
        private static void Fill(Rect r, Color c) { if (!Painting) return; var old = GUI.color; GUI.color = Skin.True(c); GUI.DrawTexture(r, Skin.White); GUI.color = old; }
        private static void Write(Rect r, string s, GUIStyle style, Color c) { if (!Painting) return; var old = GUI.color; if (Skin.Now.Light && Skin.Inked(style))
            {
                // Ink is dark there, and no color shows on it. So the letters turn white first and then get their color.
                style.normal.textColor = Color.white; GUI.color = Skin.Readable(c) * old; GUI.Label(r, s, style); style.normal.textColor = Skin.Ink; GUI.color = old; return;
            }
            GUI.color = c * old; GUI.Label(r, s, style); GUI.color = old;
        }
        /// <summary>Words in exactly this color, for places that bring their own background, like a filled button.</summary>
        private static void Paint(Rect r, string s, GUIStyle style, Color c) { if (!Painting) return; var was = style.normal.textColor; style.normal.textColor = c; GUI.Label(r, s, style); style.normal.textColor = was; }
        /// <summary>The line that shows where the film is.</summary>
        private static Color Needle => Skin.Now.Light ? Skin.Red : Color.white;
        private static void Sign(Rect r, string name, float size, Color c)
        {
            if (!Painting) return;
            var old = GUI.color; GUI.color = Skin.True(c); GUI.DrawTexture(new Rect(Mathf.Round(r.center.x - size / 2), Mathf.Round(r.center.y - size / 2), size, size), Skin.Sign(name)); GUI.color = old;
        }

        /// <summary>Some looks have all their buttons in capitals.</summary>
        private static string Loud(string s) => Skin.Now.Caps ? s.ToUpperInvariant() : s;
        private static bool Press(Rect r, string s, GUIStyle style)
        {
            bool hit = GUI.Button(r, Loud(s), style);
            // Otherwise Space would press the last clicked button again.
            if (hit) GUIUtility.keyboardControl = 0;
            return hit;
        }
        private static bool Button(Rect r, string s, bool lit = false) => Press(r, s, lit ? Skin.Lit : Skin.Button);
        private static bool SignButton(Rect r, string sign, bool lit = false, float size = 16) { bool hit = Press(r, "", lit ? Skin.Lit : Skin.Button); Sign(r, sign, size, lit ? Skin.Lit.normal.textColor : Skin.Ink); return hit; }

        /// <summary>A button that shows its key on the right.</summary>
        private static bool KeyButton(Rect r, string s, string key, bool lit)
        {
            bool hit = Press(r, "", lit ? Skin.Lit : Skin.Button);
            var chip = new Rect(r.xMax - 28, r.y + (r.height - 20) / 2, 20, 20);
            Write(new Rect(r.x + 4, r.y, r.width - 34, r.height - 1), Loud(s), Skin.Middle, lit ? Skin.Lit.normal.textColor : Color.white);
            Shape(chip, Skin.Inset); Write(new Rect(chip.x, chip.y + 2, 20, 16), key, Skin.SmallMiddle, Skin.Muted);
            return hit;
        }

        /// <summary>One of several: a dark strip in which the chosen one stands out.</summary>
        private static int Tabs(Rect r, int now, params string[] names)
        {
            Shape(r, Skin.Inset); float w = (r.width - 6) / names.Length; int pick = now;
            for (int i = 0; i < names.Length; i++) if (Press(new Rect(r.x + 3 + i * w, r.y + 3, w, r.height - 6), names[i], i == now ? Skin.TabLit : Skin.Tab)) pick = i;
            return pick;
        }

        /// <summary>The same, but every tab is as wide as its word needs, so that a long one is not cut off where there are many.</summary>
        private static int Fitted(Rect r, int now, params string[] names)
        {
            tabbed = false;
            Shape(r, Skin.Inset); var wide = names.Select(n => Skin.Tab.CalcSize(new GUIContent(Loud(n))).x).ToArray(); float spare = (r.width - 6 - wide.Sum()) / names.Length, x = r.x + 3; int pick = now;
            for (int i = 0; i < names.Length; i++) { float w = wide[i] + spare; if (Press(new Rect(x, r.y + 3, w, r.height - 6), names[i], i == now ? Skin.TabLit : Skin.Tab)) { pick = i; tabbed = true; } x += w; }
            return pick;
        }

        private static bool tabbed;   // one of them was clicked, even if it was the lit one

        private static bool Check(Rect r, string name, bool on)
        {
            bool hit = Press(r, "", Skin.Button); var box = new Rect(r.x + 9, r.y + (r.height - 16) / 2, 16, 16);
            Shape(box, Skin.Tile, on ? Skin.Accent : Skin.Edge); if (on) Sign(box, "check", 14, Skin.OnAccent);
            Write(new Rect(r.x + 34, r.y + (r.height - 22) / 2, r.width - 38, 22), name, text, on ? Color.white : Skin.Muted);
            return hit;
        }

        private static float Slider(Rect r, float now, float from, float to, float normal)
        {
            const float knob = 16; float Along(float v) => r.x + knob / 2 + (r.width - knob) * Mathf.InverseLerp(from, to, v);
            var line = new Rect(r.x, r.y + r.height / 2 - 2, r.width, 4); Shape(line, Skin.Track, Skin.Edge);
            // Filled from the normal value, so that it shows which way and how far it was moved.
            float a = Along(normal), b = Along(now); if (Mathf.Abs(a - b) > 6) Shape(new Rect(Mathf.Min(a, b), line.y, Mathf.Abs(a - b), 4), Skin.Track, Skin.Accent);
            Fill(new Rect(a - 1, line.y - 4, 2, 12), Skin.Muted);
            return GUI.HorizontalSlider(new Rect(r.x, r.y + r.height / 2 - 8, r.width, 16), now, from, to, Skin.None, Skin.Thumb);
        }

        private static void Caption(float x, float y, string s) => GUI.Label(new Rect(x, y, 430, 18), s.ToUpperInvariant(), Skin.Caption);

        private static string Clock(float t) => (int)t / 60 + ":" + ((int)t % 60).ToString("00");
        private static string Speed(float ms) => Measure.Speed(ms);
        /// <summary>By the game's own speed of sound, which falls with height.</summary>
        private static float Mach(float ms, float height) => ms / Mathf.Max(340f - 0.005f * height, 290f);
        private static string Height(float m) => Measure.Height(m);
        private static string Range(float m) => Measure.Range(m);
        private static string Far(float m) => Measure.Range(m);

        private int menuSeen = -1; private bool atMenu;
        /// <summary>Whether the game's main menu is on the screen. Looked up once for each frame.</summary>
        private bool AtMenu { get { if (menuSeen != Time.frameCount) { menuSeen = Time.frameCount; atMenu = Settings.MenuButton.Value && GameBridge.InMenu; } return atMenu; } }

        private float menuLooked = -9f; private readonly List<Rect> menuTaken = new List<Rect>();
        /// <summary>Goes into the corner from the settings. When another mod, such as UI Plus, has a button of its own there, it moves out of its way.</summary>
        private void DrawMenuButton()
        {
            // The game's own menu has its headers at the top and its buttons on the left.
            var place = Settings.MenuPlace.Value; bool left = place == Corner.TopLeft || place == Corner.BottomLeft, top = place == Corner.TopLeft || place == Corner.TopRight;
            if (Pulse.Now - menuLooked > 1f) { menuLooked = Pulse.Now; GameBridge.MenuButtons(menuTaken, W / Mathf.Max(1f, Screen.width), viewH); } var r = Berth.Free(left, top, W, viewH, 200, 34, menuTaken.ConvertAll(b => (b.x, b.y, b.xMax, b.yMax))) is var (ax, ay) ? new Rect(ax, ay, 200, 34) : default; Shape(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), Skin.Panel);
            if (Press(r, "Debrief replays  (" + Plugin.OpenKey.Value + ")", Skin.Button)) { picker = true; message = ""; ListFiles(); }
        }

        private void DrawCover()
        {
            Fill(new Rect(0, 0, W, viewH), new Color(Skin.Base.r, Skin.Base.g, Skin.Base.b, 1f));
            float waited = Pulse.Now - launchAt, y = viewH / 2; var box = new Rect(W / 2 - 320, y - 90, 640, 180); Shape(box, Skin.Inset);
            void Line(float at, string s, GUIStyle look, Color c) => Write(new Rect(box.x, at, box.width, 30), s, new GUIStyle(look) { alignment = TextAnchor.UpperCenter }, c);
            Line(y - 58, launch != null ? "Loading the map for this replay" : "Opening the replay", title, Color.white);
            Line(y - 24, launch != null ? launch.Title : loadingRow?.Title ?? "", text, Skin.Muted);
            if ((launch ?? loadingRow) is FileRow big && big.Long) Line(y + 42 + (launch != null && waited > PatienceS ? 24 : 0), big.Warning, text, Skin.Muted);
            // How long it takes is not known, so the light only runs to and fro.
            var bar = new Rect(W / 2 - 200, y + 20, 400, 4); Shape(bar, Skin.Track, Skin.Edge);
            Shape(new Rect(bar.x + (bar.width - 90) * (0.5f - 0.5f * Mathf.Cos(waited * 2.2f)), bar.y, 90, bar.height), Skin.Track, accent);
            if (launch != null && waited > PatienceS) Line(y + 42, "This takes unusually long. " + Plugin.OpenKey.Value + " stops waiting.", text, Skin.Amber);
        }

        /// <summary>A slim slider between the picture and the numbers. Up is closer.</summary>
        private void DrawZoom()
        {
            if (map || setup || skyOpen) return; if (rig.Flown) DrawPace();
            var r = new Rect(Film ? W - 56 : 1492, viewH / 2 - 180, 40, 360);
            if (!Film && Settings.FoldZoom.Value) { r = new Rect(r.x, viewH / 2 - 20, 40, 40); Panel(r); if (Press(r, "", Skin.None)) Settings.FoldZoom.Value = false; Sign(r, "plus", 14, accent); return; }
            Panel(r); if (!Film) { var ear = new Rect(r.x, r.yMax + 4, 40, 28); Panel(ear); if (FoldButton(ear, Settings.FoldZoom)) return; }
            if (rig.Flown) Headed(r, "Zoom"); float near = Mathf.Log(rig.Closest, 2f), far = Mathf.Log(rig.Widest, 2f), now = Mathf.Log(rig.Zoom, 2f);
            if (SignButton(new Rect(r.x + 5, r.y + 5, 30, 30), "plus")) rig.Zoom /= 1.5f;
            if (SignButton(new Rect(r.x + 5, r.yMax - 35, 30, 30), "minus")) rig.Zoom *= 1.5f;
            var track = new Rect(r.x + 12, r.y + 44, 16, r.height - 88); float Along(float v) => track.y + 8 + (track.height - 16) * Mathf.InverseLerp(near, far, v);
            Shape(new Rect(track.center.x - 2, track.y, 4, track.height), Skin.Track, Skin.Edge);
            float a = Along(0f), b = Along(now); if (Mathf.Abs(a - b) > 6) Shape(new Rect(track.center.x - 2, Mathf.Min(a, b), 4, Mathf.Abs(a - b)), Skin.Track, accent);
            // A mark at the normal view.
            Fill(new Rect(track.center.x - 7, a - 1, 14, 2), Skin.Muted);
            float to = GUI.VerticalSlider(track, now, near, far, Skin.None, Skin.Thumb);
            if (Mathf.Abs(to - now) > 0.002f) rig.Zoom = Mathf.Pow(2f, Mathf.Abs(to) < 0.15f ? 0f : to);
        }

        // ---- time of day and weather ----

        private bool skyOpen, skyHeld; private Mood mood;
        /// <summary>A film has a sky of its own, which is saved with it. Otherwise it is the sky of this replay, until it is closed.</summary>
        private bool FilmSky => edit != null && (editing || rolling);
        private Mood Mood { get => FilmSky ? edit.Mood : mood; set { if (!FilmSky) { mood = value; return; } if (edit.Mood.Equals(value)) return; if (!skyHeld) Before(); skyHeld = true; edit.Mood = value; dirty = true; } }
        private static string Hours(float h) { int m = Mathf.RoundToInt(Mathf.Repeat(h, 24f) * 60f) % 1440; return m / 60 + ":" + (m % 60).ToString("00"); }
        private static string Cloudy(float c) => c < 0.08f ? "Clear" : c < 0.35f ? "Few clouds" : c < 0.6f ? "Cloudy" : c < 0.8f ? "Overcast" : "Storm";
        private static readonly string[] hourNames = { "Dawn", "Morning", "Noon", "Sunset", "Night" }; private static readonly float[] hourTimes = { 6.3f, 9f, 12f, 17.6f, 22f };
        private static readonly string[] skyNames = { "Clear", "Few clouds", "Cloudy", "Overcast", "Storm" }; private static readonly float[] skyAmounts = { 0f, 0.25f, 0.5f, 0.7f, 0.95f };
        private void DrawSky()
        {
            if (rec == null || rec.Skies.Count == 0) { skyOpen = false; return; } if (!Input.GetMouseButton(0)) skyHeld = false;
            var real = rec.RecordedSky(time); var m = Mood; var now = m.Over(real); float high = 330f; var r = new Rect(W - 16 - 520, viewH - 24 - barHigh - (Film ? StripHigh + (StripHigh > 0f ? 8f : 0f) : 0f) - high, 520, high); Panel(r, true); float x = r.x + 20, w = r.width - 40, y = r.y + 14;
            Write(new Rect(x, y, 380, 28), "Time and weather", title, Color.white); if (SignButton(new Rect(r.xMax - 44, r.y + 12, 30, 30), "cross")) { skyOpen = false; return; } y += 30;
            Write(new Rect(x, y, w, 20), FilmSky ? "Saved with this cinematic, and used in its video." : "For this replay, until you close it.", small, Skin.Muted); y += 28;
            void Line(string name, string value, bool own) { Write(new Rect(x, y, 200, 24), name, text, Color.white); Write(new Rect(x + w - 260, y, 260, 24), value + (own ? "" : "  (recorded)"), right, own ? Color.white : Skin.Muted); y += 24; }
            Line("Time of day", Hours(now.Hour), m.Hour.HasValue); float hour = Slider(new Rect(x, y, w, 22), now.Hour, 0f, 23.99f, real.Hour); if (Mathf.Abs(hour - now.Hour) > 0.01f) m.Hour = hour; y += 26;
            int day = Tabs(new Rect(x, y, w, 32), m.Hour is float h0 ? Array.FindIndex(hourTimes, t => Mathf.Abs(t - h0) < 0.02f) : -1, hourNames); if (day >= 0 && !(m.Hour is float h1 && Mathf.Abs(h1 - hourTimes[day]) < 0.02f)) m.Hour = hourTimes[day]; y += 42;
            Line("Clouds", Cloudy(now.Clouds), m.Clouds.HasValue); float cloud = Slider(new Rect(x, y, w, 22), now.Clouds, 0f, 1f, real.Clouds); if (Mathf.Abs(cloud - now.Clouds) > 0.002f) m.Clouds = cloud; y += 26;
            Line("Cloud height", Height(now.CloudHeight), m.Height.HasValue); float up = Slider(new Rect(x, y, w, 22), now.CloudHeight, 500f, 5000f, real.CloudHeight); if (Mathf.Abs(up - now.CloudHeight) > 3f && !(now.CloudHeight < 500f && up <= 500f) && !(now.CloudHeight > 5000f && up >= 5000f)) m.Height = up; y += 32;
            if (Press(new Rect(x, y, 200, 36), "Recorded conditions", m.Any ? Skin.Primary : Skin.Button) && m.Any) m = default; if (Plain) Write(new Rect(x + 212, y + 1, w - 212, 36), "Clear view hides clouds in Tactical. Cinematic shows them.", Skin.WrapSmall, Skin.Muted);
            if (!m.Equals(Mood)) Mood = m;
        }

        // ---- how fast the free camera flies ----

        /// <summary>With two sliders side by side, each says what it is.</summary>
        private static void Headed(Rect r, string s) { var b = new Rect(r.x - 4, r.y - 25, r.width + 8, 21); Shape(b, Skin.Panel); Write(b, s, Skin.SmallMiddle, Color.white); }
        /// <summary>The wheel has just changed the speed.</summary>
        private bool PaceFresh => rig.Flown && !rolling && Pulse.Now - rig.PacedAt < 2f;
        private string PaceText => rig.Pace < 10f ? rig.Pace.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m/s" : rig.Pace < 1000f ? rig.Pace.ToString("0") + " m/s" : (rig.Pace / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km/s";
        /// <summary>Stands where the zoom is for the other cameras: slow at the bottom and fast at the top. It can be dragged.</summary>
        private void DrawPace()
        {
            var r = new Rect((Film ? W - 56 : 1492) - 48, viewH / 2 - 180, 40, 360); Panel(r); var (slow, fast) = rig.PaceEnds; float low = Mathf.Log(slow, 2f), high = Mathf.Log(fast, 2f), now = Mathf.Log(rig.Pace, 2f);
            if (SignButton(new Rect(r.x + 5, r.y + 5, 30, 30), "plus")) rig.Pace *= 1.25f; if (SignButton(new Rect(r.x + 5, r.yMax - 35, 30, 30), "minus")) rig.Pace /= 1.25f;
            var track = new Rect(r.x + 12, r.y + 44, 16, r.height - 88); float b = Mathf.Lerp(track.yMax - 8, track.y + 8, Mathf.InverseLerp(low, high, now));
            Shape(new Rect(track.center.x - 2, track.y, 4, track.height), Skin.Track, Skin.Edge); if (track.yMax - b > 6) Shape(new Rect(track.center.x - 2, b, 4, track.yMax - b), Skin.Track, accent);
            float to = GUI.VerticalSlider(track, now, high, low, Skin.None, Skin.Thumb); if (Mathf.Abs(to - now) > 0.002f) rig.Pace = Mathf.Pow(2f, to);
            Headed(r, "Speed"); DrawLean(new Rect(r.x, r.y - 60, 88, 31)); var tag = new Rect(r.x - 104, r.y + 160, 98, 40); Panel(tag); Write(new Rect(tag.x, tag.y, tag.width, 39), PaceText, Skin.Middle, Color.white);
        }
        private float leanedAt;
        /// <summary>Two small arrows that tip the free camera to the side while they are held, and between them how far. A press on the number levels it. Also the keys [ and ].</summary>
        private void DrawLean(Rect r)
        {
            Panel(r); float way = 0f; if (GUI.RepeatButton(new Rect(r.x + 2, r.y + 2, 25, 27), "", Skin.Tab)) way = 1f; if (GUI.RepeatButton(new Rect(r.xMax - 27, r.y + 2, 25, 27), "", Skin.Tab)) way = -1f; Sign(new Rect(r.x + 2, r.y + 2, 25, 27), "tipleft", 15, Skin.Ink); Sign(new Rect(r.xMax - 27, r.y + 2, 25, 27), "tipright", 15, Skin.Ink);
            if (Press(new Rect(r.x + 27, r.y + 2, 34, 27), "", Skin.Tab)) rig.Level(); Write(new Rect(r.x + 27, r.y + 6, 34, 20), Mathf.RoundToInt(rig.Tipped) + "\u00b0", Skin.SmallMiddle, Mathf.Abs(rig.Tipped) < 0.5f ? Skin.Muted : Color.white);
            if (way != 0f) { float now = Pulse.Now; rig.TipBy(way * 40f * Mathf.Clamp(now - leanedAt, 0f, 0.05f)); GUIUtility.keyboardControl = 0; } leanedAt = Pulse.Now;
        }
        /// <summary>In the middle of the picture while the wheel turns, because there the eyes are.</summary>
        private void DrawPaceNote()
        {
            var r = new Rect(W / 2 - 150, viewH / 2 + 70, 300, 58); Shape(r, Skin.Panel); var (slow, fast) = rig.PaceEnds; float part = Mathf.InverseLerp(Mathf.Log(slow, 2f), Mathf.Log(fast, 2f), Mathf.Log(rig.Pace, 2f));
            Write(new Rect(r.x, r.y + 6, r.width, 26), "Camera speed   " + PaceText, Skin.Middle, Color.white); var bar = new Rect(r.x + 20, r.y + 40, r.width - 40, 6); Shape(bar, Skin.Track, Skin.Edge); if (part > 0.02f) Shape(new Rect(bar.x, bar.y, bar.width * part, bar.height), Skin.Track, accent);
        }

        // ---- folding panels away, in Tactical ----

        private static float barHigh => !Settings.Cinematic.Value && Settings.FoldBar.Value ? 44f : 108f;

        /// <summary>The small arrow in the corner of a panel.</summary>
        private static bool FoldButton(Rect r, BepInEx.Configuration.ConfigEntry<bool> folded)
        {
            bool hit = Press(r, "", Skin.Tab); Sign(r, folded.Value ? "closed" : "open", 14, r.Contains(Event.current.mousePosition) ? Skin.Strong : Skin.Muted);
            if (hit) folded.Value = !folded.Value;
            return hit;
        }

        /// <summary>What is left of a panel that is folded away: its name. A click anywhere on it brings the panel back.</summary>
        private bool Folded(Rect r, string name, BepInEx.Configuration.ConfigEntry<bool> folded)
        {
            if (Film || !folded.Value) return false;
            Panel(r); if (Press(r, "", Skin.None)) folded.Value = false;
            Write(new Rect(r.x + 14, r.y + (r.height - 24) / 2, r.width - 44, 24), name, text, Skin.Muted); Sign(new Rect(r.xMax - 34, r.y, 24, r.height), "closed", 14, accent);
            return true;
        }

        // ---- mode, camera and director ----

        private void DrawModes()
        {
            if (Folded(new Rect(432, 16, 230, 44), "Tactical tools", Settings.FoldTools)) { setup = lookOpen = false; return; }
            float wide = !Film ? 960 : following ? W - 448 : 1510; var r = new Rect(Film && !following ? W / 2 - wide / 2 : 432, 16, wide, 52); Panel(r);
            if (!Film && FoldButton(new Rect(r.xMax - 40, r.y + 8, 32, 36), Settings.FoldTools)) return;
            float x = r.x + 8; Rect Next(float w) { var at = new Rect(x, r.y + 8, w, 36); x += w + 6; return at; }
            int mode = Tabs(Next(204), Film ? 0 : 1, "Cinematic", "Tactical"); if (mode != (Film ? 0 : 1)) Mode(mode == 0);
            x += 6;
            if (Button(Next(158), "Camera & director", setup)) { setup = !setup; lookOpen = false; }
            if (Film && KeyButton(Next(110), "Editor", "O", editing)) ToggleEditor();
            var look = Next(226); var seen = looking == 1 ? LookedAt : chosen;
            if (Button(look, "Look at: " + (looking == 0 ? "ahead" : looking == 1 ? seen == null ? "no target now" : seen.TypeLabel : seen != null ? seen.TypeLabel : ""), looking > 0 || lookOpen)) { lookOpen = !lookOpen; setup = false; lookAtRows = -1f; }
            lookArea = new Rect(look.x, r.yMax + 6, 420, 560);
            x += 6;
            if (KeyButton(Next(142), "Ride missiles", "B", !director && Settings.RideMissiles.Value)) Along(Settings.RideMissiles);
            if (KeyButton(Next(142), "Follow target", "J", !director && Settings.FollowTarget.Value)) Along(Settings.FollowTarget);
            if (Film && KeyButton(Next(130), "Impact view", "I", Settings.ImpactView.Value)) ToggleImpact();
            if (Film && Button(Next(r.xMax - 8 - x), "Following: " + (rig.Subject != null ? rig.Subject.Label : "nothing"), following)) following = !following;
        }

        /// <summary>What the chase camera should keep in sight.</summary>
        private void DrawLook()
        {
            var r = lookArea; Panel(r, true);
            if (Button(new Rect(r.x + 10, r.y + 10, 196, 32), "Straight ahead", looking == 0)) { LookAt(0, null); lookOpen = false; return; }
            if (Button(new Rect(r.x + 214, r.y + 10, 196, 32), "Current target  (G)", looking == 1)) { LookAt(1, null); lookOpen = false; return; }
            int filter = Tabs(new Rect(r.x + 10, r.y + 50, r.width - 20, 32), lookFilter, lookFilters);
            if (filter != lookFilter || Pulse.Now - lookAtRows > 1f)
            {
                lookFilter = filter; lookAtRows = Pulse.Now; lookRows.Clear(); var from = MeasuredFrom;
                lookRows.AddRange(rec.Tracks.Where(k => k != rig.Subject && k.AliveAt(time) && k.Kind != UnitKind.Building && k.Kind != UnitKind.Other && (filter == 0 ? Enemy(k) && k.Kind != UnitKind.Missile : filter == 1 ? k.IsFlyer : filter == 2 ? k.Kind == UnitKind.Missile : filter == 3 ? k.Kind == UnitKind.Ship || k.Kind == UnitKind.Vehicle : true)).OrderBy(k => !Played(k)).ThenBy(k => Vec3.Distance(k.At(time).Pos, from)));
                // The player's own aircraft and the pinned units come first, whatever the filter says.
                var top = pinned.Where(k => k != rig.Subject && k.AliveAt(time)).ToList(); if (Own is Track own && own != rig.Subject && own.AliveAt(time) && !top.Contains(own)) top.Insert(0, own);
                lookRows.RemoveAll(top.Contains); lookRows.InsertRange(0, top);
            }
            var area = new Rect(r.x + 10, r.y + 90, r.width - 20, r.height - 100);
            if (lookRows.Count == 0) { Write(area, "Nothing of this kind right now.", text, Skin.Muted); return; }
            lookScroll = GUI.BeginScrollView(area, lookScroll, new Rect(0, 0, area.width - 18, lookRows.Count * 30));
            Track pick = null; int first = Mathf.Max(0, (int)(lookScroll.y / 30)), end = Mathf.Min(lookRows.Count, first + (int)(area.height / 30) + 2);
            for (int i = first; i < end; i++)
            {
                var k = lookRows[i]; var at = new Rect(0, i * 30, area.width - 18, 28); PinButton(ref at, k);
                if (UnitRow(at, k, k.Label, looking == 2 && k == chosen, 0)) pick = k;
            }
            GUI.EndScrollView();
            if (pick != null) { LookAt(2, pick); lookOpen = false; }
        }

        private static readonly string[] lookFilters = { "Enemies", "Air", "Missiles", "Ground", "All" };

        /// <summary>Distances in the lists are from the followed unit, or from the camera when that flies free.</summary>
        private Vec3 MeasuredFrom => rig.Kind != CameraKind.Free && rig.Subject != null && rig.Subject.Samples.Count > 0 ? rig.Subject.At(time).Pos : U.V(rig.Position);
        private string Miles(Track k) => k == rig.Subject && rig.Kind != CameraKind.Free || !k.ExistsAt(time) ? "" : Measure.Range(Vec3.Distance(k.At(time).Pos, MeasuredFrom));

        private void DrawSetup()
        {
            var r = setupArea; Panel(r, true);
            float x = r.x + 24, y = r.y + 20;
            float narrow = 68; void Head(string s) { Caption(x, y, s); y += 28; }
            void Slide(string name, BepInEx.Configuration.ConfigEntry<float> e, float from, float to, string shown)
            {
                GUI.Label(new Rect(x, y, 170, 24), name, text);
                float v = Slider(new Rect(x + 168, y, 200, 24), e.Value, from, to, (float)e.DefaultValue);
                if (Mathf.Abs(v - e.Value) > (to - from) * 0.001f) e.Value = v;
                Write(new Rect(x + 368, y, narrow, 24), shown, right, e.Value == (float)e.DefaultValue ? Skin.Muted : Color.white); y += 34;
            }
            bool Tick(string name, BepInEx.Configuration.ConfigEntry<bool> e, float dx)
            {
                if (!Check(new Rect(x + dx, y, 206, 32), name, e.Value)) return false;
                e.Value = !e.Value; return true;
            }
            string Percent(float v) => (v * 100f).ToString("0") + "%";

            Head("Camera");
            Slide("Distance", Settings.Distance, 0.4f, 4f, Settings.Distance.Value.ToString("0.0") + "x");
            Slide("Height", Settings.Height, -1f, 1f, Settings.Height.Value.ToString("+0.0;-0.0;0"));
            Slide("Turn around", Settings.Side, -180f, 180f, Settings.Side.Value.ToString("0") + "\u00b0");
            Slide("Field of view", Settings.Lens, 12f, 100f, Settings.Lens.Value.ToString("0") + "\u00b0");
            Slide("Follow delay", Settings.Delay, 0f, 1.5f, Settings.Delay.Value.ToString("0.0") + " s");
            GUI.Label(new Rect(x, y + 6, 170, 24), "Chase camera", text);
            int style = Tabs(new Rect(x + 118, y, 318, 34), (int)Settings.Chase.Value, chaseNames);
            if (style != (int)Settings.Chase.Value) { Settings.Chase.Value = (ChaseStyle)style; rig.ResetView(); }
            y += 54; Head("Picture and sound");
            Slide("Shake", Settings.Shake, 0f, 1f, Percent(Settings.Shake.Value));
            Slide("Motion blur", Settings.MotionBlur, 0f, 1f, Percent(Settings.MotionBlur.Value));
            Slide("Background blur", Settings.Focus, 0f, 1f, Percent(Settings.Focus.Value));
            Slide("Far detail", Settings.Detail, 1f, 4f, Settings.Detail.Value.ToString("0.0") + "x");
            Slide("Sound volume", Settings.Volume, 0f, 1f, Percent(Settings.Volume.Value)); if (Check(new Rect(x, y, 436, 32), "No sound in Tactical mode", Settings.MuteTactical.Value)) Settings.MuteTactical.Value = !Settings.MuteTactical.Value; y += 40;
            Slide("Distant haze", Settings.Haze, 0f, 1f, Settings.Haze.Value < 0.005f ? "off" : Percent(Settings.Haze.Value));
            Slide("Trail width", Settings.TrailWidth, 0.3f, 4f, Settings.TrailWidth.Value.ToString("0.0") + "x");
            y += 2; if (Check(new Rect(x, y, 436, 32), "The TV camera sometimes has to find its focus", Settings.FocusPull.Value)) Settings.FocusPull.Value = !Settings.FocusPull.Value; y += 34; if (Check(new Rect(x, y, 436, 32), "Clear view in Tactical (no clouds, haze, heat)", Settings.ClearView.Value)) Settings.ClearView.Value = !Settings.ClearView.Value;
            if (Button(new Rect(x, r.yMax - 54, 140, 34), "Reset sliders")) { Settings.ResetSliders(); Replan(); }
            Write(new Rect(x + 156, r.yMax - 54, 300, 36), "Shake, blur and far detail only work in Cinematic. More far detail costs frame rate.", Skin.WrapSmall, Skin.Muted);

            Fill(new Rect(r.x + 484, r.y + 20, 1, r.height - 40), Skin.Edge);
            x = r.x + 510; y = r.y + 20; bool changed = false;
            Head("Director may use these angles");
            int n = 0;
            foreach (var a in Settings.Angles) { changed |= Tick(a.Key == CameraKind.Mount ? "Custom cameras" : a.Key.ToString(), a.Value, n % 2 * 214); if (n++ % 2 == 1) y += 38; }
            if (n % 2 == 1) y += 38;
            y += 16; Head("Director shows");
            changed |= Tick("Launches", Settings.Launches, 0); changed |= Tick("Missile rides", Settings.Missiles, 214); y += 38;
            changed |= Tick("Hits", Settings.Kills, 0); changed |= Tick("Flying", Settings.Flying, 214); y += 38;
            Tick("Slow motion on hits", Settings.SlowHits, 0); changed |= Tick("Look at targets", Settings.Aims, 214); y += 38;
            Tick("Show big events again", Settings.ManyAngles, 0); if (Settings.ManyAngles.Value) { int times = Mathf.RoundToInt(Slider(new Rect(x + 218, y + 4, 90, 24), Settings.AngleCount.Value, 2f, 4f, 3f)); if (times != Settings.AngleCount.Value) Settings.AngleCount.Value = times; Write(new Rect(x + 314, y + 6, 106, 24), Settings.AngleCount.Value + " angles", right, Color.white); }
            y += 50; Head("Director follows");
            bool all = Settings.WholeBattle.Value; int scope = Tabs(new Rect(x, y, 420, 34), all ? 1 : 0, "Selected aircraft", "Whole battle"); if ((scope == 1) != all) { Settings.WholeBattle.Value = !all; changed = true; } y += 42;
            changed |= Tick("Dynamic shot length", Settings.DynamicShots, 0); if (all) changed |= Tick("Only players' fights", Settings.PlayersOnly, 214); y += 42;
            narrow = 52; float before = Settings.ShotLength.Value;
            if (Settings.DynamicShots.Value) { Write(new Rect(x, y, 170, 24), "Shot length", text, Skin.Muted); Write(new Rect(x + 168, y, 252, 24), "the director decides", right, Skin.Muted); y += 34; }
            else Slide("Shot length", Settings.ShotLength, 3f, 25f, Settings.ShotLength.Value.ToString("0") + " s");
            changed |= before != Settings.ShotLength.Value;
            y += 16; Head("When a missile arrives");
            if (Check(new Rect(x, y, 420, 32), "Show the hit and the wreck from the side", Settings.ImpactView.Value)) ToggleImpact();
            y += 36; Write(new Rect(x, y, 420, 20), "Works for missiles you follow or ride, and for the director. Key: I", Skin.WrapSmall, Skin.Muted);
            y += 26; if (Check(new Rect(x, y, 420, 32), "Instruments in Cockpit, gun camera in Nose", Settings.Hud.Value)) Settings.Hud.Value = !Settings.Hud.Value;
            y += 38; if (Check(new Rect(x, y, 420, 32), "Target camera in Cockpit and Nose", Settings.TargetCamera.Value)) Settings.TargetCamera.Value = !Settings.TargetCamera.Value;
            if (changed) Replan();
        }

        private static readonly string[] chaseNames = { "Aircraft", "Level", "Unlocked" };

        // ---- file list ----

        private Rect RenderArea => new Rect(W / 2 - 480, viewH / 2 - 375, 960, 750);
        private void DrawPicker()
        {
            var r = Rendering ? RenderArea : new Rect(W / 2 - 480, viewH / 2 - 340, 960, 680);
            Panel(r, true);
            if (!Rendering) GUI.Label(new Rect(r.x + 24, r.y + 18, 500, 34), "Debrief", Skin.Big);
            // Always the version that is running, from the plugin itself.
            Write(new Rect(r.xMax - 174, r.yMax - 23, 160, 18), "Debrief " + Plugin.Version, new GUIStyle(small) { alignment = TextAnchor.MiddleRight }, Skin.Muted);
            if (Rendering) { DrawRenderSetup(r); return; }
            int turned = Tabs(new Rect(r.x + 150, r.y + 14, 420, 38), page, "Replays  (" + files.Count + ")", "Cinematics  (" + edits.Count + ")"); if (turned != page) { page = turned; message = ""; doomed = null; doomedEdit = null; renaming = null; editRenaming = null; }
            if (SignButton(new Rect(r.xMax - 56, r.y + 18, 32, 32), "cross")) { picker = false; GameBridge.RefreshCursor(); return; }
            if (SignButton(new Rect(r.xMax - 96, r.y + 18, 32, 32), "cog", page == 2, 20)) { page = page == 2 ? 0 : 2; message = ""; doomed = null; doomedEdit = null; renaming = null; editRenaming = null; }
            if (page == 2) { DrawThemes(new Rect(r.x + 24, r.y + 72, r.width - 48, r.height - 96)); return; }
            string state = !GameBridge.CanRecord ? "Recording is unavailable: this game version hides something Debrief needs. See BepInEx/LogOutput.log."
                : Recorder.Recording ? "Recording now: " + Clock(Recorder.Clock) + ", " + Recorder.UnitCount + " units" : "Not recording. It starts by itself when a mission does.";
            Fill(new Rect(r.x + 24, r.y + 96, r.width - 48, 1), Skin.Edge);
            if (Recorder.Recording) Shape(new Rect(r.x + 26, r.y + 66, 10, 10), Skin.Track, Skin.Red);
            Write(new Rect(r.x + (Recorder.Recording ? 44 : 24), r.y + 60, 660, 26), state, text, Skin.Muted);
            if (Recorder.Recording && Press(new Rect(r.xMax - 304, r.y + 56, 280, 32), "Watch this match so far", Skin.Primary)) WatchCurrent();
            if (launched && Button(new Rect(r.xMax - 304, r.y + 56, 280, 32), "Back to main menu")) { ToMenu(); return; }
            var area = new Rect(r.x + 24, r.y + 110, r.width - 48, r.height - 200);
            if (page == 1) { DrawCinematics(area); goto below; }
            if (files.Count == 0) Write(area, "No finished recordings yet. Fly a mission and it will be here.", text, Skin.Muted);
            float wide = area.width - 20;
            fileScroll = GUI.BeginScrollView(area, fileScroll, new Rect(0, 0, wide, shelfHeight));
            string toggle = null; FileRow flip = null, named = null; float y = 0;
            foreach (var l in shelf)
            {
                float high = l.High; var at = new Rect(l.Indent, y, wide - l.Indent, high - 4); y += high;
                if (at.yMax < fileScroll.y || at.y > fileScroll.y + area.height) continue;
                if (l.File == null)
                {
                    if (l.Indent > 0) Shape(at, Skin.Tile, Skin.Card);
                    if (GUI.Button(at, "", Skin.Row)) toggle = l.Key;
                    Sign(new Rect(at.x + 4, at.y, 24, at.height), openGroups.Contains(l.Key) ? "open" : "closed", 14, accent);
                    Write(new Rect(at.x + 32, at.y + (l.Indent == 0 ? 5 : 7), at.width - 36, 28), l.Text, l.Indent == 0 ? title : text, Color.white);
                    continue;
                }
                var f = l.File;
                Shape(at, Skin.Tile, Skin.Card);
                // The lock is a checkbox: ticked recordings are never deleted.
                if (Check(new Rect(at.x + 8, at.y + 11, 84, 32), "Lock", f.Saved)) flip = f;
                if (renaming == f)
                {
                    var ev = Event.current;
                    if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); named = f; }
                    else if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); renaming = null; continue; }
                    GUI.SetNextControlName("Debrief name");
                    newName = GUI.TextField(new Rect(at.x + 104, at.y + 11, at.width - 320, 32), newName, 60, Skin.Field);
                    if (focusName) { GUI.FocusControl("Debrief name"); if (ev.type == EventType.Repaint) focusName = false; }
                    if (Press(new Rect(at.xMax - 206, at.y + 11, 96, 32), "Save name", Skin.Primary)) named = f;
                    if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Cancel")) renaming = null;
                    continue;
                }
                GUI.Label(new Rect(at.x + 104, at.y + 6, at.width - 450, 24), l.Text, text); Details(new Rect(at.x + 104, at.y + 30, at.width - 450, 20), f);
                if (doomed == f)
                {
                    GUI.Label(new Rect(at.xMax - 390, at.y + 16, 180, 24), "Delete it for good?", text);
                    if (Press(new Rect(at.xMax - 196, at.y + 11, 90, 32), "Delete", Skin.Danger)) { doomed = null; GUI.EndScrollView(); Delete(f); return; }
                    if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Keep")) doomed = null;
                    continue;
                }
                if (!f.Saved && Button(new Rect(at.xMax - 86, at.y + 11, 78, 32), "Delete")) doomed = f;
                if (Button(new Rect(at.xMax - 170, at.y + 11, 80, 32), "Rename")) { renaming = f; newName = NameOf(f); focusName = true; doomed = null; }
                if (f.Map == null) continue;
                if (Press(new Rect(at.xMax - 336, at.y + 11, 78, 32), "Watch", Skin.Primary)) { waiting = null; Watch(f); }
                if (Button(new Rect(at.xMax - 254, at.y + 11, 80, 32), "Tacview")) Export(f);
            }
            GUI.EndScrollView();
            if (flip != null) { Lock(flip); return; }
            if (named != null) { Rename(named, newName); return; }
            if (toggle != null) { if (!openGroups.Remove(toggle)) openGroups.Add(toggle); Arrange(); }
            below: Fill(new Rect(r.x + 24, r.yMax - 80, r.width - 48, 1), Skin.Edge);
            Write(new Rect(r.x + 24, r.yMax - 66, r.width - 350, 50), message, Skin.Wrap, Skin.Amber);
            int days = Settings.KeepDays.Value; if (page == 1) return;
            if (Button(new Rect(r.xMax - 304, r.yMax - 58, 280, 34), days > 0 ? "Keep unlocked recordings: " + days + " days" : "Keep unlocked recordings: forever")) { Settings.KeepDays.Value = keepChoices[(Array.IndexOf(keepChoices, days) + 1) % keepChoices.Length]; ListFiles(); }
        }

        /// <summary>The page behind the cog: every look of the screens beside each other, each drawn as it is.</summary>
        private void DrawThemes(Rect area)
        {
            Write(new Rect(area.x, area.y, 500, 28), "Look of the screens", title, Color.white); Write(new Rect(area.x, area.y + 28, area.width, 22), "Click one to use it everywhere in Debrief. The instruments in the cockpit stay as they are.", small, Skin.Muted);
            var all = Skin.Samples; const float gap = 16f; float w = (area.width - 2 * gap) / 3f, h = 232f; int pick = -1;
            for (int i = 0; i < all.Length; i++)
            {
                var at = new Rect(area.x + i % 3 * (w + gap), area.y + 62 + i / 3 * (h + gap), w, h); bool on = Settings.Theme.Value == (ThemeKind)i, over = at.Contains(Event.current.mousePosition); if (on || over) Shape(new Rect(at.x - 3, at.y - 3, at.width + 6, at.height + 6), Skin.Tile, on ? Skin.Accent : Skin.Edge); Shape(at, Skin.Tile, Skin.Card);
                if (GUI.Button(at, "", Skin.None)) pick = i; DrawSample(new Rect(at.x + 8, at.y + 8, at.width - 16, h - 62), all[i]); Write(new Rect(at.x + 12, at.yMax - 48, w - 60, 24), Theme.Names[i], text, Color.white); Write(new Rect(at.x + 12, at.yMax - 26, w - 16, 20), all[i].Look.Does, small, Skin.Muted);
                if (on) { var dot = new Rect(at.xMax - 34, at.yMax - 46, 22, 22); Shape(dot, Skin.Tile, Skin.Accent); Sign(dot, "check", 16, Skin.OnAccent); }
            }
            if (pick >= 0 && Settings.Theme.Value != (ThemeKind)pick) Settings.Theme.Value = (ThemeKind)pick;
        }

        private static void DrawSample(Rect r, Skin.Sample s)
        {
            if (!Painting) return; var look = s.Look; string Say(string words) => look.Caps ? words.ToUpperInvariant() : words;
            void Words(Rect at, string words, GUIStyle style, Color c) { var was = style.normal.textColor; style.normal.textColor = c; style.Draw(at, words, false, false, false, false); style.normal.textColor = was; }
            // A bit of sky and land, so that a see-through panel shows what it is.
            Fill(r, new Color(0.42f, 0.58f, 0.74f)); Fill(new Rect(r.x, r.y + r.height * 0.62f, r.width, r.height * 0.38f), new Color(0.36f, 0.42f, 0.34f)); var p = new Rect(r.x + 10, r.y + 10, r.width - 20, r.height - 20); s.Panel.Draw(p, false, false, false, false); float x = p.x + 12, w = p.width - 24, y = p.y + 11;
            Words(new Rect(x, y, w, 26), "KR-67 Ifrit", s.Title, look.Strong); y += 28; var strip = new Rect(x, y, 128, 26); s.Inset.Draw(strip, false, false, false, false); s.TabLit.Draw(new Rect(strip.x + 2, strip.y + 2, 62, 22), Say("Free"), false, false, false, false); s.Tab.Draw(new Rect(strip.x + 64, strip.y + 2, 62, 22), Say("Chase"), false, false, false, false);
            var box = new Rect(x + 138, y - 26, w - 138, 52); Shape(box, s.Tile, look.Card); Words(new Rect(box.x + 8, box.y + 5, box.width - 10, 18), Say("Speed"), s.Small, look.Muted); Words(new Rect(box.x + 8, box.y + 20, box.width - 10, 30), "501", s.Big, look.Strong); y += 34;
            var line = new Rect(x, y + 4, w, 6); Fill(line, look.Edge); Fill(new Rect(line.x, line.y, w * 0.42f, 6), look.ChosenEdge); s.Knob.Draw(new Rect(line.x + w * 0.42f - 7, line.y - 5, 16, 16), false, false, false, false); y += 20;
            s.Button.Draw(new Rect(x, y, 78, 28), Say("Trails"), false, false, false, false); s.Primary.Draw(new Rect(x + 86, y, 82, 28), Say("Render"), false, false, false, false); Words(new Rect(x + 178, y + 5, w - 178, 20), "3.1 nm", s.Small, look.Amber);
        }

        private int page; private Vector2 filmScroll; private EditFile editRenaming;
        /// <summary>The page with everything made in the editor.</summary>
        private void DrawCinematics(Rect area)
        {
            if (edits.Count == 0) { Write(area, "Nothing here yet. A cinematic is a film made out of shots from a replay.\n\nOpen a replay on the Replays page, press O for the editor, and add the shots that you like.\nThen it stands here, where you can play it and render it to a video file.", Skin.Wrap, Skin.Muted); return; }
            float wide = area.width - 20; filmScroll = GUI.BeginScrollView(area, filmScroll, new Rect(0, 0, wide, edits.Count * 58f)); int first = Mathf.Max(0, (int)(filmScroll.y / 58f)), end = Mathf.Min(edits.Count, first + (int)(area.height / 58f) + 2);
            for (int i = first; i < end; i++) if (FilmRow(new Rect(0, i * 58f, wide, 54f), edits[i])) break;
            GUI.EndScrollView();
        }

        /// <summary>One cinematic in the list. True when the list has changed.</summary>
        private bool FilmRow(Rect at, EditFile f)
        {
            string called = f.Edit != null ? f.Edit.Name : Path.GetFileNameWithoutExtension(f.Path); Shape(at, Skin.Tile, Skin.Card); Sign(new Rect(at.x + 8, at.y, 34, at.height), "play", 16, accent); var from = f.Edit != null ? RecordingOf(f.Edit) : null;
            if (editRenaming == f)
            {
                var ev = Event.current; bool done = false; if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); done = true; } else if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); editRenaming = null; return true; }
                GUI.SetNextControlName("Debrief name"); newName = GUI.TextField(new Rect(at.x + 54, at.y + 11, at.width - 270, 32), newName, 50, Skin.Field); if (focusName) { GUI.FocusControl("Debrief name"); if (ev.type == EventType.Repaint) focusName = false; }
                if (Press(new Rect(at.xMax - 206, at.y + 11, 96, 32), "Save name", Skin.Primary)) done = true; if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Cancel")) { editRenaming = null; return true; }
                if (!done) return false; editRenaming = null; GUIUtility.keyboardControl = 0; string to = newName.Trim(); if (to == "" || to == called) return true;
                try { string next = FreeEdit(to); f.Edit.Name = Path.GetFileNameWithoutExtension(next); f.Edit.Save(next); File.Delete(f.Path); } catch (Exception e) { message = "Could not rename it: " + e.Message; } ListFiles(); return true;
            }
            GUI.Label(new Rect(at.x + 54, at.y + 6, at.width - 450, 24), called, text);
            Write(new Rect(at.x + 54, at.y + 30, at.width - 450, 20), f.Edit == null ? f.Trouble : f.Edit.Shots.Count + (f.Edit.Shots.Count == 1 ? " shot, " : " shots, ") + Exact(f.Edit.Length) + "   " + (from != null ? "from " + NameOf(from) + ", " + from.From.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : "its recording is missing: " + f.Edit.Recording), small, from != null ? Skin.Muted : Skin.Red);
            if (doomedEdit == f)
            {
                GUI.Label(new Rect(at.xMax - 390, at.y + 16, 180, 24), "Delete it for good?", text);
                if (Press(new Rect(at.xMax - 196, at.y + 11, 90, 32), "Delete", Skin.Danger)) { try { File.Delete(f.Path); message = "Deleted " + called + ". The recording is still there."; } catch (Exception e) { message = "Could not delete it: " + e.Message; } ListFiles(); return true; }
                if (Button(new Rect(at.xMax - 100, at.y + 11, 90, 32), "Keep")) doomedEdit = null; return false;
            }
            if (from != null && f.Edit.Shots.Count > 0)
            {
                if (Press(new Rect(at.xMax - 366, at.y + 11, 78, 32), "Play", Skin.Primary)) { PlayEdit(f); return true; }
                if (Press(new Rect(at.xMax - 282, at.y + 11, 92, 32), "Render", Skin.Primary)) { ChooseRender(f); return true; }
            }
            if (f.Edit != null && Button(new Rect(at.xMax - 184, at.y + 11, 86, 32), "Rename")) { editRenaming = f; newName = called; focusName = true; doomedEdit = null; }
            if (Button(new Rect(at.xMax - 92, at.y + 11, 82, 32), "Delete")) { doomedEdit = f; editRenaming = null; } return false;
        }

        /// <summary>The map, the size, the version that recorded it, and when it will be deleted.</summary>
        private static void Details(Rect r, FileRow f)
        {
            void Next(string s, Color c) { Write(r, s, small, c); float w = small.CalcSize(new GUIContent(s)).x + 14; r.x += w; r.width -= w; }
            Next(f.Detail, f.Map == null ? Skin.Red : Skin.Muted); if (f.Map == null) return;
            int age = Compared(f.Version); Next("v" + f.Version + (age < 0 ? " (older)" : age > 0 ? " (newer)" : ""), age == 0 ? Skin.Muted : Skin.Red);
            if (f.DaysLeft >= 0 && f.DaysLeft <= 7) Next(f.DaysLeft == 0 ? "Auto-deletes at the next start" : "Auto-deletes in " + f.DaysLeft + (f.DaysLeft == 1 ? " day" : " days"), f.DaysLeft <= 1 ? Skin.Amber : Skin.Muted);
        }

        /// <summary>Below 0: from before this version of Debrief. Above 0: from after it.</summary>
        private static int Compared(string version) => Version.TryParse(version, out var theirs) && Version.TryParse(Plugin.Version, out var ours) ? theirs.CompareTo(ours) : -1;

        // Days, sessions within a day, and the recordings of a session, each foldable.
        private struct Shelved { public string Key, Text; public float Indent; public FileRow File; public float High => File != null ? 58f : 40f; }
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
            shelfHeight = shelf.Sum(l => l.High);
        }

        private static string Hours(DateTime from, DateTime to) => from.ToString("HH:mm") + " to " + to.ToString("HH:mm");

        // ---- bottom bar ----

        private int snapHint = -1; private static readonly string[] snapSigns = { "first", "cutback", "cuton", "last" }, snapNames = { "To the beginning", "To the previous cut or bookmark", "To the next cut or bookmark", "To the end" };
        /// <summary>Where one shot goes over into the next: in the film, in the plan of the director, or of the film on the whole recording.</summary>
        private IEnumerable<float> Seams()
        {
            if (edit == null || !InFilm) foreach (float m in marks) yield return m;
            if (edit != null && InFilm) { for (int i = 1; i < edit.Shots.Count; i++) yield return edit.Start(i); }
            else if (director && cuts != null) { foreach (var c in cuts) yield return c.Start; }
            else if (edit != null) foreach (var s in edit.Shots) { yield return s.From; yield return s.To; }
        }
        /// <summary>The four buttons: beginning, previous cut, next cut, end.</summary>
        private void Snap(int which)
        {
            bool film = edit != null && InFilm && edit.Shots.Count > 0; if (film) Settle(); float end = film ? edit.Length : rec.Duration, now = film ? roll : time, to = which == 0 ? 0f : end;
            // While it plays, a second press soon after a cut goes on to the one before.
            float slack = playing ? 0.6f : 0.05f; if (which == 1) to = Seams().Where(t => t < now - slack).DefaultIfEmpty(0f).Max(); else if (which == 2) to = Seams().Where(t => t > now + 0.05f).DefaultIfEmpty(end).Min();
            if (!film) { Jump(to); return; } bool ran = playing; int shot = edit.At(to + (which == 3 ? 0f : 0.0005f)).Shot; if (editing) Pick(shot, which == 3 ? 1f : 0f); else Roll(which == 3 ? end : to + 0.0005f); playing = ran && which != 3;
        }

        private void DrawBar()
        {
            bool slim = barHigh < 100f; var bar = new Rect(16, viewH - 16 - barHigh, W - 32, barHigh); Panel(bar);
            // The time, the length, and the line between them.
            float shift = slim ? -4 : 0; if (!Film && FoldButton(new Rect(bar.xMax - 34, bar.y + 8 + (slim ? 0 : 4), 26, 28), Settings.FoldBar)) return;
            string now = Clock(time) + (playing ? "" : (Mathf.Floor(time % 1f * 100f) / 100f).ToString(".00", System.Globalization.CultureInfo.InvariantCulture));
            Write(new Rect(bar.x + 18, bar.y + 12 + shift, 90, 28), now, title, Color.white); Write(new Rect(bar.xMax - (Film ? 88 : 108), bar.y + 14 + shift, 70, 24), Clock(rec.Duration), right, Skin.Muted);
            var line = new Rect(bar.x + 112, bar.y + 22 + shift, bar.width - 112 - (Film ? 90 : 110), 8); float head = line.x + line.width * time / rec.Duration;
            Shape(line, Skin.Track, Skin.Edge);
            if (head - line.x > 6) Shape(new Rect(line.x, line.y, head - line.x, line.height), Skin.Track, Skin.ChosenEdge);
            foreach (var e in analysis.Events)
            {
                if (e.Kind == EventKind.Launch) Fill(new Rect(line.x + line.width * e.T / rec.Duration, line.yMax + 3, 1.5f, 6), Skin.Amber);
                else if (e.Subject.IsFlyer) Sign(new Rect(line.x + line.width * e.T / rec.Duration - 6, line.y - 13, 12, 12), "diamond", 11, Palette.Of(e.Subject.Side));
            }
            if (Film) DrawSpans(line); foreach (float m in marks) { float at = line.x + line.width * m / rec.Duration; Fill(new Rect(at - 1, line.y - 11, 2, 21), Skin.Accent); Sign(new Rect(at - 1, line.y - 15, 13, 13), "flag", 13, Skin.Accent); }
            // The handle stands on top of the line, where no mark and no numbered piece can hide it.
            Fill(new Rect(head - 1.5f, line.y - 8, 3, line.height + 13), Needle); Shape(new Rect(head - 9, line.y - 21, 18, 18), Skin.Knob);
            var grab = new Rect(line.x - 9, line.y - 21, line.width + 18, 41); var ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0 && grab.Contains(ev.mousePosition)) { scrubbing = true; PressLine((ev.mousePosition.x - line.x) / line.width * rec.Duration); ev.Use(); }
            float Caught(float t) { float reach = rec.Duration * 5f / line.width; foreach (float m in marks) if (Mathf.Abs(m - t) < reach) return m; return t; }
            if (scrubbing) { Jump(Caught((Mouse.x - line.x) / line.width * rec.Duration)); if (!Input.GetMouseButton(0)) scrubbing = false; }
            else if (grab.Contains(ev.mousePosition))
            {
                float at = (ev.mousePosition.x - line.x) / line.width * rec.Duration, reach = rec.Duration * 6f / line.width;
                var near = analysis.Events.Where(e => Mathf.Abs(e.T - at) < reach && (e.Kind == EventKind.Launch || e.Subject.IsFlyer)).OrderBy(e => e.Kind == EventKind.Launch).ThenBy(e => Mathf.Abs(e.T - at)).FirstOrDefault();
                string tip = (marks.Contains(Caught(at)) ? "Bookmark  " : "") + Clock(Caught(at)) + (near != null ? "   " + near.Text : ""); float w = text.CalcSize(new GUIContent(tip)).x + 20;
                var box = new Rect(Mathf.Clamp(ev.mousePosition.x - w / 2, 16, W - w - 16), bar.y - 38, w, 32);
                Shape(box, Skin.Panel); GUI.Label(box, tip, Skin.Middle);
            }

            if (slim) return;
            float x = bar.x + 12, y = bar.yMax - 48;
            Rect At(float w, float gap = 6) { var at = new Rect(x, y, w, 36); x += w + gap; return at; }
            void Step(string sign, int way)
            {
                var at = At(40); if (GUI.RepeatButton(at, "", Skin.Button)) { heldWay = way; heldOn = Time.frameCount; GUIUtility.keyboardControl = 0; }
                Sign(at, sign, 16, Skin.Ink);
            }
            // Left: who holds the camera.
            if (!Film)
            {
                int plain = Tabs(At(170, 14), tactic != Tactic.None ? -1 : rig.Kind == CameraKind.Free ? 0 : rig.Kind == CameraKind.Chase ? 1 : -1, "Free", "Chase"); if (plain >= 0 && (plain == 0) != (rig.Kind == CameraKind.Free) || plain == 1 && tactic != Tactic.None) Use(plain == 0 ? CameraKind.Free : CameraKind.Chase);
                DrawTactics(x, y);
            }
            else
            {
            if (Button(At(84, 10), "Director", director)) ToggleDirector();
            int seenBy = editing && InFilm && Chosen != null && seeking == 0 ? Array.IndexOf(cameras, Chosen.Camera) : director || rolling ? -1 : Array.IndexOf(cameras, rig.Kind), camera = Fitted(At(570), seenBy, cameraNames); if (camera >= 0 && (tabbed || !director && !rolling && cameras[camera] != rig.Kind)) Use(cameras[camera]);
            }
            if (!Film) { x = W / 2 - 258 - 80; if (Button(Spot("Sky", At(64)), "Sky", skyOpen || Mood.Any)) skyOpen = !skyOpen; }
            // Middle: playing.
            x = W / 2 - 258;
            if (Button(At(58), "\u2212" + "10 s")) Jump(time - 10);
            Step("back", -1);
            if (SignButton(At(44), "reverse", reverse)) { reverse = !reverse; playing = true; }
            var play = At(64); if (Press(play, "", Skin.Primary)) TogglePlay();
            Sign(play, playing ? "pause" : "play", 20, Skin.Primary.normal.textColor);
            Step("forward", 1);
            if (Button(At(58, 22), "+10 s")) Jump(time + 10);
            if (SignButton(At(34, 0), "minus")) speed = Mathf.Max(0, speed - 1);
            if (Press(At(56, 0), speeds[speed].ToString("0.##") + "x", speed == Normal ? Skin.Tab : Skin.Lit)) speed = Normal;   // back to normal speed
            if (SignButton(At(34, 22), "plus")) speed = Mathf.Min(speeds.Length - 1, speed + 1);
            var kill = At(110); if (Press(kill, "", Skin.Button)) NextEvent();
            Write(new Rect(kill.x + 8, kill.y, 72, 35), Loud("Next kill"), Skin.Middle, Color.white); Sign(new Rect(kill.xMax - 30, kill.y, 24, 36), "next", 16, Skin.Ink);
            float room = Film ? 6 : 2, each = Film ? 38 : 33; x += Film ? 16 : 2; for (int i = 0; i < 4; i++) { var b = At(each, room); if (SignButton(Spot("Snap " + i, b), snapSigns[i])) Snap(i); if (b.Contains(ev.mousePosition)) snapHint = i; }
            if (snapHint >= 0) { string tip = snapNames[snapHint]; float w = text.CalcSize(new GUIContent(tip)).x + 20; var box = new Rect(Spots["Snap " + snapHint].center.x - w / 2, bar.y - 38, w, 32); Shape(box, Skin.Panel); GUI.Label(box, tip, Skin.Middle); snapHint = -1; }
            if (Film) { x += 16; if (Button(Spot("Sky", At(64)), "Sky", skyOpen || Mood.Any)) skyOpen = !skyOpen; }
            // Right: what is shown.
            x = bar.xMax - 12 - (Film ? 60 + 90 + 76 + 12 : 60 + 104 + 72 + 90 + 76 + 24);
            if (Button(At(60), "Map", map)) map = !map;
            if (!Film && Button(At(104), labels == 0 ? "Labels: off" : labels == 1 ? "Labels: air" : "Labels: all", labels > 0)) labels = (labels + 2) % 3;
            if (!Film && Button(At(72), "Trails", effects.Trails)) effects.Trails = !effects.Trails;
            if (KeyButton(At(90), "Hide", "H", false)) Hide();
            if (Button(At(76), "Exit")) { Leave(); GUIUtility.ExitGUI(); }
        }

        private static readonly CameraKind[] cameras = { CameraKind.Chase, CameraKind.Nose, CameraKind.Flyby, CameraKind.Free, CameraKind.Wing, CameraKind.Front, CameraKind.Cockpit, CameraKind.TV, CameraKind.Canopy, CameraKind.Pair, CameraKind.Mount };
        private static readonly string[] cameraNames = cameras.Select(k => k == CameraKind.Mount ? "Custom" : k.ToString()).ToArray();

        // ---- left: units ----

        /// <summary>An aircraft with a person in it. Those come before everything that the computer flies or drives.</summary>
        private bool Played(Track k) => k.IsFlyer && k.Player != "" && k.ExistsAt(time);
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
            if (Pulse.Now - rowsAt > 1f || rowsFor != unitFilter || rowsWith != search) ListRows();
            // Only as tall as the list needs, so that it hides less of the picture.
            var r = new Rect(16, 16, 400, Mathf.Clamp(rows.Count * 30 + 108, 150, viewH - 48 - barHigh));
            if (Folded(new Rect(16, 16, 230, 44), "Units (" + rows.Count + ")", Settings.FoldUnits)) { searching = false; return; }
            Panel(r); if (!Film && FoldButton(new Rect(r.xMax - 38, r.y + 10, 30, 34), Settings.FoldUnits)) return;
            unitFilter = Fitted(new Rect(r.x + 10, r.y + 10, r.width - (Film ? 20 : 52), 34), unitFilter, unitFilters); SearchBox(new Rect(r.x + 10, r.y + 52, r.width - 20, 32));
            var area = new Rect(r.x + 10, r.y + 92, r.width - 20, r.height - 102); if (rows.Count == 0) Write(area, search != "" ? "No unit in this recording has that name." : "Nothing of this kind right now.", text, Skin.Muted); bool rolls = rows.Count * 30 > area.height + 1; float wide = area.width - (rolls ? 14 : 0);
            unitScroll = GUI.BeginScrollView(area, unitScroll, new Rect(0, 0, wide, rows.Count * 30));
            int from = Mathf.Max(0, (int)(unitScroll.y / 30)), to = Mathf.Min(rows.Count, from + (int)(area.height / 30) + 2);
            Track open = null, pick = null;
            for (int i = from; i < to; i++)
            {
                var (k, shot, shots) = rows[i]; float indent = shot != null ? 24 : 0; var at = new Rect(indent, i * 30, wide - indent, 28);
                if (shot == null) PinButton(ref at, k); else at.width -= 28;
                // Missiles this aircraft fired fold out below it.
                var fold = new Rect(at.xMax - 126, at.y + 2, 48, 24);
                if (UnitRow(at, k, shot != null ? Clock(shot.Launch) + "  " + k.TypeLabel : k.Label, k == rig.Subject, shots > 0 ? 54 : shot != null ? 52 : 0)) pick = k;
                if (shot != null) Badge(new Rect(at.xMax - 128, at.y + 5, 50, 18), shot);
                if (shots > 0)
                {
                    bool on = opened.Contains(k); if (Press(fold, "", on ? Skin.Lit : Skin.Button)) open = k;
                    Sign(new Rect(fold.x + 4, fold.y, 16, 24), on ? "open" : "closed", 12, Skin.Muted); Write(new Rect(fold.x + 20, fold.y, 24, 23), shots.ToString(), Skin.Middle, Skin.Strong);
                }
            }
            GUI.EndScrollView();
            if (open != null) { if (!opened.Remove(open)) opened.Add(open); rowsAt = -1f; return; }
            if (pick == null) return; bool later = search != "" && pick.Kind != UnitKind.Missile && !pick.ExistsAt(time); LeaveSearch();
            Follow(pick); if (later) { Jump(Mathf.Min(pick.Start + 1f, Mathf.Max(pick.Start, pick.LastSample))); rowsAt = -1f; return; }
            // A missile that is not in the air right now is shown from its launch.
            if (pick.Kind == UnitKind.Missile && !pick.ExistsAt(time)) { rig.Kind = CameraKind.Chase; Jump(pick.Start); playing = true; reverse = false; }
        }

        /// <summary>The aircraft of whoever recorded this: the one they fly now, or else the last one before.</summary>
        private Track Own => lives.LastOrDefault(k => k.Start <= time) ?? (lives.Count > 0 ? lives[0] : null);

        /// <summary>Keeps a unit on top of the lists. The player's own aircraft is always there, so its pin is only a sign.</summary>
        private void PinButton(ref Rect at, Track k)
        {
            at.width -= 28; var r = new Rect(at.xMax + 3, at.y + 2, 25, 24); bool on = pinned.Contains(k);
            if (k == Own) { Sign(r, "pin", 14, Skin.Accent); return; }
            if (Press(r, "", Skin.Tab)) { if (!pinned.Remove(k)) pinned.Add(k); rowsAt = lookAtRows = -1f; }
            Sign(r, "pin", 14, on ? Skin.Amber : r.Contains(Event.current.mousePosition) ? Skin.Strong : Skin.Muted);
        }

        /// <summary>One line of a list: the color of its side, its name, and how far away it is.</summary>
        private bool UnitRow(Rect at, Track k, string name, bool chosen, float taken)
        {
            if (chosen) Shape(at, Skin.Tile, Skin.Chosen);
            var old = GUI.color; if (!k.AliveAt(time)) GUI.color = new Color(1, 1, 1, 0.45f);
            if (!chosen && at.Contains(Event.current.mousePosition)) Shape(at, Skin.Tile, Skin.CardLit);
            // Whatever is taken on the right is another button's place.
            bool hit = Press(new Rect(at.x, at.y, at.width - (taken > 0 ? 80 + taken : 0), at.height), "", Skin.None);
            Shape(new Rect(at.x + 2, at.y + 5, 4, at.height - 10), Skin.Track, Palette.Of(k.Side) * GUI.color);
            GUI.Label(new Rect(at.x + 14, at.y + 3, at.width - 92 - taken, 22), name, text); Write(new Rect(at.xMax - 82, at.y + 3, 76, 22), Miles(k), right, Skin.Muted);
            GUI.color = old; return hit;
        }

        private static void Badge(Rect r, Shot s)
        {
            var c = s.Result == ShotResult.Kill ? Skin.Red : s.Result == ShotResult.NearMiss ? Skin.Amber : Skin.Muted;
            Shape(r, Skin.Tile, Color.Lerp(Skin.Well, c, 0.14f)); Write(new Rect(r.x, r.y - 1, r.width, r.height), ResultOf(s), Skin.SmallMiddle, c);
        }

        private readonly List<(Track, Shot, int)> rows = new List<(Track, Shot, int)>();
        private readonly HashSet<Track> opened = new HashSet<Track>();
        private float rowsAt = -1f, searchSeen; private int rowsFor; private string search = "", rowsWith = ""; private bool searching;

        /// <summary>Finds units by their type, their name or their pilot, also those that are not there at this moment.</summary>
        private void SearchBox(Rect r)
        {
            var ev = Event.current; searchSeen = Pulse.Now; bool clear = search != "";
            if (searching && ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter || ev.keyCode == KeyCode.Escape)) { if (ev.keyCode == KeyCode.Escape) search = ""; LeaveSearch(); ev.Use(); return; }
            if (clear && SignButton(new Rect(r.xMax - 34, r.y, 34, r.height), "cross", false, 13)) { search = ""; LeaveSearch(); return; }
            var field = new Rect(r.x, r.y, r.width - (clear ? 40 : 0), r.height); if (ev.type == EventType.MouseDown) { bool hit = field.Contains(ev.mousePosition); if (searching && !hit) LeaveSearch(); searching = hit; }
            GUI.SetNextControlName("Debrief search"); search = GUI.TextField(field, search, 40, Skin.Field); if (search == "" && !searching) Write(new Rect(field.x + 12, field.y + 5, field.width - 20, 24), "Search units", text, Skin.Muted);
        }
        private void LeaveSearch() { searching = false; GUIUtility.keyboardControl = 0; }
        private static bool Fits(Track k, string words)
        {
            string all = k.Label + " " + k.TypeLabel + " " + k.Player + " " + k.ModelKey; foreach (var w in words.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (all.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) return false; return true;
        }

        private void ListRows()
        {
            rowsAt = Pulse.Now; rowsFor = unitFilter; rowsWith = search; rows.Clear(); var here = MeasuredFrom;
            var fired = analysis.Shots.Where(s => s.Shooter != null).ToLookup(s => s.Shooter);
            var own = Own; string words = search.Trim();
            if (words != "")
            {
                // Those that are here now come first, then those that come later or are gone already.
                foreach (var k in rec.Tracks.Where(k => k.Samples.Count > 0 && Wanted(k) && Fits(k, words)).OrderBy(k => !k.AliveAt(time)).ThenBy(k => k.Kind == UnitKind.Missile).ThenBy(k => !Played(k)).ThenBy(k => k.ExistsAt(time) ? Vec3.Distance(k.At(time).Pos, here) : 1e8f + Mathf.Abs(k.Start - time)).Take(300))
                {
                    int n = fired[k].Count(); rows.Add((k, null, n)); if (n > 0 && opened.Contains(k)) foreach (var s in fired[k].OrderBy(s => s.Launch)) rows.Add((s.Weapon, s, 0));
                }
                return;
            }
            foreach (var k in rec.Tracks.Where(k => k == own || pinned.Contains(k) && k.Samples.Count > 0 || Wanted(k) && k.ExistsAt(time) && !(k.Kind == UnitKind.Missile && k.Owner >= 0))
                         .OrderBy(k => k != own).ThenBy(k => pinned.Contains(k) ? pinned.IndexOf(k) : int.MaxValue).ThenBy(k => !Played(k)).ThenBy(k => k != (anchor ?? rig.Subject)).ThenBy(k => !k.AliveAt(time)).ThenBy(k => !k.IsFlyer).ThenBy(k => Vec3.Distance(k.At(time).Pos, here)))
            {
                int n = fired[k].Count();
                rows.Add((k, null, n));
                if (n > 0 && opened.Contains(k)) foreach (var s in fired[k].OrderBy(s => s.Launch)) rows.Add((s.Weapon, s, 0));
            }
        }

        private static string ResultOf(Shot s) => s.Result == ShotResult.Kill ? "kill" : s.Result == ShotResult.NearMiss ? "close" : s.Result == ShotResult.Miss ? "miss" : "flying";

        // ---- right: numbers for the followed unit ----

        private void DrawReadout()
        {
            var k = rig.Subject;
            if (k == null) return;
            if (Folded(new Rect(W - 376, 16, 360, 44), k.Label, Settings.FoldNumbers)) return;
            var r = new Rect(W - 376, 16, 360, 300);
            Panel(r); if (FoldButton(new Rect(r.xMax - 38, r.y + 8, 30, 32), Settings.FoldNumbers)) return;
            Shape(new Rect(r.x + 14, r.y + 15, 4, 20), Skin.Track, Palette.Of(k.Side)); Write(new Rect(r.x + 26, r.y + 11, r.width - 68, 28), k.Label, title, Color.white);
            if (!k.ExistsAt(time)) { Write(new Rect(r.x + 26, r.y + 44, 320, 26), time < k.Start ? "Not here yet" : "Gone", text, Skin.Muted); return; }
            var p = k.At(time); p.Rot.ToAttitude(out float pitch, out float roll, out float heading);
            float half = (r.width - 28 - 8) / 2, third = (r.width - 28 - 16) / 3, x = r.x + 14, y = r.y + 46;
            void Number(float w, float h, string name, string value, GUIStyle big)
            {
                var box = new Rect(x, y, w, h); Shape(box, Skin.Tile, Skin.Card); Caption(x + 10, y + 6, name); GUI.Label(new Rect(x + 10, y + 21, w - 12, h - 21), value, big); x += w + 8;
            }
            void Next(float h) { x = r.x + 14; y += h + 8; }
            float mach = Mach(p.Vel.Length, p.Pos.Y); float left = x; Number(half, 58, "Speed", Speed(p.Vel.Length), Skin.Big); Write(new Rect(left, y + 26, half - 10, 22), "M " + mach.ToString("0.00"), right, mach >= 1f ? Skin.Amber : Skin.Muted);  Number(half, 58, "Altitude", Height(p.Pos.Y), Skin.Big); Next(58);
            Number(third, 48, "Climb", Measure.Climb(p.Vel.Y), text); Number(third, 48, "Heading", heading.ToString("000") + "\u00b0", text); Number(third, 48, "Load (est.)", k.IsFlyer ? k.LoadFactor(time).ToString("0.0") + " G" : "\u2013", text); Next(48);
            Number(third, 48, "Pitch", pitch.ToString("0") + "\u00b0", text); Number(third, 48, "Roll", roll.ToString("0") + "\u00b0", text); Number(third, 48, "Gear", !k.IsFlyer ? "\u2013" : k.Flags(time).HasFlag(SampleFlags.GearDown) ? "down" : "up", text); Next(48);
            var foe = k.Kind == UnitKind.Missile && k.Target >= 0 ? rec.Tracks[k.Target] : NearestFoe(k, p.Pos); bool there = foe != null && foe.ExistsAt(time);
            var strip = new Rect(r.x + 14, y, r.width - 28, r.yMax - 14 - y); Shape(strip, Skin.Tile, Skin.Card); Caption(strip.x + 10, strip.y + 6, k.Kind == UnitKind.Missile ? "Target" : "Nearest enemy aircraft");
            if (!there) { Write(new Rect(strip.x + 10, strip.y + 24, strip.width - 20, 22), "none", text, Skin.Muted); return; }
            var q = foe.At(time); Vec3 between = q.Pos - p.Pos;
            Write(new Rect(strip.x + 10, strip.y + 22, strip.width - 130, 22), foe.Label, text, Palette.Of(foe.Side));
            GUI.Label(new Rect(strip.xMax - 122, strip.y + 5, 112, 22), Range(between.Length), right);
            float closing = -Vec3.Dot(q.Vel - p.Vel, between.Normalized);
            Write(new Rect(strip.xMax - 132, strip.y + 27, 122, 18), Speed(Mathf.Abs(closing)) + (closing < 0 ? " opening" : " closing"), Skin.SmallRight, Skin.Muted);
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
            float top = Settings.FoldNumbers.Value ? 70 : 326; var r = new Rect(W - 376, top, 360, viewH - top - 32 - barHigh);
            if (Folded(new Rect(r.x, r.y, r.width, 44), "Shots and kills", Settings.FoldLists)) return;
            Panel(r); if (FoldButton(new Rect(r.xMax - 38, r.y + 10, 30, 34), Settings.FoldLists)) return;
            listTab = Tabs(new Rect(r.x + 10, r.y + 10, r.width - 52, 34), listTab, "Shots", "Kills");
            var area = new Rect(r.x + 10, r.y + 52, r.width - 20, r.height - 62);
            if (listTab == 0) DrawShots(area); else DrawKills(area);
        }

        private void DrawShots(Rect area)
        {
            var shots = analysis.Shots;
            if (shots.Count == 0) { Write(area, "No missiles or bombs in this recording.", text, Skin.Muted); return; }
            shotScroll = GUI.BeginScrollView(area, shotScroll, new Rect(0, 0, area.width - 18, shots.Count * 76));
            int from = Mathf.Max(0, (int)(shotScroll.y / 76)), to = Mathf.Min(shots.Count, from + (int)(area.height / 76) + 2);
            for (int i = from; i < to; i++)
            {
                var s = shots[i]; var at = new Rect(0, i * 76, area.width - 18, 72);
                bool flying = time >= s.Launch && time <= s.End;
                Shape(at, Skin.Tile, flying ? Skin.CardLit : Skin.Card); if (s.Weapon == rig.Subject) Shape(new Rect(0, at.y + 8, 3, at.height - 16), Skin.Track, accent);
                Write(new Rect(12, at.y + 6, 42, 22), Clock(s.Launch), text, Skin.Muted); Write(new Rect(54, at.y + 6, at.width - 124, 22), s.Weapon.TypeLabel, text, Palette.Of(s.Weapon.Side != "" ? s.Weapon.Side : s.Shooter?.Side));
                Badge(new Rect(at.width - 62, at.y + 8, 52, 18), s);
                GUI.Label(new Rect(12, at.y + 29, at.width - 20, 18), (s.Shooter?.Label ?? "?") + "  \u2192  " + (s.Target?.Label ?? "no target"), small);
                Write(new Rect(12, at.y + 48, at.width - 20, 18), "Range " + Range(s.RangeAtLaunch) + "    from " + Height(s.ShooterAltitude) + "    closest " + Range(s.ClosestApproach), small, Skin.Muted);
                if (GUI.Button(at, GUIContent.none, GUIStyle.none)) { Hands(); Follow(s.Weapon); rig.Kind = CameraKind.Chase; Jump(s.Launch); playing = true; reverse = false; }
            }
            GUI.EndScrollView();
        }

        private void DrawKills(Rect area)
        {
            var list = analysis.Events.Where(e => e.Kind != EventKind.Launch).ToList();
            if (list.Count == 0) { Write(area, "Nothing was destroyed.", text, Skin.Muted); return; }
            shotScroll = GUI.BeginScrollView(area, shotScroll, new Rect(0, 0, area.width - 18, list.Count * 50));
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i]; var at = new Rect(0, i * 50, area.width - 18, 46);
                if (at.yMax < shotScroll.y || at.y > shotScroll.y + area.height) continue;
                Shape(at, Skin.Tile, Skin.Card); Shape(new Rect(at.x + 4, at.y + 8, 4, at.height - 16), Skin.Track, Palette.Of(e.Subject.Side));
                Write(new Rect(16, at.y + 5, 42, 20), Clock(e.T), small, Skin.Muted); GUI.Label(new Rect(56, at.y + 5, at.width - 64, 40), e.Text, Skin.WrapSmall);
                if (GUI.Button(at, GUIContent.none, GUIStyle.none)) { Hands(); Follow(e.Subject); rig.Kind = CameraKind.Chase; Jump(e.T - 5); playing = true; reverse = false; }
            }
            GUI.EndScrollView();
        }

        // ---- names in the world and on the map ----

        private struct Name { public Vector2 At; public Track Of; public string More; public float Far, Off; public bool Strong; }
        private readonly List<Name> names = new List<Name>(); private readonly List<Rect> plates = new List<Rect>(); private readonly Dictionary<string, float> tagWide = new Dictionary<string, float>();

        private float Wide(string s, GUIStyle style)
        {
            // The name stays, the number behind it changes all the time: digits are all equally wide, so only the pattern counts.
            var key = style == Skin.Tag ? s : "#" + System.Text.RegularExpressions.Regex.Replace(s, "[0-9]", "0"); if (tagWide.TryGetValue(key, out float w)) return w;
            if (tagWide.Count > 600) tagWide.Clear(); return tagWide[key] = style.CalcSize(new GUIContent(style == Skin.Tag ? s : key.Substring(1))).x;
        }

        /// <summary>
        /// Name plates in the style of the panels: a dark plate with the color of the side at its edge, the name in white, and a number behind it. The
        /// important ones choose their place first, and whoever finds none keeps only the mark.
        /// </summary>
        private void Plates(Rect area, int most)
        {
            names.Sort((a, b) => a.Strong != b.Strong ? (a.Strong ? -1 : 1) : a.Of.IsFlyer != b.Of.IsFlyer ? (a.Of.IsFlyer ? -1 : 1) : a.Far.CompareTo(b.Far)); plates.Clear();
            foreach (var n in names)
            {
                if (plates.Count >= most) break; string name = n.Of.Kind == UnitKind.Missile ? n.Of.TypeLabel : n.Of.Label; float own = Wide(name, Skin.Tag), more = n.More == "" ? 0f : Wide(n.More, Skin.TagSmall) + 9f, w = own + more + 20f, off = Mathf.Max(15f, n.Off); const float h = 22f;
                Rect r = default; bool fits = false;
                for (int i = 0; i < 6 && !fits; i++)
                {
                    r = new Rect(i % 2 == 0 ? n.At.x + off : n.At.x - off - w, n.At.y - h / 2 + (i / 2 == 0 ? 0f : i / 2 == 1 ? -h : h), w, h);
                    fits = r.x >= area.x && r.xMax <= area.xMax && r.y >= area.y && r.yMax <= area.yMax; if (fits) foreach (var p in plates) if (p.Overlaps(r)) { fits = false; break; }
                }
                if (!fits) continue; plates.Add(new Rect(r.x - 2, r.y - 1, r.width + 4, r.height + 2)); var c = Palette.Of(n.Of.Side);
                Shape(r, Skin.Tile, n.Strong ? Skin.Now.PlateStrong : Skin.Now.Plate); Shape(new Rect(r.x + 4, r.y + 4, 3, h - 8), Skin.Track, c);
                Write(new Rect(r.x + 12, r.y - 1, own + 6, h), name, Skin.Tag, Color.Lerp(c, Skin.Strong, 0.72f)); if (n.More != "") Write(new Rect(r.x + 12 + own + 9f, r.y - 1, more + 6, h), n.More, Skin.TagSmall, Skin.Now.PlateMore);
            }
        }

        /// <summary>A mark for a thing: a diamond for aircraft, a small one for missiles, a square for what is on the ground, each with a dark rim.</summary>
        private static void Mark(Vector2 at, Track u, float size)
        {
            var c = Palette.Of(u.Side); if (u.Kind == UnitKind.Missile) c = Color.Lerp(c, Color.white, 0.4f); var rim = new Color(0.02f, 0.03f, 0.05f, 0.85f);
            if (u.IsFlyer || u.Kind == UnitKind.Missile) { Sign(new Rect(at.x - size, at.y - size, size * 2, size * 2), "diamond", size + 5f, rim); Sign(new Rect(at.x - size, at.y - size, size * 2, size * 2), "diamond", size, c); }
            else { float s = Mathf.Round(size * 0.62f); Fill(new Rect(at.x - s / 2 - 1.5f, at.y - s / 2 - 1.5f, s + 3f, s + 3f), rim); Fill(new Rect(at.x - s / 2, at.y - s / 2, s, s), c); }
        }

        private void DrawLabels()
        {
            if (Event.current.type != EventType.Repaint || stage.Camera == null) return;
            var origin = GameBridge.Origin; float k = W / Screen.width; names.Clear(); onGround.Clear();
            void Add(Track u, Vector3 s) { var at = new Vector2(s.x * k, (Screen.height - s.y) * k); float room = 0f, real = Vector3.Distance(rig.Position, U.V(u.At(time).Pos)); if (u.IsFlyer && real < SymbolReach) { float solid = Symbolic(u, real); if (solid > 0.02f) { Symbol(at, u, real, solid); room = 34f; } } else Mark(at, u, u.IsFlyer ? 13f : u.Kind == UnitKind.Missile ? 9f : 11f); names.Add(new Name { At = at, Of = u, More = Far(s.z), Far = s.z, Off = room, Strong = u == rig.Subject }); }
            foreach (var u in rec.Tracks)
            {
                bool vehicle = u.Kind == UnitKind.Vehicle;
                if (!u.IsFlyer && u.Kind != UnitKind.Missile && (labels < 2 || !vehicle && u.Kind != UnitKind.Ship) || !u.AliveAt(time)) continue;
                var pos = u.At(time).Pos; var s = stage.Camera.WorldToScreenPoint(U.V(pos) + origin);
                if (s.z < 1 || s.x < 0 || s.y < 0 || s.x > Screen.width || s.y > Screen.height) continue;
                // On a map everybody counts, however high the camera is.
                if (vehicle) { if (s.z < 25000f || Tactical) onGround.Add(new KeyValuePair<float, (Track, Vector3)>(s.z, (u, s))); continue; }
                if (u.Kind == UnitKind.Missile && s.z > 20000 && !Tactical || u == rig.Subject && s.z < 200) continue;
                Add(u, s);
            }
            // The closest vehicles get their names, the rest of a big convoy only a mark.
            onGround.Sort((a, b) => a.Key.CompareTo(b.Key)); for (int i = 0; i < onGround.Count && i < (Tactical ? 600 : 150); i++) Add(onGround[i].Value.Item1, onGround[i].Value.Item2);
            DrawSymbols(); Plates(new Rect(0, 0, W, viewH), 60);
        }

        private readonly List<KeyValuePair<float, (Track, Vector3)>> onGround = new List<KeyValuePair<float, (Track, Vector3)>>();
    }

    internal static class TrackExtras
    {
        public static SampleFlags Flags(this Track k, float t) => k.At(t).Flags;
    }
}
