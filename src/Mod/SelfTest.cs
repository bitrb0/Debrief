using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    internal sealed partial class Theater
    {
        /// <summary>
        /// Tests the mod in the real game while nobody is at the computer. It only runs when "Debrief Replays/Self test/request.txt" is
        /// there and has not expired. Each request is used once. It opens recordings from the main menu, tries every camera and the
        /// controls, takes pictures, writes a report, and closes the game. Any key or mouse button stops it. The player's settings and
        /// recordings stay as they were.
        /// </summary>
        internal sealed partial class SelfTest : MonoBehaviour, ILogListener
        {
            private const float PictureWide = 1280f;
            private static readonly CameraKind[] kinds = { CameraKind.Chase, CameraKind.Nose, CameraKind.Flyby, CameraKind.Free, CameraKind.Wing, CameraKind.Front, CameraKind.Cockpit, CameraKind.TV, CameraKind.Canopy, CameraKind.Mount };

            private sealed class Look { public string Recording = "", Name = "", Unit = ""; public float At; public CameraKind Camera; public bool Director, Film; public (Vector3, Vector3)? Seat; }

            private Theater t; private ConfigFile config; private Dictionary<ConfigDefinition, object> settings;
            private string folder, replays, step = "waiting for the main menu"; private StreamWriter report;
            private readonly List<string> wanted = new List<string>(); private readonly List<Look> looks = new List<Look>();
            private sealed class Ride { public Look Of; public float To; }
            private readonly List<Ride> rides = new List<Ride>();
            private bool quit = true, record = true, full = true, nuclear, sound, background, firm; private float minutes = 25f, began, volume;
            private readonly Queue<(string Name, IEnumerator Work)> jobs = new Queue<(string, IEnumerator)>(); private readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
            private int passed, failed, pictures; private bool over, stopping, bare; private readonly List<string> failures = new List<string>();
            private readonly object gate = new object(); private readonly List<(bool Ours, string Text)> errors = new List<(bool, string)>();

            // ---- starting ----

            public static void Begin(GameObject host, ConfigFile config)
            {
                string request = Path.Combine(Plugin.Folder, "Self test", "request.txt");
                if (!File.Exists(request)) return;
                try
                {
                    var lines = File.ReadAllLines(request); File.Delete(request);   // once only, whatever happens next
                    var test = host.AddComponent<SelfTest>(); test.config = config; test.t = host.GetComponent<Theater>();
                    if (test.Read(lines)) return;
                    Destroy(test);
                }
                catch (Exception e) { Plugin.Log.LogWarning("The self-test did not start: " + e.Message); }
            }

            /// <summary>For the Canopy camera: where it is and what it looks at, both in the aircraft.</summary>
            private static (Vector3, Vector3)? SeatOf(string s) { var n = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return (new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5])); }

            /// <returns>False when the request is too old, so that a forgotten one never surprises the player.</returns>
            private bool Read(string[] lines)
            {
                bool fresh = false;
                foreach (var raw in lines)
                {
                    int cut = raw.IndexOf('='); if (cut < 1 || raw.StartsWith("#")) continue;
                    string key = raw.Substring(0, cut).Trim().ToLowerInvariant(), value = raw.Substring(cut + 1).Trim(); bool yes = value == "yes";
                    if (key == "until") fresh = DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var end) && DateTime.UtcNow < end;
                    else if (key == "recordings") wanted.AddRange(value.Split('|').Select(x => x.Trim()).Where(x => x != ""));
                    else if (key == "quit") quit = yes;
                    else if (key == "record") record = yes;
                    else if (key == "full") full = yes;
                    else if (key == "firm") firm = yes;   // only Escape stops it, so that the PC can be used meanwhile
                    else if (key == "nuclear") nuclear = yes;
                    else if (key == "sound") sound = yes;
                    else if (key == "minutes") minutes = Mathf.Clamp(float.Parse(value, CultureInfo.InvariantCulture), 1f, 60f);
                    else if (ReadFilm(key, value)) { }
                    else if (key == "ride")
                    {
                        // recording ; from ; to ; camera or Director ; cinematic or tactical ; name ; part of the unit's name (optional). Played at 1x, every frame is measured.
                        var p = value.Split(';').Select(x => x.Trim()).ToArray(); bool director = p[3].Equals("Director", StringComparison.OrdinalIgnoreCase);
                        rides.Add(new Ride { To = float.Parse(p[2], CultureInfo.InvariantCulture), Of = new Look { Recording = p[0], At = float.Parse(p[1], CultureInfo.InvariantCulture), Director = director, Camera = director ? CameraKind.Chase : (CameraKind)Enum.Parse(typeof(CameraKind), p[3], true), Film = p[4] != "tactical", Name = p[5], Unit = p.Length > 6 ? p[6] : "" } });
                    }
                    else if (key == "look")
                    {
                        // recording ; seconds ; camera or Director ; cinematic or tactical ; name of the picture ; part of the unit's name (optional)
                        var p = value.Split(';').Select(x => x.Trim()).ToArray(); bool director = p[2].Equals("Director", StringComparison.OrdinalIgnoreCase);
                        looks.Add(new Look { Recording = p[0], At = float.Parse(p[1], CultureInfo.InvariantCulture), Director = director, Camera = director ? CameraKind.Chase : (CameraKind)Enum.Parse(typeof(CameraKind), p[2], true), Film = p[3].StartsWith("c", StringComparison.OrdinalIgnoreCase), Name = p[4], Unit = p.Length > 5 ? p[5] : "", Seat = p.Length > 6 ? SeatOf(p[6]) : null });
                    }
                }
                if (!fresh) { Plugin.Log.LogInfo("A self-test request was too old, so nothing is tested."); return false; }
                replays = Plugin.Folder;
                folder = Path.Combine(replays, "Self test", Plugin.Version + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)); Directory.CreateDirectory(folder);
                report = new StreamWriter(Path.Combine(folder, "report.txt"), false, new UTF8Encoding(false)) { AutoFlush = true };
                Say("Debrief " + Plugin.Version + " self-test, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)); Say(GameBridge.Report());
                settings = config.Keys.ToDictionary(k => k, k => config[k].BoxedValue);
                background = Application.runInBackground; volume = AudioListener.volume; began = Time.realtimeSinceStartup;
                BepInEx.Logging.Logger.Listeners.Add(this);
                stack.Push(Setup());
                Plugin.Log.LogInfo("The self-test has started. Any key stops it.");
                return true;
            }

            // ---- running: one step per frame, so that an error in one job does not end the others ----

            private void Update()
            {
                if (over) return;
                Beat();
                Application.runInBackground = true; if (!sound && !Rendering) AudioListener.volume = 0f;
                if (Time.realtimeSinceStartup - began < 5f && stack.Count == 0) return;
                if (!stopping && Time.frameCount % 60 == 0 && File.Exists(Path.Combine(Path.GetDirectoryName(folder.TrimEnd('\\', '/')), "stop.txt"))) { Say("STOPPED by a file during: " + step); stopping = true; jobs.Clear(); stack.Clear(); stack.Push(Tidy()); }
                if (!stopping && (firm ? Input.GetKeyDown(KeyCode.Escape) : Input.anyKeyDown)) { Say("STOPPED by a key or mouse button during: " + step); quit = firm && quit; stopping = true; jobs.Clear(); stack.Clear(); stack.Push(Tidy()); }
                if (!stopping && Time.realtimeSinceStartup - began > minutes * 60f) { Check(false, "The test ends in time", "it took more than " + minutes + " minutes, during: " + step); stopping = true; jobs.Clear(); stack.Clear(); stack.Push(Tidy()); }
                // Even the tidying may hang.
                if (stopping && Time.realtimeSinceStartup - began > minutes * 60f + 120f) { Finish(); return; }
                try
                {
                    while (stack.Count > 0)
                    {
                        var top = stack.Peek();
                        if (!top.MoveNext()) { stack.Pop(); continue; }
                        if (top.Current is IEnumerator inner) { stack.Push(inner); continue; }
                        return;
                    }
                    if (jobs.Count == 0) { Finish(); return; }
                    var next = jobs.Dequeue(); Say(""); Say("== " + next.Name + " =="); step = next.Name; stack.Push(Tidy()); stack.Push(next.Work);
                }
                catch (Exception e) { Check(false, step, "error in the test: " + e); stack.Clear(); if (!stopping) stack.Push(Tidy()); else Finish(); }
            }

            private long beat; private bool guarded;
            /// <summary>Nobody may be there to close a frozen game. So a test that has not moved for three minutes ends the game by itself, from outside of the frozen part.</summary>
            private void Beat()
            {
                System.Threading.Interlocked.Exchange(ref beat, DateTime.UtcNow.Ticks); if (guarded || !quit) return; guarded = true; string note = Path.Combine(folder, "frozen.txt");
                var guard = new System.Threading.Thread(() =>
                {
                    while (!over)
                    {
                        System.Threading.Thread.Sleep(2000); if (over || new TimeSpan(DateTime.UtcNow.Ticks - System.Threading.Interlocked.Read(ref beat)).TotalSeconds < 180) continue;
                        try { File.WriteAllText(note, "The game stopped moving during: " + step + ". The test closed it."); } catch (Exception) { }
                        System.Diagnostics.Process.GetCurrentProcess().Kill();
                    }
                }) { IsBackground = true, Name = "Debrief test guard" }; guard.Start();
            }

            private void OnGUI()
            {
                if (over || bare || Event.current.type != EventType.Repaint) return;
                var r = new Rect(Screen.width / 2f - 330f, 6f, 660f, 26f); var old = GUI.color; GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.Label(new Rect(r.x + 10f, r.y + 3f, r.width - 20f, 22f), "Debrief is testing itself: " + step + (firm ? ". Press Escape to stop." : ". Press any key to stop.")); GUI.color = old;
            }

            private void Finish()
            {
                over = true; Restore(); Application.runInBackground = background; AudioListener.volume = volume; Plugin.Folder = replays;
                Say(""); Say("RESULT: " + passed + " passed, " + failed + " failed, " + pictures + " pictures, " + ((Time.realtimeSinceStartup - began) / 60f).ToString("0.0") + " minutes."); foreach (var f in failures) Say("  FAILED " + f);
                Say("FINISHED"); report.Dispose(); BepInEx.Logging.Logger.Listeners.Remove(this);
                Plugin.Log.LogInfo("The self-test is over: " + passed + " passed, " + failed + " failed.");
                if (quit) Application.Quit();
            }

            private void OnApplicationQuit() { if (over) return; over = true; Restore(); Plugin.Folder = replays; try { Say("The game was closed during: " + step); report.Dispose(); } catch (ObjectDisposedException) { } }

            // ---- the report ----

            private void Say(string s) => report.WriteLine(s);
            private void Note(string s) => Say("  note  " + s);
            private void Check(bool ok, string what, string detail = "")
            {
                if (ok) passed++; else { failed++; failures.Add(step + ": " + what); }
                Say((ok ? "  pass  " : "  FAIL  ") + what + (detail != "" ? "  (" + detail + ")" : ""));
            }

            public void LogEvent(object sender, LogEventArgs e)
            {
                if ((e.Level & (LogLevel.Error | LogLevel.Fatal)) == 0 && !((e.Level & LogLevel.Warning) != 0 && e.Source.SourceName == "Debrief")) return;
                string s = e.Data == null ? "" : e.Data.ToString(); lock (gate) if (errors.Count < 400) errors.Add((e.Source.SourceName == "Debrief" || s.Contains("Debrief."), e.Level + ": " + s));
            }
            public void Dispose() { }

            /// <summary>Everything that went wrong in the log since the last time this was asked.</summary>
            private void Errors(string during)
            {
                List<(bool Ours, string Text)> all; lock (gate) { all = errors.ToList(); errors.Clear(); }
                var ours = all.Where(x => x.Ours).ToList(); Check(ours.Count == 0, "No errors from Debrief " + during, ours.Count == 0 ? "" : ours.Count.ToString());
                foreach (var x in ours.GroupBy(x => x.Text).Take(8)) Say("        " + x.Count() + "x " + Short(x.Key, 900));
                foreach (var x in all.Where(x => !x.Ours).GroupBy(x => Short(x.Text, 160)).Take(6)) Note("from the game or another mod " + during + ", " + x.Count() + "x " + x.Key);
            }
            private static string Short(string s, int most) { s = s.Replace("\r", "").Replace("\n", " / "); return s.Length > most ? s.Substring(0, most) + "..." : s; }

            // ---- helpers ----

            private static IEnumerator Wait(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }
            private static IEnumerator Until(Func<bool> what, float patience) { float end = Time.realtimeSinceStartup + patience; while (!what() && Time.realtimeSinceStartup < end) yield return null; }

            private void Restore() { foreach (var s in settings) if (!Equals(config[s.Key].BoxedValue, s.Value)) config[s.Key].BoxedValue = s.Value; }

            private IEnumerator Picture(string name)
            {
                bool done = false; bare = true; yield return null; StartCoroutine(Take(name, () => done = true)); yield return Until(() => done, 5f); bare = false;
                if (!done) Check(false, "Picture " + name, "nothing was drawn");
            }

            private IEnumerator Take(string name, Action done)
            {
                yield return new WaitForEndOfFrame();
                Texture2D whole = null, small = null; RenderTexture shrunk = null; var before = RenderTexture.active;
                try
                {
                    int w = Screen.width, h = Screen.height, sw = (int)Mathf.Min(PictureWide, w), sh = Mathf.Max(1, sw * h / w);
                    RenderTexture.active = null; whole = new Texture2D(w, h, TextureFormat.RGB24, false); whole.ReadPixels(new Rect(0, 0, w, h), 0, 0); whole.Apply();
                    shrunk = RenderTexture.GetTemporary(sw, sh, 0); whole.filterMode = FilterMode.Bilinear; Graphics.Blit(whole, shrunk);
                    RenderTexture.active = shrunk; small = new Texture2D(sw, sh, TextureFormat.RGB24, false); small.ReadPixels(new Rect(0, 0, sw, sh), 0, 0); small.Apply();
                    float least = 1f, most = 0f; for (int x = 1; x < 16; x++) for (int y = 1; y < 9; y++) { float g = small.GetPixel(sw * x / 16, sh * y / 9).grayscale; least = Mathf.Min(least, g); most = Mathf.Max(most, g); }
                    var write = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")?.GetMethod("EncodeToJPG", new[] { typeof(Texture2D), typeof(int) }); if (write == null) throw new InvalidOperationException("pictures cannot be written");
                    string file = (++pictures).ToString("000") + " " + Recorder.Safe(name) + ".jpg"; File.WriteAllBytes(Path.Combine(folder, file), (byte[])write.Invoke(null, new object[] { small, 88 }));
                    if (most - least < 0.03f) Check(false, "Picture " + file + " shows something", "it is all one color"); else Say("        picture " + file);
                }
                catch (Exception e) { Check(false, "Picture " + name, e.Message); }
                finally { RenderTexture.active = before; if (shrunk != null) RenderTexture.ReleaseTemporary(shrunk); Destroy(whole); Destroy(small); done(); }
            }

            private static bool Real(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);
            private void Pause() { t.playing = t.reverse = false; t.speed = Normal; }
            private void Reset() { Pause(); t.perch = null; if (t.tactic != Tactic.None) t.UseTactic(t.tactic); t.director = t.map = t.setup = t.lookOpen = t.following = false; t.looking = 0; t.chosen = null; t.panels = true; Settings.RideMissiles.Value = Settings.FollowTarget.Value = false; }

            // ---- the jobs ----

            private IEnumerator Setup()
            {
                yield return Until(() => GameBridge.InMenu && GameBridge.MainCamera != null, 240f);
                if (!GameBridge.InMenu) { Check(false, "The main menu appears"); yield break; }
                yield return Wait(8f); Check(true, "The main menu appears", Time.realtimeSinceStartup.ToString("0") + " s after the start");
                Say("Screen " + Screen.width + " x " + Screen.height + ", " + (Application.isFocused ? "in front" : "in the background, where the game runs slower, so frame times say little") + ".");
                Errors("while starting"); yield return Picture("Main menu");
                t.picker = true; t.message = ""; t.ListFiles(); yield return Wait(1f); yield return Picture("Recordings list"); t.page = 1; yield return Wait(0.5f); yield return Picture("Cinematics list"); if (themed) { t.page = 2; yield return Wait(1f); yield return Picture("UI looks"); var had = Settings.Theme.Value; for (int i = 1; i < Theme.Names.Length; i++) { Settings.Theme.Value = (ThemeKind)i; t.page = 0; yield return Wait(0.6f); yield return Picture("UI " + Theme.Names[i] + " list"); yield return Wait(3f); yield return Picture("UI " + Theme.Names[i] + " list, 3 seconds later"); } Settings.Theme.Value = had; } t.page = 0; t.picker = false; Check(!Directory.Exists(Path.Combine(replays, "Edits")) || Directory.GetFiles(Path.Combine(replays, "Edits"), "*.edit").Length == 0, "Old edits are now cinematics", t.edits.Count + ": " + string.Join(", ", t.edits.Select(e => (e.Edit != null ? e.Edit.Name : e.Path + " cannot be read"))));
                Check(t.files.Count > 0, "The list shows recordings", t.files.Count.ToString()); Check(t.files.All(f => f.Map != null), "Every recording can be read", string.Join(", ", t.files.Where(f => f.Map == null).Select(f => f.Title)));
                var rows = new List<FileRow>();
                foreach (var w in wanted.Concat(looks.Select(l => l.Recording)).Concat(rides.Select(r => r.Of.Recording)).Concat(FilmRecordings))
                {
                    var row = t.files.FirstOrDefault(f => f.Map != null && f.Title.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (row == null) Check(false, "There is a recording called " + w); else if (!rows.Any(r => r.Path == row.Path)) rows.Add(row);
                }
                if (rows.Count == 0) rows.AddRange(t.files.Where(f => f.Map != null).Take(1));
                foreach (var row in rows) jobs.Enqueue((row.Title, Replay(row)));
                if (record && rows.Count > 0) jobs.Enqueue(("Record a mission and watch it", Record(rows[0])));
            }

            /// <summary>Runs after every job, also when that broke off: settings back, replay closed, back to the main menu.</summary>
            private IEnumerator Tidy()
            {
                Restore(); bare = false; Stage.Flows = false; bool was = t.Active;
                if (was) t.Close();
                t.launch = null; t.picker = false; yield return null;
                if (was) { Check(Time.timeScale > 0f, "Time runs again after closing", "pace " + Time.timeScale); Check(!Patches.CameraHeld, "The game has its camera back"); }
                if (!GameBridge.InMenu) { yield return Until(() => !GameBridge.Loading, 120f); if (!GameBridge.InMenu) { t.ToMenu(); yield return Until(() => GameBridge.InMenu, 90f); Check(GameBridge.InMenu, "Back in the main menu"); } }
                yield return Wait(3f); t.picker = false; t.launched = false; t.Recorder.Off = false; Plugin.Folder = replays;
                Errors("while closing");
            }

            private IEnumerator Replay(FileRow row)
            {
                float start = Time.realtimeSinceStartup; t.Launch(row);
                yield return Until(() => t.Active || t.launch == null && t.loading == null && !t.Covered, 260f);
                Check(t.Active, "It opens from the main menu", t.Active ? (Time.realtimeSinceStartup - start).ToString("0") + " s" : t.message);
                if (!t.Active) yield break;
                Check(t.message == "", "It opens without a warning", t.message);
                yield return Wait(8f); Errors("while opening"); Reset(); t.begun = true;
                Check(t.puppets.StandIns == 0, "Every unit has its real model", t.puppets.StandIns + " plain shapes");
                foreach (var l in looks.Where(l => row.Title.IndexOf(l.Recording, StringComparison.OrdinalIgnoreCase) >= 0)) yield return LookAt(l);
                if (nuclear) { nuclear = false; yield return Nuclear(row); yield break; }
                foreach (var r in rides.Where(r => row.Title.IndexOf(r.Of.Recording, StringComparison.OrdinalIgnoreCase) >= 0)) yield return RideAlong(r);
                yield return Films(row); if (moments.Any(m => row.Title.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0)) yield return Moments();
                if (!full || wanted.Count > 0 && !wanted.Any(w => row.Title.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) yield break;
                Reset(); var k = t.rig.Subject; if (k == null) { Check(false, "There is something to follow"); yield break; }
                float at = Flying(k); Note("following " + k.TypeLabel + " at " + at.ToString("0.0") + " s");
                foreach (bool film in new[] { true, false }) foreach (var kind in kinds) if (film || kind == CameraKind.Chase || kind == CameraKind.Free) yield return Angle(k, at, kind, film);
                yield return Controls(k, at); yield return Screens(k, at); yield return Directing(k);
            }

            /// <summary>A moment at which it is well under way.</summary>
            private float Flying(Track k)
            {
                float end = Mathf.Min(t.rec.Duration, float.IsNaN(k.DestroyedAt) ? t.rec.Duration : k.DestroyedAt), best = k.Start, score = -1f;
                for (float s = k.Start; s < end - 12f; s += 1f) { if (!k.ExistsAt(s)) continue; float v = Mathf.Min(k.At(s).Vel.Length, 150f) - Mathf.Abs(s - (k.Start + (end - k.Start) * 0.4f)) * 0.3f; if (v > score) { score = v; best = s; } }
                return best;
            }

            private IEnumerator Angle(Track k, float at, CameraKind kind, bool film)
            {
                step = kind + " camera, " + (film ? "Cinematic" : "Tactical"); Say("  -- " + step); Pause(); Settings.Cinematic.Value = film; t.Follow(k); t.Use(kind); t.Jump(at); t.mouseMovedAt = -99f;
                yield return Wait(1.5f); t.playing = true;
                int frames = 0, seen = 0, bad = 0, under = 0; float sum = 0f, slowest = 0f, first = t.time, drift = 0f, end = Time.realtimeSinceStartup + 4f; Vector3? sat = null;
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null; frames++; sum += Time.unscaledDeltaTime; slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
                    var cam = t.stage.Camera; var pos = t.rig.Position; if (!Real(pos) || !(t.rig.Lens > 0.5f && t.rig.Lens < 170f)) { bad++; continue; }
                    // Set in the last frame, together with this time.
                    var s = k.At(t.time); var place = U.V(s.Pos); if (pos.y < CameraRig.Ground(pos, GameBridge.Origin) - 0.5f) under++;
                    var v = cam.WorldToViewportPoint(place + GameBridge.Origin); if (v.z > 0f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f) seen++;
                    if (kind == CameraKind.Canopy || kind == CameraKind.Mount) { var seat = Quaternion.Inverse(U.Q(s.Rot)) * (pos - place); if (sat == null) sat = seat; drift = Mathf.Max(drift, (seat - sat.Value).magnitude); }
                }
                if (frames == 0) { Check(false, "Frames are drawn"); yield break; }
                Check(t.time > first + 1f, "The replay plays", first.ToString("0.0") + " to " + t.time.ToString("0.0") + " s"); Check(bad == 0, "The camera has a real position", bad + " of " + frames + " frames do not");
                Check(under == 0, "The camera stays above the ground", under + " of " + frames + " frames are below");
                if (kind == CameraKind.Chase || kind == CameraKind.Flyby || kind == CameraKind.Front || kind == CameraKind.TV) Check(seen > frames * 0.7f, "The aircraft is in the picture", seen + " of " + frames + " frames");
                if (kind == CameraKind.Canopy || kind == CameraKind.Mount) Check(drift < 0.02f, "The camera is rigid", "moves " + (drift * 100f).ToString("0.0") + " cm in the aircraft");
                Note("frames: average " + (sum / frames * 1000f).ToString("0") + " ms, slowest " + (slowest * 1000f).ToString("0") + " ms" + (Application.isFocused ? "" : ", in the background"));
                yield return Picture(kind + (film ? " cinematic" : " tactical")); Errors("with this camera");
            }

            private IEnumerator Controls(Track k, float at)
            {
                step = "Playback controls"; Say("  -- " + step); Reset(); t.Follow(k); t.Use(CameraKind.Chase); t.Jump(at); yield return Wait(0.5f);
                float was = t.time; yield return Wait(1.5f); Check(t.time == was, "Pause holds the time");
                foreach (int s in new[] { 0, Normal, 5 })
                {
                    t.Jump(at); t.speed = s; t.playing = true; yield return null; float real = 0f; was = t.time;
                    // The replay itself never counts more than 0.1 s for one frame.
                    while (real < 2f) { yield return null; real += Mathf.Min(Time.unscaledDeltaTime, 0.1f); }
                    float pace = (t.time - was) / real; t.playing = false; Check(Mathf.Abs(pace / speeds[s] - 1f) < 0.12f, "Speed " + speeds[s] + "x", pace.ToString("0.00") + "x measured");
                }
                t.speed = Normal; t.Jump(at); t.reverse = t.playing = true; yield return Wait(1.5f); Check(t.time < at - 0.5f, "Rewind goes back", at.ToString("0.0") + " to " + t.time.ToString("0.0") + " s"); Pause();
                t.Use(CameraKind.Front); t.Jump(at); yield return Wait(1f); var there = t.rig.Position; t.Jump(Mathf.Min(at + 8f, t.rec.Duration)); yield return Wait(1f); t.Jump(at); yield return Wait(1f);
                Check((t.rig.Position - there).magnitude < 1f, "Jumping away and back shows the same view", (t.rig.Position - there).magnitude.ToString("0.00") + " m apart");
                was = t.time; t.NextEvent(); Check(t.analysis.Events.All(e => e.Kind == EventKind.Launch || e.T - 5f <= was + 0.5f) || t.time > was, "Next event jumps ahead");
                t.Jump(at); yield return null; int others = t.rec.Tracks.Count(x => x.IsFlyer && x.AliveAt(at)); var before = t.anchor; t.NextUnit(1); yield return null; Check(others < 2 || t.anchor != before, "Next unit changes the unit", others + " in the air");
                t.Jump(t.rec.Duration - 1f); t.playing = true; yield return Wait(2.5f); Check(!t.playing && t.time >= t.rec.Duration, "It stops at the end"); yield return Wait(1f);
                t.Jump(0f); yield return Wait(1f); Errors("while using the controls");
            }

            private IEnumerator Screens(Track k, float at)
            {
                step = "UI"; Say("  -- UI"); Reset(); t.Follow(k); t.Use(CameraKind.Chase); t.Jump(at); Settings.Cinematic.Value = false;
                t.labels = 2; yield return Wait(1f); yield return Picture("UI tactical with all labels");
                t.map = true; yield return Wait(4f); yield return Picture("UI map"); t.map = false;
                t.setup = true; yield return Wait(0.7f); yield return Picture("UI camera and director settings"); t.setup = false;
                t.lookOpen = true; yield return Wait(0.7f); yield return Picture("UI look at"); t.lookOpen = false;
                Settings.Cinematic.Value = true; t.mouseMovedAt = Time.unscaledTime; yield return Wait(0.3f); yield return Picture("UI cinematic with controls");
                Check(t.panels, "The UI did not switch itself off"); Errors("while drawing the UI"); t.labels = 1;
            }

            private IEnumerator Directing(Track k)
            {
                step = "Director"; Say("  -- Director, following " + k.TypeLabel); Reset(); t.Follow(k); Settings.Cinematic.Value = true; var cuts = t.cuts; Check(cuts != null && cuts.Count > 0, "The director has a plan"); if (cuts == null || cuts.Count == 0) yield break;
                float all = cuts.Sum(c => c.End - c.Start), gap = 0f; for (int i = 1; i < cuts.Count; i++) gap = Mathf.Max(gap, Mathf.Abs(cuts[i].Start - cuts[i - 1].End));
                Check(gap < 0.05f, "The plan has no gaps", gap.ToString("0.00") + " s"); var brief = cuts.Where(c => c.End - c.Start < 1f && c.End < t.rec.Duration - 1f).ToList(); Check(brief.Count == 0, "No shot is shorter than a second", string.Join(", ", brief.Select(c => c.Camera + " at " + c.Start.ToString("0.0"))));
                Note(cuts.Count + " shots: " + string.Join(", ", cuts.GroupBy(c => c.Camera).OrderByDescending(g => g.Sum(c => c.End - c.Start)).Select(g => g.Key + " " + (g.Sum(c => c.End - c.Start) / all * 100f).ToString("0") + "%")));
                t.director = true; int wrong = 0;
                // One picture for every kind of shot, in the middle of the longest one.
                foreach (var g in cuts.GroupBy(c => c.Camera))
                {
                    var c = g.OrderByDescending(x => x.End - x.Start).First(); float middle = (c.Start + c.End) / 2f; t.Jump(Mathf.Max(c.Start, middle - 1.5f)); t.speed = Normal; t.playing = true; t.mouseMovedAt = -99f; yield return Wait(1.5f);
                    if (t.rig.Kind != c.Camera) wrong++; if (!Real(t.rig.Position)) wrong++; yield return Picture("Director " + c.Camera + " at " + t.time.ToString("0") + " s"); t.playing = false;
                }
                Check(wrong == 0, "The director shows the planned cameras", wrong + " wrong");
                t.Jump(0f); t.speed = 6; t.playing = true; float slowest = 0f, end = Time.realtimeSinceStartup + 90f; int lost = 0; while (t.playing && Time.realtimeSinceStartup < end) { yield return null; slowest = Mathf.Max(slowest, Time.unscaledDeltaTime); if (!Real(t.rig.Position)) lost++; }
                Check(lost == 0, "The whole recording plays at 8x", "up to " + t.time.ToString("0") + " of " + t.rec.Duration.ToString("0") + " s, slowest frame " + (slowest * 1000f).ToString("0") + " ms"); Pause(); t.director = false; Errors("with the director");
            }

            /// <summary>Plays a stretch as the player would see it and measures every frame: how long it took, where the camera was, how the wings and brakes moved.</summary>
            private IEnumerator RideAlong(Ride r)
            {
                var l = r.Of; step = "Ride: " + l.Name; Say("  -- " + step); Reset(); Settings.Cinematic.Value = l.Film; t.Jump(l.At); yield return null;
                Track Whom() => Find(l.Unit, l.At + 1f);
                var k = l.Unit == "" ? t.rig.Subject : Whom(); if (l.Unit != "") Check(k != null, "There is a " + l.Unit); if (k == null) yield break;
                t.Follow(k); if (l.Director) t.director = true; else t.Use(l.Camera); t.Jump(l.At); t.mouseMovedAt = -99f; yield return Wait(3f);
                var took = new List<float>(); int under = 0, bad = 0; float wing = 0f, brake = 0f, wingMost = 0f, brakeMost = 0f, wingStep = 0f, brakeStep = 0f, deep = 0f; bool first = true, taken = false; float half = (l.At + r.To) / 2f, end = Time.realtimeSinceStartup + (r.To - l.At) * 3f + 20f; t.playing = true;
                while (t.playing && t.time < r.To && Time.realtimeSinceStartup < end)
                {
                    yield return null; if (!first) took.Add(Time.unscaledDeltaTime);
                    var pos = t.rig.Position; if (!Real(pos)) { bad++; continue; }
                    float down = CameraRig.Ground(pos, GameBridge.Origin) - pos.y; if (down > 0.5f) { under++; deep = Mathf.Max(deep, down); }
                    var rig = t.puppets.RigOf(k); if (rig != null)
                    {
                        if (!first) { wingStep = Mathf.Max(wingStep, Mathf.Abs(rig.WingNow - wing)); brakeStep = Mathf.Max(brakeStep, Mathf.Abs(rig.BrakeNow - brake)); }
                        wing = rig.WingNow; brake = rig.BrakeNow; wingMost = Mathf.Max(wingMost, wing); brakeMost = Mathf.Max(brakeMost, brake);
                    }
                    first = false; if (!taken && t.time >= half) { taken = true; t.playing = false; yield return Picture(l.Name); t.playing = true; first = true; }
                }
                Pause(); if (took.Count == 0) { Check(false, "Frames are drawn"); yield break; }
                took.Sort(); string Ms(float s) => (s * 1000f).ToString("0.0", CultureInfo.InvariantCulture);
                Check(t.time >= r.To - 0.5f, "It plays to the end", "up to " + t.time.ToString("0") + " s"); Check(bad == 0, "The camera has a real position", bad + " frames do not"); Check(under == 0, "The camera stays above the ground", under + " of " + took.Count + " frames are below, up to " + deep.ToString("0") + " m");
                Note("following " + k.TypeLabel + ", " + took.Count + " frames: average " + Ms(took.Average()) + " ms, middle " + Ms(took[took.Count / 2]) + ", 1 in 100 above " + Ms(took[Math.Min(took.Count - 1, took.Count * 99 / 100)]) + ", slowest " + Ms(took[took.Count - 1]) + ", " + took.Count(x => x > 0.05f) + " above 50 ms, " + took.Count(x => x > 0.1f) + " above 100 ms" + (Application.isFocused ? "" : ", in the background"));
                Note("wings up to " + wingMost.ToString("0.0") + " degrees back, largest step " + wingStep.ToString("0.00") + "; brakes up to " + brakeMost.ToString("0.0") + " degrees open, largest step " + brakeStep.ToString("0.00")); Errors("in this ride");
            }

            private IEnumerator LookAt(Look l)
            {
                step = "Look: " + l.Name; Say("  -- " + step); Reset(); Settings.Cinematic.Value = l.Film; t.Jump(l.At);
                var k = Find(l.Unit, l.At);
                if (l.Unit != "") Check(k != null, "There is a " + l.Unit); if (k != null) t.Follow(k);
                if (l.Director) t.director = true; else t.Use(l.Camera);
                t.perch = l.Seat;
                // For the free camera these are places on the map.
                if (l.Camera == CameraKind.Free && l.Seat is (Vector3, Vector3) spot) t.rig.Stand(spot.Item1, spot.Item2);
                // Played up to the moment, so that smoke, sounds and slow cameras are where they would be.
                t.Jump(Mathf.Max(0f, l.At - 2f)); t.mouseMovedAt = -99f; yield return Wait(1f); t.playing = true; yield return Until(() => t.time >= l.At || !t.playing, 30f); t.playing = false; t.Jump(l.At); yield return null;
                yield return Picture(l.Name); Errors("in this look");
            }

            /// <summary>The recording goes into the folder of the test, never among the player's own.</summary>
            private IEnumerator Record(FileRow row)
            {
                Plugin.Folder = folder; t.Recorder.Off = false; bool auto = Plugin.AutoRecord.Value; Plugin.AutoRecord.Value = true;
                GameBridge.StartMap(row.Map, row.Mission); yield return Until(() => t.Recorder.Recording && !GameBridge.Loading, 240f);
                Check(t.Recorder.Recording, "A mission is recorded"); if (!t.Recorder.Recording) { Plugin.AutoRecord.Value = auto; yield break; }
                string file = t.Recorder.CurrentFile; Check(Path.GetDirectoryName(file) == folder, "The recording is kept apart from the player's own");
                yield return Wait(3f); float was = t.Recorder.Clock; yield return Wait(40f); float went = t.Recorder.Clock - was; Check(went > 15f, "The recorder keeps up", went.ToString("0") + " s recorded in 40 s, " + t.Recorder.UnitCount + " units"); Errors("while recording"); yield return Picture("Mission that is being recorded");
                t.WatchCurrent(); yield return Until(() => t.Active || t.loading == null, 60f); Check(t.Active, "The running match can be watched", t.message);
                if (t.Active)
                {
                    Reset(); t.begun = true; yield return Wait(5f); Check(t.rec.Tracks.Count > 0 && t.rec.Duration > 15f, "It holds the match", t.rec.Tracks.Count + " units, " + t.rec.Duration.ToString("0") + " s");
                    t.playing = true; yield return Wait(4f); yield return Picture("Replay of the running match"); Errors("while watching it"); Restore(); Plugin.AutoRecord.Value = true; t.Leave(); yield return null;
                    was = t.Recorder.Clock; yield return Wait(8f); Check(t.Recorder.Recording && t.Recorder.Clock > was + 1f, "The match and its recording go on afterwards", (t.Recorder.Clock - was).ToString("0.0") + " s in 8 s");
                }
                t.ToMenu(); yield return Until(() => GameBridge.InMenu && !t.Recorder.Recording, 90f); Plugin.AutoRecord.Value = auto;
                var r = ReplayFile.Load(file); Check(r.Complete && r.Duration > 15f, "The finished file is complete", r.Duration.ToString("0") + " s, " + r.Tracks.Count + " units, " + new FileInfo(file).Length / 1024 + " KB");
            }
        }
    }
}
