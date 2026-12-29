using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// Where another player's aircraft is, the game only hears from the network and has to guess between two messages. The guess is right to the
    /// side, but along the way it flies it jumps a few metres ahead and back, many times a second. In a formation that looks like a rubber
    /// band. Here each position is moved along that way to where the second around it says it was. The file is not changed.
    /// </summary>
    public static class Relayed
    {
        /// <summary>Seconds to each side that are looked at.</summary>
        private const float Reach = 1.4f, Gap = 0.3f, Slow = 25f;

        /// <returns>How many units were steadied.</returns>
        public static int Smooth(Recording rec) { int n = 0; System.Threading.Tasks.Parallel.ForEach(rec.Tracks, k => { if (k.IsFlyer && Smooth(k)) System.Threading.Interlocked.Increment(ref n); }); return n; }

        public static bool Smooth(Track k)
        {
            var all = k.Samples; int n = all.Count; if (n < 20) return false;
            // Flown on this computer or by it, the steps are even, and then nothing here is touched.
            if (Unrest(k) < 0.04f) return false;
            var shift = new Vec3[n]; int from = 0;
            while (from < n)
            {
                // One piece without gaps, and not across the moment in which it is destroyed.
                int to = from; while (to + 1 < n && all[to + 1].T - all[to].T < Gap && !(all[to].T < k.DestroyedAt && all[to + 1].T >= k.DestroyedAt)) to++;
                if (to - from >= 12 && !(all[from].T >= k.DestroyedAt)) for (int i = from; i <= to; i++) shift[i] = Shift(all, i, from, to);
                from = to + 1;
            }
            for (int i = 0; i < n; i++) { var s = all[i]; s.Pos += shift[i]; all[i] = s; }
            return true;
        }

        /// <summary>How far a position is off the line between its neighbours, along the way it flies. The middle value of all, in metres.</summary>
        public static float Unrest(Track k)
        {
            var all = k.Samples; var off = new List<float>();
            for (int i = 1; i + 1 < all.Count && !(all[i + 1].T >= k.DestroyedAt); i++)
            {
                Sample a = all[i - 1], b = all[i], c = all[i + 1]; float h = c.T - a.T; if (h > 2f * Gap || h < 1e-3f) continue; var way = c.Pos - a.Pos; float far = way.Length; if (far < Slow * h) continue;
                off.Add(Math.Abs(Vec3.Dot(b.Pos - (a.Pos + way * ((b.T - a.T) / h)), way * (1f / far))));
            }
            if (off.Count < 20) return 0f; off.Sort(); return off[off.Count / 2];
        }

        private static Vec3 Shift(List<Sample> all, int i, int from, int to)
        {
            float t = all[i].T; int a = i, b = i; while (a > from && t - all[a - 1].T < Reach) a--; while (b < to && all[b + 1].T - t < Reach) b++;
            var way = all[b].Pos - all[a].Pos; float far = way.Length, whole = all[b].T - all[a].T; if (b - a < 8 || far < Slow * whole) return default;
            // Which way it flies right here, from close by but not from the next sample alone.
            int c = Math.Max(a, i - 4), d = Math.Min(b, i + 4); way = (all[d].Pos - all[c].Pos).Normalized; int n = b - a + 1; var x = new double[n]; var y = new double[n]; var w = new double[n];
            for (int j = 0; j < n; j++) { var s = all[a + j]; x[j] = (s.T - t) / Reach; y[j] = Vec3.Dot(s.Pos - all[i].Pos, way); double e = 1 - Math.Abs(x[j] * x[j] * x[j]); w[j] = Math.Max(0, e * e * e); }
            double value = 0, spread = 0; var trust = new double[n]; for (int j = 0; j < n; j++) trust[j] = 1;
            // A speed that changes evenly. Whatever does not fit counts less in the next round.
            for (int round = 0; round < 3; round++)
            {
                double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0, r0 = 0, r1 = 0, r2 = 0;
                for (int j = 0; j < n; j++) { double g = w[j] * trust[j], q = x[j] * x[j]; s0 += g; s1 += g * x[j]; s2 += g * q; s3 += g * q * x[j]; s4 += g * q * q; r0 += g * y[j]; r1 += g * x[j] * y[j]; r2 += g * q * y[j]; }
                double m = s0 * (s2 * s4 - s3 * s3) - s1 * (s1 * s4 - s3 * s2) + s2 * (s1 * s3 - s2 * s2); if (Math.Abs(m) < 1e-9) return default;
                value = (r0 * (s2 * s4 - s3 * s3) - s1 * (r1 * s4 - s3 * r2) + s2 * (r1 * s3 - s2 * r2)) / m;
                double v1 = (s0 * (r1 * s4 - r2 * s3) - r0 * (s1 * s4 - s3 * s2) + s2 * (s1 * r2 - r1 * s2)) / m, v2 = (s0 * (s2 * r2 - s3 * r1) - s1 * (s1 * r2 - r1 * s2) + r0 * (s1 * s3 - s2 * s2)) / m;
                if (round == 2) break; var rest = new double[n]; for (int j = 0; j < n; j++) rest[j] = Math.Abs(y[j] - value - v1 * x[j] - v2 * x[j] * x[j]);
                var order = (double[])rest.Clone(); Array.Sort(order); spread = Math.Max(0.05, order[n / 2] * 5); for (int j = 0; j < n; j++) { double e = rest[j] / spread; trust[j] = e >= 1 ? 0 : (1 - e * e) * (1 - e * e); }
            }
            // The first and the last place are known best: there it was launched, and there it hit.
            float ends = Math.Min(1f, Math.Min(t - all[from].T, all[to].T - t) / 0.5f); return way * ((float)Math.Max(-15, Math.Min(15, value)) * ends);
        }
    }
}
