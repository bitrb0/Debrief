using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What is written over the picture in two of the views: the instruments in front of the pilot, and the recording of a gun
    /// camera. The game's own head-up display only works for a living aircraft, so this one is drawn from the recording. Lines that
    /// stand for something outside (horizon, direction of flight, targets) lie exactly on it, whatever the zoom.
    /// </summary>
    internal sealed partial class Theater
    {
        private struct Stroke { public Vector2 A, B; public float Thick; public Color C; }
        private readonly List<Stroke> strokes = new List<Stroke>();
        private Texture2D lines, noise;
        private Color hudColor; private float hudScale, glass = 1f; private bool smallPrint;
        private static readonly Color Friendly = new Color(0.45f, 0.78f, 1f, 0.95f), Hostile = new Color(1f, 0.4f, 0.32f, 0.97f);
        private int sightTrouble; private string weaponsFor; private List<string> weaponNames;
        private float radarAt = -1f, radarHeight, mostG; private Track mostGOf;

        /// <summary>The view from the pilot's seat. A wreck or a missile has no seat.</summary>
        private bool InCockpit => rig.Kind == CameraKind.Cockpit && rig.Strike == null && rig.Seated(time);
        /// <summary>The view of a gun camera.</summary>
        private bool GunCamera => rig.Kind == CameraKind.Nose && rig.Strike == null && Settings.Hud.Value && rig.Subject != null && rig.Subject.ExistsAt(time);

        private void DrawHud()
        {
            if (!Painting) return;
            if (Lost(out float since)) { NoSignal(since); return; }
            Inset();
            if (!Settings.Hud.Value) return;
            bool cockpit = InCockpit; if (!cockpit && !GunCamera) return;
            var k = rig.Subject; var p = k.At(time);
            hudColor = cockpit ? GameBridge.HudColor : new Color(0.88f, 1f, 0.88f, 0.92f); hudScale = cockpit ? 0.85f : 1.15f; smallPrint = cockpit;
            // The glass is a fixed part of the cockpit, about twenty degrees wide, so it grows and shrinks with the zoom.
            glass = cockpit ? Mathf.Clamp(Mathf.Tan(32.5f * Mathf.Deg2Rad) / Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad) * viewH / 1080f, 0.75f, 1.8f) : 1f;
            if (!cockpit) Film35();
            strokes.Clear();
            float speed = p.Vel.Length, up = AboveGround(p); var rot = U.Q(p.Rot); p.Rot.ToAttitude(out float pitch, out float roll, out float heading);
            float load = k.IsFlyer ? k.LoadFactor(time) : 1f;
            // A missile has no pilot to read all this. It shows what its own guidance sees.
            if (!cockpit && k.Kind == UnitKind.Missile) { Guidance(k, p, speed, up); Flush(); return; }
            bool ahead = Seen(rot * Vector3.forward, out var middle) && middle.x > -200 && middle.x < W + 200 && middle.y > -200 && middle.y < viewH + 200;
            // The symbols stand on the glass in front of the pilot, so they leave the picture when the pilot looks away.
            bool copy = cockpit && Mirrored;
            if (ahead && !copy) { Ladder(middle, heading, cockpit ? 150f * glass : 420f, 5, cockpit ? middle.y - 186 * glass : viewH - 213); Heads(p.Vel, speed, middle); }
            if (copy && ahead) { } else if (cockpit) Seat(k, p, rot, middle, ahead, speed, up, load, heading);
            else Gun(k, p, middle, speed, up, load, heading, pitch);
            // The game's own symbols do this in the copied display.
            if (k.IsFlyer && !(copy && mirror.HasSight) && (!cockpit || ahead)) try { Aiming(k, p, middle, ahead, cockpit ? (Vector2?)null : new Vector2(W / 2 + (panels && !Film ? 380f : 530f), 96f)); } catch (System.Exception e) { if (sightTrouble++ < 3) Plugin.Log.LogWarning("The sight: " + e); }
            Marks(k, p, cockpit, middle, ahead);
            Flush();
        }

        // ---- drawing ----

        /// <summary>Where a direction (on the map) is in the picture. False when it is behind the camera.</summary>
        private bool Seen(Vector3 way, out Vector2 at)
        {
            var v = Quaternion.Inverse(rig.Rotation) * way; at = default;
            if (v.z <= 0.02f * way.magnitude) return false;
            float f = viewH * 0.5f / Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad);
            at = new Vector2(W / 2 + v.x / v.z * f, viewH / 2 - v.y / v.z * f); return true;
        }

        private void Stroked(Vector2 a, Vector2 b, float thick = 2f, float solid = 1f) { var c = hudColor; c.a *= solid; strokes.Add(new Stroke { A = a, B = b, Thick = thick * hudScale, C = c }); }
        private void Box(Rect r, float thick = 2f)
        {
            Vector2 a = new Vector2(r.x, r.y), b = new Vector2(r.xMax, r.y), c = new Vector2(r.xMax, r.yMax), d = new Vector2(r.x, r.yMax);
            Stroked(a, b, thick); Stroked(b, c, thick); Stroked(c, d, thick); Stroked(d, a, thick);
        }
        private void Ring(Vector2 at, float r, int parts = 18) { for (int i = 0; i < parts; i++) { float a = i * 6.28318f / parts, b = (i + 1) * 6.28318f / parts; Stroked(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, at + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r); } }

        /// <summary>Letters around a point: 0 from it to the right, 1 centered on it, 2 up to it.</summary>
        private void Say(float x, float y, string s, int side = 0, float solid = 1f)
        {
            var style = side == 0 ? Skin.Hud : side == 1 ? Skin.HudMiddle : Skin.HudRight; float w = 400, h = 26; if (smallPrint) { fine ??= new[] { Small(Skin.Hud), Small(Skin.HudMiddle), Small(Skin.HudRight) }; style = fine[side]; } var r = new Rect(side == 0 ? x : side == 1 ? x - w / 2 : x - w, y - h / 2, w, h);
            Write(new Rect(r.x + 1.5f, r.y + 1.5f, w, h), s, style, new Color(0, 0, 0, 0.55f * solid)); var c = hudColor; c.a *= solid; Write(r, s, style, c);
        }

        private GUIStyle[] fine; private static GUIStyle Small(GUIStyle s) => new GUIStyle(s) { fontSize = Mathf.RoundToInt(s.fontSize * 0.8f) };

        private void Flush()
        {
            if (ink == null) ink = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave };
            if (!ink.SetPass(0)) return;
            GL.PushMatrix(); if (inkFlips) GL.LoadPixelMatrix(0, Screen.width, 0, Screen.height); else GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0); GL.Begin(GL.QUADS);
            float s = Screen.width / W;
            // A dark edge first, so that the lines can be read in front of a bright sky.
            for (int pass = 0; pass < 2; pass++)
                foreach (var l in strokes)
                {
                    Vector2 a = l.A * s, b = l.B * s, run = b - a; float far = run.magnitude; if (far < 0.05f) continue;
                    var along = run / far; float thick = (l.Thick + (pass == 0 ? 1.6f : 0f)) * s * 0.5f; var side = new Vector2(-along.y, along.x) * thick;
                    GL.Color(pass == 0 ? new Color(0, 0, 0, 0.3f * l.C.a) : Skin.True(l.C));
                    GL.Vertex3(a.x + side.x, a.y + side.y, 0); GL.Vertex3(b.x + side.x, b.y + side.y, 0); GL.Vertex3(b.x - side.x, b.y - side.y, 0); GL.Vertex3(a.x - side.x, a.y - side.y, 0);
                }
            GL.End(); GL.PopMatrix();
        }

        // ---- symbols that lie on the world ----

        /// <summary>The horizon, and a line for every few degrees above and below it.</summary>
        private void Ladder(Vector2 middle, float heading, float reach, int step, float compass)
        {
            Vector3 Way(float up, float side) { float e = up * Mathf.Deg2Rad, h = (heading + side) * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(h) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(h) * Mathf.Cos(e)); }
            for (int a = -90 + step; a < 90; a += step)
            {
                // Lines of the same length on the screen, whatever the pitch.
                float wide = 1f / Mathf.Max(0.15f, Mathf.Cos(a * Mathf.Deg2Rad)), outer = (a == 0 ? 12f : 6.5f) * wide, inner = 2.2f * wide;
                if (!Seen(Way(a, 0), out var here)) continue;
                // Towards the edges the lines fade. Switched on and off there, they flickered whenever the camera shook.
                float solid = Mathf.Clamp01((reach - (here - middle).magnitude) / 70f) * Mathf.Clamp01((Mathf.Abs(here.y - compass) - 42f) / 36f); if (solid < 0.01f) continue;
                foreach (int s in new[] { -1, 1 })
                {
                    if (!Seen(Way(a, inner * s), out var from) || !Seen(Way(a, outer * s), out var to)) continue;
                    if (a >= 0) Stroked(from, to, a == 0 ? 2.4f : 2f, solid);
                    else for (int i = 0; i < 4; i++) Stroked(from + (to - from) * (i / 4f), from + (to - from) * ((i + 0.6f) / 4f), 2f, solid);
                    if (a == 0) continue;
                    // A short end that points to the horizon.
                    if (Seen(Way(a - Mathf.Clamp(a, -1, 1) * 0.9f, outer * s), out var hook)) Stroked(to, hook, 2f, solid);
                    var past = (to - from).normalized * 22f; Say(to.x + past.x, to.y + past.y, Mathf.Abs(a).ToString(), 1, solid);
                }
            }
        }

        /// <summary>Where it is really going, which is not where the nose points.</summary>
        private void Heads(Vec3 vel, float speed, Vector2 middle)
        {
            Stroked(middle + new Vector2(-22, 0), middle + new Vector2(-9, 0)); Stroked(middle + new Vector2(9, 0), middle + new Vector2(22, 0)); Stroked(middle + new Vector2(0, 5), middle + new Vector2(0, 12));
            if (speed < 10f || !Seen(U.V(vel), out var at)) return;
            Ring(at, 9f); Stroked(at + new Vector2(-24, 0), at + new Vector2(-9, 0)); Stroked(at + new Vector2(9, 0), at + new Vector2(24, 0)); Stroked(at + new Vector2(0, -19), at + new Vector2(0, -9));
        }

        // ---- the numbers ----

        private static float Shown(float metres) => Measure.High(metres);
        private static float Knots(float ms) => Measure.Fast(ms);
        private static string Mach2(Core.Pose p) => Mach(p.Vel.Length, p.Pos.Y).ToString("0.00");

        /// <summary>The height above the ground below, in metres.</summary>
        private float AboveGround(Core.Pose p)
        {
            if (Mathf.Abs(time - radarAt) > 0.1f || radarAt < 0f) { radarAt = time; radarHeight = p.Pos.Y - CameraRig.Ground(U.V(p.Pos) + Vector3.up * 2f, GameBridge.Origin); }
            return Mathf.Max(0f, radarHeight);
        }

        /// <summary>A scale beside the view: a tick for every step, a number at every fifth, and the value itself in a box.</summary>
        /// <param name="side">-1 for the left one, 1 for the right one.</param>
        private void Tape(float x, float y, float half, float value, float step, string shown, int side, float per, int digits)
        {
            float gap = smallPrint ? 11f : 15f; float first = Mathf.Ceil((value - half / gap * step) / step) * step;
            for (float v = first; v <= value + half / gap * step; v += step)
            {
                float at = y - (v - value) / step * gap; bool big = Mathf.Abs(v / (step * 5f) - Mathf.Round(v / (step * 5f))) < 0.01f;
                if (v < -0.01f) continue;
                Stroked(new Vector2(x, at), new Vector2(x + side * (big ? 12 : 6), at));
                if (big && Mathf.Abs(at - y) > 24f) Say(x + side * 18, at, (v / per).ToString(digits == 0 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture), side > 0 ? 0 : 2);
            }
            float w = smallPrint ? 66f : 92f, tall = smallPrint ? 24f : 32f; var box = new Rect(side > 0 ? x + 20 : x - 20 - w, y - tall / 2, w, tall); float near = side > 0 ? box.x : box.xMax, off = side > 0 ? box.xMax : box.x;
            Stroked(new Vector2(near, box.y), new Vector2(off, box.y)); Stroked(new Vector2(off, box.y), new Vector2(off, box.yMax)); Stroked(new Vector2(off, box.yMax), new Vector2(near, box.yMax));
            Stroked(new Vector2(near, box.y), new Vector2(x + side * 4, y)); Stroked(new Vector2(x + side * 4, y), new Vector2(near, box.yMax));
            Say(side > 0 ? box.xMax - 8 : box.xMax - 8, y, shown, 2);
        }

        private void Compass(float x, float y, float half, float heading)
        {
            float gap = smallPrint ? 6.5f : 9f;   // for one degree
            for (int d = Mathf.FloorToInt(heading - half / gap); d <= heading + half / gap; d++)
            {
                if (d % 5 != 0) continue;
                float at = x + (d - heading) * gap; int n = (d % 360 + 360) % 360; if (Mathf.Abs(at - x) > half) continue;
                Stroked(new Vector2(at, y), new Vector2(at, y - (d % 10 == 0 ? 11 : 6)));
                if (d % 10 == 0 && Mathf.Abs(at - x) > 38f) Say(at, y - 24, n == 0 ? "N" : n == 90 ? "E" : n == 180 ? "S" : n == 270 ? "W" : (n / 10).ToString("00"), 1);
            }
            Box(new Rect(x - 32, y - 38, 64, 28)); Say(x, y - 24, Mathf.Repeat(Mathf.Round(heading), 360f).ToString("000"), 1); Stroked(new Vector2(x, y + 3), new Vector2(x, y + 12));
        }

        /// <summary>In the pilot's seat.</summary>
        private void Seat(Track k, Core.Pose p, Quaternion rot, Vector2 middle, bool ahead, float speed, float up, float load, float heading)
        {
            if (!ahead)
            {
                // Looking around: the few numbers that a helmet shows.
                float y = viewH - 220;
                Say(W / 2, y, Measure.Speed(speed) + "     " + heading.ToString("000") + "     " + Measure.Height(p.Pos.Y), 1); Say(W / 2, y + 26, load.ToString("0.0") + " G", 1);
                return;
            }
            // All of it on the glass, clear of the instrument panel and the frame of the canopy.
            float x0 = middle.x - 185 * glass, x1 = middle.x + 185 * glass, y0 = middle.y - 10 * glass;
            Tape(x0, y0, 70 * glass, Knots(speed), 10, Knots(speed).ToString("0"), -1, 1, 0); Say(x0 - 84, y0 - 27, Measure.FastName, 0, 0.8f);
            float high = Shown(p.Pos.Y), step = Measure.Imperial ? 100 : 20; Tape(x1, y0, 70 * glass, high, step, high.ToString("#,0"), 1, 1, 0); Say(x1 + 92, y0, Measure.HighName, 0, 0.8f);
            Compass(middle.x, middle.y - 175 * glass, 130 * glass, heading);
            var into = Quaternion.Inverse(rot) * U.V(p.Vel); float angle = speed > 15f ? Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg : 0f;
            const float row = 19f; float y1 = y0 + 88 * glass; Say(x0 - 84, y1, "M  " + Mach2(p)); Say(x0 - 84, y1 + row, "G  " + load.ToString("0.0")); Say(x0 - 84, y1 + row * 2, "\u03b1  " + angle.ToString("0.0"));
            if (k.ControlsAt(time, out var c)) { Say(x0 - 84, y1 + row * 3, "THR " + (c.Throttle * 100f).ToString("0") + "%"); var bar = new Rect(x0 - 84, y1 + row * 3 + 12, 84, 6); Box(bar, 1.5f); Stroked(new Vector2(bar.x, bar.center.y), new Vector2(bar.x + bar.width * Mathf.Clamp01(c.Throttle), bar.center.y), 4f); }
            Say(x1 + 20, y1, "R  " + Shown(up).ToString("#,0")); Say(x1 + 20, y1 + row, "VS " + Shown(p.Vel.Y).ToString("+0;-0;0"));
            float at = y1 + row * 2 + 4; if (k.GearDown(time, out _)) { Say(x1 + 20, at, "GEAR DOWN"); at += row; }
            foreach (var line in Weapons(k)) { Say(x1 + 20, at, line); at += row; if (at > y1 + 110) break; }
        }

        /// <summary>What still hangs under the aircraft, by name.</summary>
        private IEnumerable<string> Weapons(Track k)
        {
            if (k.Loadout == "") yield break;
            if (weaponsFor != k.Loadout) { weaponsFor = k.Loadout; try { weaponNames = GameBridge.WeaponNames(k.Loadout); } catch (System.Exception e) { weaponNames = new List<string>(); Plugin.Log.LogWarning("The weapons have no names: " + e.Message); } }
            foreach (var g in weaponNames.Select((n, i) => (Name: n, Left: !k.IsSpent(i, time))).Where(w => w.Name != "").GroupBy(w => w.Name)) { int left = g.Count(w => w.Left); yield return g.Count() == 1 ? g.Key + (left == 0 ? " 0" : "") : g.Key + " " + left; }
        }

        /// <summary>A gun camera, laid out like the head-up display of an F-16.</summary>
        private void Gun(Track k, Core.Pose p, Vector2 middle, float speed, float up, float load, float heading, float pitch)
        {
            // The symbols are part of the camera here, so they stay in place.
            if (mostGOf != k || time < 1f) { mostGOf = k; mostG = load; }
            mostG = Mathf.Max(load, mostG);
            // The panels of Tactical would cover the numbers on both sides, so there they stand closer together.
            float apart = panels && !Film ? 345f : 430f, x0 = W / 2 - apart, x1 = W / 2 + apart, y = viewH / 2 - 20, high = Shown(p.Pos.Y);
            Tape(x0, y, 180, Knots(speed), 10, Knots(speed).ToString("0"), -1, 1, 0); Say(x0 - 20 - 92, y - 28, Measure.FastName);
            Tape(x1, y, 180, high, Measure.Imperial ? 100 : 20, high.ToString("#,0"), 1, 1, 0); Say(x1 + 122, y, Tall.Trim());
            Say(x0 - 46, y - 214, load.ToString("0.0") + " G"); Say(x0 - 46, y + 214, "MACH " + Mach2(p)); Say(x0 - 46, y + 240, "MAX " + mostG.ToString("0.0") + " G"); Say(x0 - 46, y + 266, k.GearDown(time, out _) ? "LG" : "NAV");
            Say(x1 - 34, y + 222, "AGL"); Box(new Rect(x1 + 12, y + 206, 126, 32)); Say(x1 + 130, y + 222, Shown(up).ToString("#,0") + Tall, 2);
            var foe = analysis.TargetOf(rec, k, time); int line = 0; void Down(string s) => Say(x1 - 34, y + 262 + 26 * line++, s);
            Down("BRG " + Mathf.Repeat(Mathf.Round(foe != null && foe.ExistsAt(time) ? Bearing(p.Pos, foe.At(time).Pos) : heading), 360f).ToString("000") + "\u00b0");
            if (foe != null && foe.ExistsAt(time))
            {
                float far = Vec3.Distance(foe.At(time).Pos, p.Pos), closing = -Vec3.Dot(foe.At(time).Vel - p.Vel, (foe.At(time).Pos - p.Pos).Normalized), eta = closing > 5f ? far / closing : float.NaN;
                Down("RNG " + Measure.Range(far).ToUpperInvariant()); Down("TIME " + (float.IsNaN(eta) || eta > 5999f ? "--:--" : ((int)eta / 60).ToString("0") + ":" + ((int)eta % 60).ToString("00")));
            }
            Compass(W / 2, viewH - 200, 180, heading);
            // Time stamp and mark of the recorder.
            Say(W / 2 - 530, 96, "REC " + Clock(time) + "." + ((int)(time * 10f) % 10)); Say(W / 2 - 530, 122, k.TypeLabel.ToUpperInvariant());
        }

        private static float Bearing(Vec3 from, Vec3 to) { float b = Mathf.Atan2(to.X - from.X, to.Z - from.Z) * Mathf.Rad2Deg; return b < 0 ? b + 360f : b; }

        // What the radars of a side see is not in the recording. This comes close: enemies within reach of the aircraft's own radar with nothing
        // solid in between, or in front of a friend's eyes, because the game shares what one of them finds with all.
        private readonly Dictionary<Track, (float At, Track By, bool Seen)> tracked = new Dictionary<Track, (float, Track, bool)>();
        private int looks; private readonly List<Vector2> named = new List<Vector2>();
        private bool Tracked(Track k, Track u)
        {
            if (same) return tracked.TryGetValue(u, out var first) && first.By == k && first.Seen;
            if (tracked.TryGetValue(u, out var was) && was.By == k && Mathf.Abs(time - was.At) < 0.8f || looks++ > 6) return was.By == k && was.Seen;
            var origin = GameBridge.Origin; Vector3 there = U.V(u.At(time).Pos) + Vector3.up * 2f;
            bool Clear(Track from) { var here = U.V(from.At(time).Pos) + Vector3.up * 2f; return !Physics.Linecast(here + origin, there + origin, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore); }
            float far = (there - U.V(k.At(time).Pos)).magnitude; bool seen = far < (u.IsFlyer ? 40000f : 12000f) && Clear(k); int asked = 0;
            if (!seen) foreach (var f in rec.Tracks) if (f != k && f.IsFlyer && f.Side == k.Side && f.AliveAt(time) && (U.V(f.At(time).Pos) - there).sqrMagnitude < (u.IsFlyer ? 2.25e8f : 3.6e7f)) { if (Clear(f)) { seen = true; break; } if (++asked >= 3) break; }
            tracked[u] = (time, k, seen); return seen;
        }

        private static bool Against(Track a, Track b) => a.Side != "" && b.Side != "" && a.Side != b.Side;

        /// <summary>Boxes around others: the selected target, enemies on the radar, friends, and missiles in both directions. Red is hostile and blue is friendly.</summary>
        private void Marks(Track k, Core.Pose p, bool cockpit, Vector2 middle, bool ahead)
        {
            var target = analysis.TargetOf(rec, k, time); var targets = analysis.TargetsOf(rec, k, time); int coming = 0; looks = 0; float soonest = float.MaxValue; named.Clear();
            // Many aircraft in one place would write their names over each other. The target has the first word, and after that whoever still finds room.
            bool Room(Vector2 where) { foreach (var x in named) if (Mathf.Abs(x.x - where.x) < 120f && Mathf.Abs(x.y - where.y) < 21f) return false; named.Add(where); return true; }
            // Those that are close together on the screen share one label.
            var seen = new List<Track>(); var spots = new List<(float X, float Y)>();
            foreach (var u in targets) if (u.AliveAt(time) && Vec3.Distance(u.At(time).Pos, p.Pos) >= 5f && Seen(U.V(u.At(time).Pos) - rig.Position, out var spot) && spot.x >= 40 && spot.x <= W - 40 && spot.y >= 40 && spot.y <= viewH - 40) { seen.Add(u); spots.Add((spot.x, spot.y)); }
            var groups = Cluster.Of(spots, cockpit ? 100f : 150f, cockpit ? 62f : 118f);
            foreach (var g in groups) { var area = Around(spots, g, 20f); float x = area.center.x; named.Add(new Vector2(x, area.yMax + 14f)); named.Add(new Vector2(x, area.yMin - 14f)); if (!cockpit) { named.Add(new Vector2(x, area.yMin - 40f)); named.Add(new Vector2(x, area.yMax + 40f)); } }
            foreach (var u in rec.Tracks)
            {
                if (u == k || !u.AliveAt(time)) continue;
                bool threat = u.Kind == UnitKind.Missile && Warnings.Hunts(u, k, time); bool hostile = Against(u, k), mine = u.Kind == UnitKind.Missile && u.Owner == k.Index, ground = u.Kind == UnitKind.Vehicle || u.Kind == UnitKind.Ship;
                bool wanted = targets.Contains(u); if (!wanted && !threat && !mine && !u.IsFlyer && !(ground && hostile)) continue;
                var q = u.At(time); var way = U.V(q.Pos - p.Pos); float far = way.magnitude; if (far < 5f) continue;
                if (threat) { coming++; float close = -Vec3.Dot(q.Vel - p.Vel, (q.Pos - p.Pos).Normalized); if (close > 1f) soonest = Mathf.Min(soonest, far / close); }
                else if (!wanted && !mine && (far > (hostile ? 40000f : 15000f) || ground && far > 12000f || hostile && !Tracked(k, u))) continue;
                var old = hudColor; hudColor = threat ? new Color(1f, 0.28f, 0.22f, 1f) : hostile ? Hostile : u.Side != "" || mine ? Friendly : hudColor;
                if (!Seen(U.V(q.Pos) - rig.Position, out var at) || at.x < 40 || at.x > W - 40 || at.y < 40 || at.y > viewH - 40)
                {
                    // Out of the picture: an arrow at the edge of the glass.
                    if ((wanted || threat) && ahead)
                    {
                        var v = Quaternion.Inverse(rig.Rotation) * way; var d = new Vector2(v.x, -v.y).normalized; float ring = cockpit ? 150f * glass : 215f; var tip = middle + d * ring; var side = new Vector2(-d.y, d.x);
                        Stroked(middle + d * (ring - 35f), tip, threat ? 3f : 2f); Stroked(tip, tip - d * 12f + side * 8f); Stroked(tip, tip - d * 12f - side * 8f);
                    }
                    hudColor = old; continue;
                }
                if (wanted && !threat) { hudColor = old; continue; }   // these come last, on top of the others
                // Far more is on the radar than fits in a picture, so small and distant things get small marks.
                float r = ground ? 6f : 12f;
                if (threat) { Stroked(at + new Vector2(0, -14), at + new Vector2(13, 10)); Stroked(at + new Vector2(13, 10), at + new Vector2(-13, 10)); Stroked(at + new Vector2(-13, 10), at + new Vector2(0, -14)); }
                else if (mine) { Stroked(at + new Vector2(0, -8), at + new Vector2(8, 0)); Stroked(at + new Vector2(8, 0), at + new Vector2(0, 8)); Stroked(at + new Vector2(0, 8), at + new Vector2(-8, 0)); Stroked(at + new Vector2(-8, 0), at + new Vector2(0, -8)); }
                else if (hostile) Box(new Rect(at.x - r, at.y - r, r * 2, r * 2), 1.6f); else Ring(at, 6f, 10);
                if (threat || !ground && far < (hostile ? 40000f : 8000f) && Room(at + new Vector2(0, r + 14))) Say(at.x, at.y + r + 14, Far(far), 1, threat ? 1f : 0.8f);
                if (hostile && u.IsFlyer && far < 20000f && Room(at - new Vector2(0, r + 14))) Say(at.x, at.y - r - 14, u.TypeLabel, 1, 0.8f);
                hudColor = old;
            }
            foreach (var g in groups) Targeted(k, p, g.ConvertAll(i => seen[i]), g.ConvertAll(i => spots[i]), target, cockpit);
            if (!cockpit || coming == 0) return;
            var was = hudColor; hudColor = new Color(1f, 0.32f, 0.25f, 0.55f + 0.45f * Mathf.Cos(time * 12f));
            Say(W / 2, viewH / 2 - 190, "MISSILE" + (coming > 1 ? " x" + coming : "") + (soonest < 60f ? "  " + soonest.ToString("0") + " s" : ""), 1); hudColor = was;
        }

        // ---- the film ----

        /// <summary>Lines and specks of an old video recorder. The colors are done by Look.</summary>
        private void Film35()
        {
            if (lines == null)
            {
                lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                lines.SetPixels(new[] { new Color(0, 0, 0, 0.17f), new Color(0, 0, 0, 0.17f), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0) }); lines.Apply();
                noise = new Texture2D(128, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                var all = new Color[128 * 64]; var chance = new System.Random(3); for (int i = 0; i < all.Length; i++) { float v = (float)chance.NextDouble(); all[i] = new Color(v > 0.5f ? 1 : 0, v > 0.5f ? 1 : 0, v > 0.5f ? 1 : 0, Mathf.Abs(v - 0.5f) * 0.12f); }
                noise.SetPixels(all); noise.Apply();
            }
            var whole = new Rect(0, 0, W, viewH); GUI.DrawTextureWithTexCoords(whole, lines, new Rect(0, 0, 1, viewH / 5f));
            // New specks 25 times a second of the film, so that a paused picture stands still.
            int f = (int)(time * 25f); GUI.DrawTextureWithTexCoords(whole, noise, new Rect(f * 37 % 128 / 128f, f * 17 % 64 / 64f, 3.75f, 4.2f));
        }
    }
}
