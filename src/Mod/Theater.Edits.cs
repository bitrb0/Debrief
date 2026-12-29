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
        private static string EditsFolder => Path.Combine(Plugin.Folder, "Edits");
        private sealed class EditFile { public string Path; public Edit Edit; public string Trouble; public FileRow Recording; }
        private List<EditFile> edits = new List<EditFile>();

        private Edit edit; private string editPath; private bool editing, rolling, dirty; private float roll, savedAt; private int picked = -1, rolled = -1, only = -1;   // only: one shot by itself, and not the whole film
        private bool editNaming, editFocus, editList; private string editName = ""; private float editScroll; private int trimming; private float trimFrom, trimTo; private bool stripping; private EditFile waiting, doomedEdit;

        /// <summary>Whoever takes a camera in hand ends the film, and stays where it was.</summary>
        private void Hands() { director = false; if (!rolling) return; rolling = false; rig.ShotFrom = rig.ShotTo = float.NaN; if (rig.Kind == CameraKind.Free) rig.StartFree(); }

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
            foreach (var (path, e) in AllEdits().ToList()) if (string.Equals(e.Recording, from, StringComparison.OrdinalIgnoreCase)) try { e.Recording = to; e.Save(path); } catch (Exception x) { Plugin.Log.LogWarning("An edit still has the old name of its recording: " + x.Message); }
        }

        private void KeepEdit(bool now = false)
        {
            if (!dirty || edit == null || !now && Time.unscaledTime - savedAt < 2f) return;
            dirty = false; savedAt = Time.unscaledTime; if (edit.Shots.Count == 0 && !File.Exists(editPath)) return;
            try { edit.Version = Plugin.Version; edit.Save(editPath); } catch (Exception e) { message = "Could not save the edit: " + e.Message; Plugin.Log.LogWarning(message); }
        }

        private static string FreeEdit(string name)
        {
            name = Recorder.Safe(name).Trim().TrimEnd('.').Trim(); if (name == "") name = "Edit"; string path = Path.Combine(EditsFolder, name + Edit.Extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(EditsFolder, name + " " + n + Edit.Extension); return path;
        }

        private string recordingTitle = "";
        private void NewEdit()
        {
            KeepEdit(true); editPath = FreeEdit("Edit of " + (rec.Mission != "" ? rec.Mission : "a battle"));
            edit = new Edit { Name = Path.GetFileNameWithoutExtension(editPath), Recording = recordingTitle, Print = Edit.PrintOf(rec), Version = Plugin.Version }; picked = only = -1; rolling = false; dirty = false;
        }
        private void OpenEdit(EditFile f) { KeepEdit(true); edit = f.Edit; editPath = f.Path; picked = edit.Shots.Count > 0 ? 0 : -1; only = -1; rolling = editNaming = editList = false; dirty = false; }

        private void ToggleEditor()
        {
            if (editing) { editing = editNaming = false; KeepEdit(true); return; }
            editing = true; Settings.Cinematic.Value = true; following = setup = lookOpen = map = false; panels = true;
            if (edit != null) return; ListEdits(); string mine = Edit.PrintOf(rec); var last = edits.FirstOrDefault(e => e.Edit != null && e.Edit.Print == mine); if (last != null) OpenEdit(last); else NewEdit();
        }

        private void ForgetEdit() { KeepEdit(true); edit = null; editPath = null; editing = rolling = editNaming = editList = dirty = stripping = false; picked = rolled = only = -1; trimming = 0; }

        /// <summary>From the list of recordings: opens the recording and plays the film.</summary>
        private void PlayEdit(EditFile f)
        {
            f.Recording = RecordingOf(f.Edit); if (f.Recording == null) { message = "The recording of this edit is gone: " + f.Edit.Recording; return; }
            Watch(f.Recording); waiting = loading != null || launch != null ? f : null;
        }
        private FileRow RecordingOf(Edit e) => files.FirstOrDefault(r => r.Map != null && string.Equals(r.Title, e.Recording, StringComparison.OrdinalIgnoreCase));

        private void StartWaiting()
        {
            var f = waiting; waiting = null; if (f == null) return;
            if (f.Edit.Print != Edit.PrintOf(rec)) { message = "This edit was made with another recording, so it does not play with this one."; return; }
            OpenEdit(f); Settings.Cinematic.Value = true; Roll(0f); playing = true;
        }

        // ---- playing ----

        private void Roll(float film, int shot = -1) { if (edit == null || edit.Shots.Count == 0) return; director = false; rolling = true; only = shot; rolled = -1; roll = film; reverse = false; Roll(); jumpedAt = Time.unscaledTime; }
        private float RollFrom => only >= 0 ? edit.Start(only) : 0f;
        private float RollTo => only >= 0 ? edit.Start(only) + edit.Shots[only].Length : edit.Length;
        private Track UnitOf(int i) => i >= 0 && i < rec.Tracks.Count ? rec.Tracks[i] : null;
        private float RollPace { get { if (!rolling || rolled < 0 || rolled >= edit.Shots.Count) return 1f; return edit.Shots[rolled].PaceAt(time); } }
        private Track RollLook => rolled >= 0 && rolled < edit.Shots.Count ? UnitOf(edit.Shots[rolled].Look) : null;

        private Cut CutOf(EditShot s)
        {
            var k = UnitOf(s.Unit) ?? rig.Subject; bool arrives = k != null && k.Kind == UnitKind.Missile && (s.Camera == CameraKind.Impact || s.Camera == CameraKind.TV);
            return new Cut { Start = Mathf.Min(s.PlanFrom, s.From), End = Mathf.Max(s.PlanTo, s.To), Camera = s.Camera, Subject = k, Look = UnitOf(s.Look), Shot = arrives ? ShotOf(k) : null, Framing = new Framing { Move = s.Move }, Group = s.Together && k != null ? Formation.Of(rec, k, s.PlanFrom, s.PlanTo) : null };
        }

        /// <summary>Puts the time and the camera where the film says.</summary>
        private void Roll()
        {
            if (edit == null || edit.Shots.Count == 0) { rolling = false; return; }
            if (only >= edit.Shots.Count) only = -1; roll = Mathf.Clamp(roll, RollFrom, RollTo);
            var (i, into) = edit.At(roll); if (only >= 0 && i != only) { into = roll < RollTo - 0.001f ? 0f : edit.Shots[only].Length; i = only; } var s = edit.Shots[i];
            if (i != rolled)
            {
                rolled = i; rolledCut = CutOf(s); jumpedAt = Time.unscaledTime; rig.ShotFrom = float.NaN; if (rolledCut.Subject != null) anchor = rolledCut.Subject;
            }
            time = Mathf.Clamp(s.Time(into), 0f, rec.Duration); Show(rolledCut); rig.View(s.Yaw, s.Pitch, s.Zoom);
            if (!(s.View is View from)) return; var v = s.Goal is View to ? Core.View.Between(from, to, s.Length > 0f ? into / s.Length : 0f) : from;
            if (s.Camera == CameraKind.Free) rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); else if (s.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens);
        }
        private Cut rolledCut;

        /// <summary>What the next shot of the film needs, a few seconds before it. True while there is more to do.</summary>
        private bool RollAhead()
        {
            if (only >= 0 || rolled < 0 || rolled + 1 >= edit.Shots.Count || edit.Start(rolled + 1) - roll > 12f) return false; var s = edit.Shots[rolled + 1]; var c = CutOf(s);
            if (c.Camera == CameraKind.TV && c.Subject != null && !rig.Scout(s.From, c)) return true;
            return puppets.Ahead(rec, s.From, begun && playing);
        }

        // ---- making shots ----

        /// <summary>Takes over the camera that is on the screen now.</summary>
        private void Take(EditShot s)
        {
            s.Camera = rig.Kind; s.Unit = rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1; s.Look = -1; s.Named = ""; s.Move = Move.None; s.Together = false; s.Goal = null; s.View = See(); s.PlanFrom = s.From; s.PlanTo = s.To;
            (s.Yaw, s.Pitch, s.Zoom) = rig.Viewed; if (s.Camera == CameraKind.Free || s.Camera == CameraKind.Mount) { s.Yaw = s.Pitch = 0f; s.Zoom = 1f; }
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
                var c = Swapped(cuts[cutNow]); s.From = c.Start; s.To = Mathf.Max(c.Start + 1f, c.End); Take(s); s.Camera = c.Camera; s.Unit = rec.Tracks.IndexOf(c.Subject); s.Look = c.Look != null ? rec.Tracks.IndexOf(c.Look) : -1; s.Move = c.Framing.Move; s.Together = c.Group != null; s.Named = c.Own != null ? c.Own.Name : "";
                if (c.Shot != null && (c.Camera == CameraKind.Impact || c.Camera == CameraKind.TV)) s.Unit = rec.Tracks.IndexOf(c.Shot.Weapon);
            }
            else Take(s);
            int at = picked >= 0 && picked < edit.Shots.Count ? picked + 1 : edit.Shots.Count; edit.Shots.Insert(at, s); Pick(at); Changed();
        }
        private void Changed() { dirty = true; rolled = -1; if (rolling && only < 0) roll = Mathf.Min(roll, edit.Length); }
        /// <summary>Shows one shot by itself, from its beginning.</summary>
        private void Pick(int i) { picked = i; playing = false; if (i >= 0 && i < edit.Shots.Count) Roll(edit.Start(i), i); trimming = 0; }

        private static string CameraName(EditShot s) => s.Camera == CameraKind.Mount ? s.Named != "" ? s.Named : "Custom" : s.Camera == CameraKind.Movie ? "Movie move" : s.Camera.ToString();
        private static string Exact(float t) => (int)t / 60 + ":" + (Mathf.Floor(t % 60f * 10f) / 10f).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);

        // ---- the panel ----

        private void DrawEditor()
        {
            if (!editing || edit == null) return;
            // On a wide and low screen the list gets shorter, so that everything else stays above the bar.
            var shot = picked >= 0 && picked < edit.Shots.Count ? edit.Shots[picked] : null; float top = 76f, free = viewH - 16f - barHigh - 8f - StripHigh - 8f - top; int rows = Mathf.Clamp((int)((free - 480f) / 34f), 2, 9);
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
            if (Button(Next(ref a, 80), "New")) { NewEdit(); return; }
            if (Button(Next(ref a, 90), "Open", editList)) { KeepEdit(true); ListEdits(); editList = !editList; editScroll = 0; return; }
            if (Button(Next(ref a, 90), "Rename")) { editNaming = editFocus = true; editName = edit.Name; }
            Write(new Rect(a + 4, y + 6, x + w - a - 4, 22), "Saves by itself", small, Skin.Muted); y += 44;

            float listHigh = rows * 34f; var area = new Rect(x, y, w, listHigh);
            if (editList) { if (OpenList(area, rows)) return; y += listHigh + 8; Write(new Rect(x, y, w, 40), "Only edits of this recording are listed. The others open from the list of recordings.", Skin.WrapSmall, Skin.Muted); return; }
            if (edit.Shots.Count == 0) Write(area, "Find a moment, choose a camera, then press Add shot.\nWith the director on, its whole shot is added.", Skin.WrapSmall, Skin.Muted);
            if (area.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { editScroll += Mathf.Sign(ev.delta.y); ev.Use(); }
            editScroll = Mathf.Clamp(editScroll, 0, Mathf.Max(0, edit.Shots.Count - rows)); int first = (int)editScroll;
            for (int i = first; i < Mathf.Min(edit.Shots.Count, first + rows); i++)
            {
                var s = edit.Shots[i]; var line = new Rect(x, y + (i - first) * 34f, w, 30); if (Press(line, "", i == picked ? Skin.Lit : Skin.Button)) { Pick(i); return; }
                var k = UnitOf(s.Unit); Write(new Rect(line.x + 10, line.y + 4, 26, 22), (i + 1).ToString(), text, Skin.Muted); Write(new Rect(line.x + 38, line.y + 4, 130, 22), CameraName(s), text, Color.white);
                Write(new Rect(line.x + 172, line.y + 4, 152, 22), s.Camera == CameraKind.Free ? "" : k != null ? k.Label : "", small, Skin.Muted); Write(new Rect(line.xMax - 84, line.y + 4, 74, 22), Exact(s.Length), right, Color.white);
            }
            y += listHigh + 6; a = x;
            if (Press(Next(ref a, 118, 34), "Add shot", Skin.Primary)) { AddShot(); return; }
            if (edit.Shots.Count > 0 && Button(Next(ref a, 118, 34), "Play all")) { Roll(0f); playing = true; return; }
            Write(new Rect(a + 4, y + 7, x + w - a - 4, 22), edit.Shots.Count + (edit.Shots.Count == 1 ? " shot, " : " shots, ") + Exact(edit.Length), right, Skin.Muted); y += 46;
            Fill(new Rect(x, y - 6, w, 1), Skin.Edge); if (shot == null) return;

            Caption(x, y, "Shot " + (picked + 1)); y += 22; a = x;
            if (Press(Next(ref a, 70), "Play", Skin.Primary)) { Roll(edit.Start(picked), picked); playing = true; return; }
            if (Button(Next(ref a, 50), "Up") && picked > 0) { edit.Shots.RemoveAt(picked); edit.Shots.Insert(--picked, shot); Changed(); Pick(picked); return; }
            if (Button(Next(ref a, 66), "Down") && picked < edit.Shots.Count - 1) { edit.Shots.RemoveAt(picked); edit.Shots.Insert(++picked, shot); Changed(); Pick(picked); return; }
            if (Button(Next(ref a, 66), "Copy")) { edit.Shots.Insert(picked + 1, shot.Copy()); Changed(); Pick(picked + 1); return; }
            if (Button(Next(ref a, 60), "Split")) { Split(shot); return; }
            if (Button(Next(ref a, 70), "Delete")) { edit.Shots.RemoveAt(picked); rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; Changed(); Pick(Mathf.Min(picked, edit.Shots.Count - 1)); return; }
            y += 42;

            Trim(new Rect(x, y, w, 26), shot); y += 34; a = x;
            if (Button(Next(ref a, 110), "Start here")) { SetEnds(shot, time, Mathf.Max(shot.To, time + 1f)); Ended(true); }
            Write(new Rect(a, y + 6, 76, 22), Exact(shot.From), text, Color.white); Write(new Rect(x + w - 116 - 78, y + 6, 72, 22), Exact(shot.To), right, Color.white);
            if (Button(new Rect(x + w - 110, y, 110, 32), "End here")) { SetEnds(shot, Mathf.Min(shot.From, time - 1f), time); Ended(false); } y += 42;

            Pace(x, ref y, w, "Speed at the start", shot, true); Pace(x, ref y, w, "Speed at the end", shot, false); y += 4; a = x;
            bool moves = shot.Camera == CameraKind.Free || shot.Camera == CameraKind.Mount;
            if (Button(Next(ref a, 200), "Use the camera I see") && !rolling) { float from = shot.From, to = shot.To; Take(shot); Changed(); Keepsake(shot, from, to); }
            if (moves && shot.Goal != null) { if (Button(Next(ref a, 206), "Stop moving")) { shot.Goal = null; Changed(); } }
            else if (moves && Button(Next(ref a, 206), "End at the view I see") && !rolling && rig.Kind == shot.Camera && See() is View goal) { shot.Goal = goal; Changed(); Keepsake(shot, shot.From, shot.To); }
            y += 38; Write(new Rect(x, y, w, 36), rolling ? "To change the camera, choose or move one below first. Free and custom cameras can move to a second view." : "You hold the camera. Take it over for this shot, or click the shot to go back.", Skin.WrapSmall, Skin.Muted);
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
            message = ""; var second = s.Copy(); float pace = s.PaceAt(time);
            if (s.Goal is View g && s.View is View v) { float u = 0f; for (float f = 0f; f < s.Length; f += 0.02f) if (s.Time(f) >= time) { u = f / s.Length; break; } var half = Core.View.Between(v, g, u); s.Goal = half; second.View = half; }
            s.To = time; s.PaceTo = pace; second.From = time; second.Pace = pace; edit.Shots.Insert(picked + 1, second); Changed(); Pick(picked + 1);
        }

        private void Pace(float x, ref float y, float w, string name, EditShot s, bool start)
        {
            Write(new Rect(x, y, 150, 24), name, text, Color.white); float now = start ? s.Pace : s.PaceTo, to = Mathf.Pow(2f, Slider(new Rect(x + 150, y, w - 150 - 62, 24), Mathf.Log(now, 2f), Mathf.Log(EditShot.Slowest, 2f), 2f, 0f));
            if (Mathf.Abs(to - now) > 0.004f * now)
            {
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
            if (ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition)) { trimming = Mathf.Abs(ev.mousePosition.x - a) <= Mathf.Abs(ev.mousePosition.x - b) ? 1 : 2; ev.Use(); }
            if (trimming == 0) return; if (!Input.GetMouseButton(0)) { trimming = 0; return; }
            float to = Mathf.Clamp(T(Mouse.x), trimFrom, trimTo); if (trimming == 1) { if (Mathf.Abs(to - s.From) < 0.02f) return; SetEnds(s, Mathf.Min(to, s.To - EditShot.Shortest), s.To); } else { if (Mathf.Abs(to - s.To) < 0.02f) return; SetEnds(s, s.From, to); }
            Ended(trimming == 1);
        }

        private bool OpenList(Rect area, int rows)
        {
            string mine = Edit.PrintOf(rec); var all = edits.Where(e => e.Edit != null && e.Edit.Print == mine).ToList(); if (all.Count == 0) Write(area, "No saved edits of this recording yet.", text, Skin.Muted);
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
            var r = new Rect(16, viewH - 16 - barHigh - 8 - StripHigh, W - 32, StripHigh); Panel(r); float whole = edit.Length, at = rolling ? roll : -1f; var ev = Event.current;
            var play = new Rect(r.x + 12, r.y + 10, 64, 36); bool runs = rolling && only < 0 && playing; if (Press(play, "", Skin.Primary)) { if (runs) playing = false; else { if (!rolling || only >= 0 || roll >= whole - 0.05f) Roll(0f); playing = true; } } Sign(play, runs ? "pause" : "play", 20, Skin.Well);
            Write(new Rect(r.x + 88, r.y + 17, 170, 24), (at >= 0f ? Exact(at) : "Film") + " / " + Exact(whole), text, Color.white);
            var line = new Rect(r.x + 236, r.y + 9, r.width - 236 - 14, r.height - 18); Shape(line, Skin.Inset); float x = line.x + 3, wide = line.width - 6;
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
