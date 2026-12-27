using System;

namespace Debrief.Core
{
    /// <summary>
    /// When the game has to skip a step of its physics, everything stands still for a moment while the clock goes on. In a recording that is an
    /// aircraft that lags a metre or two behind from one snapshot to the next. Up close it looks like a jerk along the way it flies. Here that
    /// step is spread over the second before and after it, where nobody sees it. The file is not changed.
    /// </summary>
    public static class Hiccups
    {
        private const float Reach = 1f;

        /// <returns>How many steps were smoothed.</returns>
        public static int Smooth(Recording rec) { int n = 0; foreach (var k in rec.Tracks) if (k.IsFlyer || k.Kind == UnitKind.Missile) n += Smooth(k); return n; }

        public static int Smooth(Track k)
        {
            var all = k.Samples; int found = 0; if (all.Count < 9) return 0;
            var speed = new float[all.Count - 1]; for (int i = 0; i < speed.Length; i++) { float h = all[i + 1].T - all[i].T; speed[i] = h > 1e-4f ? Vec3.Distance(all[i].Pos, all[i + 1].Pos) / h : float.NaN; }
            var shift = new Vec3[all.Count]; var near = new float[7];
            for (int i = 3; i + 3 < speed.Length; i++)
            {
                float h = all[i + 1].T - all[i].T; if (h > 0.2f || !(speed[i] > 0f) || all[i].T > k.DestroyedAt) continue;
                bool whole = true; for (int j = 0; j < 7; j++) { near[j] = speed[i - 3 + j]; whole &= !float.IsNaN(near[j]); } if (!whole) continue;
                // The middle of its neighbours: braking, a turn or a crash changes the speed for good, and then this says nothing is wrong.
                Array.Sort(near); float usual = near[3], off = (usual - speed[i]) * h;
                if (usual < 30f || Math.Abs(off) < 0.12f || Math.Abs(off) > 12f || Math.Abs(usual - speed[i]) < 0.04f * usual) continue;
                var missing = (all[i + 1].Pos - all[i].Pos).Normalized * (off * 0.5f); float mid = (all[i].T + all[i + 1].T) * 0.5f; found++;
                for (int j = i; j >= 0 && mid - all[j].T < Reach; j--) shift[j] -= missing * Fade((mid - all[j].T) / Reach);
                for (int j = i + 1; j < all.Count && all[j].T - mid < Reach; j++) shift[j] += missing * Fade((all[j].T - mid) / Reach);
            }
            if (found > 0) for (int i = 0; i < all.Count; i++) { var s = all[i]; s.Pos += shift[i]; all[i] = s; }
            return found;
        }

        private static float Fade(float x) { x = 1f - Math.Min(1f, x); return x * x * (3f - 2f * x); }
    }
}
