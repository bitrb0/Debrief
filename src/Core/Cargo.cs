using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// A vehicle or a container that left a transport aircraft: from which one, when, and where it was in the hold before. The recording only knows it from
    /// the moment it left, but whatever comes out must have been inside.
    /// </summary>
    public sealed class Cargo
    {
        public Track Unit, Carrier; public float T;
        /// <summary>Where it was at that moment, as the aircraft sees it.</summary>
        public Vec3 Left;
        /// <summary>Which one of the cargo of this aircraft it is. The one closest to the ramp is number 0.</summary>
        public int Number;
        /// <summary>Whether it was dropped in flight, and so hangs from parachutes.</summary>
        public bool Airborne;
        public float Lands = float.PositiveInfinity;

        private const float Fall = 9.81f, Reach = 45f;

        public static List<Cargo> All(Recording rec)
        {
            var all = new List<Cargo>(); var from = rec.Tracks.Where(k => k.IsFlyer && k.Samples.Count > 1 && Bays.Hauls(k)).ToList(); if (from.Count == 0) return all;
            foreach (var u in rec.Tracks)
            {
                if (u.IsFlyer || u.Kind == UnitKind.Missile || u.Kind == UnitKind.Building || u.Kind == UnitKind.Ship || u.Samples.Count < 2 || u.Start < 1f || u.ModelKey.StartsWith("Pilot", StringComparison.OrdinalIgnoreCase)) continue;
                Track best = null; float near = Reach;
                foreach (var k in from) { if (u.Start < k.Start + 1f || u.Start >= k.DestroyedAt || u.Start > k.LastSample + 0.5f) continue; float far = Vec3.Distance(u.Samples[0].Pos, k.At(u.Start).Pos); if (far < near) { near = far; best = k; } }
                if (best == null) continue;
                var p = best.At(u.Start); var c = new Cargo { Unit = u, Carrier = best, T = u.Start, Left = Back(p.Rot).Rotate(u.Samples[0].Pos - p.Pos) };
                float drop = 0f; for (float t = 0f; t < 4f; t += 0.5f) drop = Math.Max(drop, u.Samples[0].Pos.Y - u.At(Math.Min(u.LastSample, u.Start + t)).Pos.Y); c.Airborne = drop > 5f; if (c.Airborne) c.Lands = Landing(u);
                all.Add(c);
            }
            foreach (var g in all.GroupBy(c => c.Carrier)) { int n = 0; foreach (var c in g.OrderBy(c => c.T)) c.Number = n++; }
            return all;
        }
        private static Quat Back(Quat q) => new Quat(-q.X, -q.Y, -q.Z, q.W);

        /// <summary>When it stops falling. Infinity when it never does.</summary>
        private static float Landing(Track u)
        {
            float still = float.NaN;
            for (float t = u.Start + 1.5f; t <= Math.Min(u.End, u.LastSample + 1.5f); t += 0.1f)
            {
                if (u.At(t).Vel.Y < -1f) { still = float.NaN; continue; } if (float.IsNaN(still)) still = t; if (t - still >= 0.6f) return still;
            }
            return float.PositiveInfinity;
        }

        // ---- on the way down ----

        /// <summary>
        /// Heard of over the network, a dropped vehicle hangs in the air for a moment where it was let go, jumps after the aircraft and then swings to and fro along its way.
        /// Here it falls as it must have fallen. The file is not changed.
        /// </summary>
        /// <returns>How many needed it.</returns>
        public static int Smooth(Recording rec)
        {
            int n = 0; foreach (var c in All(rec)) if (c.Airborne && c.Steady()) n++; return n;
        }

        private bool Steady()
        {
            var all = Unit.Samples; var p = Carrier.At(T); if (all.Count < 20 || p.Vel.Length < 20f) return false;
            // It has rolled over the length of the ramp by now, so it is this much slower than the aircraft.
            var speed = p.Vel - p.Rot.Rotate(new Vec3(0, 0, 9f)); var start = p.Pos + p.Rot.Rotate(Left); Vec3 Free(float s) => start + speed * s - new Vec3(0, Fall * 0.5f * s * s, 0);
            float end = Math.Min(Lands, Unit.LastSample), worst = 0f; int j = -1;
            for (int i = 1; i < all.Count && all[i].T < T + 1.6f; i++) { float s = all[i].T - T; worst = Math.Max(worst, (all[i].Pos - Free(s)).Length); if (j < 0 && s >= 0.8f) j = i; }
            if (j < 0 || end - T < 3f || worst < 4f) return false;
            // Smooth what comes after the first jumps: on every place a curve through its neighbours within a second.
            var made = new List<Sample>(); int last = all.FindLastIndex(s => s.T <= end); if (last - j < 12) return false;
            for (int i = j; i <= last; i++) { var s = all[i]; float room = Math.Min(0.9f, Math.Max(0f, end - s.T)); if (room > 0.15f) s.Pos = Fit(all, i, j, last, Math.Min(room, 0.35f + (s.T - all[j].T))); made.Add(s); }
            // The network was ahead of the aircraft by a part of a second. That gap closes over the next seconds.
            float t0 = made[0].T; var off = Free(t0 - T) - made[0].Pos; if (off.Length > 25f) off = off.Normalized * 25f;
            for (int i = 0; i < made.Count; i++) { var s = made[i]; float u = Math.Min(1f, (s.T - t0) / 3.5f); s.Pos += off * (1f - u * u * (3f - 2f * u)); made[i] = s; }
            var goal = made[0]; var arrives = (made[Math.Min(4, made.Count - 1)].Pos - made[0].Pos) * (1f / Math.Max(0.01f, made[Math.Min(4, made.Count - 1)].T - made[0].T)); float h = t0 - T; var first = new List<Sample>(); const float Step = 0.05f;
            for (float s = 0f; s < h - 0.01f; s += Step)
            {
                float u = s / h, u2 = u * u, u3 = u2 * u; var at = start * (2 * u3 - 3 * u2 + 1) + speed * (h * (u3 - 2 * u2 + u)) + goal.Pos * (3 * u2 - 2 * u3) + arrives * (h * (u3 - u2));
                first.Add(new Sample { T = T + s, Pos = at, Rot = Quat.Slerp(p.Rot, goal.Rot, u), Flags = all[0].Flags });
            }
            all.RemoveRange(0, last + 1); first.AddRange(made); all.InsertRange(0, first); return true;
        }

        private static Vec3 Fit(List<Sample> all, int i, int from, int to, float reach)
        {
            float t = all[i].T; double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0; var r0 = new Vec3(0, 0, 0); var r1 = r0; var r2 = r0; var here = all[i].Pos;
            for (int j = i; j >= from && t - all[j].T < reach; j--) Take(j); for (int j = i + 1; j <= to && all[j].T - t < reach; j++) Take(j);
            void Take(int j) { double x = (all[j].T - t) / reach, w = 1 - Math.Abs(x * x * x); w = w * w * w; var d = all[j].Pos - here; s0 += w; s1 += w * x; s2 += w * x * x; s3 += w * x * x * x; s4 += w * x * x * x * x; r0 += d * (float)w; r1 += d * (float)(w * x); r2 += d * (float)(w * x * x); }
            double m = s0 * (s2 * s4 - s3 * s3) - s1 * (s1 * s4 - s3 * s2) + s2 * (s1 * s3 - s2 * s2); if (Math.Abs(m) < 1e-7) return here;
            return here + (r0 * (float)((s2 * s4 - s3 * s3) / m) + r1 * (float)((s2 * s3 - s1 * s4) / m) + r2 * (float)((s1 * s3 - s2 * s2) / m));
        }

        // ---- in the hold ----

        /// <summary>Where it is in the hold before it leaves, as the aircraft sees it. False when it is not on board.</summary>
        /// <param name="lengths">How long each piece of the cargo is, in the order in which it leaves.</param>
        /// <param name="middle">The middle of the floor.</param>
        public bool Aboard(float t, float[] lengths, Vec3 middle, out Vec3 at)
        {
            at = default; if (t >= T || t < Carrier.Start || Number >= lengths.Length) return false;
            float all = 0f, before = 0f; for (int i = 0; i < lengths.Length; i++) { all += lengths[i] + Gap; if (i < Number) before += lengths[i] + Gap; }
            var rest = middle; rest.Z += -all * 0.5f + before + (lengths[Number] + Gap) * 0.5f;
            // It rolls out by its own weight once the ramp is open: slow at first, and then quicker and quicker.
            float way = rest.Z - Left.Z, takes = (float)Math.Sqrt(Math.Max(0f, 2f * way / Fall)); if (!Airborne) takes = Math.Max(takes, way / 5f); float u = takes > 0.05f ? Math.Max(0f, 1f - (T - t) / takes) : 0f; u *= u;
            at = rest + (Left - rest) * u; return true;
        }
        private const float Gap = 0.4f;
    }
}
