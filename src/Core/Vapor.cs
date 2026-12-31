using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>The outline of an aircraft seen from above, as far as vapor needs it: x to the right, y up, z to the nose, all in metres from its middle.</summary>
    public sealed class Outline
    {
        /// <summary>From the root of the right wing to its tip: how far out, front edge, rear edge, height.</summary>
        public float[] X, Front, Rear, Y; /// <summary>The lowest point of the aircraft there, or nothing when it is not known.</summary>
        public float[] Under; public float Length, Nose, Tail;

        /// <summary>A swept wing of the usual kind, for when nothing better is known.</summary>
        public static Outline Usual(float length)
        {
            const int n = 24; var o = new Outline { X = new float[n], Front = new float[n], Rear = new float[n], Y = new float[n], Length = length, Nose = length * 0.5f, Tail = -length * 0.5f };
            for (int i = 0; i < n; i++) { float u = i / (n - 1f); o.X[i] = length * (0.06f + 0.26f * u); o.Front[i] = length * (0.12f - 0.27f * u); o.Rear[i] = length * (-0.26f + 0.02f * u); }
            return o;
        }
        public (float X, float Front, float Rear, float Y) At(float u) { float at = Math.Max(0f, Math.Min(1f, u)) * (X.Length - 1); int i = Math.Min((int)at, X.Length - 2); float k = at - i; float L(float[] a) => a[i] + (a[i + 1] - a[i]) * k; return (L(X), L(Front), L(Rear), L(Y)); }
    }

    /// <summary>Finds the wings in two shadows of an aircraft, one from above and one from the front.</summary>
    public static class Shadow
    {
        /// <param name="above">Whether something is there: cells to the side of the middle, and cells from the tail (0) to the nose.</param>
        /// <param name="ahead">The same from the front: cells to the side, and cells from the bottom to the top.</param>
        /// <param name="n">Cells across. The middle of the aircraft is in the middle.</param> <param name="cell">Metres.</param>
        /// <returns>Nothing when there are no wings to be seen.</returns>
        public static Outline Read(Func<int, int, bool> above, Func<int, int, bool> ahead, int n, float cell)
        {
            int half = n / 2, low = n, high = -1; var front = new int[half]; var rear = new int[half]; int tip = -1;
            for (int z = 0; z < n; z++) for (int x = 0; x < 3; x++) if (above(x, z)) { low = Math.Min(low, z); high = Math.Max(high, z); }
            if (high < low) return null; float length = (high - low + 1) * cell;
            for (int x = half - 1; x >= 0; x--)
            {
                int bestFrom = -1, bestTo = -2;
                for (int z = 0; z < n; z++)
                {
                    if (!above(x, z)) continue; int from = z; while (z + 1 < n && above(x, z + 1)) z++;
                    // From the tip inwards it stays with the wing, also where the tail reaches as far out.
                    if (tip < 0 ? z - from > bestTo - bestFrom : z >= rear[x + 1] - 1 && from <= front[x + 1] + 1 && z - from > bestTo - bestFrom) { bestFrom = from; bestTo = z; }
                }
                if (bestTo < bestFrom) { if (tip < 0) continue; front[x] = front[x + 1]; rear[x] = rear[x + 1]; continue; }
                if (tip < 0) tip = x; front[x] = bestTo; rear[x] = bestFrom;
            }
            if (tip * cell < 1.5f) return null;
            // A missile on the tip is longer than the wing is deep there.
            int inner = tip * 9 / 10; for (int x = tip; x > inner; x--) if (front[x] - rear[x] > 1.5f * (front[inner] - rear[inner]) || front[x] - front[inner] > 2) tip = x - 1;
            float[] F = Even(front, tip), R = Even(rear, tip); int root = 0;
            for (int x = tip - 1; x >= 0; x--)
            {
                // The rear edge never sweeps back that steeply on the way to the body: that is the tail.
                R[x] = Math.Max(R[x], R[x + 1] - 0.8f);
                if (x * cell < 0.045f * length || x < tip * 0.7f && (F[x] - F[Math.Min(tip, x + 3)] > 12f || (F[x] - R[x]) * cell > 0.6f * length)) { root = x + 1; break; }
            }
            // The height of the wing: a line through its outer part, where neither body nor tail is in the way.
            var points = new List<(float X, float Y)>(); for (int x = tip * 55 / 100; x <= tip * 93 / 100; x++) for (int y = n - 1; y >= 0; y--) if (ahead(x, y)) { points.Add((x * cell, (y + 1 - half) * cell)); break; }
            var slopes = new List<float>(); for (int i = 0; i < points.Count; i++) for (int j = i + 3; j < points.Count; j++) slopes.Add((points[j].Y - points[i].Y) / (points[j].X - points[i].X)); slopes.Sort(); float slope = slopes.Count > 0 ? Math.Max(-0.4f, Math.Min(0.4f, slopes[slopes.Count / 2])) : 0f;
            var bases = new List<float>(); foreach (var p in points) bases.Add(p.Y - slope * p.X); bases.Sort(); float level = bases.Count > 0 ? bases[bases.Count / 2] : 0f;
            const int m = 24; var o = new Outline { X = new float[m], Front = new float[m], Rear = new float[m], Y = new float[m], Under = new float[m], Length = length, Nose = (high + 1 - half) * cell, Tail = (low - half) * cell };
            for (int i = 0; i < m; i++) { float at = root + (tip - root) * i / (m - 1f); int x = Math.Min((int)at, tip - 1); float k = at - x; o.X[i] = (at + 0.5f) * cell; o.Front[i] = (F[x] + (F[x + 1] - F[x]) * k + 1 - half) * cell; o.Rear[i] = (R[x] + (R[x + 1] - R[x]) * k - half) * cell; o.Y[i] = level + slope * o.X[i]; int b = 0; while (b < n && !ahead(x, b)) b++; o.Under[i] = b < n ? (b - half) * cell : o.Y[i] - 9f; }
            return o;
        }

        /// <summary>Without what sticks out in single places, like a missile under the wing.</summary>
        private static float[] Even(int[] a, int tip)
        {
            int wide = Math.Max(2, tip / 12); var o = new float[a.Length]; var some = new List<int>();
            for (int x = 0; x <= tip; x++) { some.Clear(); int w = Math.Min(wide, Math.Min(x, tip - x)); for (int k = -w; k <= w; k++) some.Add(a[x + k]); some.Sort(); o[x] = some[some.Count / 2]; }
            return o;
        }
    }

    /// <summary>What the air around an aircraft does at one moment, each 0 to 1.</summary>
    public struct Damp
    {
        /// <summary>Sheets on the wings, ropes from the wing roots, lines behind the tips, and the cloud near the speed of sound.</summary>
        public float Sheet, Rope, Tip, Cone;
        /// <summary>0 for a slow wing, 1 for one that has a shock standing on it.</summary>
        public float Swift;
        /// <summary>How hard the wings pull beyond what keeps the aircraft up. Below 0 when it is pushed down.</summary>
        public float Lift;

        /// <param name="load">In g.</param> <param name="angle">Degrees between the nose and the way it flies.</param> <param name="mach">1 is the speed of sound.</param> <param name="height">Metres above the sea.</param>
        public static Damp Of(float load, float angle, float mach, float height)
        {
            // Air is damp near the ground and dry high up.
            float damp = 1f - Rise(3500f, 9500f, height), pull = Math.Max(-1f, Math.Min(1f, (load - 1f) / 4f)); load = Math.Abs(load); angle = Math.Abs(angle); float fast = Rise(0.3f, 0.62f, mach), near = 1f - Math.Min(1f, Math.Abs(mach - 0.985f) / 0.055f);
            // Close to the speed of sound a gentle turn is already enough.
            float early = 1.6f * Rise(0.8f, 0.95f, mach) * (1f - Rise(1.02f, 1.12f, mach));
            return new Damp { Sheet = damp * fast * Rise(4.2f - early, 8.2f - early, load), Rope = damp * Rise(0.22f, 0.4f, mach) * Math.Max(Rise(9f, 20f, angle) * Rise(2f, 4f, load), 0.8f * Rise(5.5f, 8.5f, load)), Tip = damp * fast * Rise(2.8f, 5.5f, load), Swift = Rise(0.74f, 0.92f, mach), Lift = pull, Cone = (1f - Rise(2200f, 6500f, height)) * near * near * (3f - 2f * near) };
        }
        public static float Rise(float a, float b, float x) { x = Math.Max(0f, Math.Min(1f, (x - a) / (b - a))); return x * x * (3f - 2f * x); }
    }

    /// <summary>The thin lines that wing tips leave in the air. Worked out anew for every moment from the time alone. Lights and colors come later.</summary>
    public sealed class Vapor
    {
        private const int Along = 90, Around = 9;
        /// <summary>Metres per second. The speed of the aircraft itself would let the pattern jump whenever that changes.</summary>
        private const float Flow = 240f;
        public readonly List<int> Faces = new List<int>(); public Vec3[] Points, Normals; public float[] Solid;

        public Vapor()
        {
            int n = 0; for (int k = 0; k < 4; k++) { for (int i = 0; i + 1 < Along; i++) for (int j = 0; j < Around; j++) { int p = n + i * (Around + 1) + j; Faces.Add(p); Faces.Add(p + Around + 1); Faces.Add(p + 1); Faces.Add(p + 1); Faces.Add(p + Around + 1); Faces.Add(p + Around + 2); } n += Along * (Around + 1); }
            Points = new Vec3[n]; Normals = new Vec3[n]; Solid = new float[n];
        }

        /// <summary>The lines behind the tips.</summary>
        /// <param name="tip">Where the tip of the left (-1) or right (1) wing was so many seconds ago, on the map.</param>
        /// <param name="much">How strong the line was when the wing passed there, so many seconds ago, 0 to 1. A line starts at the tip and grows with the flight, and what was made stays behind.</param>
        /// <param name="eye">The camera, on the map.</param>
        public void Trail(Func<float, float> much, float t, int seed, Vec3 eye, Func<int, float, Vec3> tip) => Tips(much, t, seed, eye, tip);
        /// <summary>How long the strongest line hangs in the air, in seconds.</summary>
        public const float Hangs = 2.6f; private readonly float[] force = new float[Along];

        /// <summary>The thin lines behind the tips. They stay in the air where they were made, and curl up as they get old.</summary>
        private void Tips(Func<float, float> was, float t, int seed, Vec3 eye, Func<int, float, Vec3> tip)
        {
            int n = 0; float most = 0f; if (was != null && tip != null) for (int i = 0; i < Along; i++) { float s = i / (Along - 1f); most = Math.Max(most, force[i] = was(s * s * Hangs)); } if (most < 0.01f) { Array.Clear(Solid, 0, Solid.Length); return; }
            for (int k = 0; k < 4; k++)
            {
                int side = k % 2 == 0 ? -1 : 1; bool core = k >= 2; 
                for (int i = 0; i < Along; i++)
                {
                    float along = i / (Along - 1f), age = along * along * Hangs, much = force[i], lasts = 0.4f + (Hangs - 0.4f) * much, s = (float)Math.Sqrt(Math.Min(1f, age / lasts)), left = t - age, own = seed * 2.3f + side * 11f; var at = tip(side, age); var ahead = tip(side, Math.Max(0f, age - 0.01f)) - tip(side, age + 0.01f); ahead = ahead.Length > 0.01f ? ahead.Normalized : new Vec3(0, 0, 1);
                    Vec3 x = Vec3.Cross(new Vec3(0, 1, 0), ahead); x = x.Length > 0.01f ? x.Normalized : new Vec3(1, 0, 0); var y = Vec3.Cross(ahead, x); float mark = (float)((left * (double)Flow) % 65536.0), wild = Damp.Rise(0.05f, 0.9f, s), curl = 0.6f * wild;
                    at += x * (curl * ((Noise(mark * 0.16f, own, 1f) - 0.5f) * 2.4f + 0.45f * (float)Math.Cos(mark * 0.8f + age * 9f))) + y * (curl * ((Noise(mark * 0.16f, own, 7f) - 0.5f) * 2.4f + 0.45f * (float)Math.Sin(mark * 0.8f + age * 9f)));
                    float r = (0.05f + 0.24f * (float)Math.Sqrt(s) * (0.6f + 0.8f * Noise(mark * 0.5f, own, 5f))) * (core ? 0.5f : 1f), solid = Math.Min(1f, much * 1.5f) * Damp.Rise(0f, 0.02f, s) * (float)Math.Pow(1f - s, 1.3f) * (core ? 0.6f : 0.34f) * (0.5f + 0.9f * Noise(mark * 0.35f, own, 3f));
                    // Flat, always facing the camera, and soft toward both sides.
                    var look = (eye - at).Normalized; var flank = Vec3.Cross(ahead, look); flank = flank.Length > 0.01f ? flank.Normalized : x;
                    for (int j = 0; j <= Around; j++, n++) { float q = 2f * j / Around - 1f; Points[n] = at + flank * (q * 1.7f * r); Normals[n] = flank * q + look * (float)Math.Sqrt(1f - q * q); Solid[n] = Math.Min(0.9f, solid * 1.5f) * Math.Max(0f, (float)Math.Exp(-3f * q * q) - 0.0498f); }
                }
            }
        }

        /// <summary>Soft noise in three directions, 0 to 1.</summary>
        public static float Noise(float x, float y, float z)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y), iz = (int)Math.Floor(z); float fx = x - ix, fy = y - iy, fz = z - iz; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float H(int a, int b, int c) { uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u; h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
            float M(float a, float b, float u) => a + (b - a) * u;
            return M(M(M(H(ix, iy, iz), H(ix + 1, iy, iz), fx), M(H(ix, iy + 1, iz), H(ix + 1, iy + 1, iz), fx), fy), M(M(H(ix, iy, iz + 1), H(ix + 1, iy, iz + 1), fx), M(H(ix, iy + 1, iz + 1), H(ix + 1, iy + 1, iz + 1), fx), fy), fz);
        }
    }
}
