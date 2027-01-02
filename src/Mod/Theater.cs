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
        private sealed class FileRow { public string Path, Title, Detail, Map, Mission = ""; public DateTime From, To; public bool Saved; public int DaysLeft = -1; public string Version = "";
            /// <summary>How long it was recorded for, in minutes, going by the times of the file. 0 when they make no sense.</summary>
            public int Minutes { get { double m = (To - From).TotalMinutes; return m > 0 && m < 1440 ? (int)Math.Round(m) : 0; } } public bool Long => Minutes >= 30; public string Warning => "This recording is " + (Minutes < 60 ? Minutes + " min" : Minutes / 60 + " h " + Minutes % 60 + " min") + " long, so this could take a while."; }

        // A replay opened from the main menu needs its map first.
        private FileRow launch; private float launchAt, launchReady; private bool launched, back;

        private static readonly float[] speeds = { 0.1f, 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f }; private const int Normal = 3;
        private bool picker;
        private List<FileRow> files = new List<FileRow>();
        private string message = "";
        private sealed class Ready { public Recording Rec; public Analysis About; public List<Cut> Cuts; public List<Splash> Wet; public Dictionary<Track, List<float>> Landed; public string Took; } private Task<Ready> loading; private FileRow loadingRow;
        private Task<string> exporting;

        private Recording rec; private Analysis analysis; private List<Cut> cuts;
        private Stage stage; private Puppets puppets; private Effects effects; private Look look; private Sounds sounds; private float reflectionsAt, mouseMovedAt; private Vector3 mouseWas;
        private bool Film => Settings.Cinematic.Value;
        private readonly CameraRig rig = new CameraRig();
        private float time; private int speed = 3; private bool playing, reverse, director, following, panels = true, map, dragging, inputTaken;

        private int labels = 2;   // 0 none, 1 aircraft and missiles, 2 everything
        private int looking; private Track chosen;   // what the chase camera looks at: 0 nothing special, 1 the current target, 2 the chosen one

        private Obstacles obstacles; private float haze = -1f, hazeBefore;
        private readonly List<Track> pinned = new List<Track>(); private List<Track> lives = new List<Track>();   // what the player pinned, and every aircraft that whoever recorded this has flown
        private bool begun;   // until it has played for the first time, the controls stay on the screen

        private string home = "";   // the side of whoever recorded this
        private bool Enemy(Track k) => k.Side != "" && home != "" && k.Side != home;

        public bool Active => stage != null;

        // Where the time goes, for the log.
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private readonly string[] jobs = { "game", "models", "effects", "sound", "screen", "map", "ahead" };
        private readonly double[,] spent = new double[2, 7]; private readonly double[] thisFrame = new double[7]; private int slowTold, collections; private float nextTold; private readonly double[] frames = new double[2], frameTime = new double[2]; private readonly float[] slowest = new float[2];
        private void Spent(int job) { double ms = watch.Elapsed.TotalMilliseconds; spent[Film ? 1 : 0, job] += ms; thisFrame[job] += ms; watch.Restart(); }

        /// <summary>Writes down what a frame that took long was busy with.</summary>
        private void Tell(float seconds)
        {
            if (begun && seconds > 0.07f && Pulse.Now > nextTold && slowTold++ < 400)
            {
                // At most one line in two seconds, so that a long replay is covered to its end.
                nextTold = Pulse.Now + 2f; int collected = GC.CollectionCount(0); bool swept = collected != collections;
                Plugin.Log.LogInfo("A frame took " + (seconds * 1000f).ToString("0") + " ms at " + time.ToString("0.0") + " s. Debrief: " + string.Join(", ", jobs.Select((j, i) => (j, thisFrame[i])).Where(x => x.Item2 > 3).Select(x => x.j + " " + x.Item2.ToString("0"))) + (swept ? " (memory was tidied up)" : "") + (Pulse.Now - jumpedAt < 1.5f ? " (right after a jump)" : cutNow >= 0 && cutNow < cuts.Count && Mathf.Abs(time - cuts[cutNow].Start) < 0.4f ? " (at a cut to " + rig.Kind + ")" : "") + Cost.Tell(true) + ".");
            }
            else Cost.Tell(false);
            collections = GC.CollectionCount(0); Array.Clear(thisFrame, 0, thisFrame.Length);
        }

        /// <summary>Another place for the Canopy camera, only for the self-test.</summary>
        private (Vector3 At, Vector3 Eye)? perch;
        private readonly HashSet<float> scouted = new HashSet<float>();   // the planned shots that are ready
        private int turnOf; private Proof proof;
        /// <summary>
        /// Gets things ready that will be needed in a few seconds, one at a time and only when there is time for it. Before the first
        /// time it plays there is.
        /// </summary>
        private void Ahead()
        {
            bool calm = Pulse.Delta < 0.045f; if (begun && playing && !calm && turnOf++ % 6 != 0) return;
            float t = time; if (rolling && RollAhead()) return;
            // The crew for a shot that comes soon goes before everything else: looking for its place takes long, and at the cut itself the picture would stop for that.
            if (director && begun && playing && !reverse) for (int i = Mathf.Max(0, cutNow); i < cuts.Count && cuts[i].Start < t + 14f; i++)
            {
                var c = cuts[i]; if (c.Start <= t || scouted.Contains(c.Start)) continue;
                if (c.Camera == CameraKind.TV && !rig.Scout(t, c)) return;
                if (c.Camera == CameraKind.Flyby || c.Camera == CameraKind.TV) { Foresee(i, 4.0); if (foreseen.TryGetValue(c.Start, out var o) && !o.Done && !swaps.ContainsKey(c.Start)) return; }
                scouted.Add(c.Start); break;
            }
            if (!reverse) foreach (var s in Coming(t)) if (!rig.Scout(s)) return;
            if (puppets.Ahead(rec, t, begun && playing) && begun) return;
            if (effects.Ahead(t) || Fit()) return;
            if (proof != null && !playing) { try { if (proof.Work(GameBridge.Origin)) return; } catch (Exception e) { Plugin.Log.LogWarning("No pictures of the Canopy cameras: " + e.Message); } proof.Destroy(); proof = null; }
            Cut? next = null; if (director) foreach (var c in cuts) if (c.End > t && c.Start < t + 10f && c.Camera == CameraKind.TV && (c.Start > t || next == null)) { next = c; if (c.Start > t) break; }
            if (!director || next != null) rig.Scout(t, next);
        }

        /// <summary>The hits that will be on the screen within a few seconds.</summary>
        private IEnumerable<Strike> Coming(float t)
        {
            if (!director) { if (Settings.ImpactView.Value && rig.Subject != null && rig.Subject.Kind == UnitKind.Missile && StrikeOf(ShotOf(rig.Subject)) is Strike s && s.Impact > t && s.From < t + 10f) yield return s; yield break; }
            for (int i = Mathf.Max(0, cutNow); i < cuts.Count && cuts[i].Start < t + 10f; i++) if (cuts[i].Start > t && cuts[i].Camera == CameraKind.Impact && StrikeOf(cuts[i].Shot) is Strike next) yield return next;
        }

        private void Awake() => useGUILayout = false;   // this mod places everything by hand, which saves a whole extra pass per frame

        private void Start() { try { ClearOld(); } catch (Exception e) { Plugin.Log.LogWarning("Old recordings were not cleared: " + e.Message); } }
        private void OnEnable() { RenderPipelineManager.beginContextRendering += BeforeDrawing; RenderPipelineManager.endContextRendering += AfterDrawing; }
        private void OnDisable() { RenderPipelineManager.beginContextRendering -= BeforeDrawing; RenderPipelineManager.endContextRendering -= AfterDrawing; Close(); GameBridge.SetGameInput(true); }

        private void Update()
        {
            try
            {
                if (Plugin.OpenKey.Value.IsDown()) { if (Active) Leave(); else if (launch != null) { if (Pulse.Now - launchAt > PatienceS) { launch = null; picker = true; ListFiles(); message = "Stopped waiting for the map."; } } else if (loading == null || !launched) { picker = !picker; message = ""; if (picker) ListFiles(); else GameBridge.RefreshCursor(); } }
                if (Plugin.Pressed(Plugin.MarkKey.Value) && !Typing && !picker && !Covered) Mark();
                Launching();
                if (loading != null && loading.IsCompleted) Loaded(); if (planning != null && planning.IsCompleted) Planned();
                if (exporting != null && exporting.IsCompleted) { message = exporting.IsFaulted ? "Export failed: " + exporting.Exception.GetBaseException().Message : exporting.Result; exporting = null; }
                if (Active && photographing && !Calm) Resume(); if (Active) Keys();
            }
            catch (Exception e) { Fail(e); }
        }

        private void LateUpdate()
        {
            bool ours = picker || Active || Covered; Hush(Covered);
            if (ours != inputTaken) { inputTaken = ours; GameBridge.SetGameInput(!ours); }
            if (ours) { Cursor.lockState = CursorLockMode.None; Cursor.visible = picker || !Active || Stirred; }
            if (!Active) return;
            try
            {
                if (stage.Broken) { Plugin.Log.LogInfo("The map was unloaded, so the replay closed."); Close(); return; }
                if (Busy) { Bench.Was(Bench.Stage.Game); Develop(); if (!Active) return; }
                if (!Pulse.Rendering) Tell(Pulse.Delta); watch.Restart(); frames[Film ? 1 : 0]++; frameTime[Film ? 1 : 0] += Pulse.Delta * 1000.0; slowest[Film ? 1 : 0] = Mathf.Max(slowest[Film ? 1 : 0], Pulse.Delta * 1000f);
                Patches.Clock = time; stage.Hold(); Skies(); Haze();
                if (Input.mousePosition != mouseWas || Input.GetMouseButton(0)) { mouseWas = Input.mousePosition; mouseMovedAt = Pulse.Now; }
                float pace = playing ? speeds[speed] * (rolling ? RollPace : HitPace()) * (reverse ? -1 : 1) : 0f;
                if (rolling && playing)
                {
                    begun = true; if (!Busy) roll += Mathf.Min(Pulse.Delta, 0.1f) * speeds[speed] * (reverse ? -1 : 1); if (roll >= RollTo || roll <= RollFrom) playing = false;
                }
                else if (playing)
                {
                    begun = true; time += Mathf.Min(Pulse.Delta, 0.1f) * pace;
                    if (time >= rec.Duration || time <= 0) playing = false;
                    time = Mathf.Clamp(time, 0, rec.Duration);
                }
                var origin = GameBridge.Origin; if (Several) Gather(origin); else Compose(origin); puppets.Rides = effects.Rides = Several;
                stage.Aim(rig.World(origin), rig.Rotation, rig.Lens);
                GameBridge.AfterCameraMoved();
                if (Pulse.Now > reflectionsAt) { reflectionsAt = Pulse.Now + 1f; GameBridge.RefreshReflections(); }
                // The world may just have been re-centred around the camera.
                origin = GameBridge.Origin;
                stage.Aim(rig.World(origin), rig.Rotation, rig.Lens);
                float half = Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad); U.Closer = Mathf.Clamp(half * 2.4f, 0.03f, 1f);
                U.Sight = rig.Rotation * Vector3.forward; U.Edge = Mathf.Cos(Mathf.Min(Mathf.Atan(half * 2.1f) + 0.06f, 3f));
                Bench.Was(Bench.Stage.Setup); var pilot = Pilot(); look.Show(Film, rig.Reach, rig.Lens, Through, Faint(), rig.Soft); Spent(0);
                // Trouble with one of these spoils part of the picture, which is no reason to end the replay.
                if (trouble[0] < Enough) try { puppets.Show(rec, time, origin, stage.Camera.transform.position, Film); puppets.Sit(InCockpit ? rig.Subject : null, sounds != null ? sounds.Lights : default); Instruments(origin); } catch (Exception e) { Trouble(0, "models", e); }
                Spent(1); Bench.Was(Bench.Stage.Models);
                if (trouble[1] < Enough) try { Filming.Now = time; effects.Recorder = rig.Kind == CameraKind.Nose && rig.Strike == null; effects.Show(rec, time, origin, stage.Camera, Film); Bench.Was(Bench.Stage.Effects); if (Filming.On) Filming.Show(rec, time, origin, stage.Camera); } catch (Exception e) { Trouble(1, "effects", e); }
                Spent(2);
                // The eyes of the game get used to a flash slowly. After a jump they already are, or the picture would stay dark for no reason.
                // The same goes for playing backwards past a flash: before it nobody was blinded. What the eyes aim for is always a frame behind.
                if (!(Mathf.Abs(time - settledAt) < 1.5f) || rig.Quakes.Exists(q => settledAt >= q.Impact && time < q.Impact)) settling = 3;
                if (settling > 0) { settling--; try { GameBridge.SettleExposure(); } catch { } }
                settledAt = time; Accustom();
                if (sounds != null)
                    try { sounds.Show(time, scrubbing || stripping ? 0f : pace, origin, stage.Camera.transform.position, InCockpit ? rig.Subject : null, rig.Subject, Attached, Lost(out float dead) ? dead : -1f, pilot, rig.Kind == CameraKind.Nose && rig.Strike == null, Crewed, Crewed != null ? AboveGround(rig.Subject.At(time)) : 0f, !Film && Settings.MuteTactical.Value || Pulse.Rendering); }
                    catch (Exception e) { Plugin.Log.LogError("Sound is off for this replay: " + e); sounds.Destroy(); sounds = null; }
                Spent(3);
                if (chart != null)
                    try { chart.Work(map ? 5f : 1f, origin); }
                    catch (Exception e) { Plugin.Log.LogWarning("The map uses the game's own picture: " + e.Message); chart.Destroy(); }
                Spent(5);
                try { if (!Pulse.Rendering) Ahead(); } catch (Exception e) { if (trouble[1]++ < 3) Plugin.Log.LogWarning("Nothing was prepared ahead: " + e.Message); }
                Spent(6); Bench.Was(Bench.Stage.Rest);
                if (Several) { Hang(); Shift(run, 0); Bench.Was(Bench.Stage.Setup); }
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Works out what the camera looks at and where it stands, for the moment that is to be shown.</summary>
        private void Compose(Vector3 origin)
        {
            WatchHands(); WatchSides(); if (photographing) Pose(); else if (rolling) Roll(); else if (director) Direct(); else { rig.Framing = default; rig.Group = null; rig.ShotFrom = rig.ShotTo = float.NaN; cutLook = null; }
            rig.PassEvery = rolling && rolled >= 0 && rolled < edit.Shots.Count ? edit.Shots[rolled].Angle.Every : director && !Settings.DynamicShots.Value ? Settings.ShotLength.Value : 8f;
            Accompany(); if (!rolling && !photographing) WatchAngle();
            rig.Spare = director ? Spare(rig.Subject) : rig.Kind == CameraKind.TV ? CameraKind.Flyby : CameraKind.Chase;
            rig.Shown = director || rolling ? showing : null; KeepEdit(); if (shutAt > 0f && Pulse.Now - shutAt > 4f) { shutAt = -99f; message = ""; } rig.Look = LookedAt; rig.Strike = Hit();
            rig.Launcher = rig.Subject != null && rig.Subject.Kind == UnitKind.Missile && rig.Subject.Owner >= 0 && rig.Subject.Owner < rec.Tracks.Count && time < rig.Subject.Start + 8f ? rec.Tracks[rig.Subject.Owner] : null;
            if (taking != null) Take(); if (!Typing && !rolling && !photographing) rig.Input(Mathf.Min(Pulse.Delta, 0.1f), !MouseOnPanel, dragging);
            rig.Eye = rig.Kind == CameraKind.Cockpit ? puppets.EyeOf(rig.Subject) : null; rig.Perch = rig.Kind == CameraKind.Canopy ? perch ?? puppets.PerchOf(rig.Subject) : null;
            rig.Place(time, origin, Film); Overlook(); Watchful();
        }

        private float settledAt = float.NaN; private int settling;
        private Breath breath; private Track breathes;
        private Breath BreathOf(Track k) { if (breathes != k) { breathes = k; breath = new Breath(k); } return breath; }
        /// <summary>The aircraft that the camera is in, with somebody at the controls: not a missile, a wreck, or an aircraft without a cockpit.</summary>
        private Track Crewed
        {
            get
            {
                if (InCockpit) return rig.Subject; var k = rig.Kind == CameraKind.Nose && rig.Strike == null ? rig.Subject : null;
                return k != null && k.IsFlyer && k.ExistsAt(time) && !(time >= k.DestroyedAt) && puppets.EyeOf(k) != null ? k : null;
            }
        }
        /// <summary>The pilot is heard in the Nose and in the Cockpit camera. In Nose the picture stays clear however hard they pull, because it comes from a recorder and not from their eyes.</summary>
        private Breath Pilot() => Crewed is Track k ? BreathOf(k) : null;
        /// <summary>How much of the sight is gone, for the camera that shows what the pilot sees.</summary>
        private float Faint() => InCockpit ? BreathOf(rig.Subject).Strain(time) : 0f;

        // The game may move its camera after us. The last word before drawing is ours.
        private void BeforeDrawing(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!Active || stage.Broken) return; Bench.Was(run != null && run.ByHand ? Bench.Stage.Drawing : Bench.Stage.Others);
            stage.Aim(rig.World(GameBridge.Origin), rig.Rotation, rig.Lens); stage.Inside(InCockpit, (rig.Kind == CameraKind.Canopy || rig.Kind == CameraKind.Mount) && rig.Strike == null); Haze(); if (run != null) Nudge();
        }
        private static void AfterDrawing(ScriptableRenderContext context, List<Camera> cameras) => Bench.Was(Bench.Stage.Drawing);

        /// <summary>
        /// The game sets its haze again every now and then. Whatever it says then counts as the full amount, and only a part of
        /// that is shown. Unity takes over the haze before it starts to draw, so this has to be done before that as well: doing it
        /// only then showed the full amount in every frame in which the game had just set it.
        /// </summary>
        private void Skies()
        {
            bool clear = Plain; Shell.Plain(clear); rec.Mood = Mood;
            if (rec.Skies.Count > 0) { var s = rec.SkyAt(time); if (clear) s.Clouds = 0f; GameBridge.SetSky(s); return; }
            // A recording without weather is shown under the sky of the mission, whose clouds have to come back afterwards.
            if (!(skyBefore is Sky was)) return; if (clear) was.Clouds = 0f; else if (!cleared) return; cleared = clear; GameBridge.SetSky(was);
        }
        private bool cleared;
        /// <summary>Nothing that hides what happens: no clouds, no haze, no hot air.</summary>
        private bool Plain => !Film && Settings.ClearView.Value;

        private void Haze()
        {
            float now = RenderSettings.fogDensity; if (haze < 0f || now != haze) hazeBefore = now;
            haze = Plain ? 0f : hazeBefore * Settings.Haze.Value; if (haze != now) RenderSettings.fogDensity = haze;
        }
        private void HazeBack() { if (haze >= 0f && RenderSettings.fogDensity == haze) RenderSettings.fogDensity = hazeBefore; haze = -1f; }

        private Gates gates;
        private const int Enough = 200;
        private readonly int[] trouble = new int[2];
        private void Trouble(int job, string what, Exception e)
        {
            if (++trouble[job] <= 3) Plugin.Log.LogError("Problem with the " + what + ", the replay goes on: " + e);
            if (trouble[job] == Enough) Plugin.Log.LogError("The " + what + " are off for the rest of this replay.");
        }

        /// <summary>What the chase camera should keep in sight, if anything.</summary>
        private Track LookedAt => rolling ? RollLook : director ? cutLook : looking == 0 || rig.Subject == null ? null : looking == 2 ? chosen : analysis.TargetOf(rec, rig.Subject.Kind == UnitKind.Missile || anchor == null ? rig.Subject : anchor, time);

        // ---- going along with missiles and targets, and coming back ----

        private readonly Dictionary<Shot, Strike> strikes = new Dictionary<Shot, Strike>();

        /// <summary>The impact camera for a shot, or nothing when that did not arrive anywhere.</summary>
        private Strike StrikeOf(Shot s)
        {
            if (s == null) return null;
            if (strikes.TryGetValue(s, out var k)) return k;
            return strikes[s] = Strike.Of(s, puppets.Models.TryGetValue(s.Weapon.ModelKey, out var m) ? GameBridge.Yield(m) : float.NaN);
        }

        private readonly HashSet<Strike> chosenPlaces = new HashSet<Strike>();
        private Strike Hit()
        {
            Shot s = null; if (!Film) return null;
            if (director || rolling) { if (rig.Kind == CameraKind.Impact || rig.Kind == CameraKind.TV && showing != null && !rig.Televises(time)) s = showing; }
            else if (Settings.ImpactView.Value && rig.Kind != CameraKind.Free && rig.Kind != CameraKind.TV && rig.Subject != null && rig.Subject.Kind == UnitKind.Missile) s = ShotOf(rig.Subject);
            var k = StrikeOf(s);
            // From the nose of the weapon the last moments are the best ones.
            if (k == null || time < (rig.Kind == CameraKind.Nose ? k.Impact : k.From)) return null;
            // Where to stand depends on the hills around it, so that waits until it is needed.
            if (chosenPlaces.Add(k))
            {
                var origin = GameBridge.Origin; float own = s.Nuclear ? 60f : s.Target.Size * 0.6f + 3f;
                k.Choose(U.V(GameBridge.Wind), (a, b) =>
                {
                    Vector3 from = U.V(a) + origin, way = U.V(b) - U.V(a); float far = way.magnitude;
                    // What is right at the target is the target.
                    return far <= own || !CameraRig.Solid(from + way / far * own, way / far, far - own) && !(obstacles != null && obstacles.TreesBetween(U.V(b), U.V(a)));
                });
            }
            return k;
        }

        /// <summary>The crew on the ground. It asks the map where it can stand and what it can see from there.</summary>
        private Telecast Crew()
        {
            var trees = obstacles; var roofs = Roofs();
            return new Telecast(rec, analysis, StrikeOf, new Telecast.Land
            {
                Height = (x, z) => CameraRig.Top(x, z, GameBridge.Origin),
                Taken = at => trees.InTree(U.V(at)), Roofs = roofs,
                Sees = (from, to, near) => Sees(U.V(from), U.V(to), near)
            });
        }

        /// <summary>Flat roofs that a crew can stand on: the middle of every building that is well above the ground around it.</summary>
        private List<Vec3> Roofs()
        {
            var found = new List<Vec3>(); var origin = GameBridge.Origin;
            float Top(Vector3 at, float x, float z) => CameraRig.Top(at.x + x, at.z + z, origin);
            try
            {
                foreach (var b in GameBridge.Standing().Values.SelectMany(l => l))
                {
                    float top = Top(b, 0f, 0f); if (top < 1f) continue;
                    // Antennas, cranes and pipes have no room for a tripod.
                    if (Mathf.Abs(Top(b, 1.5f, 1.5f) - top) > 0.4f || Mathf.Abs(Top(b, -1.5f, 1.5f) - top) > 0.4f || Mathf.Abs(Top(b, 1.5f, -1.5f) - top) > 0.4f || Mathf.Abs(Top(b, -1.5f, -1.5f) - top) > 0.4f) continue;
                    float foot = Mathf.Min(Mathf.Min(Top(b, 40f, 0f), Top(b, -40f, 0f)), Mathf.Min(Top(b, 0f, 40f), Top(b, 0f, -40f)));
                    if (top - foot > 4f && top - foot < 120f) found.Add(new Vec3(b.x, top, b.z));
                }
                Plugin.Log.LogInfo("Roofs for the TV camera: " + found.Count + ".");
            }
            catch (Exception e) { Plugin.Log.LogWarning("The TV camera stays off roofs: " + e.Message); }
            return found;
        }

        private Shot showing, lastShot;
        private Shot ShotOf(Track weapon) => lastShot != null && lastShot.Weapon == weapon ? lastShot : lastShot = analysis.Shots.FirstOrDefault(x => x.Weapon == weapon);

        private string livesOf; private List<Track> ownLives; private Track anchor, ridesFor; private List<Cut> rides;   // the unit the player chose, which everything returns to

        private void Accompany()
        {
            if (rolling) return;
            if (!director && rig.Kind == CameraKind.Impact) rig.Kind = CameraKind.Chase;
            // The director has its own plan. Whoever it shows last is where the player takes over.
            if (director) { anchor = Settings.WholeBattle.Value || star == null ? rig.Subject : star; return; }
            if (rig.Kind == CameraKind.Free || anchor == null) { anchor = rig.Subject; return; }
            // Whoever got out or was shot down comes back in another aircraft, and the camera goes there with them. The same when it plays backwards.
            if (anchor.Player != "" && anchor.IsFlyer) { if (livesOf != anchor.Player) { livesOf = anchor.Player; ownLives = Lives.Of(rec, anchor); } anchor = Lives.Now(ownLives, time); }
            var show = anchor;
            if (anchor.Kind != UnitKind.Missile)
            {
                if (Settings.FollowTarget.Value) show = analysis.TargetOf(rec, anchor, time) ?? anchor;
                // The crew on the ground follows missiles in its own way.
                if (Settings.RideMissiles.Value && rig.Kind != CameraKind.TV && rig.Kind != CameraKind.Mount)
                {
                    if (ridesFor != anchor) { ridesFor = anchor; rides = analysis.RidesOf(anchor, Settings.ImpactView.Value ? StrikeOf : (Func<Shot, Strike>)null); }
                    foreach (var r in rides) if (time >= r.Start && time < r.End) { show = r.Subject; break; }
                }
            }
            if (show == rig.Subject) return;
            rig.Subject = show; rig.ResetView(true);
        }

        private void ToggleImpact() { if (Held()) return; Settings.ImpactView.Value = !Settings.ImpactView.Value; ridesFor = null; Replan(); }

        private void Along(BepInEx.Configuration.ConfigEntry<bool> what)
        {
            if (Held()) return;
            // Pressing it while the director is on means: now with me in charge.
            bool on = director || !what.Value; what.Value = on;
            if (!on) return;
            if (director && rig.Subject != null && rig.Subject.Kind == UnitKind.Missile && rig.Subject.Owner >= 0 && rig.Subject.Owner < rec.Tracks.Count) anchor = rec.Tracks[rig.Subject.Owner];
            Hands(); if (rig.Kind == CameraKind.Free) rig.Kind = CameraKind.Chase;
        }

        private void Fail(Exception e)
        {
            Plugin.Log.LogError("Replay problem: " + e);
            Close();
            picker = true; ListFiles();
            message = "The replay stopped because of an error. Details are in BepInEx/LogOutput.log.";
        }

        /// <summary>Slow motion around hits, in Cinematic, whoever chooses the camera.</summary>
        private float HitPace()
        {
            if (!Film || reverse || !Settings.SlowHits.Value || speeds[speed] < 0.9f || analysis == null) return 1f;
            if (hitsOf != analysis) { hitsOf = analysis; hits = Blow.All(analysis); slowed = null; }
            float pace = 1f;
            foreach (var h in hits)
            {
                if (h.T > time + 1f) break; if (!(time > h.T - 0.6f && time < h.T + 0.9f)) { if (slowed == h) slowed = null; continue; }
                // Whoever shows it, the one that is hit, the missile, a wingman or somebody on the ground: as long as it can be seen, it is slow. Once slow, it stays slow until it is over.
                if (slowed == h || rig.Subject == h.Of || h.Shot != null && (rig.Subject == h.Shot.Weapon || rig.Strike != null && rig.Strike.Shot == h.Shot) || InSight(h.Of)) { slowed = h; pace = 0.3f; }
            }
            return pace;
        }
        private Analysis hitsOf; private List<Blow> hits; private Blow slowed;
        /// <summary>Is the one that is hit in the picture, and large enough to be more than a dot?</summary>
        private bool InSight(Track k)
        {
            if (k == null || !k.ExistsAt(time)) return false; var way = U.V(k.At(time).Pos) - rig.Position; float far = way.magnitude;
            if (far < 1f || !Seen(way, out var at) || at.x < W * 0.04f || at.x > W * 0.96f || at.y < viewH * 0.04f || at.y > viewH * 0.96f) return false;
            float size = k.IsFlyer ? 16f : k.Kind == UnitKind.Ship ? 90f : 8f; return size / far / (2f * Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad)) > 0.006f;
        }

        private Track cutLook;
        private Track star;   // the unit the director stays with
        /// <summary>Whom a replay begins with.</summary>
        private static Track First(Recording rec) => rec.Tracks.Where(k => k.IsFlyer && k.Samples.Count > 1).OrderByDescending(k => k.Player != "" && k.Player == rec.LocalPlayer).ThenByDescending(k => k.Player != "").FirstOrDefault() ?? rec.Tracks.FirstOrDefault(k => k.Samples.Count > 0);

        private Task<List<Cut>> planning;
        /// <param name="beside">While a replay opens, the director has a plan already. It only misses where nuclear weapons went off, so the full one may come a moment later.</param>
        private void Replan(bool beside = false)
        {
            planning = null; var (r, a, o) = (rec, analysis, Wishes()); if (beside) { Forget(); planning = Task.Run(() => Director.Plan(r, a, o)); return; } Forget(); cuts = Director.Plan(r, a, o);
        }
        private void Forget() { swaps.Clear(); foreseen.Clear(); scouted.Clear(); blockedAt = float.NaN; }
        private void Planned()
        {
            var done = planning; planning = null; if (rec == null) return; if (done.IsFaulted) { Plugin.Log.LogWarning("The director plans again: " + done.Exception.GetBaseException().Message); Replan(); return; } Forget(); cuts = done.Result;
        }

        private DirectorOptions Wishes() => Wishes(star); private DirectorOptions Wishes(Track star) { var o = Settings.ForDirector(star); o.Own.AddRange(OwnCameras.Where(m => m.Use)); return o; }

        private void Choose(Track k)
        {
            if (k != null && k.Kind == UnitKind.Missile && k.Owner >= 0 && k.Owner < rec.Tracks.Count) k = rec.Tracks[k.Owner];
            if (k == null || k == star || k.Kind == UnitKind.Missile) return;
            star = k; Replan();
        }

        private void ToggleDirector()
        {
            if (Held()) return; if (!Film) { Tip("The director works in Cinematic (C)."); return; } if (editing && InFilm) ToRecording(); bool on = !director; if (on) Choose(anchor ?? rig.Subject); Hands(); director = on;
        }

        // ---- big events from several angles ----

        private List<BigEvent> big; private BigEvent again; private List<Cut> angles; private int round; private float wasAt = float.NaN; private readonly HashSet<BigEvent> seen = new HashSet<BigEvent>(); private CameraKind firstCamera;
        /// <summary>When a big event is over that the director has just shown, it goes back and shows it again from somewhere else. True while it does.</summary>
        private bool Encored()
        {
            float before = wasAt; wasAt = time; if (!Settings.ManyAngles.Value || !Film || reverse) { again = null; return false; }
            if (big == null) { try { big = Encore.Events(rec, analysis, Crash.All(rec), k => puppets.IsPilot(k)); } catch (Exception e) { big = new List<BigEvent>(); Plugin.Log.LogWarning("No events for several angles: " + e.Message); } Plugin.Log.LogInfo("Events that can be shown from several angles: " + big.Count + "."); }
            if (again != null)
            {
                if (time < again.From - 0.3f || time > again.To + 0.6f) { again = null; return false; }
                if (time < again.To) { ShowAngle(); return true; }
                if (playing && ++round < Mathf.Min(Settings.AngleCount.Value, angles.Count + 1)) { Return(); return true; }
                again = null; return false;
            }
            if (!playing || float.IsNaN(before)) return false; seen.RemoveWhere(e => time < e.From - 2f);
            foreach (var e in big)
            {
                if (time >= e.T && before < e.T) firstCamera = rig.Kind; if (!(time >= e.To && before < e.To && before > e.To - 1f) || seen.Contains(e)) continue;
                // Only what was on the screen when it happened.
                bool shown = false; foreach (var c in cuts) if (c.Start <= e.T && c.End > e.T) { var s = Swapped(c); shown = e.Shows(s.Subject, s.Look, s.Shot); break; } if (!shown) continue;
                seen.Add(e); angles = Encore.Angles(e, firstCamera, (k, t) => k.AliveAt(t)); if (angles.Count == 0) continue; again = e; round = 1; Return(); return true;
            }
            return false;
        }
        private void Return() { time = again.From; wasAt = time; jumpedAt = Pulse.Now; rig.ShotFrom = float.NaN; ShowAngle(); }
        private void ShowAngle()
        {
            // An angle that shows nothing, because no camera crew can see it from the ground, is left out.
            for (; ; ) { var c = angles[round - 1]; Show(c); if (c.Camera != CameraKind.TV || rig.Televises(Mathf.Clamp(time, again.From, again.To)) || angles.Count <= 1 || time > again.From + 0.5f) return; angles.RemoveAt(round - 1); if (round > angles.Count) { round = angles.Count; Show(angles[round - 1]); return; } }
        }

        private void Direct()
        {
            if (Encored()) return;
            for (int i = 0; i < cuts.Count; i++)
                if (time >= cuts[i].Start && time < cuts[i].End)
                {
                    cutNow = i; var c = Swapped(cuts[i]); Show(c);
                    // Nowhere for the crew to stand from where it can be seen: then another camera has this shot from the beginning.
                    if (c.Camera == CameraKind.TV && c.Shot == null && !rig.Televises(time) && Swap(i, c.Start)) Show(Swapped(cuts[i]));
                    else if (Foresee(i, 8.0)) Show(Swapped(cuts[i]));
                    return;
                }
            cutNow = -1;
        }

        private void Show(Cut c)
        {
            showing = c.Shot; cutLook = c.Look; rig.Framing = c.Framing; rig.Group = c.Group;
            if (rig.Subject != c.Subject || rig.Kind != c.Camera || rig.ShotFrom != c.Start) { rig.ShotFrom = c.Start; rig.ShotTo = c.End; rig.Subject = c.Subject; rig.Kind = c.Camera; rig.ResetView(); rig.Snap(); if (c.Own != null) rig.Fix(U.V(c.Own.At), U.Q(c.Own.Turn), c.Own.Lens); }
        }

        // ---- when something is in the way ----

        /// <summary>How long the director puts up with a hill, a house, trees or clouds in front of what it films, in seconds.</summary>
        private const float Patience = 0.6f;
        private readonly Dictionary<float, (float At, CameraKind To)> swaps = new Dictionary<float, (float, CameraKind)>();   // by the start of the planned shot
        private int cutNow = -1; private float blockedAt = float.NaN, checkedAt = float.NaN; private int blockedCut = -1;

        /// <summary>The shot as it was planned, or what took over from it. Decided once, so that it looks the same when it is played again.</summary>
        private Cut Swapped(Cut c)
        {
            if (!swaps.TryGetValue(c.Start, out var s)) return c;
            if (time < s.At) return c;
            c.Start = s.At; c.Camera = s.To; c.Own = null; c.Framing = default; c.Look = null; return c;
        }

        /// <summary>The camera that the director falls back on: the chase camera only if it may use that.</summary>
        private static CameraKind Spare(Track k)
        {
            bool On(CameraKind x) => Settings.Angles.TryGetValue(x, out var e) && e.Value; if (On(CameraKind.Chase)) return CameraKind.Chase;
            if (k != null && k.Kind == UnitKind.Missile) return On(CameraKind.Nose) ? CameraKind.Nose : CameraKind.Chase;
            return On(CameraKind.Front) ? CameraKind.Front : On(CameraKind.Wing) ? CameraKind.Wing : Settings.Angles.Any(a => a.Value.Value) ? CameraKind.Front : CameraKind.Chase;
        }

        /// <summary>Gives the rest of a shot to another camera. False when there is none for it.</summary>
        private bool Swap(int number, float at)
        {
            var c = cuts[number]; if (swaps.ContainsKey(c.Start) || c.End - at < 0.8f || c.Subject.Kind == UnitKind.Missile) return false;
            CameraKind? before = number > 0 && cuts[number - 1].Subject == c.Subject ? cuts[number - 1].Camera : (CameraKind?)null, after = number + 1 < cuts.Count && cuts[number + 1].Subject == c.Subject ? cuts[number + 1].Camera : (CameraKind?)null;
            // The nearer a camera is to the aircraft, the less can get in between.
            bool Allowed(CameraKind k) => k != c.Camera && Settings.Angles.TryGetValue(k, out var on) && on.Value; bool flies = c.Subject.IsFlyer, dead = c.End > c.Subject.DestroyedAt;
            var ways = new List<CameraKind>(); foreach (var k in new[] { CameraKind.Wing, CameraKind.Nose, CameraKind.Front, CameraKind.Canopy }) if (Allowed(k) && !dead && (flies || k == CameraKind.Wing || k == CameraKind.Front) && (k != CameraKind.Canopy || puppets.PerchOf(c.Subject) != null)) ways.Add(k);
            var fresh = ways.Where(k => k != before && k != after).ToList(); if (fresh.Count == 0) fresh = ways;
            var to = fresh.Count > 0 ? fresh[number % fresh.Count] : Spare(c.Subject); if (to == c.Camera) return false;
            swaps[c.Start] = (at, to); return true;
        }

        private sealed class Outlook { public float At; public int Hidden; public bool Done; }
        private readonly Dictionary<float, Outlook> foreseen = new Dictionary<float, Outlook>();   // how far each planned shot was looked at already
        /// <summary>Goes through a shot that is not on the screen yet, without touching the camera that is.</summary>
        private readonly CameraRig probe = new CameraRig();
        /// <summary>
        /// A camera that stands still can be tried before anybody looks through it. If a hill or a cloud will hide the aircraft for a while, another
        /// camera takes over just before that, and not only after a second of bare ground.
        /// </summary>
        /// <param name="budget">Milliseconds. What is left goes on in the next picture.</param>
        /// <returns>Whether another camera has some of this shot now.</returns>
        private bool Foresee(int number, double budget)
        {
            var c = cuts[number]; if (c.Camera != CameraKind.TV && c.Camera != CameraKind.Flyby || c.Shot != null || swaps.ContainsKey(c.Start)) return false;
            if (!foreseen.TryGetValue(c.Start, out var o)) foreseen[c.Start] = o = new Outlook { At = Mathf.Max(c.Start, c.Subject.Start) }; if (o.Done) return false;
            const float Step = 0.2f; var k = c.Subject; var origin = GameBridge.Origin; var clock = System.Diagnostics.Stopwatch.StartNew();
            probe.Obstacles = rig.Obstacles; probe.Crew = rig.Crew; probe.Downs = rig.Downs; probe.Drops = rig.Drops; probe.Spare = Spare(k); probe.Kind = c.Camera; probe.Subject = k; probe.Framing = c.Framing; probe.Group = c.Group; probe.ShotFrom = c.Start; probe.ShotTo = c.End; probe.Strike = null; probe.Shown = null; probe.Look = null;
            for (; o.At < Mathf.Min(c.End, k.LastSample); o.At += Step)
            {
                if (clock.Elapsed.TotalMilliseconds > budget) return false;
                probe.Place(o.At, origin, false);
                if (Sees(probe.Position, U.V(k.At(o.At).Pos) + Vector3.up * Mathf.Clamp(k.Size * 0.12f, 1f, 4f), k.Size * 0.6f + 3f)) { o.Hidden = 0; continue; }
                if (++o.Hidden < 3) continue;
                // Two cuts right after each other look like a mistake. Then the other camera has all of it, or at least its last seconds.
                float at = o.At - o.Hidden * Step; if (c.End - at < 3f) at = c.End - 3f; if (at - c.Start < 3f) at = c.Start;
                o.Done = true; return Swap(number, at);
            }
            o.Done = true; return false;
        }

        /// <summary>Watches whether the director's camera sees what it films, and takes another one when it does not for longer than a moment.</summary>
        private void Watchful()
        {
            // Without the director: a crew that has lost sight of what it films hands over until it stands somewhere else.
            if (!director && !rolling && rig.Kind == CameraKind.TV && playing && rig.Strike == null && rig.Subject != null && rig.Televised)
            {
                if (blockedCut != -2 || !(Mathf.Abs(time - checkedAt) < 0.6f)) { blockedCut = -2; blockedAt = float.NaN; } else if (Mathf.Abs(time - checkedAt) < 0.1f) return;
                checkedAt = time; if (Sees(rig.Position, rig.Filmed.At + Vector3.up, rig.Filmed.Size * 0.6f + 5f)) { blockedAt = float.NaN; return; }
                if (float.IsNaN(blockedAt)) blockedAt = time; if (Mathf.Abs(time - blockedAt) > 1f) { blockedAt = float.NaN; rig.Blind(time); } return;
            }
            if (!director || !playing || reverse || cutNow < 0 || cutNow >= cuts.Count) { blockedAt = float.NaN; return; }
            if (blockedCut != cutNow || !(Mathf.Abs(time - checkedAt) < 0.6f)) { blockedCut = cutNow; blockedAt = float.NaN; checkedAt = time; } else if (time - checkedAt < 0.1f) return;
            checkedAt = time; var c = Swapped(cuts[cutNow]); var k = rig.Subject;
            bool outside = rig.Kind == CameraKind.TV || rig.Kind == CameraKind.Flyby || rig.Kind == CameraKind.Wing || rig.Kind == CameraKind.Front || rig.Kind == CameraKind.Chase || rig.Kind == CameraKind.Pair;
            // Around a hit the camera stands where the hit can be seen, and smoke and fire belong to it.
            bool crew = rig.Televised, busy = c.Shot != null && time > c.Shot.Launch && time < c.Shot.End + 2f;
            if (!outside || rig.Strike != null || k == null || k.Kind == UnitKind.Missile || !k.ExistsAt(time) || busy && (!crew || time > c.Shot.End - 3f)) { blockedAt = float.NaN; return; }
            if (crew ? Sees(rig.Position, rig.Filmed.At + Vector3.up, rig.Filmed.Size * 0.6f + 5f) : Sees(rig.Position, U.V(k.At(time).Pos) + Vector3.up * Mathf.Clamp(k.Size * 0.12f, 1f, 4f), k.Size * 0.6f + 3f)) { blockedAt = float.NaN; return; }
            if (float.IsNaN(blockedAt)) blockedAt = time;
            if (time - blockedAt > (busy ? 1.5f : Patience)) { blockedAt = float.NaN; Swap(cutNow, time); }
        }

        /// <summary>Whether nothing stands between a camera and a place on the map: no land, no house, no trees and no clouds.</summary>
        /// <param name="near">How close to that place no longer matters.</param>
        private bool Sees(Vector3 from, Vector3 to, float near)
        {
            Vector3 way = to - from; float far = way.magnitude - near; if (far <= 0f) return true;
            return !Clouded(from.y, to.y) && !CameraRig.Solid(from + GameBridge.Origin, way.normalized, far) && !(obstacles != null && obstacles.Screened(from, to, near));
        }

        /// <summary>Whether the clouds are between two heights. Where exactly there is a gap in them is not known, so any that are more than a few count.</summary>
        private bool Clouded(float a, float b)
        {
            if (rec.Skies.Count == 0 || Plain) return false; var s = rec.SkyAt(time);
            return s.Clouds > 0.15f && s.CloudHeight > 1f && Mathf.Min(a, b) < s.CloudHeight && Mathf.Max(a, b) > s.CloudHeight + 100f;
        }

        // ---- opening and closing ----

        private void ListFiles()
        {
            files = new List<FileRow>(); doomed = null; renaming = null;
            foreach (var folder in new[] { Plugin.Folder, SavedFolder })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var f in new DirectoryInfo(folder).GetFiles("*" + ReplayFile.Extension))
                {
                    if (Recorder.Recording && f.FullName == Path.GetFullPath(Recorder.CurrentFile)) continue;
                    var row = new FileRow { Path = f.FullName, Title = Path.GetFileNameWithoutExtension(f.Name), From = f.CreationTime, To = f.LastWriteTime, Saved = folder == SavedFolder };
                    if (Dated(row.Title, out var named)) row.From = named;
                    if (!row.Saved && Settings.KeepDays.Value > 0) row.DaysLeft = Mathf.Max(0, Settings.KeepDays.Value - (int)(DateTime.Now - AgeFrom(f)).TotalDays);
                    try { var h = ReplayFile.LoadHeader(f.FullName); row.Map = h.Map; row.Mission = h.Mission; row.Version = h.ModVersion != "" ? h.ModVersion : "?"; row.Detail = ShortMap(h.Map) + "   " + (f.Length / 1048576f).ToString("0.0") + " MB"; }
                    catch (Exception e) { row.Detail = "Cannot be opened. " + e.Message; }
                    files.Add(row);
                }
            }
            files.Sort((a, b) => b.From.CompareTo(a.From)); ListEdits();
            foreach (var e in edits) if (e.Edit != null) foreach (var f in files) if (string.Equals(f.Title, e.Edit.Recording, StringComparison.OrdinalIgnoreCase)) f.DaysLeft = -1;   // kept for the edit
            Arrange();
        }

        /// <summary>Removes a recording for good. The window has asked twice by now.</summary>
        private void Delete(FileRow row)
        {
            try
            {
                if (Recorder.Recording && string.Equals(row.Path, Path.GetFullPath(Recorder.CurrentFile), StringComparison.OrdinalIgnoreCase)) return;
                if (row.Saved) return;
                File.Delete(row.Path); Bookmarks.Forget(row.Path); message = "Deleted " + row.Title + ".";
            }
            catch (Exception e) { message = "Could not delete it: " + e.Message; }
            ListFiles();
        }

        private static string ShortMap(string map) => string.IsNullOrEmpty(map) ? "unknown" : Path.GetFileNameWithoutExtension(map.TrimEnd('/', '\\'));

        private bool CanWatch(out string why)
        {
            why = "";
            if (GameBridge.Loading) why = "The game is still loading.";
            else if (GameBridge.IsMultiplayer) why = "Replays freeze time, so they only open in single player. Leave this match, start any single player mission on the same map, then press " + Plugin.OpenKey.Value + ".";
            else if (!GameBridge.MissionRunning || GameBridge.MainCamera == null) why = "Replays open from the main menu or from a running single player mission.";
            return why == "";
        }

        private void Watch(FileRow row)
        {
            if (loading != null || launch != null || row.Map == null) return;
            if (GameBridge.InMenu) { Launch(row); return; }
            if (!CanWatch(out message)) return;
            loadingRow = row; message = "Loading " + row.Title + "..." + (row.Long ? " " + row.Warning : "");
            string path = row.Path; var wishes = Wishes(null); bool whole = Settings.WholeBattle.Value; var lakes = GameBridge.Lakes();
            // Everything that does not need the game is worked out beside it. While the game's own thread is busy, Windows says that the game does not respond.
            loading = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var r = ReplayFile.Load(path); long read = clock.ElapsedMilliseconds; int relayed = Relayed.Smooth(r); if (relayed > 0) Plugin.Log.LogInfo("Units whose place came over the network and is steadied: " + relayed + ".");
                int cargo = Cargo.Smooth(r); if (cargo > 0) Plugin.Log.LogInfo("Dropped cargo that is steadied: " + cargo + "."); Hiccups.Smooth(r); Wreckage.Settle(r); var a = Analysis.Of(r); long smooth = clock.ElapsedMilliseconds; if (!whole) wishes.Star = First(r);
                List<Splash> Wet() { if (lakes == null) return null; try { return Splash.Find(r, lakes.Top, lakes.Surface); } catch (Exception e) { Plugin.Log.LogWarning("The splashes are looked for again later: " + e.Message); return null; } }
                var wet = Task.Run(Wet); var landed = Task.Run(() => { var all = new Dictionary<Track, List<float>>(); foreach (var k in r.Tracks) if (k.IsFlyer) all[k] = Touchdowns.Of(k); return all; });
                var ready = new Ready { Rec = r, About = a, Cuts = Director.Plan(r, a, wishes), Wet = wet.Result, Landed = landed.Result }; ready.Took = "reading the file " + read + " ms, steadying " + (smooth - read) + ", splashes, landings and plan of the director " + (clock.ElapsedMilliseconds - smooth); return ready;
            });
        }

        // ---- from the main menu ----

        private void Launch(FileRow row)
        {
            Recorder.Off = true;
            try { GameBridge.StartMap(row.Map, row.Mission); }
            catch (Exception e)
            {
                e = e is System.Reflection.TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Recorder.Off = false; Plugin.Log.LogError("The map did not start: " + e); message = "Could not load the map: " + e.Message; return;
            }
            launch = row; launchAt = Pulse.Now; launchReady = float.NaN; launched = true; picker = false;
        }

        private const float PatienceS = 30f;
        /// <summary>While a map loads for a replay, a plain screen hides the mission that starts with it.</summary>
        private bool Covered => launch != null || launched && loading != null;
        private bool hushed;
        private void Hush(bool on) { if (on) AudioListener.pause = true; else if (hushed) AudioListener.pause = false; hushed = on; }

        private void Launching()
        {
            bool menu = (launched || Recorder.Off || back) && GameBridge.InMenu;
            if (launch == null)
            {
                if (!menu) return;
                launched = false; Recorder.Off = false;
                if (back) { back = false; picker = true; message = ""; ListFiles(); }
                return;
            }
            float waited = Pulse.Now - launchAt;
            if (waited > 240f || waited > 10f && menu)
            {
                launch = null; launched = !menu; picker = true; ListFiles(); message = "The map did not load. Details are in the game's log.";
                return;
            }
            if (GameBridge.Loading || !GameBridge.MissionRunning || GameBridge.MainCamera == null) { launchReady = float.NaN; return; }
            // Give the mission a moment to put up its buildings and screens.
            if (float.IsNaN(launchReady)) launchReady = Pulse.Now;
            if (Pulse.Now - launchReady < 2.5f) return;
            var row = launch; launch = null; picker = true; Watch(row);
        }

        /// <summary>Ends the replay. One that was opened from the main menu goes back there.</summary>
        private void Leave()
        {
            Close(); picker = false;
            if (launched) ToMenu();
        }

        private void ToMenu()
        {
            launched = false; back = true; picker = false;
            try { GameBridge.LeaveMission(); } catch (Exception e) { back = false; Plugin.Log.LogError("Could not go back to the main menu: " + e); }
        }

        private void WatchCurrent()
        {
            if (!CanWatch(out message)) return;
            string path = Recorder.CurrentFile;
            Recorder.Pause();
            waiting = null; Watch(new FileRow { Path = path, Title = "this match", Map = GameBridge.MapName });
            if (loading == null) Recorder.Resume();
        }

        private void Export(FileRow row)
        {
            if (exporting != null) return;
            message = "Exporting for Tacview...";
            exporting = Task.Run(() =>
            {
                string to = Path.Combine(Plugin.Folder, row.Title + ".txt.acmi");
                using (var f = File.Create(to)) AcmiExport.Write(ReplayFile.Load(row.Path), f);
                return "Saved " + Path.GetFileName(to) + " in the Debrief Replays folder.";
            });
        }

        private void Loaded()
        {
            var done = loading; loading = null;
            Recorder.Resume();   // recording goes on if the replay does not open
            if (done.IsFaulted) { message = "Could not open it: " + done.Exception.GetBaseException().Message; return; }
            if (!CanWatch(out message)) return;
            var ready = done.Result; (rec, analysis, cuts) = (ready.Rec, ready.About, ready.Cuts); var steps = new List<string>(); var clock = System.Diagnostics.Stopwatch.StartNew(); long all = 0; void Step(string what) { long ms = clock.ElapsedMilliseconds; all += ms; if (ms > 40) steps.Add(what + " " + ms); clock.Restart(); }
            if (rec.Duration < 1f || rec.Tracks.Count == 0) { message = "That recording is empty."; return; }
            Recorder.Pause();
            home = rec.Tracks.Where(k => k.Player != "" && k.Player == rec.LocalPlayer).Select(k => k.Side).FirstOrDefault(s => s != "") ?? rec.Tracks.Where(k => k.IsFlyer).OrderByDescending(k => k.Player != "").Select(k => k.Side).FirstOrDefault(s => s != "") ?? "";
            Palette.Reset(home);
            foreach (var k in rec.Tracks) Palette.Of(k.Side);
            Hush(false);   // before the stage remembers how things were
            stage = new Stage(GameBridge.MainCamera);
            stage.Open();
            Weather(); Step("stage"); puppets = new Puppets(); Step("models");
            // Pipelines, cranes and tunnels stand on the map already, so they need no look-alike. Older recordings do not say so.
            foreach (var k in rec.Tracks) if (k.Kind == UnitKind.Other && puppets.Models.TryGetValue(k.ModelKey, out var m) && GameBridge.KindOf(m) == UnitKind.Building) k.Kind = UnitKind.Building;
            int absent = puppets.FindAbsent(rec); if (absent > 0) Plugin.Log.LogInfo(absent + " recorded buildings are not on the map now, so they get look-alikes."); Step("buildings that are missing");
            var whole = rec; var about = analysis; Rig.Aims = k => new Aiming(whole, about, k); Rig.Leaves = k => Descent.LeavesOnGround(whole, k); Rig.Drops = k => whole.Format >= 12 ? null : Bays.Drops(whole, k); Rig.Left = k => Bays.Drops(whole, k); var lit = new Dictionary<Track, Dictionary<int, List<float>>>(); Rig.Boosted = (k, which) => lit.TryGetValue(k, out var times) ? times : lit[k] = Boosts.All(whole, k, which); slowTold = 0;
            try { gates = new Gates(rec, GameBridge.Origin); puppets.Gates = gates; Laser.Fired = new Lasers(rec); Plugin.Log.LogInfo("Hangar doors that open: " + gates.Count + ". Laser beams: " + (rec.Format < 10 ? "not in this recording (made before 0.9.2)" : rec.Beams.Count + " moments") + "."); } catch (Exception e) { gates = null; Plugin.Log.LogWarning("Hangar doors stay as they are: " + e); } Step("hangar doors");
            // Before anything is prepared: which rail each missile left, so that it slides out of there.
            try { var slots = new Dictionary<string, List<Slot>>(); int left = Salvo.Match(rec, k => { string key = k.ModelKey + "|" + k.Loadout; if (!slots.TryGetValue(key, out var l)) slots[key] = l = puppets.Models.TryGetValue(k.ModelKey, out var m) && m != null ? GameBridge.SlotsOf(m, k.Loadout) : new List<Slot>(); return l; }); Plugin.Log.LogInfo("Missiles that leave their own rail or tube: " + left + "."); }
            catch (Exception e) { Plugin.Log.LogWarning("Missiles start where the recording has them: " + e); } Step("rails");
            puppets.Prepare(rec); Step("pilots and cargo"); effects = new Effects(rec, puppets, ready.Wet, ready.Landed); Step("effects"); effects.Tell(analysis); Seeker.Veil = effects.Veil; rig.Quakes = analysis.Shots.Where(s => s.Nuclear).Select(s => Strike.Of(s, s.Yield)).ToList(); settledAt = float.NaN;
            look = new Look(GameBridge.LookLayer);
            try { sounds = new Sounds(rec, puppets, effects, gates); } catch (Exception e) { Plugin.Log.LogError("This replay has no sound: " + e); } Step("sounds");
            proof = new Proof(puppets, home);
            Array.Clear(spent, 0, spent.Length); Array.Clear(frames, 0, 2); Array.Clear(frameTime, 0, 2); Array.Clear(slowest, 0, 2); Array.Clear(trouble, 0, 2); looking = 0; chosen = null; strikes.Clear(); chosenPlaces.Clear(); showing = lastShot = null; anchor = ridesFor = null; livesOf = null; blockedAt = float.NaN; lookOpen = false; PrepareMap(); Step("map"); opened.Clear(); rowsAt = -1f; following = false; mounts = null; mountNow = mountNaming = mountDoomed = null; mountNew = false;
            Settings.HoldSaving(true); reflectionsAt = 0; mouseMovedAt = Pulse.Now; setup = skyOpen = false;
            picker = false; time = 0; playing = begun = false; reverse = false; speed = 3; map = false; panels = true;
            rig.Subject = First(rec);
            rig.Kind = CameraKind.Chase; rig.ResetView();
            // A replay begins with the aircraft and not with its missiles, whatever was switched on in the last one.
            Settings.RideMissiles.Value = Settings.FollowTarget.Value = false;
            star = rig.Subject; Replan(true); director = false; big = null; again = null; seen.Clear(); wasAt = float.NaN;
            lives = rec.Tracks.Where(k => k.IsFlyer && k.Samples.Count > 0 && k.Player != "" && k.Player == rec.LocalPlayer).OrderBy(k => k.Start).ToList(); if (lives.Count == 0 && rig.Subject != null) lives.Add(rig.Subject); pinned.Clear();
            rig.EyeLens = GameBridge.CockpitLens; haze = -1f;
            try
            {
                Step("camera"); var trees = System.Diagnostics.Stopwatch.StartNew(); obstacles = new Obstacles(rec, GameBridge.Woods()); string how = obstacles.Check(GameBridge.Origin);
                Plugin.Log.LogInfo("Trees to keep the camera out of: " + obstacles.Trees + how + " (" + trees.ElapsedMilliseconds + " ms).");
            }
            catch (Exception e) { obstacles = new Obstacles(rec, new (byte[], Vector3)[0]); Plugin.Log.LogWarning("The camera does not see trees: " + e.Message); }
            rig.Obstacles = obstacles; rig.Crew = Crew(); rig.Downs = Downfall.All(Crash.All(rec)); rig.Drops = Cargo.All(rec).ToDictionary(c => c.Unit); Step("crashes");
            if (rig.Subject != null) time = Mathf.Max(0, rig.Subject.Start);
            FitMap();
            message = ""; recordingTitle = loadingRow != null && loadingRow.Path != null ? Path.GetFileNameWithoutExtension(loadingRow.Path) : ""; LoadMarks(loadingRow?.Path);
            if (rec.Map != "GameWorld" && !string.Equals(ShortMap(rec.Map), ShortMap(GameBridge.MapName), StringComparison.OrdinalIgnoreCase))
                message = "This was recorded on " + ShortMap(rec.Map) + ", but " + ShortMap(GameBridge.MapName) + " is loaded, so the ground will not match.";
            Plugin.Log.LogInfo("Replay open: " + rec.Tracks.Count + " units, " + rec.Duration.ToString("0") + " s, " + analysis.Shots.Count + " shots, " + (rec.Complete ? "complete" : "cut short") + "."); Step("the rest"); Plugin.Log.LogInfo("Beside the game: " + ready.Took + ". Then the game stood still for " + all + " ms" + (steps.Count > 0 ? ": " + string.Join(", ", steps) : "") + ".");
            StartWaiting();
        }

        private Sky? skyBefore;
        /// <summary>The replay gets the sky it was recorded under. Older recordings do not hold it, so those go by the plan of the mission.</summary>
        private void Weather()
        {
            skyBefore = GameBridge.Sky; string how = "as recorded";
            if (rec.Skies.Count == 0)
            {
                how = "not recorded";
                if (rec.Mission != "" && rec.Mission == GameBridge.MissionName && GameBridge.MissionSky(out float pace) is Sky start)
                {
                    how = "from the mission"; var end = start; start.T = 0; end.T = Mathf.Max(1f, rec.Duration); end.Hour = Mathf.Repeat(start.Hour + end.T * pace / 3600f, 24f);
                    rec.Skies.Add(start); rec.Skies.Add(end);
                }
            }
            // An old recording gets the sky that is there, so that the player can still change it.
            if (rec.Skies.Count == 0 && skyBefore is Sky there) { there.T = 0f; rec.Skies.Add(there); }
            mood = default; if (rec.Skies.Count > 0) GameBridge.SetSky(rec.SkyAt(0));
            Plugin.Log.LogInfo("Cloud quality in the game's graphics menu: " + GameBridge.CloudQuality + ", haze " + Settings.Haze.Value.ToString("0.0") + ".");
            Plugin.Log.LogInfo("Time of day and weather: " + how + (rec.Skies.Count > 0 ? ", " + rec.SkyAt(0).Hour.ToString("0.0") + " h, clouds " + rec.SkyAt(0).Clouds.ToString("0.00") : "") + ".");
        }

        private void Close()
        {
            if (Busy) End("Stopped", null); run = null; dragging = false; ForgetEdit();
            if (stage != null) Plugin.Log.LogInfo("Replay closed. Units shown as plain shapes: " + (puppets != null ? puppets.StandIns : 0) + ".");
            // Each step on its own: whatever else goes wrong, the game must get its camera and clock back.
            for (int m = 0; stage != null && m < 2; m++)
                if (frames[m] > 0) Plugin.Log.LogInfo("Average frame in " + (m == 1 ? "Cinematic" : "Tactical") + ": " + (frameTime[m] / frames[m]).ToString("0.0") + " ms over " + frames[m] + " frames, slowest " + slowest[m].ToString("0") + " ms. Debrief's share: " + string.Join(", ", jobs.Select((j, i) => j + " " + (spent[m, i] / frames[m]).ToString("0.00"))) + ".");
            if (stage != null) try { Settings.HoldSaving(false); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { proof?.Destroy(); proof = null; } catch (Exception e) { Plugin.Log.LogError(e); }
            try { NoInstruments(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { look?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { sounds?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { effects?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { if (stage != null) GameBridge.SettleExposure(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { gates?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); } gates = null; Laser.Fired = null;
            try { puppets?.Destroy(); } catch (Exception e) { Plugin.Log.LogError(e); }
            try { chart?.Destroy(); chart = null; } catch (Exception e) { Plugin.Log.LogError(e); }
            if (skyBefore is Sky sky) try { GameBridge.SetSky(sky); } catch (Exception e) { Plugin.Log.LogError(e); }
            skyBefore = null; HazeBack(); obstacles = null; rig.Obstacles = null; rig.Crew = null; U.Closer = 1f; radarAt = -1f; tracked.Clear();
            try { stage?.Close(); } catch (Exception e) { Plugin.Log.LogError(e); Time.timeScale = 1f; }
            DropPhotos(); Rig.Aims = null; Patches.Clock = float.NaN; Seeker.Veil = null; planning = null; effects = null; look = null; sounds = null; puppets = null; stage = null; rec = null; analysis = null; cuts = null;
            if (Recorder != null) Recorder.Resume();
        }

        // ---- controls ----

        private void Keys()
        {
            if (Input.GetMouseButtonDown(1) && !MouseOnPanel) dragging = true;
            if (run != null) { dragging = false; return; }
            if (Typing) { if (!Input.GetMouseButton(1)) dragging = false; return; }
            if (!Input.GetMouseButton(1)) dragging = false;

            StepFrames();
            if (Input.GetKeyDown(KeyCode.Space)) TogglePlay();
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Jump(time - Step);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Jump(time + Step);
            if (Input.GetKeyDown(KeyCode.DownArrow)) speed = Mathf.Max(0, speed - 1);
            if (Input.GetKeyDown(KeyCode.UpArrow)) speed = Mathf.Min(speeds.Length - 1, speed + 1);
            if (Input.GetKeyDown(KeyCode.X)) speed = Normal;
            if (editing && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) { if (Input.GetKeyDown(KeyCode.Z)) Undo(); if (Input.GetKeyDown(KeyCode.Y)) Redo(); }
            if (Input.GetKeyDown(KeyCode.Escape)) { if (seeking > 0) { Back(); sheet = Sheet.None; } else sheet = Sheet.None; }
            if (editing && Film && Input.GetKeyDown(KeyCode.R)) { if (taking != null) StopTaking(); else StartTaking(); return; }
            if (editing && rolling && Input.GetKeyDown(KeyCode.Delete)) { DeleteShot(); return; }
            if (rolling && (playing || !editing))
            {
                // A film goes on whatever else is pressed.
                if (Input.GetKeyDown(KeyCode.H)) Hide();
                if (Input.GetKeyDown(KeyCode.O)) ToggleEditor();
                foreach (var key in others) if (Input.GetKeyDown(key)) Held();
                return;
            }
            if (Input.GetKeyDown(KeyCode.R)) { reverse = !reverse; playing = true; }
            if (Input.GetKeyDown(KeyCode.N)) NextEvent();
            if (Input.GetKeyDown(KeyCode.Tab)) NextUnit(Input.GetKey(KeyCode.LeftShift) ? -1 : 1);
            if (Input.GetKeyDown(KeyCode.H)) Hide();
            if (Input.GetKeyDown(KeyCode.L)) labels = (labels + 2) % 3;
            if (Input.GetKeyDown(KeyCode.T)) effects.Trails = !effects.Trails;
            if (Input.GetKeyDown(KeyCode.M)) map = !map;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Use(CameraKind.Chase);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Use(CameraKind.Nose);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Use(CameraKind.Flyby);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Use(CameraKind.Free);
            if (Input.GetKeyDown(KeyCode.Alpha5)) Use(CameraKind.Wing);
            if (Input.GetKeyDown(KeyCode.Alpha6)) Use(CameraKind.Front);
            if (Input.GetKeyDown(KeyCode.Alpha7)) Use(CameraKind.Cockpit);
            if (Input.GetKeyDown(KeyCode.Alpha8)) Use(CameraKind.TV);
            if (Input.GetKeyDown(KeyCode.Alpha9)) Use(CameraKind.Canopy);
            if (Input.GetKeyDown(KeyCode.K)) Use(CameraKind.Mount);
            if (Input.GetKeyDown(KeyCode.P)) Use(CameraKind.Pair);
            if (Input.GetKeyDown(KeyCode.Alpha0)) ToggleDirector();
            if (Input.GetKeyDown(KeyCode.F)) following = !following;
            if (Input.GetKeyDown(KeyCode.C)) Mode(!Film);
            if (Input.GetKeyDown(KeyCode.V)) { setup = !setup; lookOpen = false; }
            if (Input.GetKeyDown(KeyCode.B)) Along(Settings.RideMissiles);
            if (Input.GetKeyDown(KeyCode.J)) Along(Settings.FollowTarget);
            if (Input.GetKeyDown(KeyCode.I)) ToggleImpact();
            if (Input.GetKeyDown(KeyCode.O)) ToggleEditor();
            if (Input.GetKeyDown(KeyCode.G)) LookAt(looking == 0 ? 1 : 0, null);
        }

        private float hidAt = -99f;
        private void Hide() { panels = !panels; if (!panels) hidAt = Pulse.Now; }

        private static readonly KeyCode[] others = { KeyCode.R, KeyCode.N, KeyCode.Tab, KeyCode.L, KeyCode.T, KeyCode.M, KeyCode.F, KeyCode.C, KeyCode.V, KeyCode.B, KeyCode.J, KeyCode.I, KeyCode.G, KeyCode.K, KeyCode.Escape,
            KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9 };

        private static float Step => Input.GetKey(KeyCode.LeftShift) ? 1f : 10f;
        private void TogglePlay()
        {
            Settle(); if (editing) sheet = sheet == Sheet.Speed ? sheet : Sheet.None; if (rolling && !playing) { if (editing) only = -1; if (!reverse && roll >= RollTo - 0.01f) roll = RollFrom; if (reverse && roll <= RollFrom + 0.01f) reverse = false; playing = true; return; }
            if (!playing && !reverse && time >= rec.Duration) time = 0;
            if (!playing && reverse && time <= 0) reverse = false;
            playing = !playing;
        }
        // ---- one frame at a time ----

        /// <summary>As long as a frame of a 30 per second film. The recording has fewer snapshots than that, and the movement between them is worked out.</summary>
        private const float Frame = 1f / 30f;
        private int stepping, heldWay, heldOn = -9; private float nextStep;

        /// <summary>A press goes one frame. Holding it goes on slowly after a moment.</summary>
        private void StepFrames()
        {
            int way = Input.GetKey(KeyCode.Period) ? 1 : Input.GetKey(KeyCode.Comma) ? -1 : Time.frameCount - heldOn <= 1 ? heldWay : 0;
            bool fresh = way != stepping; stepping = way;
            if (way == 0 || !fresh && Pulse.Now < nextStep) return;
            nextStep = Pulse.Now + (fresh ? 0.4f : 0.08f);
            playing = false; Jump((Mathf.Round(time / Frame) + way) * Frame);
        }

        private float jumpedAt = -99f;
        private void Jump(float to)
        {
            if (rolling && edit != null) { if (editing && !scrubbing) only = -1; roll = Mathf.Clamp(roll + to - time, RollFrom, RollTo); jumpedAt = Pulse.Now; return; }
            time = Mathf.Clamp(to, 0, rec.Duration); jumpedAt = Pulse.Now; }
        private static bool Plainly(CameraKind k) => k == CameraKind.Free || k == CameraKind.Chase;
        private void Use(CameraKind kind) { if (Held()) return; if (editing && rolling && Chosen != null) { SetCamera(kind); return; } if (!Film && !Plainly(kind)) { Tip("Tactical has the Free and the Chase camera. The others are in Cinematic (C)."); return; } tactic = Tactic.None; rig.Overview = false; if (mountsShut && !director && !rolling && kind == rig.Kind && (kind == CameraKind.Free || kind == CameraKind.Mount)) { mountsShut = false; message = ""; return; } Hands(); if (kind == rig.Kind && kind == CameraKind.Flyby && taking == null) elsewhere = true; if (kind == CameraKind.Free) { rig.StartFree(); mountsShut = false; } else if (kind == CameraKind.Mount) UseMount(mountNow ?? OwnCameras.FirstOrDefault()); else { PairUp(kind); rig.Kind = kind; rig.ResetView(); return; } PairUp(kind); }

        private void Follow(Track k)
        {
            if (Held()) return;
            // The director keeps its chair when it is given another aircraft to stay with.
            Choose(k); if (director && !Settings.WholeBattle.Value && k.IsFlyer) { rowsAt = -1f; return; }
            Hands(); rig.Subject = anchor = k; rig.ResetView(true);
            if (k.Kind == UnitKind.Missile && k.Owner >= 0 && k.Owner < rec.Tracks.Count) opened.Add(rec.Tracks[k.Owner]);
            rowsAt = -1f;
            if (rig.Kind == CameraKind.Free) rig.Kind = CameraKind.Chase; tacticFresh = true;
        }

        /// <summary>Only the chase camera can keep something else in sight, so choosing something switches to it.</summary>
        private readonly List<float> marks = new List<float>(); private string marksOf, marked = ""; private float markedAt = -99f;
        /// <summary>While flying: a bookmark in the recording that is being made. In a replay: sets one here, or takes away the one that is here.</summary>
        private void Mark()
        {
            markedAt = Pulse.Now;
            if (!Active) { try { marked = Recorder != null && Recorder.Mark() is float t ? "Bookmark at " + Clock(t) : ""; if (marked == "") markedAt = -99f; } catch (Exception e) { marked = "The bookmark could not be saved"; Plugin.Log.LogWarning("Bookmark: " + e.Message); } return; }
            markedAt = -99f; if (marksOf == null || run != null) return; int near = marks.FindIndex(m => Mathf.Abs(m - time) < Bookmarks.Apart); if (near >= 0) marks.RemoveAt(near); else { marks.Add(time); marks.Sort(); }
            try { Bookmarks.Save(marksOf, marks); Tip(near >= 0 ? "The bookmark is gone." : "Bookmark at " + Clock(time) + ". The same key at the same place removes it."); } catch (Exception e) { Tip("The bookmark could not be saved: " + e.Message); }
        }
        private void LoadMarks(string recording) { marks.Clear(); marksOf = recording; if (recording != null) try { marks.AddRange(Bookmarks.Load(recording).Where(m => m <= rec.Duration)); } catch (Exception e) { Plugin.Log.LogWarning("Bookmarks: " + e.Message); } }

        private bool paired;
        /// <summary>Who belongs into a picture with this one: its enemy in a fight, or else whoever flies next to it.</summary>
        private Track Mate(Track k, float at)
        {
            if (k == null) return null; Track best = null; float least = 40000f; var aim = analysis.TargetOf(rec, k, at);
            foreach (var u in rec.Tracks) { if (u == k || !u.IsFlyer || !u.AliveAt(at) || !k.ExistsAt(at)) continue; float far = Vec3.Distance(u.At(at).Pos, k.At(at).Pos) * (u == aim ? 0.2f : u.Player != "" ? 0.8f : 1f); if (far < least && far > 0.5f) { least = far; best = u; } }
            return best;
        }
        /// <summary>The camera for two needs a second one. Whoever the player has chosen to look at is taken, or else the one that fits best.</summary>
        private void PairUp(CameraKind kind)
        {
            if (kind != CameraKind.Pair) { if (paired) { paired = false; looking = 0; chosen = null; } return; }
            if (LookedAt != null && looking == 2 && !paired) return; var k = rig.Subject != null && rig.Subject.Kind == UnitKind.Missile && rig.Subject.Owner >= 0 ? rec.Tracks[rig.Subject.Owner] : rig.Subject; var mate = Mate(k, time); if (mate == null) { Tip("There is no second aircraft near enough for a picture of two."); return; }
            looking = 2; chosen = mate; paired = true; Tip(k.Label + " and " + mate.Label + ". Choose another one with \"Look at\".");
        }

        private void LookAt(int what, Track whom)
        {
            if (Held()) return; looking = what; chosen = whom; paired = false;
            if (what == 0) return; if (rig.Kind == CameraKind.Pair && !director && !rolling) return;
            Hands(); bool same = rig.Kind == CameraKind.Chase; rig.Kind = CameraKind.Chase; rig.ResetView(same);
        }

        private void NextEvent()
        {
            var e = analysis.Events.FirstOrDefault(x => x.Kind != EventKind.Launch && x.T - 5f > time + 0.5f);
            if (e == null) return; if (editing && InFilm) ToRecording(); Jump(e.T - 5f);
        }

        private void NextUnit(int way)
        {
            var list = rec.Tracks.Where(k => k.IsFlyer && k.AliveAt(time)).ToList();
            if (list.Count == 0) return;
            int i = list.IndexOf(anchor ?? rig.Subject);
            Follow(list[i < 0 ? 0 : (i + way + list.Count) % list.Count]);
        }
    }
}
