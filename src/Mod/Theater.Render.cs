using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// Turns a cinematic into a video file. First it plays once at normal speed, only for its sound. Then every picture is put together from several
    /// passes, however long that takes. Afterwards everything in the game is as it was.
    /// </summary>
    internal sealed partial class Theater
    {
        private enum Phase { Ready, Sound, Prepare, Test, Pictures, Closing, Done, Failed }

        /// <summary>One film being rendered.</summary>
        private sealed class Run
        {
            public Phase Step; public string File = "", Trouble = "", Note = ""; public int W, H, Fps, Passes; public double Length, Start; public Forecast Guess; public double SecondFrom, Since; public int Learned; public long Pictures; public Shutter Shutter; public Grade Grade; public bool Sound, Glass, Fades, FromMenu;
            public SoundTape Tape; public Microphone Ear; public AudioListener Ears; public Camera Desk; public Pieces Pieces; public long From; public Lab Lab; public Darkroom Room; public RenderTexture Raw, Film, Small, Pane; public Camera Main, Second; public RenderTexture MainWas, SecondWas;
            public long Picture, Panes; public int Pass, Asked, Got, Ready; public double Shown, Clock; public bool Armed, ArmedGlass, Turned; public float Began, StepBegan, FirstAt; public int Warm, Told; public bool Seen;
            public int Sync, Rate; public bool Background; public readonly List<(Texture Of, float Was)> Sharp = new List<(Texture, float)>(); public readonly List<Behaviour> Quiet = new List<Behaviour>(); public readonly List<AudioSource> Bypassed = new List<AudioSource>(); public object Smooth; public float Exposure, Speed; public float LoudWas;
        }
        private Run run; private Pieces.Rest rest, goesOn; private string restFor; private bool restDoomed; private bool renderWaiting, renderMenu; private EditFile renderOf;
        /// <summary>The window with the settings for a video is open.</summary>
        private bool Rendering;
        private string renderName = "", renderFolder = ""; private bool browsing; private Vector2 browseScroll; private string[] browseList = new string[0]; private string browseAt;

        private static readonly int[] heights = { 720, 1080, 1440, 2160 }; private static readonly string[] heightNames = { "720p", "1080p", "1440p", "4K" };
        private static readonly int[] rates = { 24, 30, 60 }; private static readonly string[] rateNames = { "24", "30", "60" };
        private static readonly int[] passCounts = { 2, 6, 16, 32 }; private static readonly string[] qualityNames = { "Draft", "Good", "High", "Best" };
        private static readonly string[] lookNames = { "Natural", "Cinema", "Golden", "Cold", "Noir", "Old film" };
        private static int PassesFor(int quality, int height) => Mathf.Max(passCounts[Mathf.Clamp(quality, 0, 3)], height > Screen.height * 1.2f ? 4 : 1);
        private static long BitsFor(int w, int h, int fps) => (long)(w * (long)h * Math.Pow(fps, 0.75) * 1.7 * 0.33);

        // ---- the window with the settings ----

        private void ChooseRender(EditFile f)
        {
            KeepEdit(true); renderOf = f; Rendering = true; browsing = false; message = ""; restFor = null; goesOn = null; partial = false; partFrom = 0f; partTo = f != null ? f.Edit.Length : edit.Length; partGrab = 0; partSeen = float.NaN; if (f == null && Active && !rolling && edit.Shots.Count > 0) Pick(0); renderName = f != null ? f.Edit.Name : edit.Name; renderFolder = Settings.RenderFolder.Value; if (renderFolder == "") renderFolder = DefaultFolder; if (playing) playing = false;
        }
        private static string DefaultFolder => Path.Combine(Plugin.Folder, "Videos");
        private Edit Reel => renderOf != null ? renderOf.Edit : edit;

        // Only a part of the film, if the player wants that. In seconds of the whole film.
        private bool partial; private float partFrom, partTo; private int partGrab; private const float PartLeast = 1f;
        private float FilmFrom(Edit e) => partial ? Mathf.Clamp(partFrom, 0f, Mathf.Max(0f, e.Length - PartLeast)) : 0f;
        private float FilmTo(Edit e) => partial ? Mathf.Clamp(partTo, Mathf.Min(e.Length, FilmFrom(e) + PartLeast), e.Length) : e.Length;
        /// <summary>Two handles on a small copy of the film. They catch at the cuts and at the place where the editor stands.</summary>
        private void DrawPart(Rect r, Edit e)
        {
            float all = Mathf.Max(0.1f, e.Length), a = FilmFrom(e), b = FilmTo(e); var line = new Rect(r.x + 8, r.y + 7, r.width - 16, 12); float X(float t) => line.x + line.width * t / all; Shape(line, Skin.Track, Skin.Edge);
            Shape(new Rect(X(a), line.y, Mathf.Max(4f, X(b) - X(a)), line.height), Skin.Track, accent); for (int i = 1; i < e.Shots.Count; i++) Fill(new Rect(X(e.Start(i)) - 0.5f, line.y, 1, line.height), Skin.Base);
            bool here = rolling && renderOf == null && edit != null; if (here) Fill(new Rect(X(Mathf.Min(roll, all)) - 1, line.y - 4, 2, line.height + 8), Color.white);
            foreach (float t in new[] { a, b }) Shape(new Rect(X(t) - 6, line.y - 5, 12, line.height + 10), Skin.Thumb.normal.background != null ? Skin.Thumb : Skin.Track, Color.white);
            var ev = Event.current; if (ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition)) { float at = ev.mousePosition.x; partGrab = Mathf.Abs(at - X(a)) < Mathf.Abs(at - X(b)) || Mathf.Abs(a - b) < 0.01f && at < X(a) ? 1 : 2; ev.Use(); }
            // Under each handle the time it stands at, and above the mouse what the film shows there.
            string sa = Exact(a), sb = Exact(b); float wa = small.CalcSize(new GUIContent(sa)).x, wb = small.CalcSize(new GUIContent(sb)).x, xa = Mathf.Clamp(X(a) - wa / 2, r.x, r.xMax - wa - wb - 14), xb = Mathf.Clamp(X(b) - wb / 2, xa + wa + 14, r.xMax - wb); Write(new Rect(xa, line.yMax + 6, wa + 4, 20), sa, small, Color.white); Write(new Rect(xb, line.yMax + 6, wb + 4, 20), sb, small, Color.white);
            partSeen = partGrab == 1 ? a : partGrab == 2 ? b : new Rect(r.x, r.y - 4, r.width, 30).Contains(ev.mousePosition) ? Mathf.Clamp01((ev.mousePosition.x - line.x) / line.width) * all : float.NaN; partSpot = new Vector2(float.IsNaN(partSeen) ? 0f : X(partSeen), line.y - 12);
            if (partGrab == 0) return; if (!Input.GetMouseButton(0)) { partGrab = 0; return; }
            float to = Mathf.Clamp01((Mouse.x - line.x) / line.width) * all, near = 6f * all / line.width, best = near; float caught = to; void Catch(float t) { if (Mathf.Abs(t - to) < best) { best = Mathf.Abs(t - to); caught = t; } } for (int i = 0; i <= e.Shots.Count; i++) Catch(i == e.Shots.Count ? all : e.Start(i)); if (here) Catch(roll);
            if (partGrab == 1) partFrom = Mathf.Clamp(caught, 0f, Mathf.Max(0f, b - PartLeast)); else partTo = Mathf.Clamp(caught, Mathf.Min(all, a + PartLeast), all);
        }

        private float partSeen = float.NaN; private Vector2 partSpot;
        /// <summary>Whether the film stands ready behind the window, so that small pictures can be taken from it.</summary>
        private bool Previews => Rendering && partial && renderOf == null && Active && rolling && edit != null && edit.Shots.Count > 0;
        /// <summary>A small picture of the film at the place that is being chosen, with its time and the number of the shot.</summary>
        private void DrawGlimpse(Rect within, Edit e)
        {
            if (!partial || float.IsNaN(partSeen) || e.Shots.Count == 0) return; int i = 0; while (i + 1 < e.Shots.Count && e.Start(i + 1) <= partSeen + 0.001f) i++; if (partGrab == 2 && i > 0 && partSeen - e.Start(i) < 0.01f) i--; bool seen = Previews; float w = seen ? 256f : 150f, h = seen ? 144f : 0f;
            var box = new Rect(Mathf.Clamp(partSpot.x - w / 2, within.x + 8, within.xMax - w - 8), partSpot.y - h - 32, w, h + 28); Shape(new Rect(box.x - 3, box.y - 3, box.width + 6, box.height + 6), Skin.Tile, Skin.Accent); Fill(box, Skin.Base); if (seen) Photograph(e.Shots[i], new Rect(box.x, box.y, w, h), 1f, Mathf.Clamp(Mathf.Round((partSeen - e.Start(i)) * 5f) / 5f, 0f, Mathf.Max(0f, e.Shots[i].Length - 0.02f)));
            Write(new Rect(box.x, box.y + h + 3, w, 22), Exact(partSeen) + "   shot " + (i + 1), Skin.SmallMiddle, Color.white);
        }

        /// <summary>What a cinematic costs to render, as far as it can be known beforehand. Without its recording nobody knows how much smokes.</summary>
        private Forecast guessed; private string guessedFor, printed; private Recording printedOf;
        private Forecast Guess(Edit e)
        {
            if (printedOf != rec) { printedOf = rec; printed = rec != null ? Edit.PrintOf(rec) : null; } bool known = rec != null && Active && e.Print == printed && Settings.RenderSmoke.Value; string key = e.Name + "|" + e.Shots.Count + "|" + e.Length.ToString("0.00") + "|" + known + "|" + Settings.RenderPass.Value; if (guessed != null && guessedFor == key) return guessed; guessedFor = key;
            return guessed = known ? new Forecast(Forecast.Loads(rec, e, 0.5), 0.5, Settings.RenderBase.Value, Settings.RenderSmokeCost.Value) : new Forecast(new float[0], 0.5, Settings.RenderPass.Value, 0);
        }
        private static double Takes(Forecast g, double from, double to, int height, int fps, int passes) { double big = (height / 1080.0) * (height / 1080.0); return g.Between(from, to, fps, passes, 0.004 * big, 0.03 * big); }
        private Forecast Guess(Edit e, int fps, int passes) { var g = Guess(e); g.Share = Settings.RenderSmoke.Value ? Forecast.ShareOf(fps, passes, Settings.RenderShutter.Value, Smog.Holds) : 1f; return g; }
        private double Estimate(Edit e, double from, double to, int height, int fps, int passes, bool sound) => Takes(Guess(e, fps, passes), from, to, height, fps, passes) + (from > 0.0 ? 64.0 * (Guess(e).Pass + Guess(e).Smoke * Guess(e).Load(from)) : 0.0) + (sound ? to - from : 0.0) + (loaded ? 2.0 : 11.0);
        private const string RoughGuess = "Rough guess. Heavy smoke can make this take much longer.";
        private static bool loaded;
        private static string Lasts(double s) => s < 90 ? Math.Max(5, Math.Round(s / 5.0) * 5) + " seconds" : s < 5400 ? Math.Round(s / 60.0) + " minutes" : Math.Floor(s / 3600.0) + " h " + Math.Round(s % 3600 / 60.0) + " min";

        private void DrawRenderSetup(Rect r)
        {
            loaded = Active; var e = Reel; if (e == null) { Rendering = false; return; } if (browsing) { DrawBrowse(r); return; }
            float x = r.x + 24, y = r.y + 18; Write(new Rect(x, y, r.width - 100, 34), "Render: " + e.Name, Skin.Big, Color.white); if (SignButton(new Rect(r.xMax - 56, r.y + 18, 32, 32), "cross")) { Rendering = false; return; }
            y += 50; float left = x, wide = 440f, top = y; void Head(string s) { Caption(x, y, s); y += 24; }
            void Pick(string name, BepInEx.Configuration.ConfigEntry<int> set, int[] values, string[] names) { Write(new Rect(x, y + 6, 110, 24), name, text, Color.white); int now = Array.IndexOf(values, set.Value), to = Tabs(new Rect(x + 110, y, wide - 110, 34), now, names); if (to != now && to >= 0) set.Value = values[to]; y += 40; }
            void Slide(string name, BepInEx.Configuration.ConfigEntry<float> set, float from, bool signed = false)
            {
                Write(new Rect(x, y, 140, 24), name, text, Color.white); float v = Slider(new Rect(x + 140, y, wide - 200, 24), set.Value, from, 1f, (float)set.DefaultValue); if (Mathf.Abs(v - (float)set.DefaultValue) < 0.025f) v = (float)set.DefaultValue; if (Mathf.Abs(v - set.Value) > 0.002f) set.Value = v;
                Write(new Rect(x + wide - 56, y, 56, 24), signed ? (set.Value * 100f).ToString("+0;-0;0") : (set.Value * 100f).ToString("0") + "%", right, set.Value == (float)set.DefaultValue ? Skin.Muted : Color.white); y += 30;
            }
            bool Tick(string name, BepInEx.Configuration.ConfigEntry<bool> set, float dx, float w = 214f) { if (Check(new Rect(x + dx, y, w, 32), name, set.Value)) set.Value = !set.Value; return set.Value; }

            Head("Video"); Pick("Resolution", Settings.RenderHeight, heights, heightNames); Pick("Pictures / s", Settings.RenderFps, rates, rateNames); Pick("Quality", Settings.RenderQuality, new[] { 0, 1, 2, 3 }, qualityNames);
            Write(new Rect(x, y - 2, wide, 20), "Higher quality means sharper edges and softer motion, and takes longer.", small, Skin.Muted); y += 26;
            Head("Look"); int look = Settings.RenderLook.Value, want = Fitted(new Rect(x, y, wide, 34), look, lookNames); if (want != look) Settings.RenderLook.Value = want; y += 42;
            Slide("Motion blur", Settings.RenderShutter, 0f); Slide("Background blur", Settings.RenderFocus, 0f); Slide("Glow", Settings.RenderGlow, 0f); Slide("Film grain", Settings.RenderGrain, 0f); Slide("Dark corners", Settings.RenderCorners, 0f);
            Slide("Brightness", Settings.RenderExposure, -1f, true); Slide("Contrast", Settings.RenderContrast, -1f, true); Slide("Color", Settings.RenderColor, -1f, true); Slide("Warmth", Settings.RenderWarmth, -1f, true);

            x = r.x + 24 + wide + 32; y = top; Head("Only in videos"); Tick("Realistic vapor", Settings.RenderVapor, 0); Tick("Realistic Mach cone", Settings.RenderCone, 222); y += 38; Tick("Realistic smoke", Settings.RenderSmoke, 0); Tick("Aircraft stir smoke", Settings.RenderStir, 222); y += 36;
            Tick("Realistic flames", Settings.RenderFlames, 0); Tick("Sharper textures", Settings.RenderSharp, 222); y += 36; Tick("Cinema bars", Settings.RenderBars, 0); Tick("Fade in and out", Settings.RenderFades, 222); y += 38; Tick("Sound", Settings.RenderSound, 0); Tick("Instruments", Settings.RenderGlass, 222); y += 46;
            Head("File"); Write(new Rect(x, y + 5, 60, 24), "Name", text, Color.white); GUI.SetNextControlName("Debrief video"); renderName = GUI.TextField(new Rect(x + 66, y, wide - 66 - 44, 32), renderName, 60, Skin.Field); Write(new Rect(x + wide - 38, y + 5, 40, 24), ".mp4", text, Skin.Muted); y += 38;
            Write(new Rect(x, y + 5, 60, 24), "Folder", text, Color.white); renderFolder = GUI.TextField(new Rect(x + 66, y, wide - 66 - 96, 32), renderFolder, 240, Skin.Field); if (Button(new Rect(x + wide - 90, y, 90, 32), "Choose")) { Browse(Directory.Exists(renderFolder) ? renderFolder : DefaultFolder); return; } y += 38;
            if (Button(new Rect(x + 66, y, 180, 30), "My Videos folder")) renderFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos); if (Button(new Rect(x + 252, y, wide - 252, 30), "Debrief folder")) renderFolder = DefaultFolder; y += 42;
            Write(new Rect(x, y + 6, 66, 24), "Render", text, Color.white); int part = Tabs(new Rect(x + 66, y, wide - 66, 34), partial ? 1 : 0, "The whole film", "Only a part"); if (part != (partial ? 1 : 0)) { partial = part == 1; partGrab = 0; } y += 38; if (partial) DrawPart(new Rect(x, y, wide, 28), e); else partSeen = float.NaN; y += partial ? 48 : 6;

            int high = Settings.RenderHeight.Value, wideOut = high * 16 / 9, passes = PassesFor(Settings.RenderQuality.Value, high), fps = Settings.RenderFps.Value; double from = FilmFrom(e), to = FilmTo(e), takes = Estimate(e, from, to, high, fps, passes, Settings.RenderSound.Value), size = BitsFor(wideOut, high, fps) * (to - from) / 8e6;
            var box = new Rect(x, y, wide, 92); Shape(box, Skin.Tile, Skin.Card); Write(new Rect(x + 14, y + 10, wide - 20, 28), "Takes about " + Lasts(takes), title, Color.white); Write(new Rect(x + 14, y + 40, wide - 20, 20), (partial ? Exact((float)from) + " to " + Exact((float)to) + ", " : "for ") + Exact((float)(to - from)) + " of video, " + wideOut + " x " + high + ", up to " + size.ToString("#,0") + " MB", small, Skin.Muted);
            Write(new Rect(x + 14, y + 64, wide - 20, 22), RoughGuess, small, Skin.Amber);

            string restKey = renderFolder + "|" + e.Name + "|" + e.Shots.Count; if (restFor != restKey) { restFor = restKey; restDoomed = false; rest = Pieces.Find(renderFolder.Trim().Trim('"'), e); }
            if (rest != null)
            {
                var strip = new Rect(x, box.yMax + 6, wide, 78); Shape(strip, Skin.Tile, Skin.Card); Write(new Rect(strip.x + 14, strip.y + 5, strip.width - 24, 34), restDoomed ? "Throw away what is finished of this video? The cinematic stays." : "Not finished: " + (rest.Done * 100 / Math.Max(1, rest.Pictures)) + "% of " + (rest.Length > 0 && rest.Length < e.Length - 0.05f ? "a part (" + Exact((float)rest.Start) + " to " + Exact((float)(rest.Start + rest.Length)) + ")" : "a video of this cinematic") + " is backed up, from " + rest.When.ToString("d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ". It keeps its settings.", Skin.WrapSmall, Color.white);
                if (Press(new Rect(strip.x + 14, strip.y + 40, 150, 32), restDoomed ? "Throw away" : "Continue it", restDoomed ? Skin.Danger : Skin.Primary)) { if (restDoomed) { Pieces.Clear(rest.Folder); rest = null; restDoomed = false; } else GoOn(); return; }
                if (Button(new Rect(strip.x + 172, strip.y + 40, 130, 32), restDoomed ? "Keep it" : "Throw away")) restDoomed = !restDoomed;
            }
            var line = new Rect(r.x + 24, r.yMax - 58, r.width - 48, 36); if (Button(new Rect(line.x, line.y, 150, 36), "Reset the look")) foreach (var s in new[] { Settings.RenderShutter, Settings.RenderFocus, Settings.RenderGlow, Settings.RenderGrain, Settings.RenderCorners, Settings.RenderExposure, Settings.RenderContrast, Settings.RenderColor, Settings.RenderWarmth }) s.Value = (float)s.DefaultValue;
            Write(new Rect(line.x + 166, line.y + 2, 380, 36), message != "" ? message : "The game is busy until the video is done. You can stop it at any time.", Skin.WrapSmall, message != "" ? Skin.Amber : Skin.Muted);
            if (Button(new Rect(line.xMax - 300, line.y, 110, 36), "Cancel")) { Rendering = false; message = ""; return; }
            if (Press(new Rect(line.xMax - 182, line.y, 182, 36), "Start rendering", Skin.Primary)) { StartRender(); return; }
            DrawGlimpse(r, renderOf != null ? renderOf.Edit : edit);
        }

        private void Browse(string at)
        {
            browsing = true; browseScroll = Vector2.zero; browseAt = at;
            try { if (at == "") browseList = DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)).Select(d => d.Name).ToArray(); else { if (!Directory.Exists(at)) Directory.CreateDirectory(at); browseList = new DirectoryInfo(at).GetDirectories().Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).OrderBy(d => d.Name).Select(d => d.FullName).ToArray(); } message = ""; }
            catch (Exception e) { browseList = new string[0]; message = "Cannot look into that folder: " + e.Message; }
        }
        private void DrawBrowse(Rect r)
        {
            float x = r.x + 24, y = r.y + 18, w = r.width - 48; Write(new Rect(x, y, w, 34), "Where should the video go?", Skin.Big, Color.white); y += 50;
            if (Button(new Rect(x, y, 90, 32), "Up") && browseAt != "") { Browse(Path.GetDirectoryName(browseAt.TrimEnd('\\', '/')) ?? ""); return; } Write(new Rect(x + 104, y + 5, w - 110, 24), browseAt == "" ? "This PC" : browseAt, text, Color.white); y += 44;
            var area = new Rect(x, y, w, r.yMax - y - 76); if (browseList.Length == 0) Write(area, "No folders in here. You can still use this one.", text, Skin.Muted); browseScroll = GUI.BeginScrollView(area, browseScroll, new Rect(0, 0, w - 20, browseList.Length * 34)); string go = null;
            int first = Mathf.Max(0, (int)(browseScroll.y / 34)); for (int i = first; i < Mathf.Min(browseList.Length, first + (int)(area.height / 34) + 2); i++) { var row = new Rect(0, i * 34, w - 20, 30); if (Press(row, "", Skin.Button)) go = browseList[i]; Sign(new Rect(4, row.y, 26, 30), "closed", 13, accent); string name = Path.GetFileName(browseList[i].TrimEnd('\\', '/')); Write(new Rect(36, row.y + 4, w - 60, 24), name == "" ? browseList[i] : name, text, Color.white); }
            GUI.EndScrollView(); if (go != null) { Browse(go); return; }
            if (Button(new Rect(r.xMax - 24 - 300, r.yMax - 58, 110, 36), "Cancel")) { browsing = false; return; } if (browseAt != "" && Press(new Rect(r.xMax - 24 - 182, r.yMax - 58, 182, 36), "Use this folder", Skin.Primary)) { renderFolder = browseAt; browsing = false; }
        }

        /// <summary>Goes on with a video that was not finished, exactly as it was begun.</summary>
        private void GoOn()
        {
            var r = rest; if (r == null || Busy) return; if (rec != null && Active && r.Edit.Print != Edit.PrintOf(rec)) { message = "It belongs to another recording. Open that one first."; return; }
            r.Apply(); goesOn = r; Rendering = false; GUIUtility.keyboardControl = 0; message = ""; Plugin.Log.LogInfo("Going on with " + r.File + " from picture " + r.Done + " of " + r.Pictures + ".");
            if (Active) { renderMenu = false; if (edit == null || !r.Is(edit)) OpenEdit(new EditFile { Path = r.Sheet, Edit = r.Edit }); Begin(); return; }
            renderWaiting = true; renderMenu = true; PlayEdit(new EditFile { Path = r.Sheet, Edit = r.Edit }); if (waiting == null) { renderWaiting = false; goesOn = null; }
        }

        private void StartRender()
        {
            goesOn = null;
            string folder = renderFolder.Trim().Trim('"');
            try { if (folder == "" || !Path.IsPathRooted(folder)) throw new Exception("that is not a full path"); Directory.CreateDirectory(folder); string probe = Path.Combine(folder, "debrief " + Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(probe, ""); File.Delete(probe); }
            catch (Exception e) { message = "This folder cannot be used: " + e.Message; return; }
            Settings.RenderFolder.Value = folder == DefaultFolder ? "" : folder; if (Reel == null || Reel.Shots.Count == 0) { message = "There are no shots to render."; return; }
            try { var drive = new DriveInfo(Path.GetPathRoot(folder)); double need = 2.0 * BitsFor(Settings.RenderHeight.Value * 16 / 9, Settings.RenderHeight.Value, Settings.RenderFps.Value) * (FilmTo(Reel) - FilmFrom(Reel)) / 8.0; if (drive.AvailableFreeSpace < need * 1.1 + 5e7) { message = "There is not enough room on " + drive.Name + " for this video."; return; } } catch { }
            Rendering = false; GUIUtility.keyboardControl = 0; message = "";
            if (renderOf == null || Active && editPath == renderOf.Path) { renderMenu = false; Begin(); return; }
            renderWaiting = true; renderMenu = !Active; var f = renderOf; PlayEdit(f); if (waiting == null) renderWaiting = false;
        }

        // ---- rendering ----

        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
        /// <summary>Windows does not go to sleep while this is on.</summary>
        private static void KeepAwake(bool on) { try { SetThreadExecutionState(on ? 0x80000003u : 0x80000000u); } catch { } }

        private void Begin()
        {
            if (edit == null || edit.Shots.Count == 0 || run != null) return; KeepEdit(true); var on = goesOn; goesOn = null; double start = on != null ? on.Start : FilmFrom(edit), lasts = on != null && on.Length > 0 ? on.Length : on != null ? edit.Length : FilmTo(edit) - start; int h = Settings.RenderHeight.Value, w = h * 16 / 9, fps = Settings.RenderFps.Value, passes = PassesFor(Settings.RenderQuality.Value, h);
            string folder = Settings.RenderFolder.Value == "" ? DefaultFolder : Settings.RenderFolder.Value, name = Recorder.Safe(renderName).Trim().TrimEnd('.'); if (name == "") name = "Cinematic"; Directory.CreateDirectory(folder); string path = Path.Combine(folder, name + ".mp4"); for (int n = 2; File.Exists(path) || Directory.Exists(Pieces.FolderOf(path)); n++) path = Path.Combine(folder, name + " " + n + ".mp4");
            run = new Run
            {
                File = path, W = w, H = h, Fps = fps, Passes = passes, Start = start, Length = lasts, Guess = Guess(edit, fps, passes), Pictures = Math.Max(1, (long)Math.Round(lasts * fps)), Sound = Settings.RenderSound.Value && sounds != null, Glass = Settings.RenderGlass.Value, Fades = Settings.RenderFades.Value, FromMenu = renderMenu, Began = Time.realtimeSinceStartup, StepBegan = Time.realtimeSinceStartup,
                Shutter = new Shutter { Fps = fps, Passes = passes, Open = Settings.RenderShutter.Value },
                Grade = new Grade { Look = (FilmLook)Settings.RenderLook.Value, Exposure = Settings.RenderExposure.Value, Contrast = Settings.RenderContrast.Value, Saturation = Settings.RenderColor.Value, Warmth = Settings.RenderWarmth.Value, Glow = Settings.RenderGlow.Value, Grain = Settings.RenderGrain.Value, Corners = Settings.RenderCorners.Value, Bars = Settings.RenderBars.Value ? 2.39f : 0f },
                Sync = QualitySettings.vSyncCount, Rate = Application.targetFrameRate, Background = Application.runInBackground
            };
            if (on != null) { run.File = on.File; run.Picture = run.From = on.Done; run.Pictures = on.Pictures; }
            Application.runInBackground = true; KeepAwake(true); editing = setup = lookOpen = map = following = skyOpen = false; Settings.Cinematic.Value = true; seeking = 0; speed = Normal; Roll((float)start); playing = false;
            Plugin.Log.LogInfo("Rendering " + edit.Shots.Count + " shots, " + lasts.ToString("0.0") + " s from " + start.ToString("0.0") + ", " + w + "x" + h + " at " + fps + ", " + passes + " passes, screen " + Screen.width + "x" + Screen.height + ", sound " + run.Sound + ".");
        }

        private void To(Phase s) { run.Step = s; run.StepBegan = Time.realtimeSinceStartup; }

        /// <summary>Called at the start of every frame. Sets the second of the film that this frame shows.</summary>
        private void Develop()
        {
            var j = run; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; j.Armed = j.ArmedGlass = Seeker.Due = false; reverse = false; director = false; rolling = true; only = -1; if (edit == null) throw new Exception("the cinematic is gone");
            if (j.Step == Phase.Pictures || j.Step == Phase.Closing) { if (j.Lab.Error != null) { End("The video could not be made: " + j.Lab.Error.Split('\n')[0], j.Lab.Error); return; } }
            switch (j.Step)
            {
                case Phase.Ready:
                    {
                        // The places for the cameras on the ground first, because looking for them takes many frames.
                        roll = (float)j.Start; playing = false; bool busy = false;
                        for (; j.Ready < edit.Shots.Count; j.Ready++) { var s = edit.Shots[j.Ready]; if (edit.Start(j.Ready) > j.Start + j.Length + 0.1 || edit.Start(j.Ready) + s.Length < j.Start - 1.2) continue; var c = CutOf(s); if (!ScoutShot(s, c) || c.Camera == CameraKind.Impact && !rig.Scout(StrikeOf(c.Shot))) { busy = j.Warm++ < 3000; if (busy) break; } }
                        if (busy || Time.realtimeSinceStartup - j.StepBegan < 1f) return; if (j.Sound && !(j.From > 0 && Pieces.HasSound(j.File))) { StartTape(); To(Phase.Sound); } else To(Phase.Prepare); return;
                    }
                case Phase.Sound:
                    {
                        playing = true;
                        // The tape grows in blocks of a fiftieth of a second. Going by it directly, time stood still in most pictures and leapt in the next, and the pitch of everything that flew past trembled with it.
                        { double tape = j.Tape.Seconds, off = tape - j.Clock; j.Clock = Math.Abs(off) > 0.25 ? tape : j.Clock + Time.unscaledDeltaTime * Math.Max(0.5, Math.Min(1.5, 1.0 + off * 4.0)); }
                        roll = Mathf.Min((float)(j.Start + j.Clock), edit.Length); float taken = Time.realtimeSinceStartup - j.StepBegan; bool dead = taken > 4f && j.Tape.Seconds < 0.5;
                        if (dead) { Plugin.Log.LogWarning("Nothing of the sound arrives, so the video has none."); j.Note = "It has no sound, because the game did not pass any on."; j.Sound = false; } if (!dead && j.Tape.Seconds < j.Length + 0.2) return;
                        Plugin.Log.LogInfo("Sound recorded: " + j.Tape.Seconds.ToString("0.0") + " s in " + taken.ToString("0.0") + " s, loudest " + j.Tape.Peak.ToString("0.00") + "."); if (!dead && j.Tape.Peak < 0.0005f) j.Note = "Its sound is silent."; StopTape(); To(Phase.Prepare); return;
                    }
                // Getting everything ready stops the game for a while. First the screen has to say so, or it would only be black.
                case Phase.Prepare: playing = false; roll = (float)j.Start; if (j.Told < 2 && Time.realtimeSinceStartup - j.StepBegan < 3f) return; { var clock = System.Diagnostics.Stopwatch.StartNew(); StartPictures(); Plugin.Log.LogInfo("Got ready for the pictures in " + clock.ElapsedMilliseconds + " ms, " + (Application.isFocused ? "in front." : "in the background.")); } return;
                case Phase.Test: playing = false; roll = (float)j.Start; if (Time.realtimeSinceStartup - j.StepBegan > 5f) { Plugin.Log.LogWarning("The instruments could not be tried out, so the video has none."); j.Glass = false; j.Note = "It has no instruments, because the game did not draw them."; To(Phase.Pictures); } return;
                case Phase.Pictures:
                    {
                        playing = false; double at = Math.Max(0.0, Math.Min(edit.Length, j.Start + j.Shutter.At(j.Picture, j.Pass)));
                        // When a film goes on in the middle, the second before is played first, so that smoke, light and the camera are where they would have been.
                        int early = j.From > 0 || j.Start > 0 ? 64 : 4; if (early > 4 && j.Warm < early) at = Math.Max(0.0, at - (early - j.Warm) / 60.0);
                        // When the pictures come faster than they can be put together, this frame only waits.
                        if (j.Picture >= j.Pictures || j.Lab.Waiting > 14 || j.Asked - j.Got > 6) { Pulse.Step(0f); if (j.Picture >= j.Pictures && j.Lab.Over) { j.Pieces.Finish(); To(Phase.Closing); } return; }
                        Pulse.Step(j.Warm == 0 ? 0f : (float)Math.Max(0.0, at - j.Shown)); j.Shown = at; roll = (float)at; CameraRig.Exposing = j.Picture; j.Warm++; if (j.Warm <= early) return; if (j.Warm == early + 1) j.FirstAt = Time.realtimeSinceStartup; if (j.Pass == 0) Learn(j, at);
                        j.Armed = true; j.ArmedGlass = j.Glass && j.Pass == 0; Seeker.Due = j.Pass == 0; return;
                    }
                case Phase.Closing:
                    playing = false; Pulse.Step(0f); if (!j.Pieces.Done) { if (Time.realtimeSinceStartup - j.StepBegan > 1200f) End("Windows did not finish the video file.", "no answer from the encoder for twenty minutes"); return; }
                    if (j.Pieces.Error != null) { End("The video could not be made: " + j.Pieces.Error.Split('\n')[0], j.Pieces.Error + "\n" + j.Pieces.Story); return; }
                    { double took = Time.realtimeSinceStartup - j.FirstAt, fresh0 = Math.Max(1.0, (j.Pictures - j.From) * (double)j.Passes), each = took / fresh0; double extra = 0.03 * (j.H / 1080.0) * (j.H / 1080.0); float fresh = Mathf.Clamp((float)(each - 0.004 * (j.H / 1080.0) * (j.H / 1080.0) - extra / j.Passes), 0.004f, 2f), old = Settings.RenderPass.Value;
                    // One film is quicker than another, so the next guess leans on both.
                    if (j.Pictures - j.From >= 20) { Settings.RenderPass.Value = old > 0f ? Mathf.Sqrt(fresh * old) : fresh; if (j.Learned > 3) { Settings.RenderBase.Value = (float)j.Guess.Pass; if (j.Guess.Load(0) + j.Guess.Smoke > 0) Settings.RenderSmokeCost.Value = (float)j.Guess.Smoke; } }
                    Plugin.Log.LogInfo("Video finished: " + j.File + ", " + j.Pictures + " pictures, " + (each * 1000.0).ToString("0.0") + " ms for each pass, " + (Time.realtimeSinceStartup - j.Began).ToString("0") + " s in all, instruments in " + j.Panes + " pictures, encoder " + (j.Pieces.Hardware ? "graphics card" : "processor") + ". " + j.Pieces.Story); }
                    if (j.Pieces.Silenced) j.Note = "It has no sound, because Windows would not take it."; End(null, null); return;
            }
        }

        /// <summary>Every half second of film tells what it cost.</summary>
        private static void Learn(Run j, double at)
        {
            double now = Time.realtimeSinceStartup; if (j.Since <= 0) { j.Since = now; j.SecondFrom = at; return; } int some = (int)Math.Round((at - j.SecondFrom) * j.Fps); if (at - j.SecondFrom < 0.5 || some < 1) return;
            double big = (j.H / 1080.0) * (j.H / 1080.0), each = (now - j.Since) / (some * (double)j.Passes) - 0.004 * big - 0.03 * big / j.Passes; j.Guess.Learn((at + j.SecondFrom) / 2, Math.Max(0.002, each)); j.Learned++; j.Since = now; j.SecondFrom = at;
        }

        private void StartTape()
        {
            var j = run; j.Tape = new SoundTape(AudioSettings.outputSampleRate, (float)j.Length); var ears = FindObjectOfType<AudioListener>(); if (ears == null) { j.Sound = false; return; }
            Microphone.On = true; foreach (var s in FindObjectsOfType<AudioSource>()) if (s.bypassListenerEffects) { s.bypassListenerEffects = false; j.Bypassed.Add(s); }
            // What the game puts over its own sound was never over ours.
            foreach (var b in ears.GetComponents<Behaviour>()) if (b.enabled && b.GetType().Name.StartsWith("Audio") && b.GetType().Name.EndsWith("Filter")) { b.enabled = false; j.Quiet.Add(b); }
            j.LoudWas = AudioListener.volume; AudioListener.volume = 1f; 
            // The game keeps loudspeakers on the same object as the ears. Unity then gives what is heard to one of those, so we listen with ears of our own at the same place.
            var own = new GameObject("Debrief microphone"); own.transform.SetParent(ears.transform, false); ears.enabled = false; j.Ears = ears; own.AddComponent<AudioListener>(); j.Ear = own.AddComponent<Microphone>(); j.Ear.Tape = j.Tape;
        }
        private void StopTape()
        {
            var j = run; if (!Microphone.On) return; Microphone.On = false; playing = false; if (j.Ear != null) { j.Ear.Tape = null; var own = j.Ear.gameObject; own.GetComponent<AudioListener>().enabled = false; Destroy(own); j.Ear = null; } if (j.Ears != null) { j.Ears.enabled = true; j.Ears = null; } AudioListener.volume = j.LoudWas; foreach (var s in j.Bypassed) if (s != null) s.bypassListenerEffects = true; foreach (var b in j.Quiet) if (b != null) b.enabled = true; j.Bypassed.Clear(); j.Quiet.Clear();
        }

        private void StartPictures()
        {
            var j = run; playing = false; int w = Screen.width, h = Screen.height; j.Room = new Darkroom(w, h, j.W, j.H, j.Passes); j.Pieces = new Pieces(j.File, j.W, j.H, j.Fps, BitsFor(j.W, j.H, j.Fps), j.Pictures, j.From, edit, j.Start, j.Length); if (j.Sound && j.Tape != null) j.Pieces.Sound(j.Tape); j.Lab = new Lab(j.Room, j.Pieces, j.Grade, j.Pictures, j.From);
            // Exactly as large as the screen: the game's clouds break for good when they are drawn larger.
            // The game works in the kind of numbers that its target has. With plain ones everything brighter than white is cut off before the eyes of the game get used to it, so the clouds turn gray.
            j.Raw = new RenderTexture(w, h, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "Debrief film", hideFlags = HideFlags.HideAndDontSave }; j.Raw.Create(); j.Film = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { hideFlags = HideFlags.HideAndDontSave }; j.Film.Create(); j.Small = new RenderTexture(Mathf.Min(w, 1280), Mathf.Min(w, 1280) * h / w, 0, RenderTextureFormat.RGB111110Float) { hideFlags = HideFlags.HideAndDontSave }; j.Small.Create(); if (j.Glass) { j.Pane = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Debrief film instruments", hideFlags = HideFlags.HideAndDontSave }; j.Pane.Create(); }
            j.Main = stage.Camera; j.MainWas = j.Main.targetTexture; j.Main.targetTexture = j.Raw; j.Second = GameBridge.CockpitCamera as Camera; if (j.Second != null) { j.SecondWas = j.Second.targetTexture; if (GameBridge.StandsAlone(j.Second)) j.Second.targetTexture = j.Raw; else j.Second = null; }
            // The game paints buttons and texts together with the last camera that draws on the screen. While the film goes into a picture there is none, so an empty one stands in. It sees nothing and has no clouds.
            var desk = new GameObject("Debrief desk") { hideFlags = HideFlags.HideAndDontSave }; j.Desk = desk.AddComponent<Camera>(); j.Desk.cullingMask = 0; j.Desk.clearFlags = CameraClearFlags.SolidColor; j.Desk.backgroundColor = Color.black; j.Desk.depth = 100f; j.Desk.allowHDR = false; j.Desk.allowMSAA = false; j.Desk.useOcclusionCulling = false;
            j.Smooth = GameBridge.Smoothing(j.Main, null); if (Settings.RenderSharp.Value) Sharpen(); j.Exposure = float.NaN; j.Warm = 0; Pulse.Begin(); { float first = float.MaxValue, end = 0f; for (int i = 0; i < edit.Shots.Count; i++) { var s = edit.Shots[i]; if (edit.Start(i) > j.Start + j.Length + 0.1 || edit.Start(i) + s.Length < j.Start - 1.2) continue; first = Mathf.Min(first, s.From); end = Mathf.Max(end, s.To); } Filming.Begin(rec, puppets, first, end); } jumpedAt = Pulse.Now; settling = 3; To(j.Glass ? Phase.Test : Phase.Pictures); StartCoroutine(Snaps());
        }

        /// <summary>Lets the graphics card use finer versions of all pictures on things. On a screen they would flicker, but several passes together do not.</summary>
        private void Sharpen()
        {
            var j = run; float by = -Mathf.Clamp(Mathf.Log(Mathf.Max(1f, j.H / (float)Screen.height), 2f) + 0.7f + (j.Passes >= 16 ? 0.4f : 0f), 0.5f, 2f);
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture>()) if ((t is Texture2D || t is Texture2DArray) && t.mipmapCount > 1 && t.width >= 128) try { j.Sharp.Add((t, t.mipMapBias)); t.mipMapBias += by; } catch { }
            Plugin.Log.LogInfo("Finer textures: " + j.Sharp.Count + ", by " + by.ToString("0.0") + " steps.");
        }

        /// <summary>For every pass the camera looks a part of a pixel to the side.</summary>
        private void Nudge()
        {
            var j = run; if (j == null || j.Step != Phase.Pictures || j.Main == null) return; var (x, y) = j.Room.Offset(j.Pass);
            foreach (var c in new[] { j.Main, j.Second }) { if (c == null) continue; c.ResetProjectionMatrix(); var m = c.projectionMatrix; m.m02 += 2f * x / Screen.width; m.m12 += 2f * y / Screen.height; c.projectionMatrix = m; }
        }

        /// <summary>After everything is drawn, the picture is fetched from the graphics card.</summary>
        private IEnumerator Snaps()
        {
            var j = run; var end = new WaitForEndOfFrame();
            while (run == j && (j.Step == Phase.Pictures || j.Step == Phase.Test))
            {
                yield return end; if (run != j || !j.Armed || j.Step != Phase.Pictures) continue; var lab = j.Lab; long no = lab.Number(), picture = j.Picture; int pass = j.Pass; float bright = 1f; if (j.Fades) { double t = picture / (double)j.Fps, left = (j.Pictures - 1 - picture) / (double)j.Fps; bright = Mathf.SmoothStep(0f, 1f, (float)Math.Min(1.0, Math.Min(t, left) / 0.7)); }
                Graphics.Blit(j.Raw, j.Film); if (pass == 0) { Graphics.Blit(j.Raw, j.Small); j.Seen = true; }
                Fetch(j, j.Film, b => lab.Pass(no, b, picture, pass, bright)); if (++j.Pass >= j.Passes) { j.Pass = 0; j.Picture++; }
            }
        }
        private void Fetch(Run j, RenderTexture from, Action<byte[]> to)
        {
            j.Asked++; AsyncGPUReadback.Request(from, 0, TextureFormat.RGBA32, q =>
            {
                j.Got++; if (run != j) return; if (q.hasError) { Plugin.Log.LogError("The graphics card did not hand over a picture."); End("The graphics card did not hand over a picture.", "readback error"); return; }
                var data = q.GetData<byte>(); var b = j.Lab.Sheet(data.Length); data.CopyTo(b); to(b);
            });
        }

        /// <summary>The instruments are drawn twice, on black and on white. From the difference follows how much they cover.</summary>
        private float sooner;
        /// <summary>A picture of a video covers a stretch of time, and the instruments are drawn once, at its start. This is how much of the recording passes until its end.</summary>
        private float Rest(Run j)
        {
            if (edit == null || !rolling) return 0f; float last = (float)Math.Max(0.0, Math.Min(edit.Length, j.Start + j.Shutter.At(j.Picture, j.Passes - 1))); var (i, into) = edit.At(last); return i == edit.At(roll).Shot ? Mathf.Max(0f, edit.Shots[i].Time(into) - time) : 0f;
        }

        private void Glaze()
        {
            var j = run; if (j == null || !Painting || !j.Glass || j.Pane == null) return; var was = RenderTexture.active;
            try
            {
                if (j.Step == Phase.Test && !j.Turned) { j.Turned = true; Trial(j); return; }
                if (!j.ArmedGlass || !InCockpit && rig.Kind != CameraKind.Nose) return; j.Panes++; sooner = Rest(j);   // a camera that is lost during this picture shows its static from the start
                foreach (bool white in new[] { false, true }) { RenderTexture.active = j.Pane; GL.Clear(true, true, white ? Color.white : Color.black); same = white; DrawHud(); same = false; long no = j.Lab.Number(); var lab = j.Lab; bool w = white; RenderTexture.active = was; var copy = RenderTexture.GetTemporary(j.Pane.descriptor); Graphics.CopyTexture(j.Pane, copy); Fetch(j, copy, b => { lab.Glass(no, b, w); }); borrowed.Add((copy, Time.frameCount)); }
            }
            finally { same = false; sooner = 0f; RenderTexture.active = was; for (int i = borrowed.Count - 1; i >= 0; i--) if (Time.frameCount - borrowed[i].Since > 8) { RenderTexture.ReleaseTemporary(borrowed[i].Of); borrowed.RemoveAt(i); } }
        }
        /// <summary>The second of the two drawings, which has to show exactly what the first one did.</summary>
        private bool same;
        private readonly List<(RenderTexture Of, int Since)> borrowed = new List<(RenderTexture, int)>();
        /// <summary>Lines are drawn upside down compared with letters when the target is not the screen. Found out by trying.</summary>
        private bool inkFlips;

        /// <summary>Which way up things arrive when they are drawn into a picture and not on the screen. That differs between the graphics systems.</summary>
        private void Trial(Run j)
        {
            int w = j.Pane.width, h = j.Pane.height; bool Upper(Action draw)
            {
                RenderTexture.active = j.Pane; GL.Clear(true, true, Color.black); draw(); RenderTexture.active = null; var q = AsyncGPUReadback.Request(j.Pane, 0, TextureFormat.RGBA32); q.WaitForCompletion(); if (q.hasError) return true; var d = q.GetData<byte>(); long low = 0, high = 0;
                for (int y = 0; y < h; y += 8) for (int x = 0; x < w; x += 16) { int v = d[(y * w + x) * 4]; if (y < h / 2) low += v; else high += v; } Plugin.Log.LogInfo("Trial picture: first rows " + low + ", last rows " + high + "."); return high >= low;
            }
            // Rows go from the bottom up, so what is drawn in the upper half has to arrive in the last rows.
            bool letters = Upper(() => { var old = GUI.color; GUI.color = Color.white; GUI.DrawTexture(new Rect(0, 0, W, viewH / 2), Skin.White); GUI.color = old; });
            inkFlips = false; bool lines = Upper(() => { strokes.Clear(); hudScale = 1f; strokes.Add(new Stroke { A = new Vector2(0, viewH / 4), B = new Vector2(W, viewH / 4), Thick = viewH / 2, C = Color.white }); Flush(); strokes.Clear(); });
            inkFlips = letters != lines; j.Lab.FlipOver = !letters; Plugin.Log.LogInfo("Drawn into a picture, letters are " + (letters ? "upright" : "upside down") + " and lines " + (lines ? "upright" : "upside down") + "."); To(Phase.Pictures);
        }

        /// <summary>The eyes of the game get used to light in the time of the film.</summary>
        private void Accustom()
        {
            var j = run; if (j == null || j.Step != Phase.Pictures && j.Step != Phase.Test) return; if (settling > 0) { j.Exposure = float.NaN; j.Speed = 0f; return; }
            GameBridge.FilmExposure(ref j.Exposure, ref j.Speed, Pulse.Delta);
        }

        /// <summary>Ends it, however it went, and puts the game back as it was.</summary>
        private void End(string trouble, string details)
        {
            var j = run; if (j == null || j.Step == Phase.Done || j.Step == Phase.Failed) return; bool good = trouble == null; if (details != null) Plugin.Log.LogError("Rendering stopped: " + details);
            Cleared(j, !good); j.Trouble = trouble ?? ""; j.Step = good ? Phase.Done : Phase.Failed; playing = false; if (edit != null && edit.Shots.Count > 0) Roll(0f);
        }

        private void Cleared(Run j, bool drop)
        {
            void Try(Action a) { try { a(); } catch (Exception e) { Plugin.Log.LogError("After rendering: " + e); } }
            CameraRig.Exposing = -1; Try(StopTape); Try(() => { if (j.Desk != null) { j.Desk.enabled = false; Destroy(j.Desk.gameObject); j.Desk = null; } }); Try(() => Filming.End()); Try(() => Pulse.End()); Try(() => { if (j.Main != null) { j.Main.targetTexture = j.MainWas; j.Main.ResetProjectionMatrix(); if (j.Smooth != null) GameBridge.Smoothing(j.Main, j.Smooth); } }); Try(() => { if (j.Second != null) { j.Second.targetTexture = j.SecondWas; j.Second.ResetProjectionMatrix(); } });
            Try(() => { foreach (var (t, was) in j.Sharp) if (t != null) t.mipMapBias = was; j.Sharp.Clear(); }); Try(() => { AsyncGPUReadback.WaitAllRequests(); }); Try(() => { j.Lab?.Stop(); if (drop) j.Pieces?.Drop(); });
            Try(() => { foreach (var b in borrowed) RenderTexture.ReleaseTemporary(b.Of); borrowed.Clear(); foreach (var x in new[] { j.Raw, j.Film, j.Small }) if (x != null) { x.Release(); Destroy(x); } if (j.Pane != null) { j.Pane.Release(); Destroy(j.Pane); } });
            QualitySettings.vSyncCount = j.Sync; Application.targetFrameRate = j.Rate; Application.runInBackground = j.Background; KeepAwake(false); inkFlips = false; jumpedAt = Pulse.Now; settling = 3;
        }

        private bool Busy => run != null && run.Step != Phase.Done && run.Step != Phase.Failed;

        private Material projector;
        /// <summary>Shows the film on the screen. The buttons of the game brighten every picture they draw, so this goes past them.</summary>
        private void Preview(Texture of)
        {
            if (projector == null) projector = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave }; projector.mainTexture = of; if (!projector.SetPass(0)) return; float w = Screen.width, h = Screen.height;
            GL.PushMatrix(); GL.LoadPixelMatrix(0, w, h, 0); GL.Begin(GL.QUADS); GL.Color(Color.white); GL.TexCoord2(0, 1); GL.Vertex3(0, 0, 0); GL.TexCoord2(1, 1); GL.Vertex3(w, 0, 0); GL.TexCoord2(1, 0); GL.Vertex3(w, h, 0); GL.TexCoord2(0, 0); GL.Vertex3(0, h, 0); GL.End(); GL.PopMatrix();
        }

        /// <summary>How far it is, or how it ended. Covers the whole screen, because the camera does not draw there meanwhile.</summary>
        private void DrawRun()
        {
            var j = run; if (Busy && j.Raw != null && (j.Step == Phase.Pictures || j.Step == Phase.Closing || j.Step == Phase.Test)) { if (Painting && j.Seen) Preview(j.Small); }
            // Until the first picture is there, the last one from before stays, a little darker.
            bool blind = Busy && (j.Step == Phase.Prepare || !j.Seen && (j.Step == Phase.Pictures || j.Step == Phase.Test));
            if (blind && Painting) { if (j.Step == Phase.Prepare && j.Told == 0) Expose(ref cover); j.Told++; if (cover != null) GUI.DrawTexture(new Rect(0, 0, W, viewH), cover); Fill(new Rect(0, 0, W, viewH), new Color(0f, 0f, 0f, 0.45f)); }
            bool safe = Busy && j.Pieces != null && j.Pieces.Safe > 0, bare = Busy && !blind && j.Step == Phase.Pictures && j.Glass && (InCockpit || rig.Kind == CameraKind.Nose); float more = (safe ? 42f : 0f) + (bare ? 24f : 0f);
            var r = Busy ? new Rect(W / 2 - 330, viewH - 172 - more, 660, 144 + more) : new Rect(W / 2 - 360, viewH / 2 - 90, 720, 176); Panel(r, true); float x = r.x + 20, w = r.width - 40;
            if (!Busy)
            {
                bool good = j.Step == Phase.Done; Write(new Rect(x, r.y + 16, w, 28), good ? "The video is ready" : j.Trouble == "Stopped" ? "Rendering was stopped" : "The video could not be made", title, good ? Color.white : Skin.Amber);
                Write(new Rect(x, r.y + 48, w, 54), good ? j.File + (j.Note != "" ? "\n" + j.Note : "") : j.Trouble == "Stopped" ? (j.Pieces != null && j.Pieces.Safe > 0 ? "What is finished stays backed up. Press Render for the same cinematic to continue it." : "There is no file. The cinematic itself is unchanged.") : j.Trouble + (j.Pieces != null && j.Pieces.Safe > 0 ? " What is finished stays backed up." : ""), Skin.WrapSmall, Skin.Muted); float b = x, y = r.yMax - 54;
                if (good && Press(new Rect(b, y, 170, 36), "Show the folder", Skin.Primary)) try { Application.OpenURL("file:///" + Path.GetDirectoryName(j.File).Replace('\\', '/')); } catch { } if (good) b += 178;
                if (good && Button(new Rect(b, y, 130, 36), "Play the video")) try { Application.OpenURL("file:///" + j.File.Replace('\\', '/')); } catch { } if (good) b += 138;
                if (Button(new Rect(r.xMax - 20 - 170, y, 170, 36), j.FromMenu ? "Back to the menu" : "Back to the editor")) { run = null; if (j.FromMenu) { Leave(); GUIUtility.ExitGUI(); } else if (!editing) ToggleEditor(); }
                return;
            }
            double part = 0, left = -1; string what = blind ? "Getting ready for the pictures. The game may stand still for a moment." : "Getting ready"; float gone = Time.realtimeSinceStartup - j.StepBegan;
            if (j.Step == Phase.Sound) { part = j.Tape.Seconds / Math.Max(0.1, j.Length); what = "Recording the sound at normal speed, without playing it"; left = Math.Max(0, j.Length - j.Tape.Seconds) + Takes(j.Guess, j.Start + j.From / (double)j.Fps, j.Start + j.Length, j.H, j.Fps, j.Passes); }
            else if (j.Step == Phase.Pictures && !blind) { double done = (j.Picture + j.Pass / (double)j.Passes) / j.Pictures; part = done; what = "Picture " + Math.Min(j.Pictures, j.Picture + 1).ToString("#,0") + " of " + j.Pictures.ToString("#,0"); left = Takes(j.Guess, j.Start + done * j.Length, j.Start + j.Length, j.H, j.Fps, j.Passes); }
            else if (j.Step == Phase.Closing) { part = j.Pieces.Joined; what = "Putting the file together"; }
            Write(new Rect(x, r.y + 14, w, 26), "Rendering " + Path.GetFileNameWithoutExtension(j.File), title, Color.white); Write(new Rect(x, r.y + 42, w - 220, 22), what, text, Skin.Muted); if (left >= 0) Write(new Rect(x + w - 260, r.y + 42, 260, 22), "about " + Lasts(left) + " left", right, Color.white);
            var bar = new Rect(x, r.y + 74, w - 130, 8); Shape(bar, Skin.Track, Skin.Edge); if (part > 0.01) Shape(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01((float)part), bar.height), Skin.Track, accent); if (Button(new Rect(x + w - 110, r.y + 66, 110, 36), "Stop")) End("Stopped", null);
            Write(new Rect(x, r.y + 92, w - 130, 20), "Keep the game open." + (j.Pieces != null && j.Pieces.Safe > 0 ? " " + j.Pieces.Safe + (j.Pieces.Safe == 1 ? " segment backed up." : " segments backed up.") : ""), small, Skin.Muted); Write(new Rect(x, r.y + 114, w, 20), RoughGuess, small, Skin.Muted); float under = r.y + 138;
            if (safe) { Write(new Rect(x, under, w, 40), "Backed up means these parts of the video are safely on your disk. If the game crashes or you stop, you can continue from there.", Skin.WrapSmall, Skin.Muted); under += 42; }
            if (bare) Write(new Rect(x, under, w, 20), "The HUD isn't shown here, but it will be in the video.", small, Skin.Muted);
        }
    }
}
