using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>What a pilot needs to aim the selected weapon, worked out with the game's own rules.</summary>
    internal struct Sight
    {
        public GameBridge.Weaponry Arm; public bool Aimed, HasLead, HasImpact, Good, GearDown; public string Hint;
        /// <summary>To the target: metres and degrees off the nose. The furthest at which the weapon arrives, and the furthest at which nobody gets away.</summary>
        public float Far, Off, Max, Sure, Fall, Release;
        /// <summary>Directions as seen from the camera: where the gun or turret points, where it should, the target, and where a bomb would fall.</summary>
        public Vector3 Bore, Lead, Foe, Impact;
        // The same for the game's own display, in dots of the screen from the lower left corner.
        public Vector2? BoreAt, LeadAt, FoeAt, ImpactAt;
    }

    internal sealed partial class Theater
    {
        private readonly Dictionary<Track, (Vector3 Way, float Fast)> bores = new Dictionary<Track, (Vector3, float)>();
        private readonly Dictionary<string, GameBridge.Weaponry> arms = new Dictionary<string, GameBridge.Weaponry>(); private float rangeAt = float.NaN, rangeMax, rangeSure; private Track rangeOf; private string rangeFor;

        private GameBridge.Weaponry ArmOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return null; if (arms.TryGetValue(name, out var a)) return a;
            try { a = GameBridge.ArmOf(name); } catch (Exception e) { a = null; Plugin.Log.LogWarning("No sight for " + name + ": " + e.Message); }
            return arms[name] = a;
        }

        /// <summary>Which way the gun of an aircraft really shoots, seen from the aircraft, and how fast. Its recorded rounds tell.</summary>
        private (Vector3 Way, float Fast) BoreOf(Track k, GameBridge.Weaponry arm)
        {
            if (bores.TryGetValue(k, out var b)) return b; var sum = Vector3.zero; float fast = 0f; int n = 0;
            foreach (var r in rec.Tracers)
            {
                if (r.Shooter != k.Index || n >= 60) continue; var p = k.At(r.Start); var shot = U.V(r.Velocity - p.Vel); if (shot.magnitude < 150f) continue;
                var way = Quaternion.Inverse(U.Q(p.Rot)) * shot.normalized; if (way.z < 0.97f) continue; sum += way; fast += shot.magnitude; n++;
            }
            return bores[k] = n < 5 ? (Vector3.forward, arm.Muzzle) : (sum.normalized, arm.Muzzle > 0f ? arm.Muzzle : fast / n);
        }

        private static Vec3 Push(Track k, float t)
        {
            float a = Mathf.Max(k.Start, t - 0.4f), b = Mathf.Min(k.LastSample, t + 0.1f); return b - a < 0.1f ? new Vec3(0, 0, 0) : (k.At(b).Vel - k.At(a).Vel) * (1f / (b - a));
        }

        private Sight SightOf(Track k, Core.Pose p, string weapon, int rounds)
        {
            var s = new Sight { Hint = "", Arm = ArmOf(weapon), GearDown = k.GearDown(time, out _), Release = float.NaN }; if (s.Arm == null) return s;
            var rot = U.Q(p.Rot); var nose = rot * Vector3.forward; Vector3 eye = rig.Position, here = U.V(p.Pos); s.Max = s.Sure = s.Arm.Max; s.Bore = nose;
            var foe = analysis.TargetOf(rec, k, time); if (foe != null && (foe == k || !foe.AliveAt(time))) foe = null; var q = foe != null ? foe.At(time) : p; float quick = p.Vel.Length;
            if (foe != null) { var way = U.V(q.Pos) - here; s.Aimed = true; s.Far = way.magnitude; s.Off = Vector3.Angle(nose, way); s.Foe = U.V(q.Pos) - eye; }
            bool loaded = rounds != 0;
            switch (s.Arm.Kind)
            {
                case GameBridge.ArmKind.Gun:
                {
                    var (way, fast) = BoreOf(k, s.Arm); s.Bore = rot * way; if (!s.Aimed || !loaded) break; s.Hint = "OUT OF RANGE"; if (s.Far > s.Max || s.Off > 40f) { if (s.Far <= s.Max) s.Hint = ""; break; }
                    if (!Aim.Lead(p.Pos, p.Vel, U.V(s.Bore), fast, q.Pos, q.Vel, Push(foe, time), out var point, out _)) break;
                    s.HasLead = true; s.Lead = U.V(point) - here; s.Good = s.Far < s.Max * 0.75f && Vector3.Angle(s.Lead, s.Bore) < 0.9f; s.Hint = s.Good ? "SHOOT" : ""; break;
                }
                case GameBridge.ArmKind.Turret:
                    if (puppets.RigOf(k)?.Points is Vector3 aims) s.Bore = aims; else if (s.Aimed) s.Bore = U.V(q.Pos) - here;
                    if (s.Aimed && loaded) { s.Good = s.Far < s.Max * 0.5f; s.Hint = s.Far > s.Max ? "OUT OF RANGE" : s.Good ? "SHOOT" : ""; } break;
                case GameBridge.ArmKind.Bomb:
                {
                    var origin = GameBridge.Origin; if (loaded && !s.GearDown && Aim.Impact(p.Pos, p.Vel, v => CameraRig.Ground(U.V(v) + Vector3.up * 400f, origin), out var at, out s.Fall)) { s.HasImpact = true; s.Impact = U.V(at) - eye; }
                    if (!s.Aimed || !loaded) break; s.Release = Aim.Release(p.Pos, p.Vel, q.Pos + new Vec3(0, s.Arm.Burst, 0)); if (Mathf.Abs(s.Release) < 0.6f) { s.Good = true; s.Hint = "RELEASE"; } break;
                }
                case GameBridge.ArmKind.Missile: case GameBridge.ArmKind.Lased:
                {
                    if (!s.Aimed || !loaded) break;
                    if (rangeOf != k || rangeFor != weapon || !(Mathf.Abs(time - rangeAt) < 0.5f)) { rangeOf = k; rangeFor = weapon; rangeAt = time; rangeMax = s.Arm.Reach(quick, p.Pos.Y, q.Pos.Y, s.Far, q.Vel.Length, out rangeSure); }
                    s.Max = rangeMax; s.Sure = rangeSure; float arc = s.Arm.Kind == GameBridge.ArmKind.Lased ? Mathf.Min(s.Arm.Align, Mathf.Max(s.Far, s.Arm.Min) * 0.002f) : s.Arm.Align;
                    s.Hint = s.Far > s.Max ? "OUT OF RANGE" : s.Far < s.Arm.Min ? "TOO CLOSE" : s.Off > arc ? "OUT OF ARC" : quick < s.Arm.Slowest ? "TOO SLOW" : ""; if (s.Hint == "") { s.Good = true; s.Hint = s.Far < s.Sure || s.Arm.Kind == GameBridge.ArmKind.Lased ? "SHOOT" : "IN RANGE"; } break;
                }
            }
            return s;
        }

        private (string, int) Selected(Track k) { var now = k.StatusAt(time); return now is Status w && w.Weapon != "" ? (w.Weapon, w.Rounds) : Guessed(k); }

        /// <summary>The selected weapon and how to aim it, in the style of the gun camera.</summary>
        /// <param name="corner">Where the name of the weapon goes: its right end, or nothing if the display has it already.</param>
        private Sight aimedNow;
        private void Aiming(Track k, Core.Pose p, Vector2 nose, bool ahead, Vector2? corner)
        {
            var (name, rounds) = Selected(k); aimedNow = default; if (name == "") return; var s = aimedNow = SightOf(k, p, name, rounds); float big = smallPrint ? 0.62f : 1f; var plain = hudColor; var good = new Color(0.45f, 1f, 0.55f, plain.a); var warn = new Color(1f, 0.72f, 0.3f, plain.a);
            if (corner is Vector2 c)
            {
                bool empty = rounds == 0; hudColor = empty ? Hostile : plain; Say(c.x, c.y, name.ToUpperInvariant() + (rounds >= 0 ? "  " + rounds : ""), 2);
                string kind = s.Arm == null ? "" : s.Arm.Kind == GameBridge.ArmKind.Gun ? "GUN" : s.Arm.Kind == GameBridge.ArmKind.Turret ? "TURRET" : s.Arm.Kind == GameBridge.ArmKind.Bomb ? "BOMB" : s.Arm.Kind == GameBridge.ArmKind.Lased ? "LASER GUIDED" : s.Arm.Kind == GameBridge.ArmKind.Missile ? "MISSILE" : "";
                Say(c.x, c.y + 26, empty ? "EMPTY" : kind, 2, 0.8f); hudColor = plain;
            }
            if (s.Arm == null || s.GearDown || rounds == 0) return; float half = viewH / 2;
            void Dial(Vector2 at, float r, float part) { int n = 40; for (int i = 0; i < n * part; i++) { float a = i * 6.28318f / n, b = (i + 1) * 6.28318f / n; Stroked(at + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r, at + new Vector2(Mathf.Sin(b), -Mathf.Cos(b)) * r, 3.4f); } }
            void Hint(Vector2 at) { if (s.Hint == "") return; bool blink = s.Hint == "SHOOT" || s.Hint == "RELEASE"; if (blink && Mathf.Repeat(time, 0.3f) > 0.2f) return; hudColor = s.Good ? good : warn; Say(at.x, at.y, s.Hint, 1); hudColor = plain; }
            switch (s.Arm.Kind)
            {
                case GameBridge.ArmKind.Gun:
                {
                    if (!Seen(s.Bore, out var bore)) return;
                    // The cross is where the gun points. The ring is where it has to: bring the cross into it.
                    foreach (var d in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right }) Stroked(bore + d * 7f * big, bore + d * 24f * big, 2.4f); Stroked(bore + new Vector2(-1.2f, 0), bore + new Vector2(1.2f, 0), 2.4f);
                    if (s.HasLead && Seen(s.Lead, out var lead))
                    {
                        float r = 30f * big; hudColor = s.Good ? good : plain; Ring(lead, r, 30); Stroked(lead + new Vector2(-1.5f, 0), lead + new Vector2(1.5f, 0), 3f); Dial(lead, r + 5f * big, Mathf.Clamp01(s.Far / Mathf.Max(1f, s.Max)));
                        if (Seen(s.Foe, out var foe) && (foe - lead).magnitude > r + 8f) { var run = (lead - foe).normalized; Stroked(foe, lead - run * (r + 6f * big), 1.6f, 0.8f); }
                        hudColor = plain;
                    }
                    Hint(bore + new Vector2(0, 62f * big)); break;
                }
                case GameBridge.ArmKind.Turret:
                {
                    if (Seen(s.Bore, out var at)) { hudColor = s.Good ? good : plain; Ring(at, 22f * big, 26); foreach (var d in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right }) Stroked(at + d * 14f * big, at + d * 34f * big, 2.4f); if (s.Aimed) Dial(at, 28f * big, Mathf.Clamp01(s.Far / Mathf.Max(1f, s.Max))); hudColor = plain; }
                    if (ahead) Hint(nose + new Vector2(0, 62f * big)); break;
                }
                case GameBridge.ArmKind.Bomb:
                {
                    if (s.HasImpact && Seen(s.Impact, out var fall) && fall.x > 0 && fall.x < W && fall.y > 0 && fall.y < viewH)
                    {
                        float r = 20f * big; hudColor = s.Good ? good : plain; Ring(fall, r, 26); Stroked(fall + new Vector2(-1.5f, 0), fall + new Vector2(1.5f, 0), 3f); foreach (var d in new[] { Vector2.down, Vector2.left, Vector2.right }) Stroked(fall - d * r, fall - d * (r + 10f * big), 2.2f);
                        if (Seen(U.V(p.Vel), out var path) && (path - fall).magnitude > r + 24f) { var run = (path - fall).normalized; Stroked(fall + run * r, path - run * 12f, 1.6f, 0.8f); }
                        Say(fall.x + r + 16f, fall.y, "TOF " + s.Fall.ToString("0.0")); hudColor = plain;
                    }
                    // The staple beside the path runs down to the moment of release.
                    if (s.Release > -8f && s.Release < 60f && ahead)
                    {
                        float x = nose.x + 190f * big, top = nose.y - 90f * big, tall = 180f * big, mark = top + tall * (1f - Mathf.Clamp01(s.Release / 20f)); Stroked(new Vector2(x, top), new Vector2(x, top + tall), 1.6f, 0.8f); Stroked(new Vector2(x - 12f, top + tall), new Vector2(x + 12f, top + tall), 2.6f);
                        hudColor = s.Release < -0.6f ? Hostile : s.Good ? good : warn; Stroked(new Vector2(x - 9f, mark), new Vector2(x + 9f, mark), 4f); Say(x + 20f, mark, "REL " + s.Release.ToString("0.0")); hudColor = plain;
                    }
                    if (ahead) Hint(nose + new Vector2(0, 100f * big)); break;
                }
                case GameBridge.ArmKind.Missile: case GameBridge.ArmKind.Lased:
                {
                    if (!s.Aimed) return;
                    // The circle is as wide as the missile can see: the target has to be inside.
                    float arc = s.Arm.Kind == GameBridge.ArmKind.Lased ? Mathf.Min(s.Arm.Align, Mathf.Max(s.Far, s.Arm.Min) * 0.002f) : s.Arm.Align, px = half * Mathf.Tan(Mathf.Min(arc, 80f) * Mathf.Deg2Rad) / Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad);
                    if (ahead && px < viewH * 0.42f) { hudColor = s.Off <= arc ? plain : warn; int n = 64; for (int i = 0; i < n; i += 2) { float a = i * 6.28318f / n, b = (i + 1) * 6.28318f / n; Stroked(nose + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * px, nose + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * px, 1.8f, 0.85f); } hudColor = plain; }
                    // How far it reaches now, and where the target is on that way.
                    float x = (ahead ? nose.x : W / 2) + (smallPrint ? 118f * glass : 300f), low = (ahead ? nose.y : half) + 95f * big, high = low - 190f * big, over = high - 26f * big; float At(float m) => m <= s.Max ? Mathf.Lerp(low, high, Mathf.InverseLerp(s.Arm.Min, s.Max, m)) : Mathf.Lerp(high, over, (m - s.Max) / Mathf.Max(1f, s.Max));
                    Stroked(new Vector2(x, low), new Vector2(x, high), 1.8f); foreach (float m in new[] { s.Arm.Min, s.Max }) Stroked(new Vector2(x - 9f, At(m)), new Vector2(x + 9f, At(m)), 2.4f);
                    Say(x + 15f, high, "MAX " + Measure.Range(s.Max).ToUpperInvariant(), 0, 0.85f); if (s.Arm.Min > 1f) Say(x + 15f, low, "MIN " + Measure.Range(s.Arm.Min).ToUpperInvariant(), 0, 0.85f);
                    if (s.Sure > s.Arm.Min && s.Sure < s.Max * 0.9f) { float y = At(s.Sure); Stroked(new Vector2(x, y), new Vector2(x, low), 4.5f, 0.75f); Stroked(new Vector2(x - 7f, y), new Vector2(x + 7f, y), 2f); if (y - high > 22f && low - y > 22f) Say(x + 15f, y, "NEZ", 0, 0.85f); }
                    float now = At(s.Far); hudColor = s.Good ? good : warn; Stroked(new Vector2(x - 4f, now), new Vector2(x - 17f, now - 8f), 2.6f); Stroked(new Vector2(x - 4f, now), new Vector2(x - 17f, now + 8f), 2.6f); Say(x - 23f, now, Measure.Range(s.Far).ToUpperInvariant(), 2); hudColor = plain;
                    // In Nose this stands at the target itself, as long as that is in the picture.
                    if (ahead && (smallPrint || !Seen(s.Foe, out var foe) || foe.x < 40 || foe.x > W - 40 || foe.y < 40 || foe.y > viewH - 40)) Hint(nose + new Vector2(0, (smallPrint ? 78f * glass : 120f))); break;
                }
            }
        }

        /// <summary>The part of the screen that a group of targets takes up, with some room around each.</summary>
        private static Rect Around(List<(float X, float Y)> spots, List<int> group, float r)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; foreach (int i in group) { x0 = Mathf.Min(x0, spots[i].X); x1 = Mathf.Max(x1, spots[i].X); y0 = Mathf.Min(y0, spots[i].Y); y1 = Mathf.Max(y1, spots[i].Y); }
            return Rect.MinMaxRect(x0 - r, y0 - r, x1 + r, y1 + r);
        }

        /// <summary>
        /// The selected targets. Each has its own box at its own place. Those whose marks would touch share one label, which says how many they are,
        /// what they are and how far. In the Nose camera it also says whether a missile would reach them, and when those that are on their way get there.
        /// </summary>
        private void Targeted(Track k, Core.Pose p, List<Track> foes, List<(float X, float Y)> spots, Track first, bool cockpit)
        {
            var was = hudColor; int n = foes.Count; var all = new List<int>(); for (int i = 0; i < n; i++) all.Add(i);
            Color Of(Track u) => Against(u, k) ? Hostile : u.Side != "" ? Friendly : was; hudColor = Of(foes[0]);
            var far = new List<float>(); var kinds = new List<string>();
            for (int i = 0; i < n; i++)
            {
                // Two that fly wing to wing get smaller boxes, so that both can be told apart.
                float r = Cluster.Room(spots, i, 20f, 6f); hudColor = Of(foes[i]); Box(new Rect(spots[i].X - r, spots[i].Y - r, r * 2, r * 2), foes[i] == first ? 2.4f : 1.8f);
                far.Add(Vec3.Distance(foes[i].At(time).Pos, p.Pos)); kinds.Add(foes[i].TypeLabel);
            }
            hudColor = Of(foes[0]); var area = Around(spots, all, 20f); float x = area.center.x, top = area.yMin, low = area.yMax; far.Sort();
            string near = Far(far[0]), last = Far(far[n - 1]); if (n > 1 && near != last) { int cut = near.LastIndexOf(' '); near = (cut > 0 && last.EndsWith(near.Substring(cut)) ? near.Substring(0, cut) : near) + " to " + last; }
            var names = kinds.GroupBy(s => s).Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count() : "")).ToList(); if (names.Count > 2) names = new List<string> { names[0], "and " + (n - kinds.Count(s => s == kinds[0])) + " more" };
            if (cockpit)
            {
                Say(x, low + 14, near, 1); for (int i = 0; i < names.Count; i++) Say(x, top - 14 - 22 * (names.Count - 1 - i), names[i], 1); hudColor = was; return;
            }
            Say(x, low + 22, near, 1); for (int i = 0; i < names.Count; i++) Say(x, top - 22 - 25 * (names.Count - 1 - i), names[i], 1);
            // Corners outside of the boxes, so that it can't be mistaken for one of the others.
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) { var c = area.center + new Vector2(a * (area.width / 2 + 7f), b * (area.height / 2 + 7f)); Stroked(c, c - new Vector2(a * 11f, 0), 2.8f); Stroked(c, c - new Vector2(0, b * 11f), 2.8f); }
            Say(x, top - 47f - 25f * (names.Count - 1), n > 1 ? "TGT x" + n : "TGT", 1); var own = hudColor; float line = low + 47f; var s = aimedNow;
            if (foes.Contains(first) && s.Arm != null && s.Aimed && !s.GearDown && (s.Arm.Kind == GameBridge.ArmKind.Missile || s.Arm.Kind == GameBridge.ArmKind.Lased) && s.Hint != "") { hudColor = s.Good ? new Color(0.45f, 1f, 0.55f, own.a) : new Color(1f, 0.72f, 0.3f, own.a); Say(x, line, s.Hint, 1); line += 26f; }
            float soonest = float.MaxValue; int flying = 0;
            foreach (var m in rec.Tracks)
            {
                if (m.Kind != UnitKind.Missile || m.Owner != k.Index || !m.AliveAt(time)) continue;
                foreach (var foe in foes)
                {
                    if (!(m.LockedOn(foe.Index, time) ?? m.Target == foe.Index)) continue;
                    var there = foe.At(time); var q = m.At(time); var way = there.Pos - q.Pos; float gap = way.Length, close = Vec3.Dot(q.Vel - there.Vel, way.Normalized); if (close < 20f) break; flying++; soonest = Mathf.Min(soonest, gap / close); break;
                }
            }
            if (flying > 0 && soonest < 200f) { hudColor = new Color(0.88f, 1f, 0.88f, own.a); Say(x, line, "MSL" + (flying > 1 ? " x" + flying : "") + "  " + soonest.ToString("0") + " s", 1); }
            hudColor = was;
        }
    }
}
