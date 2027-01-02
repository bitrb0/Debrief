using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    internal sealed partial class Theater
    {
        /// <summary>The part of the self-test that renders videos and tries the views of Tactical.</summary>
        internal sealed partial class SelfTest
        {
            /// <summary>recording ; from ; to ; camera ; height ; pictures a second ; quality 0 to 3 ; name ; part of a unit's name ; options with commas between them</summary>
            private sealed class Reel { public string Recording, Name, Unit; public float From, To; public CameraKind Camera; public int Height, Fps, Quality; public Dictionary<string, string> With; public bool Has(string s) => With.ContainsKey(s); public float Value(string s, float other) => With.TryGetValue(s, out var v) ? float.Parse(v, CultureInfo.InvariantCulture) : other; }
            private readonly List<Reel> reels = new List<Reel>(); private readonly List<(string Recording, float At, string Unit)> views = new List<(string, float, string)>(); private readonly List<(string Recording, float From, float To, string Unit)> again = new List<(string, float, float, string)>();
            private bool themed; private readonly List<string> moments = new List<string>();
            private bool Rendering => t != null && t.run != null && t.Busy;

            private bool ReadFilm(string key, string value)
            {
                var p = value.Split(';').Select(x => x.Trim()).ToArray(); float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                if (key == "film") { var with = new Dictionary<string, string>(); if (p.Length > 9) foreach (var o in p[9].Split(',')) { var q = o.Split('='); if (q[0].Trim() != "") with[q[0].Trim()] = q.Length > 1 ? q[1].Trim() : ""; } reels.Add(new Reel { Recording = p[0], From = F(1), To = F(2), Camera = (CameraKind)Enum.Parse(typeof(CameraKind), p[3], true), Height = (int)F(4), Fps = (int)F(5), Quality = (int)F(6), Name = p[7], Unit = p.Length > 8 ? p[8] : "", With = with }); return true; }
                if (key == "moments") { moments.AddRange(value.Split('|').Select(x => x.Trim()).Where(x => x != "")); return true; }
                if (key == "themes") { themed = value == "yes"; return true; }
                if (key == "views") { views.Add((p[0], F(1), p.Length > 2 ? p[2] : "")); return true; }
                if (key == "angles") { again.Add((p[0], F(1), F(2), p.Length > 3 ? p[3] : "")); return true; }
                return false;
            }
            private IEnumerable<string> FilmRecordings => reels.Select(r => r.Recording).Concat(views.Select(v => v.Recording)).Concat(again.Select(a => a.Recording)).Concat(moments);

            private IEnumerator Films(FileRow row)
            {
                bool Here(string s) => row.Title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (var v in views.Where(v => Here(v.Recording))) { yield return Tactics(v.At, v.Unit); if (themed) { var had = Settings.Theme.Value; Settings.Cinematic.Value = false; yield return Wait(0.5f); for (int i = 1; i < Theme.Names.Length; i++) { Settings.Theme.Value = (ThemeKind)i; yield return Wait(0.6f); yield return Picture("UI " + Theme.Names[i]); } Settings.Theme.Value = had; } } foreach (var a in again.Where(a => Here(a.Recording))) yield return ManyAngles(a.From, a.To, a.Unit); foreach (var r in reels.Where(r => Here(r.Recording))) yield return Film(r);
            }

            private Track Find(string unit, float at) => unit == "" ? null : unit[0] == '@' ? t.rec.Tracks[int.Parse(unit.Substring(1))] : t.rec.Tracks.Where(x => x.ExistsAt(at)).OrderByDescending(x => x.IsFlyer).ThenByDescending(x => x.Player != "").FirstOrDefault(x => (x.TypeLabel + " " + x.Name + " " + x.Player).IndexOf(unit, StringComparison.OrdinalIgnoreCase) >= 0);

            // ---- videos ----

            private float voiced; private readonly float[] wave = new float[1024];
            /// <summary>What the loudest loudspeakers play, twenty times a second: to find out which of them makes a noise.</summary>
            private void Voices(StreamWriter to)
            {
                if (t.time - voiced < 0.05f && t.time >= voiced) return; voiced = t.time; var ear = t.stage.Camera.transform.position; float sum = 0f; AudioListener.GetOutputData(wave, 0); foreach (float x in wave) sum += x * x;
                var all = FindObjectsOfType<AudioSource>().Where(a => a.isPlaying && a.volume > 0.004f).Select(a => (A: a, Far: Vector3.Distance(a.transform.position, ear), B: a.GetComponent<Boost>())).ToList();
                float Heard(AudioSource a, float far) { float d = far / Mathf.Max(1f, a.maxDistance), k = a.spatialBlend < 0.5f ? 1f : a.rolloffMode == AudioRolloffMode.Custom ? a.GetCustomCurve(AudioSourceCurveType.CustomRolloff).Evaluate(Mathf.Clamp01(d)) : a.rolloffMode == AudioRolloffMode.Linear ? Mathf.InverseLerp(a.maxDistance, a.minDistance, far) : Mathf.Min(1f, a.minDistance / Mathf.Max(1f, far)); return a.volume * k; }
                to.WriteLine(t.time.ToString("0.000", CultureInfo.InvariantCulture) + "\t" + (Mathf.Sqrt(sum / wave.Length)).ToString("0.0000", CultureInfo.InvariantCulture) + "\t" + string.Join("\t", all.OrderByDescending(v => Heard(v.A, v.Far) * (v.B != null ? v.B.Gain : 1f)).Take(9).Select(v => (v.A.clip != null ? v.A.clip.name : v.A.name) + "|" + (Heard(v.A, v.Far) * (v.B != null ? v.B.Gain : 1f)).ToString("0.0000", CultureInfo.InvariantCulture) + "|" + v.A.volume.ToString("0.000", CultureInfo.InvariantCulture) + "|" + v.A.pitch.ToString("0.000", CultureInfo.InvariantCulture) + "|" + v.Far.ToString("0"))));
            }

            private int badly;
            private IEnumerator Film(Reel r)
            {
                if (badly >= 2) { Say("  -- Video: " + r.Name + ": left out, because two videos in a row did not work"); yield break; }
                step = "Video: " + r.Name; Say("  -- " + step); Reset(); Settings.Cinematic.Value = true; string was = Plugin.Folder, made = r.Has("edit") ? Directory.GetFiles(EditsFolder, "*" + Edit.Extension).OrderBy(f => f.Length).FirstOrDefault(f => Path.GetFileName(f).IndexOf(r.With["edit"], StringComparison.OrdinalIgnoreCase) >= 0) : null; Plugin.Folder = folder; if (r.Has("edit") && made == null) { Plugin.Folder = was; Check(false, "The cinematic is there", r.With["edit"]); yield break; } Directory.CreateDirectory(EditsFolder);
                var k = Find(r.Unit, r.From) ?? t.rig.Subject; if (r.Has("by")) { var m = t.rec.Tracks.FirstOrDefault(x => x.Kind == UnitKind.Missile && x.ExistsAt(r.From) && x.ModelKey == r.With["by"] && x.Owner >= 0); if (m != null) k = t.rec.Tracks[m.Owner]; } if (k == null) { Check(false, "There is something to film"); yield break; }
                EditShot s = null; if (made != null)
                {
                    // A film that the player made. It is only read, and what is changed here stays in the folder of the test.
                    t.edit = null; t.NewEdit(); var other = Edit.Load(made); t.edit.Shots.AddRange(other.Shots); t.edit.Mood = other.Mood; if (r.Has("live")) foreach (var o in t.edit.Shots) if (!o.Live && o.Camera != CameraKind.Impact) { o.Live = true; o.Angle = Core.Angle.Old(t.UnitOf(o.Unit), o.Camera == CameraKind.TV && t.RidesIn(o), (int)Settings.Chase.Value); }
                    int first = t.edit.At(r.From).Shot; t.Roll(r.From); yield return Wait(0.5f); s = t.edit.Shots[first]; Note("shot " + (first + 1) + " of " + t.edit.Shots.Count + ", " + s.Camera + " of " + t.UnitOf(s.Unit)?.Label + ", recording from " + s.Time(r.From - t.edit.Start(first)).ToString("0.00"));
                }
                else {
                t.edit = null; t.NewEdit(); t.Follow(k); t.Use(r.Camera); t.Jump(r.From); yield return Wait(0.5f); if (r.Has("zoom")) t.rig.Zoom = r.Value("zoom", 1f);
                yield return null; t.AddShot(); s = t.edit.Shots[t.edit.Shots.Count - 1]; s.To = r.To; s.PlanFrom = s.From; s.PlanTo = r.To; if (r.Has("yaw")) { s.Yaw = r.Value("yaw", 0f); s.Pitch = r.Value("pitch", 0f); } if (r.Has("zoom")) s.Zoom = r.Value("zoom", 1f); if (r.Has("pace")) s.Pace = s.PaceTo = r.Value("pace", 1f);
                if (r.Has("track")) { t.Pick(0); t.Track(); yield return null; Check(t.draft != null && t.draft.Follow != Core.Follow.Off, "Track Following finds a moving unit", t.UnitOf(t.draft?.Tracked ?? -1)?.TypeLabel); if (t.draft != null) { t.draft.Goal = t.See(); t.draft.TrackTo = t.draft.To; t.edit.Shots[0] = t.draft; t.draft = null; t.seeking = 0; } s = t.edit.Shots[0]; yield return Following(s); } }
                if (r.Has("hour") || r.Has("cover")) t.edit.Mood = new Mood { Hour = r.Has("hour") ? r.Value("hour", 12f) : (float?)null, Clouds = r.Has("cover") ? r.Value("cover", 0f) : (float?)null };
                Settings.RenderHeight.Value = r.Height; Settings.RenderFps.Value = r.Fps; Settings.RenderQuality.Value = r.Quality; Settings.RenderLook.Value = (int)r.Value("look", 0); Settings.RenderVapor.Value = Settings.RenderCone.Value = !r.Has("plain"); Settings.RenderStir.Value = !r.Has("plain"); Settings.RenderSmoke.Value = !r.Has("plain") && !r.Has("gamesmoke"); Settings.RenderFlames.Value = !r.Has("plain") && !r.Has("gamesmoke"); Settings.RenderSound.Value = !r.Has("silent"); Settings.RenderFades.Value = r.Has("fades"); Settings.RenderBars.Value = r.Has("bars"); Settings.RenderFocus.Value = r.Value("focus", 0f);
                Filming.Dumps = r.Has("dump") ? folder : null; Filming.Blank = r.Has("blank"); Smog.Always = r.Has("old"); Plume.Bodily = r.Has("body"); Settings.RenderPiece.Value = r.Value("piece", 10f); t.ChooseRender(null); if (made != null) { t.partial = true; t.partFrom = r.From; t.partTo = r.To; } t.renderName = r.Name; t.renderFolder = Path.Combine(folder, "Videos", r.Has("folder") ? "a new folder" : ""); yield return Wait(0.5f);
                if (r.Has("window")) { t.mouseMovedAt = Pulse.Now; yield return Picture("UI render window"); t.Browse(folder); t.browsing = true; yield return Wait(0.3f); yield return Picture("UI folder window"); t.browsing = false; string good = t.renderFolder; t.renderFolder = "Q:\\not there\\x"; t.StartRender(); Check(t.run == null && t.message != "", "A folder that does not exist is refused", t.message); t.renderFolder = good; t.message = ""; }
                int sync = QualitySettings.vSyncCount, rate = Application.targetFrameRate; var target = t.stage.Camera.targetTexture; bool measured = r.Has("measure"); t.guesses.Clear(); Grouped = (int)r.Value("grouped", 0f); Settings.RenderCard.Value = !r.Has("processor");
                if (r.Has("compare")) foreach (var (what, tell) in new (string, Func<string>)[] { ("pictures", () => Debrief.Press.Compare(1280, 720)), ("vapor", Haar.Compare), ("smoke", Kiln.Compare) }) { yield return null; string told; try { told = tell(); } catch (Exception e) { told = "FAILED: " + e; } foreach (var line in told.Split('\n')) Note(what + ", graphics card against processor: " + line); }
                if (measured) { float since = Time.realtimeSinceStartup; t.StartRender(true); yield return Until(() => t.run == null || !t.Busy, 300f); Check(t.run == null && t.Rendering, "Measuring ends in the window", (Time.realtimeSinceStartup - since).ToString("0") + " s"); yield return Picture("UI measured " + r.Name); }
                double guess = t.Estimate(t.edit, t.FilmFrom(t.edit), t.FilmTo(t.edit), r.Height, r.Fps, PassesFor(r.Quality, r.Height), Settings.RenderSound.Value); float began = Time.realtimeSinceStartup, patience = Mathf.Max(1200f, (float)guess * 4f + 60f) * (r.Has("resume") ? 4f : 1f);
                Directory.CreateDirectory(Path.Combine(folder, "Videos")); t.StartRender(); Check(t.run != null, "Rendering starts", t.message); if (t.run == null) yield break; string file = t.run.File; Filming.Told = "";
                if (r.Has("resume"))
                {
                    yield return Until(() => t.run.Pieces != null && t.run.Pieces.Safe > 0 && t.run.Picture > t.run.Pictures / 2 || !t.Busy, patience); long at = t.run.Picture; t.End("Stopped", null); yield return Wait(1.5f); yield return Picture("Rendering stopped, pieces kept"); t.run = null; t.ChooseRender(null); t.mouseMovedAt = Pulse.Now; yield return Wait(0.5f); yield return Picture("UI continue a video");
                    Check(t.rest != null && t.rest.Done > 0 && t.rest.File == file, "A stopped video can go on", (t.rest?.Done ?? 0) + " pictures saved, stopped at " + at + " of " + (t.rest?.Pictures ?? 0)); if (t.rest == null) yield break; t.GoOn(); Check(t.run != null && t.run.From > 0, "It goes on where it was", "from picture " + t.run?.From); if (t.run == null) yield break;
                }
                if (r.Has("cancel")) { yield return Until(() => t.run.Picture > t.run.Pictures / 2 || !t.Busy, patience); t.End("Stopped", null); yield return Wait(1.5f); Check(!File.Exists(file), "After stopping there is no half video"); }
                else
                {
                    float shot = 0f; bool taken = false; voiced = -1f; StreamWriter voices = r.Has("voices") ? new StreamWriter(Path.Combine(folder, r.Name + " voices.txt")) : null; while (t.Busy && Time.realtimeSinceStartup - began < patience) { yield return null; if (voices != null && t.run.Step == Phase.Sound) Voices(voices); if (!taken && t.run.Step == Phase.Pictures && t.run.Picture > t.run.Pictures / 2) { taken = true; shot = Time.realtimeSinceStartup; Note("light: " + Skylight.Words()); yield return Picture("Rendering " + r.Name); } } voices?.Dispose();
                    float took = Time.realtimeSinceStartup - began; string stuck = t.run.Step + ", picture " + t.run.Picture + " pass " + t.run.Pass + ", asked " + t.run.Asked + ", got " + t.run.Got + ", waiting " + (t.run.Lab?.Waiting ?? 0) + ", finished " + (t.run.Lab?.Finished ?? 0); if (t.Busy) t.End("Stopped", "the test had no more patience"); var j = t.run; file = j.File; if (j.Step != Phase.Done) { badly++; Note("stuck in: " + stuck); } else badly = 0; Check(j.Step == Phase.Done, "The video is made", j.Step == Phase.Done ? j.Note : j.Trouble);
                    long size = File.Exists(file) ? new FileInfo(file).Length : 0; Check(size > 20000, "The file is there", size / 1024 + " KB, " + j.Pictures + " pictures of " + j.W + " x " + j.H + ", " + j.Passes + " passes each"); Note("took " + took.ToString("0") + " s, " + (measured ? "expected " : "first guess ") + guess.ToString("0") + " s"); if (measured) Check(Math.Abs(guess - took) < 6f || guess < took * 1.25f && guess > took / 1.25f, "The time was foreseen", guess.ToString("0") + " s against " + took.ToString("0") + " s");
                    if (Filming.Told != "") Note("air: " + Filming.Told); if (Filming.Smoked != "") Note("smoke: " + Filming.Smoked); if (r.Has("smoke")) Check(Filming.Puffs > 0, "The smoke of videos was drawn", Filming.Puffs + " puffs"); if (r.Has("torn")) Check(Filming.Torn > 0, "An aircraft tore up smoke", Filming.Torn + " puffs"); if (r.Has("vapor")) Check(Filming.Strongest > 0.5f, "The vapor of videos was drawn", Filming.Strongest.ToString("0.00")); yield return Wait(0.5f);
                }
                Check(!t.Busy && t.stage.Camera.targetTexture == target && QualitySettings.vSyncCount == sync && Application.targetFrameRate == rate && !Pulse.Rendering && !Filming.On && !Microphone.On, "The game is as it was before"); if (r.Has("cancel")) yield return Picture("Rendering stopped"); else if (r.Has("window")) yield return Picture("UI video is ready");
                Filming.Dumps = null; Filming.Blank = false; Smog.Always = Plume.Bodily = false; t.run = null; Grouped = 0; t.editing = t.rolling = t.Rendering = false; t.edit = null; Plugin.Folder = was; yield return Wait(0.5f); if (r.Has("clouds")) { Settings.Cinematic.Value = true; t.Follow(k); t.Use(CameraKind.Chase); t.Jump(r.From); yield return Wait(2.5f); yield return Picture("Clouds after " + r.Name); } Errors("in this video");
            }

            private IEnumerator Following(EditShot s)
            {
                var k = t.UnitOf(s.Tracked); if (k == null) yield break; float worst = 0f; for (float u = 0.02f; u < 1f; u += 0.05f) { t.Roll(s.Length * u, 0); yield return null; yield return null; var v = t.stage.Camera.WorldToViewportPoint(U.V(k.At(t.time).Pos) + GameBridge.Origin); worst = Mathf.Max(worst, v.z <= 0f ? 9f : Mathf.Max(Mathf.Abs(v.x - 0.5f), Mathf.Abs(v.y - 0.5f)) * 2f); }
                Check(worst < 1f, "Track Following keeps it in the picture", "at most " + (worst * 100f).ToString("0") + "% of the way to the edge, moved " + Vec3.Distance(k.At(s.From).Pos, k.At(s.To).Pos).ToString("0") + " m");
            }

            // ---- Tactical ----

            private IEnumerator Tactics(float at, string unit)
            {
                step = "Views of Tactical"; Say("  -- " + step); Reset(); t.Mode(false); var k = Find(unit, at) ?? t.rig.Subject; t.Follow(k); t.Jump(at); t.labels = 1; yield return Wait(1f);
                foreach (var kind in new[] { CameraKind.Nose, CameraKind.TV, CameraKind.Cockpit }) { t.Use(kind); yield return null; yield return null; Check(t.rig.Kind == CameraKind.Chase || t.rig.Kind == CameraKind.Free, kind + " stays out of Tactical", t.rig.Kind.ToString()); if (t.Film) t.Mode(false); }
                foreach (var v in new[] { Tactic.Dogfight, Tactic.Top, Tactic.Battle, Tactic.Shot })
                {
                    t.UseTactic(v); yield return Wait(3f); Check(t.tactic == v && Real(t.rig.Position) && t.rig.Position.y > CameraRig.Ground(t.rig.Position, GameBridge.Origin), "View " + v, t.tacticText + "; " + (t.rig.Position - U.V(k.At(t.time).Pos)).magnitude.ToString("0") + " m away");
                    if (v == Tactic.Dogfight && t.foe != null) { var a = t.stage.Camera.WorldToViewportPoint(U.V(k.At(t.time).Pos) + GameBridge.Origin); var b = t.stage.Camera.WorldToViewportPoint(U.V(t.foe.At(t.time).Pos) + GameBridge.Origin); Check(a.z > 0 && b.z > 0 && a.x > 0 && a.x < 1 && a.y > 0 && a.y < 1 && b.x > 0 && b.x < 1 && b.y > 0 && b.y < 1, "Both fighters are in the picture", a.x.ToString("0.00") + "," + a.y.ToString("0.00") + " and " + b.x.ToString("0.00") + "," + b.y.ToString("0.00")); var middle = (a + b) * 0.5f; Check(Mathf.Abs(middle.x - 0.5f) < 0.15f && Mathf.Abs(middle.y - 0.5f) < 0.2f, "Their middle is in the middle", middle.x.ToString("0.00") + "," + middle.y.ToString("0.00")); }
                    yield return Picture("Tactical " + v); if (v == Tactic.Dogfight) { t.playing = true; yield return Wait(3f); t.playing = false; yield return Picture("Tactical Dogfight, 3 seconds later"); t.Jump(at); }
                }
                t.UseTactic(Tactic.Top); yield return Wait(0.3f); if (t.tactic != Tactic.None) t.UseTactic(t.tactic); t.Use(CameraKind.Chase); foreach (float z in new[] { 1f, 6f, 20f }) { t.rig.Zoom = z; yield return Wait(1.2f); yield return Picture("Symbols, zoom " + z.ToString("0")); }
                t.rig.Zoom = 1f; t.search = "rev"; t.searching = true; yield return Wait(0.6f); yield return Picture("UI search"); t.search = ""; t.LeaveSearch(); t.Mode(true); yield return null; Check(t.Film, "Back to Cinematic"); Errors("in Tactical");
            }

            // ---- several angles ----

            private IEnumerator ManyAngles(float from, float to, string unit)
            {
                step = "Big events from several angles"; Say("  -- " + step); Reset(); Settings.Cinematic.Value = true; Settings.ManyAngles.Value = true; Settings.AngleCount.Value = 3; var k = Find(unit, from); if (k != null) t.Follow(k); t.Jump(from); t.speed = Normal; t.director = true; t.playing = true; t.mouseMovedAt = -99f; yield return null;
                var shown = new List<string>(); BigEvent last = null; int turn = 0, back = 0; float was = t.time, end = Time.realtimeSinceStartup + 70f, due = float.NaN;
                while (t.playing && Time.realtimeSinceStartup < end && (t.time < to || t.again != null)) { yield return null; if (t.time < was - 1f) back++; was = t.time; if (t.again != null && (t.again != last || t.round != turn)) { last = t.again; turn = t.round; shown.Add(last.T.ToString("0.0") + " s from " + t.rig.Kind); due = Mathf.Min(last.T + 0.8f, last.To - 0.1f); } if (!float.IsNaN(due) && t.time >= due) { due = float.NaN; t.playing = false; yield return Picture("Angle " + turn + ", " + t.rig.Kind); t.playing = true; } }
                Pause(); t.director = false; Check(shown.Count > 0, "An event is shown again", string.Join("; ", shown)); Check(back == shown.Count, "It goes back once for every angle", back + " times"); Check(t.time >= to - 1f, "And then it goes on", t.time.ToString("0.0") + " s"); Errors("with several angles");
            }
        }
    }
}
