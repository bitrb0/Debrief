using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>Runs a replay: the clock, the keys, and the order things happen in each frame. The drawing of panels is in Theater.Screen.cs.</summary>
    internal sealed partial class Theater : MonoBehaviour
    {
        public Recorder Recorder;
        private sealed class FileRow { public string Path, Title, Detail, Map; }

        private static readonly float[] speeds = { 0.1f, 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f };
        private bool picker;
        private List<FileRow> files = new List<FileRow>();
        private string message = "";
        private Task<(Recording, Analysis, List<Cut>)> loading; private FileRow loadingRow;
        private Task<string> exporting;

        private Recording rec; private Analysis analysis; private List<Cut> cuts;
        private Stage stage; private Puppets puppets; private Effects effects; private Look look; private Sounds sounds; private float reflectionsAt, mouseMovedAt; private Vector3 mouseWas;
        private bool Film => Settings.Cinematic.Value;
        private readonly CameraRig rig = new CameraRig();
        private float time; private int speed = 3; private bool playing, reverse, director, following, panels = true, labels = true, map, dragging, inputTaken;

        public bool Active => stage != null;

        // Where the time goes, for the log.
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private readonly string[] jobs = { "game", "models", "effects", "sound", "screen" };
        private readonly double[,] spent = new double[2, 5]; private readonly double[] frames = new double[2], frameTime = new double[2];
        private void Spent(int job) { spent[Film ? 1 : 0, job] += watch.Elapsed.TotalMilliseconds; watch.Restart(); }

        private void Awake() => useGUILayout = false;   // this mod places everything by hand, which saves a whole extra pass per frame

        private void OnEnable() => RenderPipelineManager.beginContextRendering += BeforeDrawing;
        private void OnDisable() { RenderPipelineManager.beginContextRendering -= BeforeDrawing; Close(); GameBridge.SetGameInput(true); }

        private void Update()
        {
            try
            {
                if (Plugin.OpenKey.Value.IsDown()) { if (Active) Close(); else { picker = !picker; message = ""; if (picker) ListFiles(); else GameBridge.RefreshCursor(); } }
                if (loading != null && loading.IsCompleted) Loaded();
                if (exporting != null && exporting.IsCompleted) { message = exporting.IsFaulted ? "Export failed: " + exporting.Exception.GetBaseException().Message : exporting.Result; exporting = null; }
                if (Active) Keys();
            }
            catch (Exception e) { Fail(e); }
        }

        private void LateUpdate()
        {
            bool ours = picker || Active;
            if (ours != inputTaken) { inputTaken = ours; GameBridge.SetGameInput(!ours); }
            if (ours) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (!Active) return;
            try
            {
                if (stage.Broken) { Plugin.Log.LogInfo("The map was unloaded, so the replay closed."); Close(); return; }
                watch.Restart(); frames[Film ? 1 : 0]++; frameTime[Film ? 1 : 0] += Time.unscaledDeltaTime * 1000.0;
                stage.Hold();
                if (Input.mousePosition != mouseWas || Input.GetMouseButton(0)) { mouseWas = Input.mousePosition; mouseMovedAt = Time.unscaledTime; }
                float pace = playing ? speeds[speed] * HitPace() * (reverse ? -1 : 1) : 0f;
                if (playing)
                {
                    time += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * pace;
                    if (time >= rec.Duration || time <= 0) playing = false;
                    time = Mathf.Clamp(time, 0, rec.Duration);
                }
                if (director) Direct();
                var origin = GameBridge.Origin;
                rig.Input(Mathf.Min(Time.unscaledDeltaTime, 0.1f), !MouseOnPanel, dragging);
                rig.Place(time, origin, Film);
                stage.Aim(rig.Position + origin, rig.Rotation, rig.Lens);
                GameBridge.AfterCameraMoved();
                if (Time.unscaledTime > reflectionsAt) { reflectionsAt = Time.unscaledTime + 1f; GameBridge.RefreshReflections(); }
                // The world may just have been re-centred around the camera.
                origin = GameBridge.Origin;
                stage.Aim(rig.Position + origin, rig.Rotation, rig.Lens);
                look.Show(Film, rig.Reach, rig.Lens); Spent(0);
                puppets.Show(rec, time, origin, stage.Camera.transform.position, Film); Spent(1);
                effects.Show(rec, time, origin, stage.Camera, Film); Spent(2);
                if (sounds != null)
                    try { sounds.Show(time, pace, origin, stage.Camera.transform.position); }
                    catch (Exception e) { Plugin.Log.LogError("Sound is off for this replay: " + e); sounds.Destroy(); sounds = null; }
                Spent(3);
            }
            catch (Exception e) { Fail(e); }
        }

        // The game may move its camera after us. The last word before drawing is ours.
        private void BeforeDrawing(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (Active && !stage.Broken) stage.Aim(rig.Position + GameBridge.Origin, rig.Rotation, rig.Lens);
        }

        private void Fail(Exception e)
        {
            Plugin.Log.LogError("Replay problem: " + e);
            Close();
            picker = true; ListFiles();
            message = "The replay stopped because of an error. Details are in BepInEx/LogOutput.log.";
        }

        /// <summary>Slow motion around hits, only for the director's film.</summary>
        private float HitPace()
        {
            if (!Film || !director || reverse || !Settings.SlowHits.Value || speeds[speed] < 0.9f) return 1f;
            foreach (var e in analysis.Events)
                if (e.Kind == EventKind.Kill && time > e.T - 0.7f && time < e.T + 0.9f && (rig.Subject == e.Subject || e.Shot != null && rig.Subject == e.Shot.Weapon)) return 0.3f;
            return 1f;
        }

        private void Replan() { cuts = Director.Plan(rec, analysis, Settings.ForDirector()); }

        private void Direct()
        {
            foreach (var c in cuts)
                if (time >= c.Start && time < c.End)
                {
                    if (rig.Subject != c.Subject || rig.Kind != c.Camera) { rig.Subject = c.Subject; rig.Kind = c.Camera; rig.ResetView(); }
                    return;
                }
        }

        // ---- opening and closing ----

        private void ListFiles()
        {
            files = new List<FileRow>();
            if (!Directory.Exists(Plugin.Folder)) return;
            foreach (var f in new DirectoryInfo(Plugin.Folder).GetFiles("*" + ReplayFile.Extension).OrderByDescending(f => f.LastWriteTimeUtc).Take(200))
            {
                if (Recorder.Recording && f.FullName == Path.GetFullPath(Recorder.CurrentFile)) continue;
                var row = new FileRow { Path = f.FullName, Title = Path.GetFileNameWithoutExtension(f.Name) };
                try { var h = ReplayFile.LoadHeader(f.FullName); row.Map = h.Map; row.Detail = "Map: " + ShortMap(h.Map) + "   " + (f.Length / 1048576f).ToString("0.0") + " MB"; }
                catch (Exception e) { row.Detail = e.Message; }
                files.Add(row);
            }
        }

        private static string ShortMap(string map) => string.IsNullOrEmpty(map) ? "unknown" : Path.GetFileNameWithoutExtension(map.TrimEnd('/', '\\'));

        private bool CanWatch(out string why)
        {
            why = "";
            if (GameBridge.IsMultiplayer) why = "Replays freeze time, so they only open in single player. Leave this match, start any single player mission on the same map, then press " + Plugin.OpenKey.Value + ".";
            else if (!GameBridge.MissionRunning || GameBridge.MainCamera == null) why = "Start any single player mission on the replay's map first, then press " + Plugin.OpenKey.Value + ".";
            return why == "";
        }

        private void Watch(FileRow row)
        {
            if (loading != null) return;
            if (!CanWatch(out message)) return;
            loadingRow = row; message = "Loading " + row.Title + "...";
            string path = row.Path; var wishes = Settings.ForDirector();
            loading = Task.Run(() => { var r = ReplayFile.Load(path); var a = Analysis.Of(r); return (r, a, Director.Plan(r, a, wishes)); });
        }

        private void WatchCurrent()
        {
            if (!CanWatch(out message)) return;
            string path = Recorder.CurrentFile;
            Recorder.Paused = true; Recorder.Stop();
            Watch(new FileRow { Path = path, Title = "this match", Map = GameBridge.MapName });
        }

        private void Export(FileRow row)
        {
            if (exporting != null) return;
            message = "Exporting for Tacview...";
            exporting = Task.Run(() =>
            {
                string to = Path.ChangeExtension(row.Path, ".txt.acmi");
                using (var f = File.Create(to)) AcmiExport.Write(ReplayFile.Load(row.Path), f);
                return "Saved " + Path.GetFileName(to) + " in the Debrief Replays folder.";
            });
        }

        private void Loaded()
        {
            var done = loading; loading = null;
            Recorder.Paused = false;   // recording goes on if the replay does not open
            if (done.IsFaulted) { message = "Could not open it: " + done.Exception.GetBaseException().Message; return; }
            if (!CanWatch(out message)) return;
            (rec, analysis, cuts) = done.Result;
            if (rec.Duration < 1f || rec.Tracks.Count == 0) { message = "That recording is empty."; return; }
            Recorder.Paused = true; Recorder.Stop();
            Palette.Reset(rec.Tracks.Where(k => k.Player != "" && k.Player == rec.LocalPlayer).Select(k => k.Side).FirstOrDefault(s => s != ""));
            foreach (var k in rec.Tracks) Palette.Of(k.Side);
            stage = new Stage(GameBridge.MainCamera);
            stage.Open();
            puppets = new Puppets();
            // Pipelines, cranes and tunnels stand on the map already, so they need no look-alike. Older recordings do not say so.
            foreach (var k in rec.Tracks) if (k.Kind == UnitKind.Other && puppets.Models.TryGetValue(k.ModelKey, out var m) && GameBridge.KindOf(m) == UnitKind.Building) k.Kind = UnitKind.Building;
            effects = new Effects(rec, puppets);
            look = new Look(GameBridge.LookLayer);
            try { sounds = new Sounds(rec, puppets, effects); } catch (Exception e) { Plugin.Log.LogError("This replay has no sound: " + e); }
            Array.Clear(spent, 0, spent.Length); Array.Clear(frames, 0, 2); Array.Clear(frameTime, 0, 2); PrepareMap(); opened.Clear(); rowsAt = -1f; following = false;
            Settings.HoldSaving(true); reflectionsAt = 0; mouseMovedAt = Time.unscaledTime; setup = false;
            picker = false; time = 0; playing = true; reverse = false; speed = 3; map = false; panels = true;
            rig.Subject = rec.Tracks.Where(k => k.IsFlyer && k.Samples.Count > 1).OrderByDescending(k => k.Player != "" && k.Player == rec.LocalPlayer).ThenByDescending(k => k.Player != "").FirstOrDefault()
                ?? rec.Tracks.FirstOrDefault(k => k.Samples.Count > 0);
            rig.Kind = CameraKind.Chase; rig.ResetView(); director = cuts.Count > 0;
            if (rig.Subject != null) time = Mathf.Max(0, rig.Subject.Start);
            FitMap();
            message = "";
            if (!string.Equals(ShortMap(rec.Map), ShortMap(GameBridge.MapName), StringComparison.OrdinalIgnoreCase))
                message = "This was recorded on " + ShortMap(rec.Map) + ", but " + ShortMap(GameBridge.MapName) + " is loaded, so the ground will not match.";
            Plugin.Log.LogInfo("Replay open: " + rec.Tracks.Count + " units, " + rec.Duration.ToString("0") + " s, " + analysis.Shots.Count + " shots, " + (rec.Complete ? "complete" : "cut short") + ".");
        }

        private void Close()
        {
            dragging = false;
            if (stage != null) Plugin.Log.LogInfo("Replay closed. Units shown as plain shapes: " + (puppets != null ? puppets.StandIns : 0) + ".");
            // Each step on its own: whatever else goes wrong, the game must get its camera and clock back.
            for (int m = 0; stage != null && m < 2; m++)
                if (frames[m] > 0) Plugin.Log.LogInfo("Average frame in " + (m == 1 ? "Cinematic" : "Tactical") + ": " + (frameTime[m] / frames[m]).ToString("0.0") + " ms. Debrief's share: " + string.Join(", ", jobs.Select((j, i) => j + " " + (spent[m, i] / frames[m]).ToString("0.00"))) + ".");
            if (stage != null) try { Settings.HoldSaving(false); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { look?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { sounds?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { effects?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { puppets?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { stage?.Close(); } catch (Exception e) { Plugin.Log.LogError(e); Time.timeScale = 1f; }
            effects = null; look = null; sounds = null; puppets = null; stage = null; rec = null; analysis = null; cuts = null;
            if (Recorder != null) Recorder.Paused = false;
        }

        // ---- controls ----

        private void Keys()
        {
            if (Input.GetMouseButtonDown(1) && !MouseOnPanel) dragging = true;
            if (!Input.GetMouseButton(1)) dragging = false;

            if (Input.GetKeyDown(KeyCode.Space)) TogglePlay();
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Jump(time - Step);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Jump(time + Step);
            if (Input.GetKeyDown(KeyCode.DownArrow)) speed = Mathf.Max(0, speed - 1);
            if (Input.GetKeyDown(KeyCode.UpArrow)) speed = Mathf.Min(speeds.Length - 1, speed + 1);
            if (Input.GetKeyDown(KeyCode.R)) { reverse = !reverse; playing = true; }
            if (Input.GetKeyDown(KeyCode.N)) NextEvent();
            if (Input.GetKeyDown(KeyCode.Tab)) NextUnit(Input.GetKey(KeyCode.LeftShift) ? -1 : 1);
            if (Input.GetKeyDown(KeyCode.H)) panels = !panels;
            if (Input.GetKeyDown(KeyCode.L)) labels = !labels;
            if (Input.GetKeyDown(KeyCode.T)) effects.Trails = !effects.Trails;
            if (Input.GetKeyDown(KeyCode.M)) map = !map;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Use(CameraKind.Chase);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Use(CameraKind.Nose);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Use(CameraKind.Flyby);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Use(CameraKind.Free);
            if (Input.GetKeyDown(KeyCode.Alpha5)) Use(CameraKind.Wing);
            if (Input.GetKeyDown(KeyCode.Alpha6)) Use(CameraKind.Front);
            if (Input.GetKeyDown(KeyCode.Alpha0)) director = !director;
            if (Input.GetKeyDown(KeyCode.F)) following = !following;
            if (Input.GetKeyDown(KeyCode.C)) Settings.Cinematic.Value = !Film;
            if (Input.GetKeyDown(KeyCode.V)) setup = !setup;
        }

        private static float Step => Input.GetKey(KeyCode.LeftShift) ? 1f : 10f;
        private void TogglePlay()
        {
            if (!playing && !reverse && time >= rec.Duration) time = 0;
            if (!playing && reverse && time <= 0) reverse = false;
            playing = !playing;
        }
        private void Jump(float to) => time = Mathf.Clamp(to, 0, rec.Duration);
        private void Use(CameraKind kind) { director = false; if (kind == CameraKind.Free) rig.StartFree(); else { rig.Kind = kind; rig.ResetView(); } }

        private void Follow(Track k)
        {
            director = false; rig.Subject = k; rig.ResetView();
            if (k.Kind == UnitKind.Missile && k.Owner >= 0 && k.Owner < rec.Tracks.Count) opened.Add(rec.Tracks[k.Owner]);
            rowsAt = -1f;
            if (rig.Kind == CameraKind.Free) rig.Kind = CameraKind.Chase;
        }

        private void NextEvent()
        {
            var e = analysis.Events.FirstOrDefault(x => x.Kind != EventKind.Launch && x.T - 5f > time + 0.5f);
            if (e != null) Jump(e.T - 5f);
        }

        private void NextUnit(int way)
        {
            var list = rec.Tracks.Where(k => k.IsFlyer && k.AliveAt(time)).ToList();
            if (list.Count == 0) return;
            int i = list.IndexOf(rig.Subject);
            Follow(list[i < 0 ? 0 : (i + way + list.Count) % list.Count]);
        }
    }
}
