using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>What opens above the bar of the editor: cameras, movement, speed, the moments of the recording, and the file. And what they do.</summary>
    internal sealed partial class Theater
    {
        // ---- the two things one can watch ----

        /// <summary>Keeps whatever the player is in the middle of. Nothing has to be confirmed.</summary>
        private void Settle() { if (seeking == 1) KeepView(); else if (seeking == 2) KeepMove(false); }
        private void ToRecording() { Settle(); sheet = Sheet.None; if (!rolling) return; Leaves(); message = ""; }
        private void ToFilm() { bool took = taking != null; StopTaking(); if (took && InFilm) return; sheet = Sheet.None; if (edit.Shots.Count == 0) { Tip("Your film is still empty. Record a shot first."); return; } Pick(Mathf.Clamp(picked, 0, edit.Shots.Count - 1)); }
        private void Open(Sheet what)
        {
            if (sheet == what) { Settle(); sheet = Sheet.None; return; }
            Settle(); playing = false; sheet = what; paceHeld = -1; if (what == Sheet.Film) { ListEdits(); editScroll = 0f; editHelp = false; } if (what == Sheet.Move && Chosen?.Goal != null) Track(); if (what == Sheet.Camera) AskCameras();
        }

        private void DeleteShot()
        {
            if (seeking > 0) Back(); if (Chosen == null) return; Before(); Tip("Shot " + (picked + 1) + " is deleted. Undo brings it back."); edit.Shots.RemoveAt(picked); rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; sheet = Sheet.None; Changed(); Pick(Mathf.Min(picked, edit.Shots.Count - 1));
        }

        // ---- recording a shot ----

        private EditShot taking; private int takingAt; private float takingWas; private string takingSign = ""; private int tookShots;
        private string SignNow() => (director ? "d" + cutNow + "," + round : "") + rig.Kind + "," + (rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1) + "," + (rig.Kind == CameraKind.Mount && mountNow != null ? mountNow.Name : "") + "," + (rig.Strike != null) + "," + (LookedAt != null ? rec.Tracks.IndexOf(LookedAt) : -1);
        private void StartTaking()
        {
            if (taking != null || !Film) return; ToRecording(); if (time >= rec.Duration - 0.5f) { Tip("This is the end of the recording. Move to an earlier moment first."); return; }
            message = ""; reverse = false; playing = true; takingAt = picked >= 0 && picked < edit.Shots.Count ? picked + 1 : edit.Shots.Count; tookShots = 0; Before(); NextTaking();
        }
        private void NextTaking() { taking = Now(); taking.From = taking.To = time; takingWas = time; takingSign = SignNow(); Snap(taking); }
        private void EndTaking(float at)
        {
            var s = taking; taking = null; if (s == null) return; s.To = Mathf.Min(rec.Duration, at); if (s.To - s.From < 0.5f) return;
            if (s.Camera == CameraKind.Free && rig.Kind == CameraKind.Free && s.View is View a && See() is View b && (Vec3.Distance(a.At, b.At) > 1f || Quat.AngleDegrees(a.Turn, b.Turn) > 1f || Mathf.Abs(a.Lens - b.Lens) > 1f)) { s.Goal = b; s.Follow = Core.Follow.Off; s.TrackFrom = s.From; s.TrackTo = s.To; }
            // How the player had turned the camera in the end is how it was wanted.
            if (s.Camera != CameraKind.Free && s.Camera != CameraKind.Mount && s.Camera == rig.Kind && !director) (s.Yaw, s.Pitch, s.Zoom) = rig.Viewed;
            s.PlanFrom = s.From; s.PlanTo = s.To; takingAt = Mathf.Clamp(takingAt, 0, edit.Shots.Count); edit.Shots.Insert(takingAt, s); takingAt++; tookShots++; dirty = true;
        }
        private void StopTaking()
        {
            if (taking == null) return; playing = false; EndTaking(time); if (tookShots == 0) { Tip("That was too short for a shot. Let it run for a moment."); return; }
            // The picture stays on the last moment of it, so that the next shot can go on from there.
            picked = takingAt - 1; Changed(); Pick(picked, 1f); Tip(tookShots == 1 ? "Shot " + takingAt + " is in your film." : tookShots + " shots are in your film."); if (undo.Count > 0) redo.Clear();
        }
        /// <summary>Every frame while a shot is recorded. Another camera, another aircraft or a jump in time ends one shot and begins the next.</summary>
        private void Take()
        {
            if (taking == null) return; if (rolling || !editing || !Film) { EndTaking(takingWas); return; } if (reverse) { reverse = false; }
            bool jumped = time < takingWas - 0.01f || time > takingWas + Mathf.Max(0.6f, speeds[speed] * 0.3f);
            if (jumped) { EndTaking(takingWas); NextTaking(); } else if (SignNow() != takingSign) { EndTaking(time); NextTaking(); }
            takingWas = time; if (time >= rec.Duration - 0.01f) StopTaking();
        }

        /// <summary>What is on the screen now, as a shot. With the director in charge it is the shot of the director.</summary>
        private EditShot Now()
        {
            var s = new EditShot { From = time, To = time + 1f };
            if (!director || cutNow < 0 || cutNow >= cuts.Count) { Take(s); return s; }
            var c = again != null ? angles[round - 1] : Swapped(cuts[cutNow]); s.From = c.Start; s.To = Mathf.Max(c.Start + 1f, c.End); Take(s); Fill(s, c); return s;
        }
        private void Fill(EditShot s, Cut c)
        {
            s.Live = false; s.Angle = new Core.Angle { Every = Settings.DynamicShots.Value ? 0f : Settings.ShotLength.Value }; s.Camera = c.Camera; s.Unit = rec.Tracks.IndexOf(c.Subject); s.Look = c.Look != null ? rec.Tracks.IndexOf(c.Look) : -1; s.Together = c.Group != null; s.Named = c.Own != null ? c.Own.Name : "";
            if (c.Shot != null && (c.Camera == CameraKind.Impact || c.Camera == CameraKind.TV)) s.Unit = rec.Tracks.IndexOf(c.Shot.Weapon);
        }
        /// <summary>A shot out of a plan, without having to show it first.</summary>
        private EditShot Of(Cut c)
        {
            var s = new EditShot { From = c.Start, To = Mathf.Max(c.Start + 1f, c.End), PlanFrom = c.Start, PlanTo = Mathf.Max(c.Start + 1f, c.End), Yaw = c.Framing.Turn, Pitch = c.Framing.Rise, Zoom = 1f + c.Framing.Further }; Fill(s, c);
            if (c.Own != null) { s.View = new View { At = c.Own.At, Turn = c.Own.Turn, Lens = c.Own.Lens }; s.Yaw = s.Pitch = 0f; s.Zoom = 1f; } return s;
        }

        // ---- another camera for a shot ----

        /// <summary>One press, and the shot is seen from there. Undo brings the old camera back.</summary>
        private void SetCamera(CameraKind kind)
        {
            var s = Chosen; if (s == null) return; Settle(); s = Chosen; sheet = Sheet.None; float at = rolling && rolled == picked ? roll : edit.Start(picked);
            if (kind == CameraKind.Free || kind == CameraKind.Mount)
            {
                // These two have to be flown to their place. The film waits where it is.
                Roll(at, picked); Hands(); if (kind == CameraKind.Free) { rig.StartFree(); mountsShut = true; } else { mountsShut = false; UseMount(mountNow ?? OwnCameras.FirstOrDefault()); } seeking = 1; backTo = at; backOnly = picked; keepAt = float.NaN; message = ""; return;
            }
            var k = UnitOf(s.Unit) ?? rig.Subject; if (kind == s.Camera && s.Yaw == 0f && s.Pitch == 0f && s.Zoom == 1f) return;
            Before(); if (k != null && k.Kind == UnitKind.Missile && (kind == CameraKind.Cockpit || kind == CameraKind.Canopy || kind == CameraKind.Wing || kind == CameraKind.Front) && k.Owner >= 0) k = UnitOf(k.Owner) ?? k;
            s.Camera = kind; if (k != null) s.Unit = rec.Tracks.IndexOf(k); s.View = s.Goal = null; s.Follow = Core.Follow.Off; s.Named = ""; s.Yaw = s.Pitch = 0f; s.Zoom = 1f; s.Together = false; if (kind == CameraKind.Pair) { if (s.Look < 0 || s.Look == s.Unit) s.Look = Mate(k, (s.From + s.To) / 2f) is Track mate ? rec.Tracks.IndexOf(mate) : -1; } else if (kind != CameraKind.Chase) s.Look = -1; s.Live = !(k != null && k.Kind == UnitKind.Missile && kind == CameraKind.TV); s.Angle = s.Live ? AngleFor(kind, s.From, s.To) : default; Changed(); Roll(at, picked); Tip("Shot " + (picked + 1) + " is seen by the " + kind + " camera now.");
        }

        private float keepAt = float.NaN; private Vector3 heldPlace; private Quaternion heldTurn; private float heldLens;
        /// <summary>Every frame while the player holds the camera of a shot. Cameras that follow something are kept as soon as the hand lets go.</summary>
        private void WatchHands()
        {
            if (!editing || edit == null) return;
            if (rolling && !playing && taking == null && dragging && Chosen != null && seeking == 0 && ends == 0 && !photographing)
            {
                var s = Chosen; float at = roll; if (s.Goal != null) { sheet = Sheet.Move; Track(); return; }
                if (rig.Strike != null) return; Roll(at, picked); var (yaw, pitch, zoom) = (s.Yaw, s.Pitch, s.Zoom); Hands(); seeking = 1; backTo = at; backOnly = picked; rig.View(yaw, pitch, zoom); keepAt = float.NaN; mountsShut = true; return;
            }
            if (seeking != 1 || rig.Kind == CameraKind.Free || rig.Kind == CameraKind.Mount) { keepAt = float.NaN; return; }
            if (director) { seeking = 0; return; } if (dragging || Input.GetMouseButton(0) || float.IsNaN(keepAt)) { keepAt = Pulse.Now + 0.5f; return; } if (Pulse.Now > keepAt) KeepView();
        }
        private void KeepView()
        {
            seeking = 0; keepAt = float.NaN; var s = Chosen; if (s == null || rolling) return; Before(); float from = s.From, to = s.To, at = backTo; int look = s.Look; var was = s.Camera; bool together = s.Together; Take(s); s.From = from; s.To = to; s.PlanFrom = from; s.PlanTo = to; if (s.Camera == was) { s.Look = look; s.Together = together; }
            Changed(); playing = false; Roll(at, picked);
        }

        // ---- Track Following ----

        // ---- places on the way ----

        private EditShot.Stop? OnWay => draft != null && side >= 2 && side - 2 < draft.Stops.Length ? draft.Stops[side - 2] : (EditShot.Stop?)null;
        /// <summary>Whatever the player holds is kept, and the camera goes to one of the places on the way.</summary>
        private void AtStop(int i) { side = 2 + i; var s = draft.Stops[i]; rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; time = draft.Time(s.U * draft.Length); jumpedAt = Pulse.Now; Stand(draft.Seen(s.U * draft.Length, UnitOf)); }
        /// <summary>A new place in the middle of the longest stretch. Until it is flown somewhere else, it lies where the camera passes anyway.</summary>
        private void AddStop()
        {
            if (!GrabSide()) return; if (draft.Stops.Length >= 20) { Tip("Twenty points are the most."); return; } if (draft.Goal == null) return; var u = new List<float> { 0f }; u.AddRange(draft.Stops.Select(q => q.U)); u.Add(1f); int at = 0; for (int i = 1; i + 1 < u.Count; i++) if (u[i + 1] - u[i] > u[at + 1] - u[at] - 0.001f) at = i;
            float mid = (u[at] + u[at + 1]) / 2f; var all = draft.Stops.ToList(); all.Insert(at, new EditShot.Stop { U = mid, T = draft.Time(mid * draft.Length), View = draft.Seen(mid * draft.Length, UnitOf) }); draft.Stops = all.ToArray(); AtStop(at);
        }
        private void DropStop() { int i = side - 2; draft.Stops = draft.Stops.Where((q, n) => n != i).ToArray(); if (draft.Stops.Length > 0) AtStop(Mathf.Min(i, draft.Stops.Length - 1)); else AtEnd(true); }
        /// <summary>The camera reaches a place earlier or later. Its place beside the unit stays the same.</summary>
        private void MoveStop(float u)
        {
            int i = side - 2; if (!GrabSide()) return; var all = draft.Stops.ToArray(); float low = i > 0 ? all[i - 1].U : 0f, high = i + 1 < all.Length ? all[i + 1].U : 1f; var s = all[i]; float t = draft.Time((u = Mathf.Clamp(u, low + 0.02f, high - 0.02f)) * draft.Length); if (Mathf.Abs(u - s.U) < 0.001f) return;
            s.View = Following.Same(s.View, draft.Follow, UnitOf(draft.Tracked), s.T, t); s.U = u; s.T = t; all[i] = s; draft.Stops = all; AtStop(i);
        }
        private void DrawStops(Rect r)
        {
            Write(new Rect(r.x, r.y + 6f, 124f, 24f), "On the way", text, Color.white); float x = r.x + 100f; for (int i = 0; i < draft.Stops.Length; i++) { if (x > r.x + 330f) { break; } int first = Mathf.Max(0, Mathf.Min(side - 4, draft.Stops.Length - 7)), k = i + first; if (k >= draft.Stops.Length) break; if (Press(Spot("Stop " + (k + 1), new Rect(x, r.y, 30f, 34f)), (k + 1).ToString(), side == 2 + k ? Skin.Lit : Skin.Button) && side != 2 + k) { if (GrabSide()) { SnapSide(side); AtStop(k); } return; } x += 34f; }
            if (Button(Spot("Add a point", new Rect(x, r.y, 116f, 34f)), "Add a point")) { AddStop(); return; } x += 124f; if (!(OnWay is EditShot.Stop now)) return;
            if (Button(Spot("Remove point", new Rect(x, r.y, 86f, 34f)), "Remove")) { DropStop(); return; } x += 96f; float to = Slider(new Rect(x, r.y + 6f, r.xMax - x - 58f, 22f), now.U, 0.02f, 0.98f, now.U); Write(new Rect(r.xMax - 54f, r.y + 6f, 54f, 24f), Exact(now.U * draft.Length), right, Skin.Muted); if (Mathf.Abs(to - now.U) > 0.004f) MoveStop(to);
        }

        private EditShot draft; private int side = 1; private readonly List<int> ways = new List<int>(); private static readonly string[] trackNames = { "Fly along", "Turn with it", "Sweep the scene" }; private static readonly Core.Follow[] trackModes = { Core.Follow.Along, Core.Follow.Turn, Core.Follow.Off };

        /// <summary>Puts the player at the end of the shot, where the camera would be if it simply stayed with the unit.</summary>
        private void Track()
        {
            if (Chosen == null) return; var s = edit.Shots[picked]; playing = false; Roll(edit.Start(picked), picked); draft = s.Copy();
            if (s.Camera != CameraKind.Free && s.Camera != CameraKind.Mount)
            {
                // Any other camera becomes a free one, right where it is at the start of the shot.
                rig.Place(time, GameBridge.Origin, Film); var q = rig.Rotation; draft.Camera = CameraKind.Free; draft.View = new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; draft.Yaw = draft.Pitch = 0f; draft.Zoom = 1f; draft.Together = false; draft.Goal = null;
            }
            if (draft.Goal == null) { Nearby(); draft.TrackFrom = draft.From; draft.Tracked = ways.Count > 0 ? ways[0] : -1; draft.Follow = draft.Camera == CameraKind.Free && draft.Tracked >= 0 && Moves(UnitOf(draft.Tracked)) ? Core.Follow.Along : Core.Follow.Off; }
            else Nearby();
            seeking = 2; side = 1; mountsShut = true; backOnly = picked; backTo = edit.Start(picked); AtEnd(draft.Goal != null); AskStart();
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

        private void Stand(View v) { if (draft.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens); else { rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); rig.StartFree(true); } stoodAt = v; }
        private View stoodAt;
        /// <summary>The camera at the end of the shot, in the hands of the player.</summary>
        private void AtEnd(bool keep)
        {
            side = 1; rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; time = draft.To; jumpedAt = Pulse.Now; Stand(keep ? draft.Seen(draft.Length, UnitOf) : Following.Same(draft.View ?? default, draft.Follow, UnitOf(draft.Tracked), draft.TrackFrom, draft.To));
        }
        private void AtBeginning() { side = 0; rolling = playing = false; rig.ShotFrom = rig.ShotTo = float.NaN; time = draft.From; jumpedAt = Pulse.Now; Stand(draft.Goal != null ? draft.Seen(0f, UnitOf) : draft.View ?? default); }

        /// <summary>Whether the camera is somewhere else than where it was put.</summary>
        private bool Moved2(View v) => Vec3.Distance(v.At, stoodAt.At) > 0.05f || Quat.AngleDegrees(v.Turn, stoodAt.Turn) > 0.1f || Mathf.Abs(v.Lens - stoodAt.Lens) > 0.1f;
        /// <summary>What the player sees now becomes this end of the shot.</summary>
        private bool GrabSide()
        {
            bool mount = draft.Camera == CameraKind.Mount; if (mount && rig.Kind != CameraKind.Mount) { Tip("This shot begins on the aircraft, so it has to end there."); return false; }
            if (!mount && rig.Kind != CameraKind.Free && side == 1)
            {
                // The player took another camera to look for the end, like Chase turned to the other side. What it shows is the end, and the unit it follows is the one to stay with.
                int on = rig.Subject != null ? rec.Tracks.IndexOf(rig.Subject) : -1; if (rig.Kind != CameraKind.TV && on >= 0 && draft.Follow != Core.Follow.Turn) { draft.Tracked = on; if (Moves(UnitOf(on))) draft.Follow = Core.Follow.Along; }
            }
            var q = rig.Rotation; var v = mount ? See() ?? stoodAt : new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; if (mount) draft.Follow = Core.Follow.Off;
            if (side == 1) { draft.Goal = v; draft.TrackTo = draft.To; }
            else if (OnWay is EditShot.Stop on2) { if (Moved2(v)) { var all = draft.Stops.ToArray(); on2.View = v; on2.T = time; all[side - 2] = on2; draft.Stops = all; stoodAt = v; } }
            else if (Moved2(v)) { if (draft.Goal == null) { draft.Goal = Following.Same(draft.View ?? default, draft.Follow, UnitOf(draft.Tracked), draft.TrackFrom, draft.To); draft.TrackTo = draft.To; } draft.View = v; draft.TrackFrom = draft.From; }
            return true;
        }
        private void EndHere(bool mount) => KeepMove(true);
        /// <summary>Takes the movement over into the shot.</summary>
        private void KeepMove(bool show)
        {
            if (seeking != 2 || draft == null || Chosen == null) { seeking = 0; draft = null; return; } if (!GrabSide()) { if (!show) Back(); return; }
            bool still = draft.View is View first && draft.Goal is View end && draft.Follow == Core.Follow.Off && draft.Stops.Length == 0 && Same(first, end); if (still && edit.Shots[picked].Goal == null) { Back(); sheet = Sheet.None; if (show) Tip("The camera ends where it starts. Fly it to another place at the end of the shot."); return; }
            Before(); edit.Shots[picked] = draft; draft = null; seeking = 0; sheet = Sheet.None; Changed(); Pick(picked); if (show) { playing = true; Tip("This is how shot " + (picked + 1) + " looks now."); }
        }
        private void TakeOut() { var s = edit.Shots[picked]; if (s.Goal == null) { Back(); return; } Before(); s.Goal = null; s.Follow = Core.Follow.Off; seeking = 0; draft = null; Changed(); Pick(picked); Tip("The camera stays at its first place now."); }

        // ---- the sheets ----

        private void DrawSheet(Rect dock)
        {
            if (sheet >= Sheet.Camera && sheet <= Sheet.Speed && (Chosen == null || !InFilm)) { sheet = Sheet.None; return; }
            if (sheet == Sheet.Move && seeking != 2 && draft == null && playing) { sheet = Sheet.None; return; }
            float w = sheet == Sheet.Camera ? 1612f : sheet == Sheet.Angle ? 760f : sheet == Sheet.Move ? 780f : sheet == Sheet.Speed ? 780f : sheet == Sheet.Moments ? 720f : 520f, h = sheet == Sheet.Camera ? 188f : sheet == Sheet.Angle ? Chosen.Live ? 142f : 206f : sheet == Sheet.Move ? draft == null ? 104f : 334f : sheet == Sheet.Speed ? 284f : sheet == Sheet.Moments ? 64f + 38f * Mathf.Clamp(Big().Count, 1, 8) : editHelp ? 330f : 400f;
            string from = sheet == Sheet.Move ? "Movement" : sheet.ToString(); float at = Spots.TryGetValue(from, out var b) ? b.x : dock.x; var r = new Rect(Mathf.Clamp(at, dock.x, dock.xMax - w - 56f), dock.y - 8f - h, w, h); sheetHigh = h + 8f; Panel(r, true); r = new Rect(r.x + 16f, r.y + 14f, r.width - 32f, r.height - 28f);
            switch (sheet) { case Sheet.Camera: SheetCamera(r); break; case Sheet.Angle: SheetAngle(r); break; case Sheet.Move: SheetMove(r); break; case Sheet.Speed: SheetSpeed(r); break; case Sheet.Moments: SheetMoments(r); break; case Sheet.Film: SheetFilm(r); break; }
        }
        private void Head(Rect r, string s, string more) { Write(new Rect(r.x, r.y - 2f, r.width - 40f, 26f), s, title, Color.white); float a = title.CalcSize(new GUIContent(s)).x + 18f; Write(new Rect(r.x + a, r.y + 2f, r.width - a, 22f), more, small, Skin.Muted); }

        private static readonly string[] cameraHints = { "Behind it, or around it", "From its nose", "Flies past you", "Fly it yourself", "Beside it", "From ahead", "What the pilot sees", "From the ground", "Over the shoulder", "Two in one picture", "Fixed to the aircraft" };
        private void SheetCamera(Rect r)
        {
            Head(r, "Camera of shot " + (picked + 1), "One press takes it. Undo brings the old one back. You can also turn it by hand with the right mouse button."); float w = (r.width - (cameras.Length - 1) * 8f) / cameras.Length, y = r.y + 34f; var s = Chosen;
            for (int i = 0; i < cameras.Length; i++)
            {
                var box = Spot("Camera " + cameraNames[i], new Rect(r.x + i * (w + 8f), y, w, 126f)); bool lit = s.Camera == cameras[i]; if (Press(box, "", lit ? Skin.Lit : Skin.Button)) { SetCamera(cameras[i]); return; }
                var pic = new Rect(box.x + 4f, box.y + 4f, w - 8f, 78f); if (Views.TryGetValue(cameras[i], out var p) && p != null) Print(pic, p, 1f); else { Fill(pic, Skin.Well); Sign(pic, cameras[i] == CameraKind.Free ? "move" : "camera", 28, Skin.Muted); }
                Write(new Rect(box.x + 8f, box.y + 84f, w - 12f, 22f), cameraNames[i], text, lit ? Skin.Lit.normal.textColor : Color.white); Write(new Rect(box.x + 8f, box.y + 104f, w - 10f, 20f), cameraHints[i], small, Skin.Muted);
            }
        }

        /// <summary>One place for the whole shot, or a new one every few seconds.</summary>
        private void SheetAngle(Rect r)
        {
            var s = Chosen; bool tv = s.Camera == CameraKind.TV; Head(r, "Angle of shot " + (picked + 1), !Stands(s) ? "This camera always stays with its aircraft, so it holds its angle." : tv ? "The TV crew can stay at one place, or move when the view gets better elsewhere." : "Flyby stands still while the aircraft passes. Hold keeps it at that one place."); float y = r.y + 34f, x = r.x;
            bool One(string name, bool lit) { float w = text.CalcSize(new GUIContent(Loud(name))).x + 28f; var b = Spot("Angle " + name, new Rect(x, y, w, 36f)); x += w + 7f; return Press(b, Loud(name), lit ? Skin.Lit : Skin.Button); }
            void Set(Core.Angle a) { Before(); float at = rolling && rolled == picked ? roll : edit.Start(picked); s.Live = true; s.Angle = a; Changed(); Roll(at, picked); }
            var now = s.Angle; int chase = s.Live ? now.Chase : (int)ChaseStyle.Level;
            if (Stands(s))
            {
                if (One("Hold", s.Live && now.Stays && !(tv && now.Ride))) { Set(!s.Live ? AngleFor(s.Camera, s.From, s.To) : tv ? new Core.Angle { Since = s.From, Chase = chase } : now.Stay(Mathf.Clamp(time, s.From, s.To))); return; }
                if (tv)
                {
                    if (One("Crew moves", s.Live && !now.Stays && !now.Ride)) { var a = Core.Angle.Old(UnitOf(s.Unit), false, chase); Set(a); return; }
                    if (One("Ride missiles", s.Live && now.Ride)) { Set(Core.Angle.Old(UnitOf(s.Unit), true, chase)); return; }
                }
                else
                {
                    float every = now.Stays || !s.Live ? Settings.ShotLength.Value : now.Every; if (One("New angle every", s.Live && !now.Stays)) { Set(new Core.Angle { Every = every, Since = s.From, Side = now.Side, Chase = chase }); return; }
                    if (s.Live && !now.Stays) { if (One("-", false) && every > 3f) { now.Every = Mathf.Max(3f, Mathf.Round(every) - 1f); Set(now); return; } Write(new Rect(x, y + 7f, 52f, 24f), every.ToString("0") + " s", Skin.Middle, Color.white); x += 58f; if (One("+", false) && every < 60f) { now.Every = Mathf.Round(every) + 1f; Set(now); return; } }
                    if (s.Live && One("Other side", false)) { now.Side++; Set(now); return; }
                }
            }
            else { Write(new Rect(r.x, y + 7f, r.width, 24f), "Use Camera to choose Flyby or TV, or Movement to let it travel.", text, Skin.Muted); }
            y += 48f; x = r.x; if (s.Live) { Write(new Rect(r.x, y, r.width, 22f), "It plays exactly as you recorded it, until you change something here.", small, Skin.Muted); return; }
            Write(new Rect(r.x, y, r.width, 40f), "This shot was planned by the director, or made before version 0.16, when a recorded shot was planned anew. If you recorded it by hand, this brings back what you saw:", Skin.WrapSmall, Skin.Muted); y += 46f;
            if (One("As I recorded it", false)) { Set(Core.Angle.Old(UnitOf(s.Unit), tv && RidesIn(s), (int)Settings.Chase.Value)); Tip(tv ? "If the TV camera did not follow the missiles then, press Hold or Crew moves." : "This is what the camera did while you recorded."); return; }
            if (One("The same for all shots", false)) { Before(); foreach (var o in edit.Shots) if (!o.Live && o.Camera != CameraKind.Impact) { o.Live = true; o.Angle = Core.Angle.Old(UnitOf(o.Unit), o.Camera == CameraKind.TV && RidesIn(o), (int)Settings.Chase.Value); } Changed(); Pick(picked); return; }
        }
        /// <summary>Whether the unit of a shot fires something in it that the crew could follow.</summary>
        private bool RidesIn(EditShot s) { var k = UnitOf(s.Unit); return k != null && k.Kind != UnitKind.Missile && analysis.Shots.Any(q => q.Shooter == k && q.Launch > s.From - 4f && q.Launch < s.To); }

        private void SheetMove(Rect r)
        {
            var shot = Chosen; bool mount = shot.Camera == CameraKind.Mount; Head(r, "Camera movement of shot " + (picked + 1), draft != null ? "" : mount ? "The camera can go from one place on the aircraft to another during the shot." : "The camera can travel during the shot. Choose how, then show it where to end."); float y = r.y + 34f;
            var names = mount ? new[] { "None", "Move on the aircraft" } : new[] { "None", trackNames[0], trackNames[1], trackNames[2] }; int now = draft == null ? 0 : mount ? 1 : 1 + Array.IndexOf(trackModes, draft.Follow), pick = Tabs(new Rect(r.x, y, r.width, 36f), now, names); for (int i = 0; i < names.Length; i++) Spots["Move " + names[i]] = new Rect(r.x + 3f + i * (r.width - 6f) / names.Length, y, (r.width - 6f) / names.Length, 36f);
            if (pick != now)
            {
                if (pick == 0) { TakeOut(); return; } if (draft == null) { Track(); if (draft == null) return; }
                if (!mount) { var mode = trackModes[pick - 1]; if (mode != Core.Follow.Off && draft.Tracked < 0) { Tip("There is no unit in the picture at the start of the shot, so the camera has nothing to stay with."); if (draft.Goal == null) draft.Follow = Core.Follow.Off; return; } if (draft.Follow != mode) { draft.Follow = mode; draft.Goal = null; AtEnd(false); } }
                return;
            }
            if (draft == null) return; y += 46f; const float wide = 236f, high = 132f;
            bool Card(int which, float x, string name)
            {
                var box = Spot(name, new Rect(x, y, wide, high + 30f)); bool lit = side == which; bool hit = Press(box, "", lit ? Skin.Lit : Skin.Button); var pic = new Rect(box.x + 4f, box.y + 4f, wide - 8f, high); if (Sides[which] != null) Print(pic, Sides[which], 1f); else Fill(pic, Skin.Well);
                Write(new Rect(box.x + 10f, box.y + high + 5f, wide - 20f, 22f), name, text, Color.white); if (lit) Write(new Rect(box.x + 10f, box.y + high + 6f, wide - 22f, 20f), "you are here", Skin.SmallRight, Skin.Accent); return hit && !lit;
            }
            if (Card(0, r.x, "Start of the shot")) { SnapSide(1); if (GrabSide()) AtBeginning(); return; } if (Card(1, r.xMax - wide, "End of the shot")) { SnapSide(0); if (GrabSide()) AtEnd(draft.Goal != null); return; }
            float cx = r.x + wide + 12f, cw = r.width - 2f * wide - 24f; Sign(new Rect(cx, y + 4f, cw, 40f), "move", 34, accent);
            if (draft.Follow != Core.Follow.Off && !mount)
            {
                Write(new Rect(cx, y + 46f, cw, 20f), "stays with", Skin.SmallMiddle, Skin.Muted); int at = ways.IndexOf(draft.Tracked); if (Button(Spot("Other unit", new Rect(cx, y + 68f, cw, 34f)), Short(UnitOf(draft.Tracked)?.Label ?? "nothing", 24)) && ways.Count > 1) { draft.Tracked = ways[(at + 1) % ways.Count]; draft.Goal = null; AtEnd(false); return; }
                Write(new Rect(cx, y + 104f, cw, 20f), ways.Count > 1 ? "press for another unit" : "", Skin.SmallMiddle, Skin.Muted);
            }
            else Write(new Rect(cx + 4f, y + 50f, cw - 8f, 60f), mount ? "The camera moves on the aircraft from one place to the other." : draft.Stops.Length > 0 ? "The camera swings through all the points below on its way." : "The camera goes from its first place to the second.", Skin.WrapSmall, Skin.Muted);
            float half = (cw - 8f) / 2f; if (Press(Spot("Show it", new Rect(cx, y + high - 4f, half, 34f)), "Show it", Skin.Primary)) { KeepMove(true); return; } if (Button(Spot("Cancel", new Rect(cx + half + 8f, y + high - 4f, half, 34f)), "Cancel")) { sheet = Sheet.None; Back(); return; }
            DrawStops(new Rect(r.x, y + high + 38f, r.width, 34f)); if (draft == null || seeking != 2) return;
            Write(new Rect(r.x, y + high + 78f, r.width, 22f), side >= 2 ? "Fly the camera to where it should pass, turn, roll and zoom it. It is kept by itself. The slider says when it gets there." : side == 1 ? "Fly the camera to where the shot should end. It is kept by itself." : "Fly the camera to where the shot should begin. It is kept by itself.", small, Color.white);
        }

        private int paceHeld = -1;
        /// <summary>The hit that this shot shows, if there is one.</summary>
        private Blow HitIn(EditShot s) { if (hits == null || hitsOf != analysis) { hitsOf = analysis; hits = Blow.All(analysis); slowed = null; } var k = UnitOf(s.Unit); return hits.Where(h => h.T > s.From + 0.1f && h.T < s.To - 0.1f).OrderBy(h => k != null && (h.Of == k || h.Shot != null && (h.Shot.Weapon == k || h.Shot.Shooter == k)) ? 0 : 1).ThenBy(h => h.Of.IsFlyer ? 0 : 1).FirstOrDefault(); }
        private void SheetSpeed(Rect r)
        {
            var s = Chosen; var hit = HitIn(s); Head(r, "Speed of shot " + (picked + 1), "Press one, or drag the points. A press on the line adds a point, the right mouse button removes it."); float y = r.y + 34f, x = r.x;
            void Set(float a, float b) { Pacing(() => { s.Points = new (float, float)[0]; s.Pace = a; s.PaceTo = b; }); }
            bool One(string name, bool lit, bool off = false) { float w = text.CalcSize(new GUIContent(Loud(name))).x + 26f; var b = Spot("Speed " + name, new Rect(x, y, w, 34f)); x += w + 6f; bool on = Press(b, "", lit ? Skin.Lit : Skin.Button); Write(new Rect(b.x, b.y, w, 33f), Loud(name), Skin.Middle, off ? Skin.Muted : lit ? Skin.Lit.normal.textColor : Color.white); return on; }
            bool even = s.Points.Length == 0;
            if (One("Normal", even && s.Pace == 1f && s.PaceTo == 1f)) Set(1f, 1f); if (One("Slow", even && s.Pace == 0.3f && s.PaceTo == 0.3f)) Set(0.3f, 0.3f); if (One("Fast", even && s.Pace == 2f && s.PaceTo == 2f)) Set(2f, 2f);
            if (One("Slows down", even && s.PaceTo < s.Pace)) Set(1f, 0.3f); if (One("Speeds up", even && s.PaceTo > s.Pace)) Set(0.3f, 1f);
            if (One("Slow at the hit", s.Points.Length == 4, hit == null)) { if (hit == null) Tip("Nobody is hit in this shot."); else Pacing(() => s.SlowAround(hit.T)); }
            Write(new Rect(x + 4f, y + 7f, r.xMax - x - 4f, 22f), Exact(s.Length), right, Skin.Muted); y += 44f;
            // The curve: time in the recording from left to right, speed from bottom to top.
            var box = new Rect(r.x, y, r.width, r.yMax - y); Shape(box, Skin.Inset); var g = new Rect(box.x + 54f, box.y + 16f, box.width - 78f, box.height - 32f); float low = Mathf.Log(EditShot.Slowest, 2f), topmost = Mathf.Log(EditShot.Fastest, 2f);
            float X(float t) => g.x + g.width * Mathf.InverseLerp(s.From, s.To, t); float Y(float p) => g.yMax - g.height * Mathf.InverseLerp(low, topmost, Mathf.Log(p, 2f));
            foreach (float p in new[] { 0.3f, 1f, 2f }) { Fill(new Rect(g.x, Y(p), g.width, 1f), Skin.Edge); Write(new Rect(box.x + 6f, Y(p) - 10f, 42f, 20f), p.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x", Skin.SmallRight, Skin.Muted); }
            if (hit != null) { for (float d = g.y; d < g.yMax; d += 9f) Fill(new Rect(X(hit.T), d, 2f, 5f), Skin.Red); Write(new Rect(X(hit.T) + 6f, box.y + 2f, 60f, 18f), "hit", small, Skin.Red); }
            if (Painting) { float was = Y(s.PaceAt(s.From)); for (float px = 0; px < g.width; px += 2f) { float v = Y(s.PaceAt(Mathf.Lerp(s.From, s.To, px / g.width))); Fill(new Rect(g.x + px, Mathf.Min(was, v) - 1.5f, 2f, Mathf.Abs(v - was) + 3f), Skin.Accent); was = v; } if (rolling && rolled == picked) Fill(new Rect(X(time) - 1f, g.y - 8f, 2f, g.height + 16f), Needle); }
            var dots = new List<Vector2> { new Vector2(g.x, Y(s.Pace)) }; foreach (var p in s.Points) dots.Add(new Vector2(X(p.T), Y(p.Pace))); dots.Add(new Vector2(g.xMax, Y(s.PaceTo)));
            for (int i = 0; i < dots.Count; i++) { bool shown = i == 0 || i == dots.Count - 1 || s.Points[i - 1].T > s.From && s.Points[i - 1].T < s.To; if (shown) { Shape(new Rect(dots[i].x - 9f, dots[i].y - 9f, 18f, 18f), Skin.Knob); Spots["Point " + i] = new Rect(dots[i].x - 9f, dots[i].y - 9f, 18f, 18f); } }
            var ev = Event.current; if (ev.type == EventType.MouseDown && box.Contains(ev.mousePosition))
            {
                int near = -1; float best = 16f; for (int i = 0; i < dots.Count; i++) { float d = (dots[i] - ev.mousePosition).magnitude; if (d < best) { best = d; near = i; } }
                if (ev.button == 1) { if (near > 0 && near < dots.Count - 1) Pacing(() => s.Points = s.Points.Where((_, i) => i != near - 1).ToArray()); ev.Use(); return; }
                if (ev.button == 0) { Before(); if (near < 0 && g.Contains(ev.mousePosition)) { float t = Mathf.Lerp(s.From, s.To, (ev.mousePosition.x - g.x) / g.width), p = s.PaceAt(t); if (Mathf.Abs(Y(p) - ev.mousePosition.y) < 24f && s.Points.Length < 12) { Pacing(() => s.Points = s.Points.Concat(new[] { (t, p) }).OrderBy(q => q.Item1).ToArray()); near = 1 + Array.FindIndex(s.Points, q => q.T == t); } } paceHeld = near; ev.Use(); }
            }
            if (paceHeld < 0) return; if (!Input.GetMouseButton(0) || paceHeld > s.Points.Length + 1) { paceHeld = -1; return; }
            float to = Mathf.Pow(2f, Mathf.Lerp(low, topmost, Mathf.InverseLerp(g.yMax, g.y, Mouse.y))); if (Mathf.Abs(to - 1f) < 0.08f) to = 1f; to = Mathf.Clamp(Mathf.Round(to * 100f) / 100f, EditShot.Slowest, EditShot.Fastest); int held = paceHeld;
            if (held == 0) { if (s.Pace != to) Pacing(() => s.Pace = to, false); } else if (held == s.Points.Length + 1) { if (s.PaceTo != to) Pacing(() => s.PaceTo = to, false); }
            else { float a = held > 1 ? s.Points[held - 2].T : s.From, b = held < s.Points.Length ? s.Points[held].T : s.To, t = Mathf.Clamp(Mathf.Lerp(s.From, s.To, (Mouse.x - g.x) / g.width), a + 0.05f, b - 0.05f); if (Mathf.Abs(s.Points[held - 1].T - t) > 0.004f || s.Points[held - 1].Pace != to) Pacing(() => { var all = s.Points.ToArray(); all[held - 1] = (t, to); s.Points = all; }, false); }
        }
        /// <summary>A change of the speed. The picture stays at the same moment of the recording.</summary>
        private void Pacing(Action change, bool remember = true) { if (remember) Before(); var s = Chosen; float at = time; change(); dirty = true; if (!rolling) return; rolled = -1; only = picked; roll = edit.Start(picked) + s.Film(Mathf.Clamp(at, s.From, s.To)); }

        // ---- the moments of the recording ----

        private List<BigEvent> Big()
        {
            if (big == null) { try { big = Encore.Events(rec, analysis, Crash.All(rec), k => puppets.IsPilot(k)); } catch (Exception e) { big = new List<BigEvent>(); Plugin.Log.LogWarning("No events for several angles: " + e.Message); } Plugin.Log.LogInfo("Events that can be shown from several angles: " + big.Count + "."); }
            return big;
        }
        private string Found()
        {
            int k = Big().Count(e => e.Kind == Moment.Hit), c = big.Count(e => e.Kind == Moment.Crash), j = big.Count(e => e.Kind == Moment.Ejection), n = big.Count(e => e.Kind == Moment.Blast); string Many(int i, string one, string more) => i + " " + (i == 1 ? one : more);
            return string.Join(", ", new[] { n > 0 ? Many(n, "nuclear blast", "nuclear blasts") : "", k > 0 ? Many(k, "hit", "hits") : "", c > 0 ? Many(c, "crash", "crashes") : "", j > 0 ? Many(j, "ejection", "ejections") : "" }.Where(s => s != ""));
        }
        private string Told(BigEvent e)
        {
            if (e.Kind == Moment.Blast) return "Nuclear blast"; if (e.Kind == Moment.Crash) return e.Subject.Label + " crashes"; if (e.Kind == Moment.Ejection) return "The pilot of " + (e.Cast.FirstOrDefault(k => k.IsFlyer)?.Label ?? "an aircraft") + " ejects";
            return analysis.Events.FirstOrDefault(x => x.Kind == EventKind.Kill && x.Subject == e.Subject)?.Text ?? e.Subject.Label + " is hit";
        }
        private void SheetMoments(Rect r)
        {
            var all = Big().OrderBy(e => e.T).ToList(); Head(r, "Moments", "A press on a line takes you there. \"Add\" puts it into your film."); float y = r.y + 34f; int rows = Mathf.Max(1, Mathf.RoundToInt((r.yMax - y) / 38f)); if (all.Count == 0) { Write(new Rect(r.x, y, r.width, 24f), "Nobody is hit in this recording.", text, Skin.Muted); return; }
            var ev = Event.current; if (r.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { editScroll += Mathf.Sign(ev.delta.y); ev.Use(); } editScroll = Mathf.Clamp(editScroll, 0, Mathf.Max(0, all.Count - rows)); int first = (int)editScroll;
            for (int i = first; i < Mathf.Min(all.Count, first + rows); i++, y += 38f)
            {
                var e = all[i]; var line = Spot("Moment " + (i + 1), new Rect(r.x, y, r.width - 78f, 34f)); if (Press(line, "", Skin.Button)) { ToRecording(); director = false; Follow(e.Subject); if (rig.Kind == CameraKind.Free || rig.Kind == CameraKind.Mount) rig.Kind = CameraKind.Chase; Jump(e.T - 3f); playing = false; sheet = Sheet.Moments; return; }
                Sign(new Rect(line.x + 8f, line.y, 20f, 34f), e.Kind == Moment.Hit || e.Kind == Moment.Blast ? "diamond" : e.Kind == Moment.Crash ? "cross" : "above", 12, e.Subject != null ? Palette.Of(e.Subject.Side) : Skin.Red); Write(new Rect(line.x + 34f, line.y + 6f, 60f, 22f), Clock(e.T), text, Skin.Muted); Write(new Rect(line.x + 88f, line.y + 6f, line.width - 96f, 22f), Short(Told(e), 68), text, Color.white);
                if (Press(Spot("Add " + (i + 1), new Rect(r.xMax - 70f, y, 70f, 34f)), "Add", Skin.Primary)) { AddMoment(e); return; }
            }
        }
        private void AddMoment(BigEvent e)
        {
            Settle(); var c = Encore.Angles(e, CameraKind.TV, (k, t) => k.AliveAt(t)); if (c.Count == 0) { Tip("No camera can show this moment."); return; } var s = Of(c[0]); Before(); int at = edit.Shots.FindIndex(o => o.From > s.From); if (at < 0) at = edit.Shots.Count; edit.Shots.Insert(at, s); Changed(); sheet = Sheet.None; unproven.Add(s); Pick(at); Tip("Added as shot " + (at + 1) + ". Camera changes how it is seen.");
        }

        // ---- a first draft ----

        private readonly HashSet<EditShot> unproven = new HashSet<EditShot>();
        /// <summary>The best moments in order of time, each with a camera of its own, a calm shot at the beginning and at the end, and a breath in between.</summary>
        private void Draft()
        {
            Settle(); var made = Drafted(Big(), cuts, rec.Duration, (k, t) => k.AliveAt(t), lives); if (made.Count == 0) { Tip("Too little happens in this recording for a draft. Record a shot yourself."); return; }
            Before(); edit.Shots.Clear(); foreach (var (c, slow) in made) { var s = Of(c); if (!float.IsNaN(slow) && slow > s.From + 0.3f && slow < s.To - 0.3f) s.SlowAround(slow, 0.35f); edit.Shots.Add(s); unproven.Add(s); }
            Changed(); sheet = Sheet.None; Pick(0); Tip("This is a first draft about your aircraft with " + edit.Shots.Count + " shots. Press the play button to watch it, and change what you like.");
        }
        private static List<(Cut Cut, float Slow)> Drafted(List<BigEvent> events, List<Cut> plan, float ends, Func<Track, float, bool> alive, List<Track> own) => Core.Draft.Of(events, plan, ends, alive, own);

        // ---- the film itself ----

        private void SheetFilm(Rect r)
        {
            var ev = Event.current; float y = r.y; if (editNaming)
            {
                if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); NameEdit(true); return; } if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); NameEdit(false); return; }
                GUI.SetNextControlName("Debrief edit"); editName = GUI.TextField(new Rect(r.x, y, r.width - 172f, 34f), editName, 50, Skin.Field); if (editFocus) { GUI.FocusControl("Debrief edit"); if (ev.type == EventType.Repaint) editFocus = false; }
                if (Press(new Rect(r.xMax - 166f, y, 80f, 34f), "Save", Skin.Primary)) { NameEdit(true); return; } if (Button(new Rect(r.xMax - 80f, y, 80f, 34f), "Cancel")) { NameEdit(false); return; }
            }
            else
            {
                float a = r.x; Rect Next(float w) { var b = new Rect(a, y, w, 34f); a += w + 6f; return b; }
                if (Press(Next(150f), "New cinematic", Skin.Primary)) { StopTaking(); NewEdit(); sheet = Sheet.None; return; } if (Button(Next(90f), "Rename")) { editNaming = editFocus = true; editName = edit.Name; } if (Button(Next(70f), "Help", editHelp)) editHelp = !editHelp;
            }
            y += 46f; if (editHelp) { DrawSteps(r.x, y, r.width); return; } Caption(r.x, y, "Cinematics of this recording"); y += 24f; if (OpenList(new Rect(r.x, y, r.width, 8 * 34f), 8)) { sheet = Sheet.None; return; } Write(new Rect(r.x, r.yMax - 18f, r.width, 20f), "Everything is saved by itself, next to your recordings.", small, Skin.Muted);
        }
        private static readonly string[] steps = {
            "Recording: find a moment on the long line at the bottom, and choose a camera below it.", "Press Record or R, let it run, and press it again. Every other camera that you press meanwhile begins a new shot.",
            "Cinematic: your shots are in the strip. Drag one to move it, drag its colored ends to make it longer or shorter.", "Camera, Movement and Speed change the shot that you have chosen. Undo takes anything back.", "The large play button plays what you are watching. Render makes a video file." };
        private void DrawSteps(float x, float y, float w) { for (int i = 0; i < steps.Length; i++, y += 50f) { var dot = new Rect(x, y + 2f, 24f, 24f); Shape(dot, Skin.Inset); Write(new Rect(dot.x, dot.y + 2f, 24f, 20f), (i + 1).ToString(), Skin.SmallMiddle, accent); Write(new Rect(x + 34f, y + 2f, w - 34f, 46f), steps[i], Skin.WrapSmall, Color.white); } }
    }
}
