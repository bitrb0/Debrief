using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The editor: pieces of a recording, each with its own camera and speed, put together into a film that is saved as a small file.
    /// While a film rolls, the time in the recording and the camera both follow from the second of the film.
    /// </summary>
    internal sealed partial class Theater
    {
        // Until 0.12.0 they were called edits, and lay in a folder of that name.
        private static bool foldersMoved;
        private static string EditsFolder
        {
            get
            {
                string now = Path.Combine(Plugin.Folder, "Cinematics"), was = Path.Combine(Plugin.Folder, "Edits");
                if (!foldersMoved) { foldersMoved = true; try { if (Directory.Exists(was)) { if (!Directory.Exists(now)) Directory.Move(was, now); else foreach (var f in Directory.GetFiles(was, "*" + Edit.Extension)) { string to = Path.Combine(now, Path.GetFileName(f)); if (!File.Exists(to)) File.Move(f, to); } } } catch (Exception e) { Plugin.Log.LogWarning("The folder with the cinematics could not be renamed: " + e.Message); } }
                return now;
            }
        }
        private sealed class EditFile { public string Path; public Edit Edit; public string Trouble; public FileRow Recording; }
        private List<EditFile> edits = new List<EditFile>();

        private Edit edit; private string editPath; private bool editing, rolling, dirty; private float roll, savedAt; private int picked = -1, rolled = -1, only = -1;   // only: one shot by itself, and not the whole film
        private bool editNaming, editFocus; private string editName = ""; private float editScroll; private bool stripping; private EditFile waiting, doomedEdit;

        /// <summary>An edit that is only watched. The editor is shut, and nothing on the screen but the film and the few buttons it needs.</summary>
        private bool Viewing => rolling && !editing && edit != null;
        private bool Finished => Viewing && !playing && begun && roll >= RollTo - 0.01f;

        /// <summary>
        /// A film goes on whatever else is pressed. Only somebody who has stopped it in the editor can take the camera out of it. True when that key or button has to wait.
        /// </summary>
        private bool Held()
        {
            if (!rolling || editing && !playing) return false;
            Tip(editing ? "The cinematic is playing. Press Space to stop it, then choose a camera." : "A cinematic is playing. Press O to change it, or \"Leave it\" to look around by yourself."); return true;
        }
        private void Tip(string s) { message = s; shutAt = Pulse.Now; mouseMovedAt = Pulse.Now; }

        /// <summary>Whoever takes a camera in hand stops the film where it is. In the editor that is the beginning of a new camera for the shot.</summary>
        private void Hands()
        {
            director = false; if (!rolling) return; rolling = false; rig.ShotFrom = rig.ShotTo = float.NaN; if (rig.Kind == CameraKind.Free) rig.StartFree();
            if (!editing || rolled < 0 || rolled >= edit.Shots.Count) return; picked = rolled; seeking = 1; backTo = roll; backOnly = only;
        }
        /// <summary>What the player flies the camera for: 1 a new camera for the shot, 2 where the camera should be at its end. 0 nothing.</summary>
        private int seeking, backOnly = -1; private float backTo;
        private void Back() { keepAt = float.NaN; seeking = 0; draft = null; director = false; if (edit != null && edit.Shots.Count > 0) { playing = false; Roll(backTo, backOnly < edit.Shots.Count ? backOnly : -1); picked = rolled; } }

        private void Leaves() { if (!rolling) return; sheet = Sheet.None; rolling = playing = false; seeking = 0; rig.ShotFrom = rig.ShotTo = float.NaN; if (rig.Kind == CameraKind.Free) rig.StartFree(); Tip("This is the whole recording again. O opens the editor."); }

        /// <summary>Between the two looks. Tactical has no film.</summary>
        private void Mode(bool film)
        {
            if (Held()) return; if (!film && Film) { directed = director; camera = rig.Kind; if (director) Hands(); if (!Plainly(rig.Kind)) { rig.Kind = CameraKind.Chase; rig.ResetView(); } }
            if (film && !Film) { tactic = Tactic.None; rig.Overview = false; if (directed) director = true; else if (rig.Kind == CameraKind.Chase && !Plainly(camera) && camera != CameraKind.Mount) { rig.Kind = camera; rig.ResetView(); } directed = false; }
            if (!film) { if (editing) ToggleEditor(); rolling = false; seeking = 0; rig.ShotFrom = rig.ShotTo = float.NaN; } Settings.Cinematic.Value = film;
        }
        private bool directed; private CameraKind camera = CameraKind.Chase;   // how Cinematic was left

        // ---- taking back ----

        private readonly List<string[]> undo = new List<string[]>(); private bool pacing;
        /// <summary>Remembers how the edit is now. Called before every change.</summary>
        private void Before()
        {
            if (edit == null) return; var now = edit.Write(); if (undo.Count > 0 && undo[undo.Count - 1].SequenceEqual(now)) return;
            undo.Add(now); redo.Clear(); if (undo.Count > 60) undo.RemoveAt(0);
        }
        private bool CanUndo => undo.Count > 0;
        private void Undo()
        {
            if (edit == null) return; if (taking != null) StopTaking(); if (seeking > 0) { Back(); sheet = Sheet.None; Tip("The camera is back where it was."); return; } var now = edit.Write(); while (undo.Count > 0 && undo[undo.Count - 1].SequenceEqual(now)) undo.RemoveAt(undo.Count - 1);
            if (undo.Count == 0) { Tip("There is nothing left to undo."); return; }
            string[] to = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); redo.Add(now); Put(to); Tip("Undone.");
        }
        private readonly List<string[]> redo = new List<string[]>();
        private void Redo() { if (edit == null || taking != null) return; if (redo.Count == 0) { Tip("There is nothing to do again."); return; } var to = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1); undo.Add(edit.Write()); Put(to); Tip("Done again."); }
        private void Put(string[] to)
        {
            seeking = 0; draft = null; taking = null; sheet = sheet == Sheet.Speed ? sheet : Sheet.None; var was = Edit.Read(to); edit.Shots.Clear(); edit.Shots.AddRange(was.Shots); edit.Mood = was.Mood; rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; Changed(); Pick(Mathf.Clamp(picked, edit.Shots.Count > 0 ? 0 : -1, edit.Shots.Count - 1));
        }

        // ---- files ----

        private void ListEdits()
        {
            edits = new List<EditFile>(); doomedEdit = null; if (!Directory.Exists(EditsFolder)) return;
            foreach (var f in new DirectoryInfo(EditsFolder).GetFiles("*" + Edit.Extension).OrderByDescending(f => f.LastWriteTime))
            {
                var row = new EditFile { Path = f.FullName };
                try { row.Edit = Edit.Load(f.FullName); } catch (Exception e) { row.Trouble = "Cannot be opened. " + e.Message; }
                edits.Add(row);
            }
        }

        /// <summary>The recordings that an edit needs are never cleared out, and an edit goes along when its recording gets another name.</summary>
        private static IEnumerable<(string Path, Edit Edit)> AllEdits()
        {
            if (!Directory.Exists(EditsFolder)) yield break;
            foreach (var f in Directory.GetFiles(EditsFolder, "*" + Edit.Extension)) { Edit e = null; try { e = Edit.Load(f); } catch { } if (e != null) yield return (f, e); }
        }
        private void Renamed(string from, string to)
        {
            if (from == to) return;
            foreach (var (path, e) in AllEdits().ToList()) if (string.Equals(e.Recording, from, StringComparison.OrdinalIgnoreCase)) try { e.Recording = to; e.Save(path); } catch (Exception x) { Plugin.Log.LogWarning("A cinematic still has the old name of its recording: " + x.Message); }
        }

        private void KeepEdit(bool now = false)
        {
            if (!dirty || edit == null || !now && Pulse.Now - savedAt < 2f) return;
            dirty = false; savedAt = Pulse.Now; if (edit.Shots.Count == 0 && !File.Exists(editPath)) return;
            try { edit.Version = Plugin.Version; edit.Save(editPath); } catch (Exception e) { message = "Could not save the cinematic: " + e.Message; Plugin.Log.LogWarning(message); }
        }

        private static string FreeEdit(string name)
        {
            name = Recorder.Safe(name).Trim().TrimEnd('.').Trim(); if (name == "") name = "Cinematic"; string path = Path.Combine(EditsFolder, name + Edit.Extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(EditsFolder, name + " " + n + Edit.Extension); return path;
        }

        private string recordingTitle = "";
        private void NewEdit()
        {
            taking = null; draft = null; KeepEdit(true); editPath = FreeEdit((rec.Mission != "" ? rec.Mission : "Battle") + " cinematic");
            edit = new Edit { Name = Path.GetFileNameWithoutExtension(editPath), Recording = recordingTitle, Print = Edit.PrintOf(rec), Version = Plugin.Version }; picked = only = -1; rolling = false; dirty = false; undo.Clear(); redo.Clear(); seeking = 0;
        }
        private void OpenEdit(EditFile f) { taking = null; draft = null; KeepEdit(true); edit = f.Edit; editPath = f.Path; picked = edit.Shots.Count > 0 ? 0 : -1; only = -1; rolling = editNaming = false; dirty = false; undo.Clear(); redo.Clear(); seeking = 0; }

        private void ToggleEditor()
        {
            if (editing) { Settle(); StopTaking(); message = ""; sheet = Sheet.None; editing = editNaming = editHelp = false; seeking = 0; KeepEdit(true); if (rolling && !playing) Leaves(); return; }
            if (rolling) { playing = false; picked = rolled; } editing = true; Settings.Cinematic.Value = true; following = setup = lookOpen = map = false; panels = true;
            if (edit != null) return; ListEdits(); string mine = Edit.PrintOf(rec); var last = edits.FirstOrDefault(e => e.Edit != null && e.Edit.Print == mine); if (last != null) OpenEdit(last); else NewEdit();
        }

        private void ForgetEdit() { if (taking != null) EndTaking(time); KeepEdit(true); edit = null; editPath = null; editing = rolling = editNaming = dirty = stripping = false; picked = rolled = only = -1; seeking = 0; sheet = Sheet.None; taking = null; draft = null; undo.Clear(); redo.Clear(); }

        /// <summary>From the list of recordings: opens the recording and plays the film.</summary>
        private void PlayEdit(EditFile f)
        {
            f.Recording = RecordingOf(f.Edit); if (f.Recording == null) { message = "The recording of this cinematic is gone: " + f.Edit.Recording; return; }
            Watch(f.Recording); waiting = loading != null || launch != null ? f : null;
        }
        private FileRow RecordingOf(Edit e) => files.FirstOrDefault(r => r.Map != null && string.Equals(r.Title, e.Recording, StringComparison.OrdinalIgnoreCase));

        private void StartWaiting()
        {
            var f = waiting; waiting = null; if (f == null) { renderWaiting = false; return; }
            if (f.Edit.Print != Edit.PrintOf(rec)) { message = "This cinematic was made with another recording, so it does not play with this one."; return; }
            OpenEdit(f); Settings.Cinematic.Value = true; if (renderWaiting) { renderWaiting = false; Begin(); return; } Roll(0f); playing = true;
        }

        // ---- playing ----

        private void Roll(float film, int shot = -1) { if (edit == null || edit.Shots.Count == 0) return; director = false; rolling = true; seeking = 0; only = shot; rolled = -1; roll = film; reverse = false; Roll(); jumpedAt = Pulse.Now; }
        private float RollFrom => only >= 0 ? edit.Start(only) : 0f;
        private float RollTo => only >= 0 ? edit.Start(only) + edit.Shots[only].Length : edit.Length;
        private Track UnitOf(int i) => i >= 0 && i < rec.Tracks.Count ? rec.Tracks[i] : null;
        private float RollPace { get { if (!rolling || rolled < 0 || rolled >= edit.Shots.Count) return 1f; return edit.Shots[rolled].PaceAt(time); } }
        private Track RollLook => photographing && posed != null ? UnitOf(posed.Look) : rolled >= 0 && rolled < edit.Shots.Count ? UnitOf(edit.Shots[rolled].Look) : null;

        private Cut CutOf(EditShot s)
        {
            var k = UnitOf(s.Unit) ?? rig.Subject; bool arrives = k != null && k.Kind == UnitKind.Missile && (s.Camera == CameraKind.Impact || s.Camera == CameraKind.TV);
            return new Cut { Start = Mathf.Min(s.PlanFrom, s.From), End = Mathf.Max(s.PlanTo, s.To), Camera = s.Camera, Subject = k, Look = UnitOf(s.Look), Shot = arrives ? ShotOf(k) : null, Group = s.Together && k != null ? Formation.Of(rec, k, s.PlanFrom, s.PlanTo) : null };
        }

        /// <summary>Puts the time and the camera where the film says.</summary>
        private void Roll()
        {
            if (edit == null || edit.Shots.Count == 0) { rolling = false; return; }
            if (only >= edit.Shots.Count) only = -1; roll = Mathf.Clamp(roll, RollFrom, RollTo);
            var (i, into) = edit.At(roll); if (only >= 0 && i != only) { into = roll < RollTo - 0.001f ? 0f : edit.Shots[only].Length; i = only; } var s = edit.Shots[i];
            if (i != rolled)
            {
                rolled = i; rolledCut = CutOf(s); jumpedAt = Pulse.Now; rig.ShotFrom = float.NaN; liveShown = null; if (rolledCut.Subject != null) anchor = rolledCut.Subject;
            }
            Pose(s, into); if (editing && only < 0 && ends == 0) picked = i;
        }
        private void Pose(EditShot s, float into)
        {
            time = Mathf.Clamp(s.Time(into), 0f, rec.Duration); if (s.Live) ShowLive(s, rolledCut); else { liveShown = null; Show(rolledCut); } rig.View(s.Yaw, s.Pitch, s.Zoom);
            if (s.View == null) return; var v = s.Seen(into, UnitOf);
            if (s.Camera == CameraKind.Free) rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); else if (s.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens);
        }
        private Cut rolledCut; private EditShot liveShown;
        /// <summary>A shot that was recorded by hand: the camera works as it does in the hands of the player, not as the director would plan it.</summary>
        private void ShowLive(EditShot s, Cut c)
        {
            showing = null; cutLook = c.Look; rig.Framing = default; rig.Group = null; rig.ShotFrom = rig.ShotTo = float.NaN; rig.Angle = s.Angle; if (liveShown == s && rig.Subject == c.Subject && rig.Kind == c.Camera) return;
            liveShown = s; rig.Subject = c.Subject; rig.Kind = c.Camera; rig.ResetView(); rig.Snap();
        }
        /// <summary>Whether the camera for a shot knows where to stand. Looking for a place takes many pictures.</summary>
        private bool ScoutShot(EditShot s, Cut c) => c.Camera != CameraKind.TV || c.Subject == null || (s.Live ? rig.Scout(c.Subject, s.From, s.To, s.Angle) : rig.Scout(s.From, c));

        // ---- one place or several ----

        private Core.Angle held; private Track heldOf; private CameraKind heldKind; private float heldUntil; private bool elsewhere;
        /// <summary>
        /// Where the camera stands while the player is in charge. In the editor it stays at its place for as long as the replay runs, unless the player
        /// wants something else. Elsewhere it takes a new one as often as the shot length says.
        /// </summary>
        private void WatchAngle()
        {
            var k = rig.Subject; if (k == null) return; bool ride = Settings.RideMissiles.Value; int chase = (int)Settings.Chase.Value;
            if (seeking == 1 && Chosen is EditShot s) { rig.Angle = s.Live ? s.Angle : AngleFor(s.Camera, s.From, s.To); if (!s.Live) rig.Angle.Chase = (int)ChaseStyle.Level; return; }
            if (!editing || !Settings.HoldAngle.Value || ride && rig.Kind == CameraKind.TV) { rig.Angle = new Core.Angle { Every = Mathf.Max(3f, Settings.ShotLength.Value), Since = k.Start, Ride = ride, Chase = chase }; heldOf = null; elsewhere = false; return; }
            if (heldOf != k || heldKind != rig.Kind || elsewhere) { held = new Core.Angle { Since = time, Side = elsewhere ? held.Side + 1 : (int)time & 1 }; heldUntil = time; elsewhere = false; }
            // Somewhere else in the recording. While the line is dragged there is one place for every eight seconds, so that the picture does not run away.
            else if (time < held.Since - 0.5f || time > heldUntil + Mathf.Max(0.6f, speeds[speed] * 0.3f)) { float part = Mathf.Floor((time - k.Start) / 8f); held = new Core.Angle { Since = k.Start + part * 8f, Side = Mathf.Abs((int)part) }; heldUntil = time; }
            heldOf = k; heldKind = rig.Kind; heldUntil = Mathf.Max(heldUntil, time); held.Ride = ride; held.Chase = chase; rig.Angle = held;
        }
        /// <summary>One place for a whole shot. The crew on the ground has to be there from the beginning, the others where the unit comes past.</summary>
        private static Core.Angle AngleFor(CameraKind kind, float from, float to) => kind == CameraKind.TV ? new Core.Angle { Since = from, Chase = (int)Settings.Chase.Value } : Core.Angle.Held(from, to, false, (int)Settings.Chase.Value);

        /// <summary>What the next shot of the film needs, a few seconds before it. True while there is more to do.</summary>
        private bool RollAhead()
        {
            if (only >= 0 || rolled < 0 || rolled + 1 >= edit.Shots.Count || edit.Start(rolled + 1) - roll > 12f) return false; var s = edit.Shots[rolled + 1]; var c = CutOf(s);
            if (!ScoutShot(s, c)) return true;
            if (c.Camera == CameraKind.Impact && !rig.Scout(StrikeOf(c.Shot))) return true;
            return puppets.Ahead(rec, s.From, begun && playing);
        }

        // ---- making shots ----

        /// <summary>Takes over the camera that is on the screen now.</summary>
        private void Take(EditShot s)
        {
            s.Camera = rig.Kind; s.Unit = rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1; s.Look = -1; s.Named = ""; s.Together = false; s.Goal = null; s.Follow = Core.Follow.Off; s.View = See(); s.PlanFrom = s.From; s.PlanTo = s.To; s.Live = true; s.Angle = rig.Angle;
            (s.Yaw, s.Pitch, s.Zoom) = rig.Viewed; if (s.Camera == CameraKind.Free || s.Camera == CameraKind.Mount) { s.Yaw = s.Pitch = 0f; s.Zoom = 1f; }
            if (s.Camera == CameraKind.Mount && mountNow != null && !director) s.Named = mountNow.Name; if (LookedAt is Track l) s.Look = rec.Tracks.IndexOf(l);
            // When a missile arrives in this moment, the picture is that of the impact camera.
            if (rig.Strike != null && rig.Kind != CameraKind.TV) { s.Camera = CameraKind.Impact; s.Unit = rec.Tracks.IndexOf(rig.Strike.Shot.Weapon); s.Live = false; }
        }
        private View? See()
        {
            if (rig.Kind == CameraKind.Free) { var q = rig.Rotation; return new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; }
            if (rig.Kind == CameraKind.Mount) { var (at, q, lens) = rig.Fixed; return new View { At = U.V(at), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = lens }; }
            return null;
        }

        private void AddShot()
        {
            Settle(); var s = Now(); if (!director) { s.To = Mathf.Min(rec.Duration, time + 8f); if (s.To - s.From < 1f) s.From = Mathf.Max(0f, s.To - 8f); s.PlanFrom = s.From; s.PlanTo = s.To; } if (rolling && rolled >= 0) s = edit.Shots[rolled].Copy();
            Before(); int at = picked >= 0 && picked < edit.Shots.Count ? picked + 1 : edit.Shots.Count; edit.Shots.Insert(at, s); Pick(at, 1f); Changed(); Tip("Added as shot " + (at + 1) + ", " + Exact(s.Length) + " long. Drag its colored ends to change that.");
        }
        private void Changed() { dirty = true; editHelp = false; rolled = -1; if (rolling && only < 0) roll = Mathf.Min(roll, edit.Length); }
        /// <summary>Shows one shot, from its beginning or from a place in it between 0 and 1.</summary>
        private void Pick(int i, float into = 0f)
        {
            if (seeking == 1 && i != picked) { int count = edit.Shots.Count; KeepView(); if (edit.Shots.Count != count) return; } seeking = 0; if (sheet == Sheet.Camera && i != picked || sheet == Sheet.Move && i != picked) sheet = Sheet.None;
            picked = i; playing = false; if (i >= 0 && i < edit.Shots.Count) Roll(edit.Start(i) + edit.Shots[i].Length * into, i); else { rolling = false; }
        }

        private static string CameraName(EditShot s) => s.Camera == CameraKind.Mount ? s.Named != "" ? s.Named : "Custom" : s.Camera.ToString();
        private static string Exact(float t) => (int)t / 60 + ":" + (Mathf.Floor(t % 60f * 10f) / 10f).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The last picture of a film stays on the screen, with what one may want next.</summary>
        private void DrawEnd()
        {
            if (!Finished) return; var r = new Rect(W / 2 - 330, viewH / 2 - 60, 660, 116); Panel(r, true);
            Write(new Rect(r.x + 16, r.y + 14, r.width - 32, 28), "The end of " + edit.Name, title, Color.white); float y = r.y + 58;
            if (Press(new Rect(r.x + 16, y, 150, 38), "Play again", Skin.Primary)) { Roll(0f); playing = true; return; }
            if (Button(new Rect(r.x + 174, y, 150, 38), "Change it")) { ToggleEditor(); return; }
            if (Button(new Rect(r.x + 332, y, 192, 38), "See the whole recording")) { Leaves(); return; }
            if (Button(new Rect(r.x + 532, y, 112, 38), "Exit")) { Leave(); GUIUtility.ExitGUI(); }
        }

        private void Keepsake(EditShot s, float from, float to) { s.From = from; s.To = to; Pick(edit.Shots.IndexOf(s)); message = ""; }
        private void SetEnds(EditShot s, float from, float to)
        {
            s.From = Mathf.Clamp(from, 0f, rec.Duration - EditShot.Shortest); s.To = Mathf.Clamp(to, s.From + EditShot.Shortest, rec.Duration);
        }
        /// <summary>After an end of the shot was moved: shows that end.</summary>
        private void Ended(bool start) { Changed(); playing = false; float at = edit.Start(picked) + (start ? 0f : edit.Shots[picked].Length); Roll(at, picked); }

        private void Split(EditShot s)
        {
            if (!(time > s.From + EditShot.Shortest && time < s.To - EditShot.Shortest)) { message = "Stop somewhere inside the shot first, then split it there."; return; }
            // Both halves play on just as the whole one did.
            Before(); message = ""; var second = s.Copy(); float pace = s.PaceAt(time);
            if (s.Goal != null && s.View != null) { float f = s.Film(time); var half = s.Seen(f, UnitOf); float cut = f / s.Length; var stops = s.Stops; s.Goal = half; second.View = half; s.TrackTo = second.TrackFrom = time; s.Stops = stops.Where(o => o.U < cut - 0.02f).Select(o => new EditShot.Stop { U = o.U / cut, T = o.T, View = o.View }).ToArray(); second.Stops = stops.Where(o => o.U > cut + 0.02f).Select(o => new EditShot.Stop { U = (o.U - cut) / (1f - cut), T = o.T, View = o.View }).ToArray(); }
            s.To = time; s.PaceTo = pace; second.From = time; second.Pace = pace; edit.Shots.Insert(picked + 1, second); Changed(); Pick(picked + 1);
        }

        private bool OpenList(Rect area, int rows)
        {
            string mine = Edit.PrintOf(rec); var all = edits.Where(e => e.Edit != null && e.Edit.Print == mine).ToList(); if (all.Count == 0) Write(area, "No saved cinematics of this recording yet.", text, Skin.Muted);
            var ev = Event.current; if (area.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { editScroll += Mathf.Sign(ev.delta.y); ev.Use(); } editScroll = Mathf.Clamp(editScroll, 0, Mathf.Max(0, all.Count - rows)); int first = (int)editScroll;
            for (int i = first; i < Mathf.Min(all.Count, first + rows); i++)
            {
                var line = new Rect(area.x, area.y + (i - first) * 34f, area.width, 30); if (Press(line, "", all[i].Path == editPath ? Skin.Lit : Skin.Button)) { OpenEdit(all[i]); if (picked >= 0) Pick(picked); return true; }
                Write(new Rect(line.x + 10, line.y + 4, line.width - 100, 22), all[i].Edit.Name, text, Color.white); Write(new Rect(line.xMax - 84, line.y + 4, 74, 22), Exact(all[i].Edit.Length), right, Skin.Muted);
            }
            return false;
        }

        private void NameEdit(bool keep)
        {
            editNaming = false; GUIUtility.keyboardControl = 0; string name = editName.Trim(); if (!keep || name == "" || name == edit.Name) return;
            string to = FreeEdit(name); try { dirty = true; edit.Name = Path.GetFileNameWithoutExtension(to); if (File.Exists(editPath)) File.Move(editPath, to); editPath = to; KeepEdit(true); ListEdits(); } catch (Exception e) { message = "Could not rename it: " + e.Message; }
        }

        // ---- the strip above the bar ----

        private float StripHigh => edit == null || !Film ? 0f : editing ? DockHigh : edit.Shots.Count > 0 && rolling ? 56f : 0f;
        private void DrawStrip()
        {
            if (StripHigh <= 0f || editing) { stripping = false; return; }
            var r = new Rect(16, viewH - 16 - (Viewing ? 0f : barHigh + 8) - StripHigh, W - 32, StripHigh); Panel(r); float whole = edit.Length, at = rolling ? roll : -1f; var ev = Event.current;
            var play = new Rect(r.x + 12, r.y + 10, 130, 36); bool runs = rolling && only < 0 && playing; if (Press(play, "", Skin.Primary)) { if (runs) playing = false; else { if (!rolling || only >= 0 || roll >= whole - 0.05f) Roll(0f); playing = true; } } Sign(new Rect(play.x + 6, play.y, 32, play.height), runs ? "pause" : "play", 18, Skin.Primary.normal.textColor); Write(new Rect(play.x + 36, play.y, 88, play.height - 1), Loud(runs ? "Stop" : "Play all"), Skin.Plain, Skin.Primary.normal.textColor);
            Write(new Rect(r.x + 156, r.y + 17, 170, 24), (at >= 0f ? Exact(at) : "All") + " / " + Exact(whole), text, Color.white);
            float spare = 14f;
            if (Viewing)
            {
                spare = 378f; float b = r.xMax - 366f;
                if (KeyButton(new Rect(b, r.y + 10, 120, 36), "Change it", "O", false)) { ToggleEditor(); return; }
                if (Button(new Rect(b + 126, r.y + 10, 142, 36), "Leave it")) { Leaves(); return; }
                if (Button(new Rect(b + 274, r.y + 10, 80, 36), "Exit")) { Leave(); GUIUtility.ExitGUI(); }
            }
            var line = new Rect(r.x + 300, r.y + 9, r.width - 300 - spare, r.height - 18); Shape(line, Skin.Inset); float x = line.x + 3, wide = line.width - 6;
            for (int i = 0; i < edit.Shots.Count; i++)
            {
                float w = wide * edit.Shots[i].Length / whole; var box = new Rect(x, line.y + 3, Mathf.Max(2f, w - 2f), line.height - 6); x += w; bool lit = rolling ? i == rolled : i == picked;
                Shape(box, Skin.Tile, lit ? Skin.Chosen : Skin.Card); if (w > 26f) Write(new Rect(box.x + 8, box.y + 4, box.width - 12, 24), (i + 1) + (w > 90f ? "  " + CameraName(edit.Shots[i]) : ""), text, lit ? Color.white : Skin.Muted);
            }
            if (at >= 0f) { float head = line.x + 3 + wide * at / whole; Fill(new Rect(head - 1, line.y - 2, 3, line.height + 3), Needle); Shape(new Rect(head - 8, line.y - 8, 16, 16), Skin.Knob); }
            if (ev.type == EventType.MouseDown && ev.button == 0 && new Rect(line.x - 8, line.y - 8, line.width + 16, line.height + 8).Contains(ev.mousePosition)) { stripping = true; ev.Use(); }
            if (!stripping) return; if (!Input.GetMouseButton(0)) { stripping = false; return; }
            float to = Mathf.Clamp01((Mouse.x - line.x - 3) / wide) * whole; if (!rolling || only >= 0 || Mathf.Abs(to - roll) > 0.01f) { bool was = playing; Roll(to); playing = was; picked = rolled; }
        }
    }
}
