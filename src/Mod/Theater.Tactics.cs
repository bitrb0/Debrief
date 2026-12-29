using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The views of Tactical that look at a situation and not at one aircraft: who is where, how high, and which way everybody points. The mouse turns
    /// and zooms them like the chase camera. Also the small solid symbols of aircraft that are too far away to be seen.
    /// </summary>
    internal sealed partial class Theater
    {
        private enum Tactic { None, Dogfight, Top, Battle, Shot }
        private static readonly (Tactic Is, string Sign, string Name, string Does)[] tactics = {
            (Tactic.Dogfight, "duel", "Dogfight", "Stays centered between two aircraft that fight each other, and zooms out when they part."),
            (Tactic.Top, "above", "Top down", "Straight from above with north up, like a map of the real ground."),
            (Tactic.Battle, "group", "Whole fight", "Keeps every aircraft of the fight around the followed one in the picture."),
            (Tactic.Shot, "shot", "Missile shot", "Shows a missile, its target and whoever fired it from the side.") };
        private string tacticCast; private float glideAt = -99f, glideFar; private Vector3 glideOff; private readonly List<int> shownNow = new List<int>();
        private Tactic tactic; private Track foe; private Vector3 tacticMiddle; private float tacticFar, tacticTurn, tacticAt, tacticTime; private bool tacticFresh; private string tacticText = "";
        private bool Tactical => !Film && tactic != Tactic.None && !rolling && !director;

        private void UseTactic(Tactic t)
        {
            if (Held()) return; if (tactic == t) { tactic = Tactic.None; rig.Overview = false; rig.ResetView(); return; }
            Hands(); if (rig.Subject == null || !rig.Subject.IsFlyer && anchor != null) rig.Subject = anchor ?? rig.Subject; tactic = t; rig.Kind = CameraKind.Chase; rig.ResetView(); foe = null; tacticFresh = true; rig.Overview = true;
        }

        /// <summary>The other one in the duel: the target of the followed aircraft, or else the closest enemy in the air. It only changes when that is clearly right.</summary>
        private Track Opponent(Track k)
        {
            bool Good(Track u) => u != null && u != k && u.IsFlyer && u.AliveAt(time) && Vec3.Distance(u.At(time).Pos, k.At(time).Pos) < 60000f; float Away(Track u) => Vec3.Distance(u.At(time).Pos, k.At(time).Pos);
            // For a few seconds after a kill the picture stays where it happened.
            if (foe != null && foe != k && !foe.AliveAt(time) && foe.ExistsAt(time) && time - foe.DestroyedAt < 5f && time >= foe.DestroyedAt) return foe;
            var aim = analysis.TargetOf(rec, k, time); if (!Good(aim)) aim = null; Track near = null; float best = float.MaxValue;
            foreach (var u in rec.Tracks) if (Good(u) && Against(k, u)) { float d = Away(u) * (u.Player != "" ? 0.8f : 1f); if (d < best) { best = d; near = u; } }
            var want = aim != null && (near == null || Away(aim) < Away(near) * 2.5f + 4000f) ? aim : near;
            return Good(foe) && want != null && Away(foe) < Away(want) * 1.5f + 300f ? foe : want;
        }

        /// <summary>Everybody who is part of the same fight: who is near the followed aircraft, and who is near those.</summary>
        private List<Track> Fight(Track k)
        {
            var all = new List<Track> { k }; var left = rec.Tracks.Where(u => u != k && u.IsFlyer && u.AliveAt(time)).ToList(); var here = k.At(time).Pos;
            for (int i = 0; i < all.Count && all.Count < 40; i++) { var at = all[i].At(time).Pos; for (int j = left.Count - 1; j >= 0; j--) { var p = left[j].At(time).Pos; if (Vec3.Distance(p, at) < 12000f && Vec3.Distance(p, here) < 45000f) { all.Add(left[j]); left.RemoveAt(j); } } }
            return all;
        }

        private Shot Threat(Track k)
        {
            Shot best = null; foreach (var s in analysis.Shots)
            {
                if (s.Weapon == null || s.Target == null || !(time >= s.Weapon.Start) || time > Mathf.Min(s.Weapon.End, s.Weapon.LastSample) + 2.5f || s.Shooter != k && s.Target != k && s.Weapon != rig.Subject) continue;
                if (best == null || s.Weapon == rig.Subject || best.Weapon != rig.Subject && s.Launch > best.Launch) best = s;
            }
            return best;
        }

        /// <summary>Puts the camera where the chosen view of Tactical wants it.</summary>
        private void Overlook()
        {
            tacticText = ""; if (!Tactical || rig.Subject == null) { rig.Overview = false; if (tactic != Tactic.None && (Film || director || rolling)) tactic = Tactic.None; return; }
            if (rig.Kind != CameraKind.Chase) { tactic = Tactic.None; rig.Overview = false; return; }
            rig.Overview = true; var k = rig.Subject; if (k.Samples.Count == 0) return; float real = Pulse.Now, passed = Mathf.Clamp(real - tacticAt, 0f, 0.1f); bool fresh = tacticFresh || real - tacticAt > 0.4f || Mathf.Abs(time - tacticTime) > 3f; tacticAt = real; tacticTime = time; tacticFresh = false;
            Vector3 At(Track u) => U.V(u.At(Mathf.Clamp(time, u.Start, Mathf.Min(u.End, Mathf.Max(u.Start, u.LastSample)))).Pos);
            Vector3 me = At(k), middle = me; var points = new List<Vector3> { me }; float raise = 18f, least = 90f; Vector3? across = null; Track other = null;
            shownNow.Clear(); shownNow.Add(k.Index); switch (tactic)
            {
                case Tactic.Dogfight:
                    other = foe = Opponent(k); if (other != null) { shownNow.Add(other.Index); var you = At(other); points.Add(you); middle = (me + you) * 0.5f; across = you - me; }

                    break;
                case Tactic.Top: raise = 89.9f; least = 5000f; tacticText = "From above: " + k.Label; break;
                case Tactic.Battle: { var all = Fight(k); shownNow.AddRange(all.Select(u => u.Index).OrderBy(i => i)); points = all.Select(At).ToList(); var box = new Bounds(points[0], Vector3.zero); foreach (var p in points) box.Encapsulate(p); middle = box.center; raise = 38f; least = 400f; tacticText = all.Count + " aircraft, " + all.Count(u => Enemy(u)) + " of them enemies"; break; }
                case Tactic.Shot:
                    {
                        var s = Threat(k); if (s == null) { tacticText = "No missile from or at " + k.Label + " in the air right now"; break; }
                        Vector3 m = At(s.Weapon), g = At(s.Target); points = new List<Vector3> { m, g }; float gap = Vector3.Distance(m, g); if (s.Shooter != null && s.Shooter.ExistsAt(time) && Vector3.Distance(At(s.Shooter), m) < gap * 1.5f + 1500f) { points.Add(At(s.Shooter)); shownNow.Add(s.Shooter.Index); } shownNow.Add(s.Weapon.Index); shownNow.Add(s.Target.Index);
                        var box = new Bounds(points[0], Vector3.zero); foreach (var p in points) box.Encapsulate(p); middle = box.center; across = g - m; least = 120f; float speed = U.V(s.Weapon.At(time).Vel).magnitude; tacticText = s.Weapon.TypeLabel + " to " + s.Target.Label + "   " + Range(gap) + "   " + Speed(speed); break;
                    }
            }
            if (other != null)
            {
                var a = k.At(time); var b = other.At(time); float gap = Vec3.Distance(a.Pos, b.Pos), closing = gap > 1f ? -Vec3.Dot(b.Vel - a.Vel, (b.Pos - a.Pos) * (1f / gap)) : 0f, over = a.Pos.Y - b.Pos.Y;
                tacticText = k.Label + "  and  " + other.Label + "   " + Range(gap) + "   " + (closing >= 0f ? "closing " : "opening ") + Speed(Mathf.Abs(closing)) + "   " + Height(Mathf.Abs(over)) + (over >= 0f ? " above" : " below");
            }
            else if (tactic == Tactic.Dogfight) tacticText = "No other aircraft to fight nearby";
            // From the side of the line between the two, whichever side is closer, and without haste: a turning fight must not spin the world.
            if (across is Vector3 line && new Vector2(line.x, line.z).magnitude > 30f)
            {
                float want = Mathf.Atan2(line.x, line.z) * Mathf.Rad2Deg + 90f; if (Mathf.Abs(Mathf.DeltaAngle(tacticTurn, want)) > 90f) want += 180f;
                float off = Mathf.DeltaAngle(tacticTurn, want), lazy = Mathf.Abs(off) < 25f ? 0f : (Mathf.Abs(off) - 25f) * Mathf.Sign(off); tacticTurn = fresh ? want : tacticTurn + lazy * (1f - Mathf.Exp(-0.8f * passed));
            }
            else if (fresh && tactic == Tactic.Top) tacticTurn = 0f;
            var (yaw, pitch, zoom) = rig.Viewed; var turn = Quaternion.Euler(Mathf.Clamp(raise - pitch, -5f, 89.9f), (tactic == Tactic.Top ? 0f : tacticTurn) + yaw, 0f); const float Lens = 45f;
            // The panels cover both sides of the picture, so everything has to fit between them.
            float far = Mathf.Max(least, Overview.Fit(points.Select(U.V).ToList(), U.V(middle), new Quat(turn.x, turn.y, turn.z, turn.w), Lens, W / viewH, 0.44f, 0.56f));
            // Somebody else in the picture, like a missile that was just fired or one that is gone: the camera glides over in one go, and does not run after them.
            string cast = tactic + string.Join(",", shownNow); if (fresh) { glideAt = -99f; tacticFar = far; } else if (cast != tacticCast) { glideAt = real; glideOff = tacticMiddle - middle; glideFar = tacticFar; } tacticCast = cast;
            float gone = Mathf.Clamp01((real - glideAt) / 2f), rest = 1f - gone * gone * gone * (gone * (gone * 6f - 15f) + 10f);
            // Everything here moves at hundreds of metres a second, so what fades is how far off the camera is, and not the place itself.
            tacticMiddle = middle + glideOff * rest;
            if (gone < 1f) tacticFar = Mathf.Exp(Mathf.Lerp(Mathf.Log(far), Mathf.Log(Mathf.Max(1f, glideFar)), rest)); else tacticFar = Mathf.Exp(Mathf.Lerp(Mathf.Log(tacticFar), Mathf.Log(far), 1f - Mathf.Exp(-(far > tacticFar ? 5f : 1.6f) * passed)));
            float away = tacticFar * zoom * zoom; var at = tacticMiddle - turn * Vector3.forward * away; float floor = CameraRig.Ground(at + Vector3.up * 3000f, GameBridge.Origin) + 4f; if (at.y < floor) { at.y = floor; if ((tacticMiddle - at).sqrMagnitude > 1f) turn = Quaternion.LookRotation(tacticMiddle - at); }
            rig.Set(at, turn, Lens);
        }

        /// <summary>The buttons of these views in the bottom bar, each only a symbol. Its name shows above it under the mouse.</summary>
        private void DrawTactics(float x, float y)
        {
            foreach (var t in tactics)
            {
                var r = new Rect(x, y, 44, 36); x += 48; if (SignButton(r, t.Sign, tactic == t.Is, 24)) { UseTactic(t.Is); return; } if (!r.Contains(Event.current.mousePosition)) continue;
                float w = Mathf.Max(text.CalcSize(new GUIContent(t.Name)).x, small.CalcSize(new GUIContent(t.Does)).x) + 28; var box = new Rect(Mathf.Clamp(r.center.x - w / 2, 16, W - w - 16), viewH - 16 - barHigh - 62, w, 54); Shape(box, Skin.Sheet); Write(new Rect(box.x + 14, box.y + 7, w - 20, 22), t.Name, text, Color.white); Write(new Rect(box.x + 14, box.y + 29, w - 20, 20), t.Does, small, Skin.Muted);
            }
        }

        /// <summary>One line at the top about what the view shows.</summary>
        private void DrawTacticText()
        {
            if (!Tactical || tacticText == "" || setup || lookOpen || map) return; float w = text.CalcSize(new GUIContent(tacticText)).x + 32; var r = new Rect(432, Settings.FoldTools.Value ? 68 : 76, w, 34); Panel(r); Write(new Rect(r.x + 16, r.y + 6, w - 20, 24), tacticText, text, Color.white);
        }

        // ---- solid symbols ----

        private const float SymbolReach = 27780f;   // 15 nautical miles
        private struct Face { public Vector2 A, B, C; public float Deep; public Color Paint; }
        private readonly List<Face> faces = new List<Face>(); private Vector3[] turned = new Vector3[64];

        /// <summary>How much of the symbol shows, 0 to 1: nothing when the aircraft itself can be made out.</summary>
        private float Symbolic(Track u, float far) { if (far > SymbolReach) return 0f; float seen = u.Size / Mathf.Max(1f, far) * (viewH * 0.5f / Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad)); return 1f - Mathf.SmoothStep(0f, 1f, (seen - 26f) / 20f); }

        /// <summary>A small solid model at a place of the screen, turned the way the aircraft is turned as seen from the camera.</summary>
        private void Symbol(Vector2 at, Track u, float far, float solid)
        {
            var shape = Shapes.Of(u); var view = Quaternion.Inverse(Quaternion.LookRotation(U.V(u.At(time).Pos) - rig.Position, rig.Rotation * Vector3.up)); var turn = view * U.Q(u.At(time).Rot); float size = Mathf.Lerp(33f, 21f, far / SymbolReach) * (u == rig.Subject ? 1.15f : 1f);
            if (turned.Length < shape.Points.Length) turned = new Vector3[shape.Points.Length]; for (int i = 0; i < shape.Points.Length; i++) turned[i] = turn * shape.Points[i] * size;
            var side = Palette.Of(u.Side); var light = view * new Vector3(0.25f, 0.9f, 0.2f).normalized; int first = faces.Count; Vector2 On(Vector3 p, float grow) => new Vector2(at.x + p.x * grow, at.y - p.y * grow);
            for (int i = 0; i < shape.Faces.Length; i += 3)
            {
                Vector3 a = turned[shape.Faces[i]], b = turned[shape.Faces[i + 1]], c = turned[shape.Faces[i + 2]]; var n = Vector3.Cross(b - a, c - a).normalized;
                // Thin parts are seen from both sides. What faces up is bright and what faces down is dark, so an aircraft on its back can be told.
                if (n.z > 0f) n = -n; var paint = Color.Lerp(Color.black, side, 0.42f + 0.58f * Mathf.Clamp01(0.5f + 0.6f * Vector3.Dot(n, light))); paint = Color.Lerp(paint, Color.white, 0.25f * Mathf.Clamp01(Vector3.Dot(n, light))); paint.a = solid;
                faces.Add(new Face { A = On(a, 1f), B = On(b, 1f), C = On(c, 1f), Deep = (a.z + b.z + c.z) / 3f - far * 1000f, Paint = paint });
            }
            // A dark rim below all of it, to be read in front of a bright sky.
            int last = faces.Count; for (int i = first; i < last; i++) { var f = faces[i]; Vector2 o = (f.A + f.B + f.C) / 3f; Vector2 Out(Vector2 p) => p + (p - o).normalized * 2.2f; faces.Add(new Face { A = Out(f.A), B = Out(f.B), C = Out(f.C), Deep = 1e3f - far * 1000f, Paint = new Color(0.02f, 0.03f, 0.05f, 0.8f * solid) }); }
        }

        private void DrawSymbols()
        {
            if (faces.Count == 0) return; if (ink == null) ink = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave }; if (!ink.SetPass(0)) { faces.Clear(); return; }
            // The farthest first. Depth goes with the aircraft before it goes with its parts.
            faces.Sort((a, b) => b.Deep.CompareTo(a.Deep)); GL.PushMatrix(); GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0); GL.Begin(GL.TRIANGLES); float s = Screen.width / W;
            foreach (var f in faces) { GL.Color(Skin.True(f.Paint)); GL.Vertex3(f.A.x * s, f.A.y * s, 0); GL.Vertex3(f.B.x * s, f.B.y * s, 0); GL.Vertex3(f.C.x * s, f.C.y * s, 0); }
            GL.End(); GL.PopMatrix(); faces.Clear();
        }

        /// <summary>Shapes with a length of about 2, nose along z and up along y.</summary>
        private sealed class Shapes
        {
            public Vector3[] Points; public int[] Faces;
            private static Shapes jet, wing, hauler, rotor;
            public static Shapes Of(Track u) => u.Kind == UnitKind.Helicopter ? rotor ??= Rotor() : u.ModelKey.IndexOf("UCAV", StringComparison.OrdinalIgnoreCase) >= 0 ? wing ??= Wing() : u.Size > 24f ? hauler ??= Hauler() : jet ??= Jet();
            private static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            private static Shapes Jet() => new Shapes { Points = new[] { P(0, 0, 1.15f), P(0.16f, 0, 0.25f), P(-0.16f, 0, 0.25f), P(0, 0.17f, 0.2f), P(0, -0.12f, 0.1f), P(0.8f, 0, -0.5f), P(-0.8f, 0, -0.5f), P(0.17f, 0, -0.72f), P(-0.17f, 0, -0.72f), P(0, 0.13f, -0.75f), P(0, -0.1f, -0.7f), P(0, 0.12f, -0.2f), P(0, 0.62f, -0.92f), P(0, 0.12f, -0.8f), P(0.45f, 0, -0.98f), P(-0.45f, 0, -0.98f) },
                Faces = new[] { 0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 1, 7, 3, 3, 7, 9, 2, 3, 8, 3, 9, 8, 1, 4, 7, 4, 10, 7, 2, 8, 4, 4, 8, 10, 1, 5, 7, 2, 8, 6, 11, 12, 13, 7, 14, 10, 8, 10, 15 } };
            private static Shapes Wing() => new Shapes { Points = new[] { P(0, 0, 0.7f), P(1.05f, 0, -0.45f), P(-1.05f, 0, -0.45f), P(0, 0.17f, -0.05f), P(0, -0.1f, -0.05f), P(0, 0.02f, -0.35f), P(0.5f, 0, -0.6f), P(-0.5f, 0, -0.6f) }, Faces = new[] { 0, 1, 3, 0, 3, 2, 3, 1, 6, 3, 6, 5, 3, 5, 7, 3, 7, 2, 0, 4, 1, 0, 2, 4, 4, 6, 1, 4, 5, 6, 4, 7, 5, 4, 2, 7 } };
            private static Shapes Hauler() => new Shapes { Points = new[] { P(0, 0, 1.1f), P(0.19f, 0, 0.8f), P(-0.19f, 0, 0.8f), P(0, 0.2f, 0.75f), P(0, -0.17f, 0.75f), P(0.19f, 0, -0.4f), P(-0.19f, 0, -0.4f), P(0, 0.2f, -0.5f), P(0, -0.17f, -0.3f), P(0, 0.1f, -1.05f), P(0.1f, 0.17f, 0.35f), P(0.1f, 0.17f, -0.02f), P(1.2f, 0.17f, 0.12f), P(1.2f, 0.17f, -0.08f), P(-0.1f, 0.17f, 0.35f), P(-0.1f, 0.17f, -0.02f), P(-1.2f, 0.17f, 0.12f), P(-1.2f, 0.17f, -0.08f), P(0, 0.15f, -0.65f), P(0, 0.62f, -0.95f), P(0, 0.62f, -1.15f), P(0, 0.1f, -1.05f), P(0.48f, 0.62f, -1.18f), P(-0.48f, 0.62f, -1.18f), P(0, 0.62f, -0.88f) },
                Faces = new[] { 0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 1, 5, 3, 3, 5, 7, 2, 3, 6, 3, 7, 6, 1, 4, 5, 4, 8, 5, 2, 6, 4, 4, 6, 8, 5, 9, 7, 6, 7, 9, 5, 8, 9, 6, 9, 8, 10, 12, 11, 11, 12, 13, 14, 15, 16, 15, 17, 16, 18, 19, 20, 18, 20, 21, 24, 22, 23 } };
            private static Shapes Rotor()
            {
                var points = new List<Vector3> { P(0, -0.05f, 0.75f), P(0.2f, -0.05f, 0.3f), P(-0.2f, -0.05f, 0.3f), P(0, 0.17f, 0.25f), P(0, -0.25f, 0.2f), P(0.14f, -0.02f, -0.25f), P(-0.14f, -0.02f, -0.25f), P(0, 0.08f, -1.1f), P(0, 0.05f, -0.9f), P(0, 0.42f, -1.2f), P(0, 0.08f, -1.12f), P(0, 0.28f, 0.1f) };
                var faces = new List<int> { 0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 1, 5, 3, 2, 3, 6, 1, 4, 5, 2, 6, 4, 3, 5, 7, 3, 7, 6, 4, 7, 5, 4, 6, 7, 8, 9, 10 };
                // Four blades, which make it clear at once that this one hovers.
                for (int i = 0; i < 4; i++) { float a = (i + 0.5f) * Mathf.PI / 2f; Vector3 way = P(Mathf.Cos(a), 0, Mathf.Sin(a)), side = P(-way.z, 0, way.x) * 0.09f, hub = P(0, 0.28f, 0.1f); int n = points.Count; points.Add(hub + side * 0.4f); points.Add(hub - side * 0.4f); points.Add(hub + way * 0.98f + side); points.Add(hub + way * 0.98f - side); faces.AddRange(new[] { n, n + 2, n + 1, n + 1, n + 2, n + 3 }); }
                return new Shapes { Points = points.ToArray(), Faces = faces.ToArray() };
            }
        }
    }
}
