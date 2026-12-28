using System;

namespace Debrief.Core
{
    /// <summary>
    /// A calm companion of something that rolls or spins: where it is going, and an "up" that stays with the horizon. Measured against
    /// the horizon alone, "up" jumps to the other side the moment the nose passes straight up or straight down. Here it is carried along
    /// through such a moment and turned back to the horizon slowly, so there is never a jump. Worked out once for the whole flight,
    /// so that every moment always looks the same.
    /// </summary>
    public sealed class Steady
    {
        private const float Step = 0.1f, Most = 70f;
        private readonly Vec3[] ways, ups; private readonly float[] leans; private readonly float start;

        public Steady(Track k)
        {
            start = k.Start; float end = Math.Min(k.LastSample, k.End); int n = Math.Max(1, Math.Min(200000, (int)((end - start) / Step) + 2));
            var noses = new Vec3[n]; ways = new Vec3[n]; ups = new Vec3[n]; leans = new float[n]; var tilt = new float[n];
            var last = new Vec3(0, 0, 1);
            for (int i = 0; i < n; i++)
            {
                float t = Math.Min(end, start + i * Step); var p = k.At(t);
                // A wreck tumbles, so there its path counts and not its nose.
                bool gone = t >= k.DestroyedAt; var way = gone ? (p.Vel.Length > 8f ? p.Vel.Normalized : last) : p.Rot.Rotate(new Vec3(0, 0, 1)); if (way.Length < 0.5f) way = last;
                noses[i] = last = way;
            }
            for (int i = 0; i < n; i++)
            {
                var sum = new Vec3(0, 0, 0); for (int j = -4; j <= 4; j++) sum += noses[Math.Max(0, Math.Min(n - 1, i + j))] * (5 - Math.Abs(j));
                ways[i] = sum.Length > 0.5f ? sum.Normalized : noses[i];
            }
            for (int i = 0; i < n; i++)
            {
                var way = ways[i]; Vec3 level = Across(new Vec3(0, 1, 0), way), up;
                if (i == 0) up = level.Length > 0.02f ? level.Normalized : Across(Math.Abs(way.X) < 0.7f ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1), way).Normalized;
                else
                {
                    up = Across(ups[i - 1], way); up = up.Length > 1e-3f ? up.Normalized : ups[i - 1];
                    float flat = level.Length;
                    if (flat > 0.02f)
                    {
                        // Back to the horizon: the more there is of one, the faster.
                        float off = Turn(up, level.Normalized, way), by = Math.Min(Math.Abs(off), Math.Min(Most, 8f + Math.Abs(off) * 1.6f) * flat * flat * Step); up = Spun(up, way, off < 0f ? -by : by);
                    }
                }
                ups[i] = up;
                float t = Math.Min(end, start + i * Step); tilt[i] = !k.IsFlyer || t >= k.DestroyedAt ? 0f : (float)Math.Sin(Turn(up, Across(k.At(t).Rot.Rotate(new Vec3(0, 1, 0)), way), way) * Math.PI / 180);
            }
            for (int i = 0; i < n; i++) { float sum = 0f, all = 0f; for (int j = -7; j <= 7; j++) { float much = 8 - Math.Abs(j); sum += tilt[Math.Max(0, Math.Min(n - 1, i + j))] * much; all += much; } leans[i] = sum / all; }
        }

        /// <summary>Which way it goes, and the calm "up" that belongs to it.</summary>
        /// <param name="lean">How much its wings lean, -1 to 1. Upside down counts as level, so a barrel roll only rocks it.</param>
        public void At(float t, out Vec3 way, out Vec3 up, out float lean)
        {
            float x = Math.Max(0f, Math.Min(ways.Length - 1, (t - start) / Step)); int i = Math.Min(ways.Length - 1, (int)x), j = Math.Min(ways.Length - 1, i + 1); float u = x - i;
            way = (ways[i] * (1 - u) + ways[j] * u).Normalized; up = Across(ups[i] * (1 - u) + ups[j] * u, way).Normalized; lean = leans[i] + (leans[j] - leans[i]) * u;
        }

        private static Vec3 Across(Vec3 v, Vec3 way) => v - way * Vec3.Dot(v, way);
        private static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        /// <summary>How far one direction has to turn around an axis to become another, -180 to 180 degrees.</summary>
        private static float Turn(Vec3 from, Vec3 to, Vec3 axis) => (float)(Math.Atan2(Vec3.Dot(Cross(from, to), axis), Vec3.Dot(from, to)) * 180 / Math.PI);
        public static Vec3 Spun(Vec3 v, Vec3 axis, float degrees) { double r = degrees * Math.PI / 180; return v * (float)Math.Cos(r) + Cross(axis, v) * (float)Math.Sin(r) + axis * (Vec3.Dot(axis, v) * (float)(1 - Math.Cos(r))); }
    }
}
