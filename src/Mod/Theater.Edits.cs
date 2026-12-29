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
        private bool editNaming, editFocus, editList; private string editName = ""; private float editScroll; private int trimming; private float trimFrom, trimTo; private bool stripping; private EditFile waiting, doomedEdit;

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
        private void Back() { seeking = 0; draft = null; director = false; if (edit != null && edit.Shots.Count > 0) { playing = false; Roll(backTo, backOnly < edit.Shots.Count ? backOnly : -1); picked = rolled; } }

        private void Leaves() { if (!rolling) return; rolling = playing = false; seeking = 0; rig.ShotFrom = rig.ShotTo = float.NaN; if (rig.Kind == CameraKind.Free) rig.StartFree(); Tip("This is the whole recording again. O opens the editor."); }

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
            undo.Add(now); if (undo.Count > 60) undo.RemoveAt(0);
        }
        private bool CanUndo => undo.Count > 0;
        private void Undo()
        {
            if (edit == null) return; var now = edit.Write(); while (undo.Count > 0 && undo[undo.Count - 1].SequenceEqual(now)) undo.RemoveAt(undo.Count - 1);
            if (undo.Count == 0) { Tip("There is nothing left to undo."); return; }
            var was = Edit.Read(undo[undo.Count - 1]); undo.RemoveAt(undo.Count - 1); edit.Shots.Clear(); edit.Shots.AddRange(was.Shots); rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; Changed(); Pick(Mathf.Clamp(picked, edit.Shots.Count > 0 ? 0 : -1, edit.Shots.Count - 1)); Tip("Undone.");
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
            KeepEdit(true); editPath = FreeEdit((rec.Mission != "" ? rec.Mission : "Battle") + " cinematic");
            edit = new Edit { Name = Path.GetFileNameWithoutExtension(editPath), Recording = recordingTitle, Print = Edit.PrintOf(rec), Version = Plugin.Version }; picked = only = -1; rolling = false; dirty = false; undo.Clear(); seeking = 0;
        }
        private void OpenEdit(EditFile f) { KeepEdit(true); edit = f.Edit; editPath = f.Path; picked = edit.Shots.Count > 0 ? 0 : -1; only = -1; rolling = editNaming = editList = false; dirty = false; undo.Clear(); seeking = 0; }

        private void ToggleEditor()
        {
            if (editing) { editing = editNaming = editHelp = false; seeking = 0; KeepEdit(true); if (rolling && !playing) Leaves(); return; }
            if (rolling) { playing = false; picked = rolled; } editing = true; Settings.Cinematic.Value = true; following = setup = lookOpen = map = false; panels = true;
            if (edit != null) return; ListEdits(); string mine = Edit.PrintOf(rec); var last = edits.FirstOrDefault(e => e.Edit != null && e.Edit.Print == mine); if (last != null) OpenEdit(last); else NewEdit();
        }

        private void ForgetEdit() { KeepEdit(true); edit = null; editPath = null; editing = rolling = editNaming = editList = dirty = stripping = false; picked = rolled = only = -1; trimming = seeking = 0; undo.Clear(); }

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
        private Track RollLook => rolled >= 0 && rolled < edit.Shots.Count ? UnitOf(edit.Shots[rolled].Look) : null;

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
                rolled = i; rolledCut = CutOf(s); jumpedAt = Pulse.Now; rig.ShotFrom = float.NaN; if (rolledCut.Subject != null) anchor = rolledCut.Subject;
            }
            time = Mathf.Clamp(s.Time(into), 0f, rec.Duration); Show(rolledCut); rig.View(s.Yaw, s.Pitch, s.Zoom);
            if (s.View == null) return; var v = s.Seen(into, UnitOf);
            if (s.Camera == CameraKind.Free) rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); else if (s.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens);
        }
        private Cut rolledCut;

        /// <summary>What the next shot of the film needs, a few seconds before it. True while there is more to do.</summary>
        private bool RollAhead()
        {
            if (only >= 0 || rolled < 0 || rolled + 1 >= edit.Shots.Count || edit.Start(rolled + 1) - roll > 12f) return false; var s = edit.Shots[rolled + 1]; var c = CutOf(s);
            if (c.Camera == CameraKind.TV && c.Subject != null && !rig.Scout(s.From, c)) return true;
            if (c.Camera == CameraKind.Impact && !rig.Scout(StrikeOf(c.Shot))) return true;
            return puppets.Ahead(rec, s.From, begun && playing);
        }

        // ---- making shots ----

        /// <summary>Takes over the camera that is on the screen now.</summary>
        private void Take(EditShot s)
        {
            s.Camera = rig.Kind; s.Unit = rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1; s.Look = -1; s.Named = ""; s.Together = false; s.Goal = null; s.Follow = Core.Follow.Off; s.View = See(); s.PlanFrom = s.From; s.PlanTo = s.To;
            (s.Yaw, s.Pitch, s.Zoom) = rig.Planned(time); if (s.Camera == CameraKind.Free || s.Camera == CameraKind.Mount) { s.Yaw = s.Pitch = 0f; s.Zoom = 1f; }
            if (s.Camera == CameraKind.Mount && mountNow != null && !director) s.Named = mountNow.Name; if (LookedAt is Track l) s.Look = rec.Tracks.IndexOf(l);
            // When a missile arrives in this moment, the picture is that of the impact camera.
            if (rig.Strike != null && rig.Kind != CameraKind.TV) { s.Camera = CameraKind.Impact; s.Unit = rec.Tracks.IndexOf(rig.Strike.Shot.Weapon); }
        }
        private View? See()
        {
            if (rig.Kind == CameraKind.Free) { var q = rig.Rotation; return new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; }
            if (rig.Kind == CameraKind.Mount) { var (at, q, lens) = rig.Fixed; return new View { At = U.V(at), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = lens }; }
            return null;
        }

        private void AddShot()
        {
            var s = new EditShot { From = time, To = Mathf.Min(rec.Duration, time + 8f) }; if (s.To - s.From < 1f) s.From = Mathf.Max(0f, s.To - 8f);
            if (rolling && rolled >= 0) s = edit.Shots[rolled].Copy();
            else if (director && cutNow >= 0 && cutNow < cuts.Count)
            {
                // The whole shot of the director, exactly as it planned it.
                var c = again != null ? angles[round - 1] : Swapped(cuts[cutNow]); s.From = c.Start; s.To = Mathf.Max(c.Start + 1f, c.End); Take(s); s.Camera = c.Camera; s.Unit = rec.Tracks.IndexOf(c.Subject); s.Look = c.Look != null ? rec.Tracks.IndexOf(c.Look) : -1; s.Together = c.Group != null; s.Named = c.Own != null ? c.Own.Name : "";
                if (c.Shot != null && (c.Camera == CameraKind.Impact || c.Camera == CameraKind.TV)) s.Unit = rec.Tracks.IndexOf(c.Shot.Weapon);
            }
            else Take(s);
            Before(); int at = picked >= 0 && picked < edit.Shots.Count ? picked + 1 : edit.Shots.Count; edit.Shots.Insert(at, s); Pick(at); Changed();
            Tip("Added as shot " + (at + 1) + ", " + Exact(s.Length) + " long. Drag its ends in the panel to change that.");
        }
        private void Changed() { dirty = true; editHelp = false; rolled = -1; if (rolling && only < 0) roll = Mathf.Min(roll, edit.Length); }
        /// <summary>Shows one shot by itself, from its beginning.</summary>
        private void Pick(int i) { picked = i; playing = false; if (i >= 0 && i < edit.Shots.Count) Roll(edit.Start(i), i); trimming = 0; }

        private static string CameraName(EditShot s) => s.Camera == CameraKind.Mount ? s.Named != "" ? s.Named : "Custom" : s.Camera.ToString();
        private static string Exact(float t) => (int)t / 60 + ":" + (Mathf.Floor(t % 60f * 10f) / 10f).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);

        // ---- the panel ----

        private void DrawEditor()
        {
            if (!editing || edit == null) return;
            // On a wide and low screen the list gets shorter, so that everything else stays above the bar.
            var shot = picked >= 0 && picked < edit.Shots.Count ? edit.Shots[picked] : null; float top = 76f, free = viewH - 16f - barHigh - 8f - StripHigh - 8f - top; hint = null; int rows = Mathf.Clamp((int)((free - 480f) / 34f), 2, 9);
            var r = new Rect(16, top, 440, 480f + rows * 34f); if (r.height > free) r.height = free; Panel(r, true); float x = r.x + 14, y = r.y + 12, w = r.width - 28; var ev = Event.current;
            Rect Next(ref float at, float v, float high = 32f) { var b = new Rect(at, y, v, high); at += v + 6; return b; }

            if (editNaming)
            {
                if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); NameEdit(true); return; }
                if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); NameEdit(false); return; }
                GUI.SetNextControlName("Debrief edit"); editName = GUI.TextField(new Rect(x, y, w - 172, 32), editName, 50, Skin.Field); if (editFocus) { GUI.FocusControl("Debrief edit"); if (ev.type == EventType.Repaint) editFocus = false; }
                if (Press(new Rect(x + w - 166, y, 80, 32), "Save", Skin.Primary)) { NameEdit(true); return; } if (Button(new Rect(x + w - 80, y, 80, 32), "Cancel")) { NameEdit(false); return; }
            }
            else { Write(new Rect(x, y + 3, w - 40, 28), edit.Name, title, Color.white); if (SignButton(new Rect(x + w - 32, y, 32, 32), "cross")) { ToggleEditor(); return; } }
            y += 40; float a = x;
            if (Button(Say(Next(ref a, 52), "Starts a new, empty cinematic. This one is kept."), "New")) { NewEdit(); return; }
            if (Press(Say(Next(ref a, 78), "Makes a video file (MP4) out of this cinematic."), "Render", Skin.Primary)) { if (edit.Shots.Count == 0) Tip("Add a shot first."); else ChooseRender(null); return; }
            if (Button(Say(Next(ref a, 58), "Shows the other cinematics of this recording."), "Open", editList)) { KeepEdit(true); ListEdits(); editList = !editList; editHelp = false; editScroll = 0; return; }
            if (Button(Say(Next(ref a, 76), "Gives this cinematic another name."), "Rename")) { editNaming = editFocus = true; editName = edit.Name; }
            if (Button(Say(Next(ref a, 58), "Takes back the last change. Also Ctrl+Z."), "Undo") && CanUndo) { Undo(); return; }
            if (Button(Say(Next(ref a, 54), "How to make a cinematic, step by step."), "Help", editHelp)) { editHelp = !editHelp; editList = false; return; }
            y += 44; if (editHelp) { DrawSteps(x, y, w, r.yMax - y - 56f); if (Press(new Rect(x, r.yMax - 48, w, 34), "Got it", Skin.Primary)) editHelp = false; return; }

            float listHigh = rows * 34f; var area = new Rect(x, y, w, listHigh);
            if (editList) { if (OpenList(area, rows)) return; y += listHigh + 8; Write(new Rect(x, y, w, 40), "Only cinematics of this recording are listed. The others open from the Cinematics page of the Debrief menu.", Skin.WrapSmall, Skin.Muted); return; }
            if (edit.Shots.Count == 0) { float deep = Mathf.Min(300f, r.yMax - y - 56f); DrawSteps(x, y, w, deep); y += deep + 6f; if (Press(new Rect(x, y, w, 36), "Add this moment as the first shot", Skin.Primary)) AddShot(); return; }
            if (area.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { editScroll += Mathf.Sign(ev.delta.y); ev.Use(); }
            editScroll = Mathf.Clamp(editScroll, 0, Mathf.Max(0, edit.Shots.Count - rows)); int first = (int)editScroll;
            for (int i = first; i < Mathf.Min(edit.Shots.Count, first + rows); i++)
            {
                var s = edit.Shots[i]; var line = new Rect(x, y + (i - first) * 34f, w, 30); if (Press(Say(line, "Click a shot to see and change it."), "", i == picked ? Skin.Lit : Skin.Button)) { Pick(i); return; }
                var k = UnitOf(s.Unit); Write(new Rect(line.x + 10, line.y + 4, 26, 22), (i + 1).ToString(), text, Skin.Muted); Write(new Rect(line.x + 38, line.y + 4, 130, 22), CameraName(s), text, Color.white);
                Write(new Rect(line.x + 172, line.y + 4, 152, 22), s.Camera == CameraKind.Free ? "" : k != null ? k.Label : "", small, Skin.Muted); Write(new Rect(line.xMax - 84, line.y + 4, 74, 22), Exact(s.Length), right, Color.white);
            }
            y += listHigh + 6; a = x;
            if (Press(Say(Next(ref a, 118, 34), rolling ? "Adds a copy of the shot you see. For a new one, press \"Find a new moment\" first." : "Adds what you see now, from this moment on."), "Add shot", Skin.Primary)) { AddShot(); return; }
            if (Button(Say(Next(ref a, 158, 34), "Lets go of the cinematic, so that you can move through the whole recording and choose any camera."), "Find a new moment", !rolling && seeking == 0)) { if (rolling || seeking > 0) { rolling = true; Leaves(); Tip("Move to a moment, choose a camera, then press Add shot."); } return; }
            Write(new Rect(a + 4, y + 7, x + w - a - 4, 22), edit.Shots.Count + (edit.Shots.Count == 1 ? " shot, " : " shots, ") + Exact(edit.Length), right, Skin.Muted); y += 46;
            Fill(new Rect(x, y - 6, w, 1), Skin.Edge); if (shot == null) return;

            Caption(x, y, "Shot " + (picked + 1)); Write(new Rect(x + 90, y - 2, w - 90, 20), "Drag the ends to make it longer or shorter", small, Skin.Muted); y += 22; a = x;
            if (Press(Say(Next(ref a, 58), "Plays only this shot."), "Play", Skin.Primary)) { Roll(edit.Start(picked), picked); playing = true; return; }
            if (Button(Say(Next(ref a, 72), "Moves this shot one place forward."), "Earlier") && picked > 0) { Before(); edit.Shots.RemoveAt(picked); edit.Shots.Insert(--picked, shot); Changed(); Pick(picked); return; }
            if (Button(Say(Next(ref a, 60), "Moves this shot one place back."), "Later") && picked < edit.Shots.Count - 1) { Before(); edit.Shots.RemoveAt(picked); edit.Shots.Insert(++picked, shot); Changed(); Pick(picked); return; }
            if (Button(Say(Next(ref a, 58), "Puts the same shot after this one, for example to show it from another camera."), "Copy")) { Before(); edit.Shots.Insert(picked + 1, shot.Copy()); Changed(); Pick(picked + 1); return; }
            if (Button(Say(Next(ref a, 58), "Cuts this shot in two at the moment you see now."), "Split")) { Split(shot); return; }
            if (Button(Say(Next(ref a, 66), "Takes this shot out of the cinematic. Undo brings it back."), "Delete")) { Before(); Tip("Shot " + (picked + 1) + " is deleted. Undo brings it back."); edit.Shots.RemoveAt(picked); rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; Changed(); Pick(Mathf.Min(picked, edit.Shots.Count - 1)); return; }
            y += 42;

            Trim(new Rect(x, y, w, 26), shot); y += 34; a = x;
            if (Button(Say(Next(ref a, 110), "The shot begins at the moment you see now."), "Start here")) { Before(); SetEnds(shot, time, Mathf.Max(shot.To, time + 1f)); Ended(true); }
            Write(new Rect(a, y + 6, 76, 22), Exact(shot.From), text, Color.white); Write(new Rect(x + w - 116 - 78, y + 6, 72, 22), Exact(shot.To), right, Color.white);
            if (Button(Say(new Rect(x + w - 110, y, 110, 32), "The shot ends at the moment you see now."), "End here")) { Before(); SetEnds(shot, Mathf.Min(shot.From, time - 1f), time); Ended(false); } y += 42;

            Pace(x, ref y, w, "Speed at the start", shot, true); Pace(x, ref y, w, "Speed at the end", shot, false); y += 4; a = x;
                        if (Button(Say(Next(ref a, 200), "Lets you choose or fly another camera for this shot. Nothing changes until you say so."), "Change the camera", seeking == 1)) { if (seeking > 0) Back(); else Seek(1); return; }
            if (Button(Say(Next(ref a, 206), shot.Goal != null ? "On: " + TrackText(shot) + " Click to change it or to take it out." : "The camera moves with an aircraft or another unit, or sweeps from one place to another."), "Track Following" + (shot.Goal != null ? ": on" : ""), seeking == 2 || shot.Goal != null)) { if (seeking > 0) Back(); else Track(); return; }
            y += 38; Write(new Rect(x, y, w, 36), hint ?? (rolling ? "Hold the mouse over a button to read what it does. Everything is saved by itself." : seeking > 0 ? "The box at the top says what to do now." : "You are looking through the whole recording. Click a shot to go back to the cinematic."), Skin.WrapSmall, hint != null ? Color.white : Skin.Muted);
        }

        private bool editHelp; private string hint;
        /// <summary>What a button does, shown at the bottom of the panel while the mouse is over it.</summary>
        private Rect Say(Rect r, string what) { if (r.Contains(Event.current.mousePosition)) hint = what; return r; }

        private static readonly string[] steps = {
            "Find a moment. Drag the long line at the bottom, or let it play.", "Choose a camera at the bottom left. With the director on, its whole shot is taken.",
            "Press \"Add shot\". It is 8 seconds long at first.", "Drag the two colored ends in this panel to make it longer or shorter.",
            "Press \"Find a new moment\" and do the same again for the next shot.", "\"Play all\", above the long line, plays all of it. \"Render\" makes a video file. It is saved by itself, on the Cinematics page of the Debrief menu." };
        private void DrawSteps(float x, float y, float w, float high)
        {
            float each = Mathf.Min(46f, high / steps.Length);
            for (int i = 0; i < steps.Length; i++, y += each) { var dot = new Rect(x, y + 2, 24, 24); Shape(dot, Skin.Inset); Write(new Rect(dot.x, dot.y + 2, 24, 20), (i + 1).ToString(), Skin.SmallMiddle, accent); Write(new Rect(x + 34, y + 2, w - 34, each), steps[i], Skin.WrapSmall, Color.white); }
        }

        /// <summary>Hands the camera to the player, for a shot that is on the screen.</summary>
        private void Seek(int what)
        {
            if (picked < 0 || picked >= edit.Shots.Count) return; playing = false; float at = rolling && rolled == picked ? roll : edit.Start(picked);
            Roll(at, picked); Hands(); seeking = what; backTo = at; backOnly = picked;
        }

        /// <summary>The box at the top while the player looks for a camera. It says what is going on and has the only two ways out.</summary>
        private void DrawSeeking()
        {
            if (seeking == 0) return; if (!editing || edit == null || rolling || picked < 0 || picked >= edit.Shots.Count) { seeking = 0; return; }
            var shot = edit.Shots[picked]; if (seeking == 2) { DrawTracking(shot); return; } var r = new Rect(W / 2 - 330, 76f, 660, 96); if (rig.Kind == CameraKind.Free || rig.Kind == CameraKind.Mount) r.y = viewH - 16 - barHigh - 8 - StripHigh - 8 - r.height; Panel(r, true);
            Write(new Rect(r.x + 16, r.y + 10, r.width - 32, 26), "Choosing a new camera for shot " + (picked + 1), title, Color.white);
            Write(new Rect(r.x + 16, r.y + 36, r.width - 32, 20), "Press one of the cameras at the bottom, or move this one. The shot keeps its length.", small, Skin.Muted);
            if (Press(new Rect(r.x + 16, r.y + 58, 250, 30), "Use this camera", Skin.Primary))
            {
                Before(); float from = shot.From, to = shot.To; Take(shot); Changed(); Keepsake(shot, from, to); Tip("Shot " + (picked + 1) + " has a new camera."); return;
            }
            if (Button(new Rect(r.x + 274, r.y + 58, 220, 30), "Cancel, leave it as it was")) { Back(); return; }
            if (Button(new Rect(r.x + 502, r.y + 58, 142, 30), "Add as a new shot")) { seeking = 0; AddShot(); }
        }

        // ---- Track Following ----

        private EditShot draft; private readonly List<int> ways = new List<int>(); private static readonly string[] trackNames = { "Fly along", "Turn with it", "Off, sweep the scene" }; private static readonly Core.Follow[] trackModes = { Core.Follow.Along, Core.Follow.Turn, Core.Follow.Off };
        private string TrackText(EditShot s) => s.Follow == Core.Follow.Off ? "the camera moves between two places." : (s.Follow == Core.Follow.Along ? "the camera flies along with " : "the camera turns with ") + (UnitOf(s.Tracked)?.Label ?? "a unit") + ".";

        /// <summary>Puts the player at the end of the shot, where the camera would be if it simply stayed with the unit.</summary>
        private void Track()
        {
            if (picked < 0 || picked >= edit.Shots.Count) return; var s = edit.Shots[picked]; playing = false; Roll(edit.Start(picked), picked); draft = s.Copy();
            if (s.Camera != CameraKind.Free && s.Camera != CameraKind.Mount)
            {
                // Any other camera becomes a free one, right where it is at the start of the shot.
                rig.Place(time, GameBridge.Origin, Film); var q = rig.Rotation; draft.Camera = CameraKind.Free; draft.View = new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; draft.Yaw = draft.Pitch = 0f; draft.Zoom = 1f; draft.Together = false; draft.Goal = null;
            }
            if (draft.Goal == null) { Nearby(); draft.TrackFrom = draft.From; draft.Tracked = ways.Count > 0 ? ways[0] : -1; draft.Follow = draft.Camera == CameraKind.Free && draft.Tracked >= 0 && Moves(UnitOf(draft.Tracked)) ? Core.Follow.Along : Core.Follow.Off; }
            else Nearby();
            seeking = 2; backOnly = picked; backTo = edit.Start(picked); AtEnd(draft.Goal != null);
        }
        /// <summary>Whether the player left the camera where the tracking alone would have put it.</summary>
        private bool Same(View first, View end) { var v = Following.Same(first, draft.Follow, UnitOf(draft.Tracked), draft.TrackFrom, draft.To); return Vec3.Distance(v.At, end.At) < 0.5f && Quat.AngleDegrees(v.Turn, end.Turn) < 0.5f && Mathf.Abs(v.Lens - end.Lens) < 0.3f; }
        private bool Moves(Track k) => k != null && Vec3.Distance(k.At(Mathf.Clamp(draft.From, k.Start, k.End)).Pos, k.At(Mathf.Clamp(draft.To, k.Start, k.End)).Pos) > 15f;

        /// <summary>What can be seen from the first place, the unit of the shot first and then by how near it is to the middle of the picture.</summary>
        private void Nearby()
        {
            ways.Clear(); if (!(draft.View is View v) || draft.Camera != CameraKind.Free) return; var back = Quaternion.Inverse(U.Q(v.Turn)); float half = Mathf.Tan(v.Lens * 0.5f * Mathf.Deg2Rad); var found = new List<(int I, float Worth)>();
            for (int i = 0; i < rec.Tracks.Count; i++)
            {
                var k = rec.Tracks[i]; if (k.Kind == UnitKind.Building || k.Kind == UnitKind.Other || !k.AliveAt(draft.From)) continue; var to = back * U.V(k.At(draft.From).Pos - v.At); if (to.z < 1f) continue; float x = to.x / to.z / half / 1.78f, y = to.y / to.z / half; if (Mathf.Abs(x) > 1.05f || Mathf.Abs(y) > 1.05f) continue;
                if (i != draft.Unit && to.z > 12000f) continue; found.Add((i, (i == draft.Unit ? -10f : 0f) + new Vector2(x, y).magnitude + Mathf.Log10(to.z) * 0.8f - (k.IsFlyer ? 0.5f : 0f)));
            }
            ways.AddRange(found.OrderBy(f => f.Worth).Take(12).Select(f => f.I)); if (draft.Tracked >= 0 && draft.Goal != null) { ways.Remove(draft.Tracked); ways.Insert(0, draft.Tracked); }
        }

        /// <summary>The camera at the end of the shot, in the hands of the player.</summary>
        private void AtEnd(bool keep)
        {
            rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; time = draft.To; jumpedAt = Pulse.Now; var v = keep ? draft.Seen(draft.Length, UnitOf) : Following.Same(draft.View ?? default, draft.Follow, UnitOf(draft.Tracked), draft.TrackFrom, draft.To);
            if (draft.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens); else { rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); rig.StartFree(); }
        }

        private void DrawTracking(EditShot shot)
        {
            if (draft == null) { seeking = 0; return; } bool mount = draft.Camera == CameraKind.Mount; var r = new Rect(W / 2 - 330, 0, 660, mount ? 96f : 176f); r.y = viewH - 16 - barHigh - 8 - StripHigh - 8 - r.height; Panel(r, true); float x = r.x + 16, y = r.y + 10, w = r.width - 32;
            Write(new Rect(x, y, w, 26), "Track Following: this is the end of shot " + (picked + 1), title, Color.white); y += 28;
            if (!mount)
            {
                int now = Array.IndexOf(trackModes, draft.Follow), pick = Tabs(new Rect(x, y, w, 34), now, trackNames); y += 40;
                if (pick != now) { if (trackModes[pick] != Core.Follow.Off && draft.Tracked < 0) Tip("There is no unit in the picture at the start of the shot."); else { draft.Follow = trackModes[pick]; draft.Goal = null; AtEnd(false); } return; }
                if (draft.Follow != Core.Follow.Off)
                {
                    int at = ways.IndexOf(draft.Tracked); Write(new Rect(x, y + 6, 400, 22), "Stays with: " + (UnitOf(draft.Tracked)?.Label ?? "nothing"), text, Color.white);
                    if (ways.Count > 1 && Button(new Rect(r.xMax - 16 - 200, y, 200, 30), "Another unit (" + (at + 1) + " of " + ways.Count + ")")) { draft.Tracked = ways[(at + 1) % ways.Count]; draft.Goal = null; AtEnd(false); return; }
                }
                else Write(new Rect(x, y + 6, w, 22), "For landscapes: the camera goes from its first place to the one you choose now.", small, Skin.Muted);
                y += 36;
            }
            else { Write(new Rect(x, y - 2, w, 20), "Move the camera on the aircraft to where it should be at the end.", small, Skin.Muted); y += 20; }
            if (Press(new Rect(x, y, 206, 30), "End the shot here", Skin.Primary)) { EndHere(mount); return; }
            if (Button(new Rect(x + 214, y, 206, 30), "Cancel, change nothing")) { Back(); return; }
            if (shot.Goal != null && Button(new Rect(x + 428, y, 200, 30), "Take it out")) { Before(); shot.Goal = null; shot.Follow = Core.Follow.Off; seeking = 0; draft = null; Changed(); Pick(picked); Tip("The camera stays at its first place now."); return; }
            if (shot.Goal == null) Write(new Rect(x + 434, y + 6, 196, 20), mount ? "" : "Any camera works here.", small, Skin.Muted);
        }

        /// <summary>What the player sees now becomes the end of the shot.</summary>
        private void EndHere(bool mount)
        {
            if (mount && rig.Kind != CameraKind.Mount) { Tip("This shot starts on the aircraft, so it has to end there. Press " + CameraName(draft) + " at the bottom."); return; }
            Before();
            if (!mount && rig.Kind != CameraKind.Free)
            {
                // The player took another camera to look for the end, like Chase turned to the other side. What it shows is the end, and the unit it follows is the one to stay with.
                int on = rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1; if (rig.Kind != CameraKind.TV && on >= 0 && draft.Follow != Core.Follow.Turn) { draft.Tracked = on; if (Moves(UnitOf(on))) draft.Follow = Core.Follow.Along; }
            }
            var q = rig.Rotation; draft.Goal = mount ? See() : new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; draft.TrackTo = draft.To; if (mount) draft.Follow = Core.Follow.Off;
            bool still = draft.View is View first && draft.Goal is View end && Same(first, end); edit.Shots[picked] = draft; draft = null; seeking = 0; Changed(); Pick(picked);
            if (still) Tip("The camera ends where it starts. Move it at the end of the shot, and then press End the shot here."); else { playing = true; Tip("Track Following is on for shot " + (picked + 1) + ". This is how it looks."); } return;
        }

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
            if (s.Goal != null && s.View != null) { float f = 0f; while (f < s.Length && s.Time(f) < time) f += 0.02f; var half = s.Seen(f, UnitOf); s.Goal = half; second.View = half; s.TrackTo = second.TrackFrom = time; }
            s.To = time; s.PaceTo = pace; second.From = time; second.Pace = pace; edit.Shots.Insert(picked + 1, second); Changed(); Pick(picked + 1);
        }

        private void Pace(float x, ref float y, float w, string name, EditShot s, bool start)
        {
            Write(new Rect(x, y, 150, 24), name, text, Color.white); float now = start ? s.Pace : s.PaceTo, to = Mathf.Pow(2f, Slider(new Rect(x + 150, y, w - 150 - 62, 24), Mathf.Log(now, 2f), Mathf.Log(EditShot.Slowest, 2f), 2f, 0f));
            if (!Input.GetMouseButton(0)) pacing = false;
            if (Mathf.Abs(to - now) > 0.004f * now)
            {
                if (!pacing) { Before(); pacing = true; }
                if (Mathf.Abs(to - 1f) < 0.06f) to = 1f; to = Mathf.Clamp(Mathf.Round(to * 100f) / 100f, EditShot.Slowest, EditShot.Fastest);
                // Both ends go together until the end gets a speed of its own.
                if (start) { if (s.PaceTo == s.Pace) s.PaceTo = to; s.Pace = to; } else s.PaceTo = to; float at = time; dirty = true;
                if (rolling) { rolled = -1; float f = 0f; while (f < s.Length && s.Time(f) < at) f += 0.02f; roll = edit.Start(picked) + Mathf.Min(f, s.Length); only = picked; }
            }
            Write(new Rect(x + w - 60, y, 60, 24), now.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x", right, now == 1f ? Skin.Muted : Color.white); y += 32;
        }

        /// <summary>A piece of the recording around the shot, with a handle at each end of it.</summary>
        private void Trim(Rect r, EditShot s)
        {
            var ev = Event.current; if (trimming == 0) { float room = Mathf.Max(5f, (s.To - s.From) * 0.5f); trimFrom = Mathf.Max(0f, s.From - room); trimTo = Mathf.Min(rec.Duration, s.To + room); }
            float X(float t) => r.x + 8 + (r.width - 16) * Mathf.InverseLerp(trimFrom, trimTo, t); float T(float at) => Mathf.Lerp(trimFrom, trimTo, (at - r.x - 8) / (r.width - 16));
            Shape(r, Skin.Inset); float a = X(s.From), b = X(s.To); Shape(new Rect(a, r.y + 5, Mathf.Max(3f, b - a), r.height - 10), Skin.Tile, Skin.Chosen);
            foreach (var e in analysis.Events) if (e.Kind == EventKind.Kill && e.T > trimFrom && e.T < trimTo) Sign(new Rect(X(e.T) - 6, r.y + 7, 12, 12), "diamond", 11, Palette.Of(e.Subject.Side));
            if (time > trimFrom && time < trimTo) Fill(new Rect(X(time) - 1, r.y + 2, 2, r.height - 4), Color.white);
            Shape(new Rect(a - 5, r.y + 2, 10, r.height - 4), Skin.Tile, accent); Shape(new Rect(b - 5, r.y + 2, 10, r.height - 4), Skin.Tile, accent);
            if (ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition)) { trimming = Mathf.Abs(ev.mousePosition.x - a) <= Mathf.Abs(ev.mousePosition.x - b) ? 1 : 2; Before(); ev.Use(); }
            if (trimming == 0) return; if (!Input.GetMouseButton(0)) { trimming = 0; return; }
            float to = Mathf.Clamp(T(Mouse.x), trimFrom, trimTo); if (trimming == 1) { if (Mathf.Abs(to - s.From) < 0.02f) return; SetEnds(s, Mathf.Min(to, s.To - EditShot.Shortest), s.To); } else { if (Mathf.Abs(to - s.To) < 0.02f) return; SetEnds(s, s.From, to); }
            Ended(trimming == 1);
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
            string to = FreeEdit(name); try { dirty = true; edit.Name = Path.GetFileNameWithoutExtension(to); if (File.Exists(editPath)) File.Move(editPath, to); editPath = to; KeepEdit(true); } catch (Exception e) { message = "Could not rename it: " + e.Message; }
        }

        // ---- the strip above the bar ----

        private float StripHigh => edit != null && edit.Shots.Count > 0 && Film && (editing || rolling) ? 56f : 0f;
        private void DrawStrip()
        {
            if (StripHigh <= 0f) { stripping = false; return; }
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
            if (at >= 0f) Fill(new Rect(line.x + 3 + wide * at / whole - 1, line.y, 2, line.height), Color.white);
            if (ev.type == EventType.MouseDown && ev.button == 0 && line.Contains(ev.mousePosition)) { stripping = true; ev.Use(); }
            if (!stripping) return; if (!Input.GetMouseButton(0)) { stripping = false; return; }
            float to = Mathf.Clamp01((Mouse.x - line.x - 3) / wide) * whole; if (!rolling || only >= 0 || Mathf.Abs(to - roll) > 0.01f) { bool was = playing; Roll(to); playing = was; picked = rolled; }
        }
    }
}
