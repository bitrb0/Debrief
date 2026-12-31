using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Cameras of the player's own: attached to an aircraft from the free camera, then saved under a name.</summary>
    internal sealed partial class Theater
    {
        private static string MountsFile => Path.Combine(Plugin.Folder, "Cameras.txt");
        private List<Mount> mounts; private Mount mountNow, mountNaming, mountDoomed; private bool mountNew, mountFocus; private string mountName = ""; private float mountScroll; private bool mountsShut;
        private const float Reachable = 400f;
        private List<Mount> OwnCameras { get { if (mounts == null) try { mounts = Mounts.Load(MountsFile); } catch (Exception e) { mounts = new List<Mount>(); Plugin.Log.LogWarning("The saved cameras could not be read: " + e.Message); } return mounts; } }
        /// <summary>Whether a name is being typed, so that its letters do not steer anything.</summary>
        private bool Typing => mountNew || mountNaming != null || editNaming || searching && Pulse.Now - searchSeen < 0.5f || Rendering;

        private void StoreMounts()
        {
            // First beside the old file and then in its place, so that a crash does not cost anybody their cameras.
            try { string next = MountsFile + ".new"; File.WriteAllLines(next, Mounts.Write(OwnCameras)); if (File.Exists(MountsFile)) File.Delete(MountsFile); File.Move(next, MountsFile); }
            catch (Exception e) { message = "Could not save the cameras: " + e.Message; Plugin.Log.LogWarning(message); }
        }

        /// <summary>What a free camera would be attached to: the nearest thing that moves, with aircraft first.</summary>
        private Track Attachable()
        {
            Track best = null; float least = Reachable;
            foreach (var k in rec.Tracks)
            {
                if (k.Kind == UnitKind.Building || k.Kind == UnitKind.Other || !k.ExistsAt(time)) continue;
                float far = (U.V(k.At(time).Pos) - rig.Position).magnitude - k.Size * 0.5f + (k.IsFlyer ? 0f : 60f); if (far < least) { least = far; best = k; }
            }
            return best;
        }

        private void Attach(Track k) { if (Held()) return; mountNow = null; Hands(); Choose(k); rig.Subject = anchor = k; rig.Attach(k.At(time)); rowsAt = -1f; }

        /// <summary>Switches to one of the saved cameras, or to a place behind the tail to start from.</summary>
        private void UseMount(Mount m)
        {
            if (Held()) return; Hands(); mountsShut = false; if (rig.Subject == null) return; if (rig.Subject.Kind == UnitKind.Missile && anchor != null && anchor.IsFlyer) rig.Subject = anchor;
            mountNow = m; float s = Mathf.Clamp(rig.Subject.Size, 4f, 60f);
            if (m != null) rig.Fix(U.V(m.At), U.Q(m.Turn), m.Lens); else rig.Fix(new Vector3(0f, s * 0.22f, -s * 0.45f), Quaternion.Euler(8f, 0f, 0f), 65f);
        }

        private void EndNaming(bool keep)
        {
            if (keep)
            {
                if (mountNew) { var (at, turn, lens) = rig.Fixed; var m = new Mount { Name = Mounts.Unused(OwnCameras, mountName), MadeOn = rig.Subject != null ? rig.Subject.TypeLabel : "", At = U.V(at), Turn = new Quat(turn.x, turn.y, turn.z, turn.w), Lens = lens }; OwnCameras.Add(m); mountNow = m; Replan(); }
                else if (mountNaming != null) mountNaming.Name = Mounts.Unused(OwnCameras, mountName, mountNaming);
                StoreMounts();
            }
            mountNew = false; mountNaming = null; GUIUtility.keyboardControl = 0;
        }

        /// <summary>Only there in the Free and in the Custom camera.</summary>
        private void DrawMounts()
        {
            bool on = rig.Kind == CameraKind.Mount; bool typing = mountNew || mountNaming != null;
            if (mountsShut || director || rolling || setup || lookOpen || map || rig.Strike != null || !on && rig.Kind != CameraKind.Free) { if (typing) EndNaming(false); return; }
            var all = OwnCameras; int rowsShown = Mathf.Min(all.Count, 7); float wide = 420f, high = 12f + (on ? 120f : 84f) + (all.Count > 0 ? 26f + rowsShown * 36f + 38f : 0f);
            var r = new Rect(Film && !following ? W / 2 - wide / 2 : 432f, 76f, wide, high); Panel(r); float x = r.x + 12, y = r.y + 10, w = wide - 24; var ev = Event.current;
            if (SignButton(new Rect(r.xMax - 36, r.y + 8, 28, 28), "cross", false, 13)) { EndNaming(false); mountDoomed = null; mountsShut = true; message = "Press " + (on ? "Custom" : "Free") + " again to bring the camera panel back."; shutAt = Pulse.Now; return; }
            if (typing && ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { ev.Use(); EndNaming(true); return; }
            if (typing && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { ev.Use(); EndNaming(false); return; }
            void Field(Rect at) { GUI.SetNextControlName("Debrief camera"); mountName = GUI.TextField(at, mountName, 40, Skin.Field); if (mountFocus) { GUI.FocusControl("Debrief camera"); if (ev.type == EventType.Repaint) mountFocus = false; } }
            if (!on)
            {
                var near = Attachable(); Write(new Rect(x, y, w - 34, 24), "Camera fixed to an aircraft", text, Color.white); y += 30;
                if (near == null) Write(new Rect(x, y, w, 40), "Fly up to an aircraft, then attach the camera to it here.", Skin.WrapSmall, Skin.Muted);
                else if (Press(new Rect(x, y, w, 34), "Attach to " + near.Label, Skin.Primary)) { Attach(near); return; }
                y += 54;
            }
            else
            {
                Write(new Rect(x, y, w - 34, 24), (mountNow != null ? mountNow.Name : "New camera") + " on " + (rig.Subject != null ? rig.Subject.Label : "nothing"), text, Color.white); y += 26;
                Write(new Rect(x, y, w, 40), "W A S D and Q E move it, the right mouse button turns it.\nThe wheel zooms. With the right button held it sets the speed.", Skin.WrapSmall, Skin.Muted); y += 46;
                if (mountNew)
                {
                    Field(new Rect(x, y, w - 170, 34)); if (Press(new Rect(x + w - 164, y, 80, 34), "Save", Skin.Primary)) { EndNaming(true); return; }
                    if (Button(new Rect(x + w - 80, y, 80, 34), "Cancel")) { EndNaming(false); return; }
                }
                else
                {
                    float at = x; Rect Next(float v) { var b = new Rect(at, y, v, 34); at += v + 6; return b; }
                    if (Press(Next(110), "Save as new", Skin.Primary)) { mountNew = mountFocus = true; mountNaming = null; mountName = Mounts.Unused(all, rig.Subject != null ? rig.Subject.TypeLabel : "Camera"); }
                    if (mountNow != null && Moved && Button(Next(92), "Overwrite")) { var (p, turn, lens) = rig.Fixed; mountNow.At = U.V(p); mountNow.Turn = new Quat(turn.x, turn.y, turn.z, turn.w); mountNow.Lens = lens; StoreMounts(); message = ""; }
                    if (Button(Next(66), "Level")) rig.LevelMount();
                    if (Button(Next(74), "Detach")) { mountNow = null; rig.StartFree(); return; }
                }
                y += 48;
            }
            if (all.Count == 0) return;
            Caption(x, y, "Saved cameras, ticked for the director"); y += 24; if (all.Count > rowsShown && r.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { mountScroll += Mathf.Sign(ev.delta.y); ev.Use(); }
            mountScroll = Mathf.Clamp(mountScroll, 0, all.Count - rowsShown); int first = (int)mountScroll;
            for (int i = first; i < first + rowsShown; i++, y += 36)
            {
                var m = all[i]; var line = new Rect(x, y, w, 32);
                if (mountNaming == m) { Field(new Rect(x, y, w - 170, 32)); if (Press(new Rect(x + w - 164, y, 80, 32), "Save", Skin.Primary)) { EndNaming(true); return; } if (Button(new Rect(x + w - 80, y, 80, 32), "Cancel")) { EndNaming(false); return; } continue; }
                if (mountDoomed == m)
                {
                    Write(new Rect(x + 10, y + 5, w - 170, 24), "Delete it for good?", text, Color.white);
                    if (Press(new Rect(x + w - 164, y, 80, 32), "Delete", Skin.Danger)) { all.Remove(m); if (mountNow == m) mountNow = null; mountDoomed = null; StoreMounts(); Replan(); return; }
                    if (Button(new Rect(x + w - 80, y, 80, 32), "Keep")) mountDoomed = null; continue;
                }
                if (Check(new Rect(x, y, 34, 32), "", m.Use)) { m.Use = !m.Use; StoreMounts(); Replan(); }
                var name = new Rect(x + 40, y, w - 198, 32); if (Press(name, "", on && mountNow == m ? Skin.Lit : Skin.Button)) { mountNew = false; mountNaming = null; UseMount(m); return; }
                Write(new Rect(name.x + 10, name.y + 5, name.width - 16, 22), m.Name, text, rig.Subject == null || m.MadeOn == rig.Subject.TypeLabel ? Color.white : Skin.Muted);
                if (Button(new Rect(x + w - 152, y, 80, 32), "Rename")) { mountNaming = m; mountNew = false; mountName = m.Name; mountFocus = true; mountDoomed = null; }
                if (Button(new Rect(x + w - 66, y, 66, 32), "Delete")) { mountDoomed = m; mountNaming = null; }
            }
            Write(new Rect(x, y + 2, w, 34), "The director uses a camera only on the type of aircraft that it was made on. The others are grey.", Skin.WrapSmall, Skin.Muted);
        }

        private float shutAt = -99f;
        /// <summary>Whether the camera is somewhere else than where it was saved.</summary>
        private bool Moved { get { var (at, turn, lens) = rig.Fixed; return (at - U.V(mountNow.At)).magnitude > 0.005f || Quaternion.Angle(turn, U.Q(mountNow.Turn)) > 0.1f || Mathf.Abs(lens - mountNow.Lens) > 0.2f; } }
    }
}
