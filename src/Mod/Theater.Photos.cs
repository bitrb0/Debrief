using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The small pictures of the editor. They are taken from the screen itself, before any button is drawn on it. For a shot that is not on the screen the
    /// film jumps there for a few frames, while the player goes on seeing the picture from before.
    /// </summary>
    internal sealed partial class Theater
    {
        private const int PhotoWide = 320, PhotoHigh = 180, Settles = 5;
        private sealed class Photo { public string Key; public EditShot Shot; public float Into; public Action<RenderTexture> Done; public bool Crew; public float Asked; }
        private sealed class Last { public string Key; }
        private readonly Dictionary<string, RenderTexture> photos = new Dictionary<string, RenderTexture>(); private readonly List<string> photoAge = new List<string>(); private ConditionalWeakTable<EditShot, Last> latest = new ConditionalWeakTable<EditShot, Last>();
        private readonly Dictionary<CameraKind, RenderTexture> Views = new Dictionary<CameraKind, RenderTexture>(); private readonly RenderTexture[] Sides = new RenderTexture[2];
        private readonly List<Photo> wanted = new List<Photo>(); private Photo now; private bool photographing; private EditShot posed; private int frame, coverLeft; private Texture2D whole, cover; private float calmSince; private bool photoTrouble;
        private Action<RenderTexture> snap; private (float Time, Track Subject, View Place, bool Fly) stoodBefore;

        private static string KeyOf(EditShot s, float at)
        {
            string N(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); string V(View? v) => v is View w ? N(w.At.X) + " " + N(w.At.Y) + " " + N(w.At.Z) + " " + N(w.Turn.X * 100f) + " " + N(w.Turn.Y * 100f) + " " + N(w.Turn.Z * 100f) + " " + N(w.Lens) : "";
            return string.Join("|", s.Camera, s.Unit, s.Look, s.Together, N(s.Yaw), N(s.Pitch), N(s.Zoom * 10f), V(s.View), V(s.Goal), string.Concat(s.Stops.Select(o => V(o.View) + N(o.U * 100f))), s.Follow, s.Tracked, N(Mathf.Round(at * 2f) / 2f));
        }
        private static float Middle(EditShot s) => s.Length * 0.4f;

        /// <summary>Draws the picture of a shot, and asks for one when there is none yet.</summary>
        private void Photograph(EditShot s, Rect box, float alpha) => Photograph(s, box, alpha, Middle(s));
        /// <summary>A long shot shows several pictures side by side, each from its own moment.</summary>
        private void Frames(EditShot s, Rect box, float alpha)
        {
            if (!Painting) return; int n = Mathf.Clamp(Mathf.RoundToInt(box.width / (box.height * 16f / 9f)), 1, Mathf.Clamp(Mathf.FloorToInt(s.Length / 0.6f), 1, 14)); if (n == 1) { Photograph(s, box, alpha); return; } float w = box.width / n;
            for (int i = 0; i < n; i++) { Photograph(s, new Rect(box.x + i * w, box.y, w, box.height), alpha, s.Length * (i + 0.5f) / n); if (i > 0) Fill(new Rect(box.x + i * w - 0.5f, box.y, 1f, box.height), Skin.Base); }
        }
        private void Photograph(EditShot s, Rect box, float alpha, float into)
        {
            if (!Painting) return; string key = KeyOf(s, s.Time(into)); if (photos.TryGetValue(key, out var p) && p != null && p.IsCreated()) { latest.GetOrCreateValue(s).Key = key; Print(box, p, alpha); return; }
            if (latest.TryGetValue(s, out var old) && old.Key != null && photos.TryGetValue(old.Key, out p) && p != null && p.IsCreated()) Print(box, p, alpha); else Sign(box, "film", 26, Skin.Muted);
            if (photoTrouble) return; var asked = wanted.Find(w => w.Key == key); if (asked == null) wanted.Add(asked = new Photo { Key = key, Shot = s, Into = into }); asked.Asked = Pulse.Now;
        }
        /// <summary>Fills the box with the middle of the picture, never squeezed.</summary>
        private static void Print(Rect r, Texture p, float alpha)
        {
            if (!Painting) return; float want = r.width / r.height, has = p.width / (float)p.height; var part = want > has ? new Rect(0f, 0.5f - has / want / 2f, 1f, has / want) : new Rect(0.5f - want / has / 2f, 0f, want / has, 1f);
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, alpha); GUI.DrawTextureWithTexCoords(r, p, part); GUI.color = old;
        }

        private void Keep(string key, RenderTexture p)
        {
            if (photos.TryGetValue(key, out var old)) Drop(old); else photoAge.Add(key); photos[key] = p;
            while (photoAge.Count > 320) { string first = photoAge[0]; photoAge.RemoveAt(0); if (photos.TryGetValue(first, out var p2)) { Drop(p2); photos.Remove(first); } }
        }
        private static void Drop(RenderTexture p) { if (p == null) return; p.Release(); Destroy(p); }
        private void DropPhotos()
        {
            foreach (var p in photos.Values) Drop(p); photos.Clear(); photoAge.Clear(); foreach (var p in Views.Values) Drop(p); Views.Clear(); for (int i = 0; i < 2; i++) { Drop(Sides[i]); Sides[i] = null; }
            if (whole != null) Destroy(whole); if (cover != null) Destroy(cover); whole = cover = null; wanted.Clear(); now = null; photographing = false; posed = null; coverLeft = 0; snap = null; photoTrouble = false; latest = new ConditionalWeakTable<EditShot, Last>(); unproven.Clear();
        }

        /// <summary>Takes the picture from the screen as it is at this moment.</summary>
        private static void Expose(ref Texture2D to)
        {
            int w = Screen.width, h = Screen.height; if (to == null || to.width != w || to.height != h) { if (to != null) Destroy(to); to = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; }
            to.ReadPixels(new Rect(0, 0, w, h), 0, 0); to.Apply();
        }
        private RenderTexture Small()
        {
            Expose(ref whole); var before = RenderTexture.active; var half = RenderTexture.GetTemporary(PhotoWide * 2, PhotoHigh * 2, 0); var p = new RenderTexture(PhotoWide, PhotoHigh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; p.Create();
            half.filterMode = FilterMode.Bilinear; Graphics.Blit(whole, half); Graphics.Blit(half, p); RenderTexture.ReleaseTemporary(half); RenderTexture.active = before; return p;
        }

        /// <summary>A picture of what is on the screen now, for a shot that is being recorded.</summary>
        private void Snap(EditShot s) => snap = p => { string key = "live " + s.From + " " + s.Camera + " " + s.Unit; Keep(key, p); latest.GetOrCreateValue(s).Key = key; };
        private void SnapSide(int which) { if (which < 2) SnapEnd(which); }
        private void SnapEnd(int which) => snap = p => { Drop(Sides[which]); Sides[which] = p; };

        private void AskCameras()
        {
            var s = Chosen; if (s == null || photoTrouble) return; foreach (var p in Views.Values) Drop(p); Views.Clear(); wanted.RemoveAll(w => w.Done != null); float into = rolling && rolled == picked ? Mathf.Clamp(roll - edit.Start(picked), 0f, s.Length) : Middle(s);
            var k = UnitOf(s.Unit) ?? rig.Subject; int at = 0; foreach (var kind in cameras)
            {
                if (kind == CameraKind.Free || kind == CameraKind.Mount) { if (kind != s.Camera) continue; }
                var one = s.Copy(); if (kind != s.Camera) { var who = k; if (who != null && who.Kind == UnitKind.Missile && (kind == CameraKind.Cockpit || kind == CameraKind.Canopy || kind == CameraKind.Wing || kind == CameraKind.Front) && who.Owner >= 0) who = UnitOf(who.Owner) ?? who; one.Camera = kind; one.Unit = who != null ? rec.Tracks.IndexOf(who) : -1; one.View = one.Goal = null; one.Yaw = one.Pitch = 0f; one.Zoom = 1f; one.Together = false; one.Follow = Core.Follow.Off; if (kind == CameraKind.Pair) one.Look = s.Look >= 0 && s.Look != one.Unit ? s.Look : Mate(k, (s.From + s.To) / 2f) is Track mate ? rec.Tracks.IndexOf(mate) : -1; }
                var name = kind; wanted.Insert(at++, new Photo { Key = "camera " + kind, Shot = one, Into = into, Done = p => { if (sheet != Sheet.Camera) { Drop(p); return; } Views[name] = p; } });
            }
        }
        /// <summary>For the movement sheet: how the shot looks at its beginning.</summary>
        private void AskStart() { if (draft == null || photoTrouble) return; wanted.RemoveAll(w => w.Done != null); var s = draft.Copy(); s.Goal = null; s.Follow = Core.Follow.Off; for (int i = 0; i < 2; i++) { Drop(Sides[i]); Sides[i] = null; } wanted.Insert(0, new Photo { Key = "start", Shot = s, Into = 0f, Done = p => { Drop(Sides[0]); Sides[0] = p; } }); SnapSideSoon(); }
        private float sideAt = float.NaN; private View sideOf; private void SnapSideSoon() => sideAt = Pulse.Now + 0.6f;
        private void WatchSides()
        {
            if (seeking != 2 || draft == null || photographing) return; var q = rig.Rotation; var v = new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens };
            if (Vec3.Distance(v.At, sideOf.At) > 0.02f || Quat.AngleDegrees(v.Turn, sideOf.Turn) > 0.05f || Mathf.Abs(v.Lens - sideOf.Lens) > 0.05f) { sideOf = v; sideAt = Pulse.Now + 0.4f; } if (!float.IsNaN(sideAt) && Pulse.Now > sideAt) { sideAt = float.NaN; SnapSide(side); }
        }

        private static readonly KeyCode[] keyboard = ((KeyCode[])Enum.GetValues(typeof(KeyCode))).Where(k => k > KeyCode.None && k < KeyCode.Mouse0 && k != KeyCode.CapsLock && k != KeyCode.Numlock && k != KeyCode.ScrollLock).Distinct().ToArray();
        /// <summary>A key of the keyboard. Input.anyKey also counts the buttons of a joystick, and some throttles hold one all the time.</summary>
        private static bool KeyHeld { get { if (!Input.anyKey) return false; foreach (var k in keyboard) if (Input.GetKey(k)) return true; return false; } }
        /// <summary>Whether nobody is doing anything, so that the film can jump about behind the cover.</summary>
        private bool Calm => editing && edit != null && Film && !playing && begun && taking == null && run == null && (!Rendering || Previews) && !dragging && !scrubbing && ends == 0 && hauled < 0 && !filming && paceHeld < 0 && (!Input.GetMouseButton(0) || partGrab != 0 && Previews) && !KeyHeld && (rolling || seeking == 2 && draft != null);

        /// <summary>First thing when the screen is drawn: the picture is finished then, and no button is on it.</summary>
        private void Develops()
        {
            if (photoTrouble || edit == null) return;
            try
            {
                if (snap != null && !photographing && coverLeft == 0) { var to = snap; snap = null; to(Small()); }
                if (photographing)
                {
                    if (!Calm) { Resume(); }
                    else if (++frame > Settles && (!now.Crew || rig.Televises(time) || frame > 40))
                    {
                        var j = now; if (j.Crew && !rig.Televises(time) && unproven.Remove(j.Shot)) { var k = UnitOf(j.Shot.Unit); j.Shot.Camera = k != null && k.Kind == UnitKind.Missile ? CameraKind.Impact : CameraKind.Flyby; dirty = true; }
                        else if (j.Crew && !rig.Televises(time) && j.Done != null) { }
                        else { var p = Small(); if (j.Done != null) j.Done(p); else { Keep(j.Key, p); latest.GetOrCreateValue(j.Shot).Key = j.Key; } unproven.Remove(j.Shot); }
                        wanted.Remove(j); Next();
                    }
                }
                else if (coverLeft > 0) coverLeft--;
                else
                {
                    wanted.RemoveAll(w => w.Done == null && !edit.Shots.Contains(w.Shot) || w.Done == null && (w.Key != KeyOf(w.Shot, w.Shot.Time(w.Into)) || Pulse.Now - w.Asked > 1.5f)); if (!Calm) { calmSince = Pulse.Now; }
                    else if (wanted.Count > 0 && Pulse.Now - calmSince > 0.15f && wanted.Any(w => seeking != 2 || w.Done != null))
                    {
                        Expose(ref cover); photographing = true; var q = rig.Rotation; var place = rig.Kind == CameraKind.Mount ? See() ?? default : new View { At = U.V(rig.Position), Turn = new Quat(q.x, q.y, q.z, q.w), Lens = rig.Lens }; stoodBefore = (time, rig.Subject, place, seeking == 2); Next();
                    }
                }
                if ((photographing || coverLeft > 0) && cover != null) GUI.DrawTexture(new Rect(0f, 0f, W, viewH), cover);
            }
            catch (Exception e) { photoTrouble = true; Resume(); coverLeft = 0; wanted.Clear(); Plugin.Log.LogWarning("The editor goes on without pictures: " + e); }
        }
        private void Next() { // What was asked for by hand first, then one picture for every shot, then the others.
            now = wanted.Where(w => seeking != 2 || w.Done != null).OrderBy(w => w.Done != null || Rendering ? 0 : latest.TryGetValue(w.Shot, out var l) && l.Key != null ? 2 : 1).ThenByDescending(w => Rendering ? w.Asked : 0f).FirstOrDefault(); if (now == null) { Resume(); return; } now.Crew = now.Shot.Camera == CameraKind.TV; frame = 0; posed = null; }
        /// <summary>The film goes back to where the player left it, at once, so that a key or a press always finds it there.</summary>
        private void Resume()
        {
            if (!photographing) return; photographing = false; now = null; posed = null; coverLeft = 3; settling = 3; jumpedAt = Pulse.Now; rolled = -1; rig.ShotFrom = rig.ShotTo = float.NaN; calmSince = Pulse.Now; mouseWas = Input.mousePosition;
            time = stoodBefore.Time; if (stoodBefore.Fly && draft != null) { time = stoodBefore.Time; rig.Subject = stoodBefore.Subject; var v = stoodBefore.Place; if (draft.Camera == CameraKind.Mount) rig.Fix(U.V(v.At), U.Q(v.Turn), v.Lens); else { rig.Hold(U.V(v.At), U.Q(v.Turn), v.Lens); rig.StartFree(true); } rig.View(0f, 0f, 1f); }
            else if (rolling && edit.Shots.Count > 0) Roll();
        }
        /// <summary>In place of the film or the player: the camera where the next small picture is taken.</summary>
        private void Pose()
        {
            if (now == null) { Resume(); return; } if (posed != now.Shot) { posed = now.Shot; rolledCut = CutOf(posed); jumpedAt = Pulse.Now; rig.ShotFrom = float.NaN; liveShown = null; } Pose(now.Shot, now.Into);
        }
    }
}
