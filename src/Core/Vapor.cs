using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>The outline of an aircraft seen from above, as far as vapor needs it: x to the right, y up, z to the nose, all in metres from its middle.</summary>
    public sealed class Outline
    {
        /// <summary>From the root of the right wing to its tip: how far out, front edge, rear edge, height.</summary>
        public float[] X, Front, Rear, Y; public float Length, Nose, Tail;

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
            const int m = 24; var o = new Outline { X = new float[m], Front = new float[m], Rear = new float[m], Y = new float[m], Length = length, Nose = (high + 1 - half) * cell, Tail = (low - half) * cell };
            for (int i = 0; i < m; i++) { float at = root + (tip - root) * i / (m - 1f); int x = Math.Min((int)at, tip - 1); float k = at - x; o.X[i] = (at + 0.5f) * cell; o.Front[i] = (F[x] + (F[x + 1] - F[x]) * k + 1 - half) * cell; o.Rear[i] = (R[x] + (R[x + 1] - R[x]) * k - half) * cell; o.Y[i] = level + slope * o.X[i]; }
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

        /// <param name="load">In g.</param> <param name="angle">Degrees between the nose and the way it flies.</param> <param name="mach">1 is the speed of sound.</param> <param name="height">Metres above the sea.</param>
        public static Damp Of(float load, float angle, float mach, float height)
        {
            // Air is damp near the ground and dry high up.
            float damp = 1f - Rise(3500f, 9500f, height); load = Math.Abs(load); angle = Math.Abs(angle); float fast = Rise(0.3f, 0.62f, mach), near = 1f - Math.Min(1f, Math.Abs(mach - 0.985f) / 0.055f);
            // Close to the speed of sound a gentle turn is already enough.
            float early = 1.6f * Rise(0.8f, 0.95f, mach) * (1f - Rise(1.02f, 1.12f, mach));
            return new Damp { Sheet = damp * fast * Rise(4.2f - early, 8.2f - early, load), Rope = damp * Rise(0.22f, 0.4f, mach) * Math.Max(Rise(9f, 20f, angle) * Rise(2f, 4f, load), 0.8f * Rise(5.5f, 8.5f, load)), Tip = damp * fast * Rise(2.8f, 5.5f, load), Cone = (1f - Rise(2200f, 6500f, height)) * near * near * (3f - 2f * near) };
        }
        public static float Rise(float a, float b, float x) { x = Math.Max(0f, Math.Min(1f, (x - a) / (b - a))); return x * x * (3f - 2f * x); }
    }

    /// <summary>
    /// Vapor as it looks on photographs, made of many thin and half see-through layers. It is worked out anew for every moment from the time alone. Lights and
    /// colors come later.
    /// </summary>
    public sealed class Vapor
    {
        private const int Stations = 40, Chords = 46, Layers = 10, Along = 90, Around = 9, Spokes = 72, Rings = 26, Shells = 20;
        /// <summary>Metres per second. The speed of the aircraft itself would let the pattern jump whenever that changes.</summary>
        private const float Flow = 240f;
        public readonly List<int> Faces = new List<int>(); public Vec3[] Points = new Vec3[0], Normals; public float[] Solid;
        private readonly int sheets, ropes, tips, cone;
        /// <summary>From here on points are measured on the map, and those before from the aircraft.</summary>
        public int MapFrom => tips;

        public Vapor()
        {
            int n = 0; void Grid(int a, int b, bool closed) { for (int i = 0; i + 1 < a; i++) for (int j = 0; j + 1 < b; j++) { int p = n + i * b + j; Faces.Add(p); Faces.Add(p + b); Faces.Add(p + 1); Faces.Add(p + 1); Faces.Add(p + b); Faces.Add(p + b + 1); } n += a * b; }
            sheets = n; for (int k = 0; k < 2 * Layers; k++) Grid(Stations, Chords, false); ropes = n; for (int k = 0; k < 4; k++) Grid(Along, Around + 1, true); cone = n; for (int k = 0; k < Shells; k++) Grid(Rings, Spokes + 1, true); Grid(8, Spokes + 1, true);
            tips = n; for (int k = 0; k < 4; k++) Grid(Along, Around + 1, true); Points = new Vec3[n]; Normals = new Vec3[n]; Solid = new float[n];
        }

        /// <summary>All that sits on the aircraft, measured from its middle.</summary>
        /// <param name="seed">Any number, so that no two aircraft look the same.</param>
        public void Make(Outline o, Damp d, float t, int seed)
        {
            System.Threading.Tasks.Parallel.Invoke(() => Sheets(o, d.Sheet, t, seed, -1), () => Sheets(o, d.Sheet, t, seed, 1), () => { Ropes(o, d.Rope, t, seed); Cone(o, d.Cone * (1f - 0.45f * d.Sheet), t, seed); });
        }

        /// <summary>The lines behind the tips.</summary>
        /// <param name="tip">Where the tip of the left (-1) or right (1) wing was so many seconds ago, on the map.</param>
        public void Trail(Damp d, float t, int seed, Func<int, float, Vec3> tip) => Tips(d.Tip, t, seed, tip);

        private void Sheets(Outline o, float much, float t, int seed, int side)
        {
            int half = (ropes - sheets) / 2, n = side < 0 ? sheets : sheets + half; if (much < 0.01f) { Array.Clear(Solid, n, half); return; }
            // A turn wets the inner wing first. The more of it, the further out and back it goes.
            float reach = 0.55f + 0.5f * much, dense = Math.Min(1f, much * 1.7f);
                for (int l = 0; l < Layers; l++)
                {
                    float h = (l + 0.5f) / Layers;
                    for (int i = 0; i < Stations; i++)
                    {
                        float u = i / (Stations - 1f); var (x, front, rear, y) = o.At(u); float chord = Math.Max(0.2f, front - rear), own = seed * 7.3f + side * 31f;
                        // Its rear edge is torn, and the tears move on slowly.
                        float torn = Noise(x * 1.1f + own, t * 1.7f, 3f) * 0.75f + Noise(x * 3.1f + own, t * 4.3f, 9f) * 0.4f, ends = 1f + (0.02f + 0.55f * much) * (0.25f + torn) + 0.10f * Noise(x * 6f + own, t * 7f + l, 4f), outer = (1f - Damp.Rise(reach - 0.22f, reach, u)) * (0.6f + 0.4f * Damp.Rise(0f, 0.1f, u));
                        for (int j = 0; j < Chords; j++, n++)
                        {
                            float s = 0.03f + 1.75f * j / (Chords - 1f), z = front - s * chord;
                            // The flow draws lines into it, and lumps come and go.
                            float streak = Noise(x * 4.5f + own, (z + t * Flow * 0.27f) * 0.22f, l * 0.35f), lump = Noise(x * 0.9f + own, (z + t * Flow * 0.08f) * 0.45f, l * 0.6f + t * 1.5f);
                            float thick = Math.Min(chord, 5f) * (0.03f + (0.20f + 0.34f * much * (1f - u)) * (float)Math.Sqrt(s) + 0.12f * Math.Max(0f, s - 0.7f)) * (0.5f + 0.7f * much) * (0.7f + 0.6f * lump);
                            float solid = Damp.Rise(0.02f, 0.30f - 0.12f * much, s) * (1f - Damp.Rise(ends - 0.30f, ends, s)) * outer * (0.35f + 0.9f * lump) * (0.55f + 0.75f * streak), bell = 1f - h * h * 0.9f;
                            Points[n] = new Vec3(side * x, y + 0.04f + thick * h + 0.25f * thick * (lump - 0.5f), z); Normals[n] = new Vec3(1.8f * (streak - 0.5f), 0.35f + 0.65f * h, 2.4f * (lump - 0.5f)).Normalized; Solid[n] = 1f - (float)Math.Pow(1f - Math.Min(0.88f, solid * dense * 0.95f), bell * 1.25f / Layers);
                        }
                    }
                }
        }

        /// <summary>The two ropes that roll up where the front edge of the wing meets the body.</summary>
        private void Ropes(Outline o, float much, float t, int seed)
        {
            int n = ropes; if (much < 0.01f) { Array.Clear(Solid, ropes, cone - ropes); return; } var (x0, front, rear, y0) = o.At(0f); float far = (front - o.Tail) * (0.9f + 0.7f * much), chord = front - rear;
            for (int k = 0; k < 4; k++)
            {
                int side = k % 2 == 0 ? -1 : 1; bool core = k >= 2;
                for (int i = 0; i < Along; i++)
                {
                    float s = i / (Along - 1f), back = s * far, own = seed * 3.1f + side * 5f, wild = Damp.Rise(0.35f, 0.95f, s); float twist = back * 1.9f - t * 22f, sway = 0.05f + 0.30f * wild;
                    float cx = side * (x0 * 0.72f + 0.10f * back + sway * (Noise(back * 0.35f, t * 3f, own) - 0.5f) * 2.2f + 0.16f * wild * (float)Math.Cos(twist)), cy = y0 + 0.22f + 0.05f * back + sway * (Noise(back * 0.35f, t * 3f, own + 9f) - 0.5f) * 2f + 0.16f * wild * (float)Math.Sin(twist), cz = front + 0.12f * chord - back;
                    float r = (0.05f + 0.055f * back + 0.16f * wild * Noise(back * 0.8f, t * 12f, own + 4f)) * (core ? 0.55f : 1f), solid = much * Damp.Rise(0f, 0.06f, s) * (1f - Damp.Rise(0.55f + 0.3f * much, 1f, s)) * (core ? 0.55f : 0.30f) * (0.55f + 0.9f * Noise(back * 1.4f + t * 12f, own, 2f));
                    for (int j = 0; j <= Around; j++, n++) { double a = j * 2 * Math.PI / Around; var way = new Vec3((float)Math.Cos(a), (float)Math.Sin(a), 0); Points[n] = new Vec3(cx, cy, cz) + way * r; Normals[n] = way; Solid[n] = Math.Min(0.8f, solid); }
                }
            }
        }

        /// <summary>The cloud at the speed of sound: soft at the front, wide, and cut off sharply where the shock stands.</summary>
        private void Cone(Outline o, float much, float t, int seed)
        {
            int n = cone; if (much < 0.01f) { Array.Clear(Solid, cone, tips - cone); return; } float size = o.Length * (0.27f + 0.17f * much), rear = o.At(0.2f).Rear + o.Length * 0.03f, deep = size * 0.62f, own = seed * 1.7f;
            // Thin and pointed where the shock ends, thick around the aircraft.
            for (int l = 0; l < Shells; l++)
            {
                float shell = 1f - 0.80f * (float)Math.Pow(l / (Shells - 1f), 0.8f);
                for (int i = 0; i < Rings; i++)
                {
                    float v = i / (Rings - 1f), r = size * shell * (0.13f + 0.87f * (float)Math.Pow(v, 1.12f)), z = rear + deep * (1f - v) * (0.80f + 0.20f * shell);
                    for (int j = 0; j <= Spokes; j++, n++)
                    {
                        double a = (j % Spokes) * 2 * Math.PI / Spokes; float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a), rough = Noise(ca * 1.6f + own, sa * 1.6f, v * 1.4f + t * 2.5f), fine = Noise(ca * 5f + own, sa * 5f, v * 3f + t * 6f + l * 0.7f), edge = 1f + (0.07f * (rough - 0.5f) + 0.10f * (fine - 0.5f) * (l == 0 ? 0.2f : 1f)) * v;
                        Points[n] = new Vec3(ca * r * edge, sa * r * edge, z); Normals[n] = new Vec3(ca * 0.8f, sa * 0.8f, 0.6f);
                        // Faint in front, and full just before the edge.
                        Solid[n] = Math.Min(0.4f, much * (float)Math.Pow(v, 1.5f) * (0.55f + 0.6f * rough) * (0.7f + 0.6f * fine) * (l == 0 ? 0.15f : 0.14f * (1f - 0.72f * Damp.Rise(0.6f, 1f, v))));
                    }
                }
            }
            // The rear face, seen from behind as a flat disc with a hole for the aircraft.
            for (int i = 0; i < 8; i++) { float v = i / 7f, r = size * (0.12f + 0.88f * v); for (int j = 0; j <= Spokes; j++, n++) { double a = (j % Spokes) * 2 * Math.PI / Spokes; float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a), rough = Noise(ca * 2.2f + own, sa * 2.2f, 2.4f + t * 2.5f); Points[n] = new Vec3(ca * r * (1f + 0.05f * (rough - 0.5f)), sa * r * (1f + 0.05f * (rough - 0.5f)), rear); Normals[n] = new Vec3(ca * 0.5f, sa * 0.5f, -0.8f); Solid[n] = much * 0.42f * (1f - 0.92f * Damp.Rise(0f, 1f, v)) * (0.6f + 0.6f * rough); } }
        }

        /// <summary>The thin lines behind the tips. They stay in the air where they were made, and curl up as they get old.</summary>
        private void Tips(float much, float t, int seed, Func<int, float, Vec3> tip)
        {
            int n = tips; if (much < 0.01f || tip == null) { Array.Clear(Solid, tips, Solid.Length - tips); return; } float lasts = 0.25f + 1.5f * much;
            for (int k = 0; k < 4; k++)
            {
                int side = k % 2 == 0 ? -1 : 1; bool core = k >= 2; Vec3 before = tip(side, 0f);
                for (int i = 0; i < Along; i++)
                {
                    float s = i / (Along - 1f), age = s * s * lasts, left = t - age, own = seed * 2.3f + side * 11f; var at = tip(side, age); var ahead = tip(side, Math.Max(0f, age - 0.01f)) - tip(side, age + 0.01f); ahead = ahead.Length > 0.01f ? ahead.Normalized : new Vec3(0, 0, 1);
                    Vec3 x = Vec3.Cross(new Vec3(0, 1, 0), ahead); x = x.Length > 0.01f ? x.Normalized : new Vec3(1, 0, 0); var y = Vec3.Cross(ahead, x); float mark = (float)((left * (double)Flow) % 65536.0), wild = Damp.Rise(0.05f, 0.9f, s), curl = 0.6f * wild;
                    at += x * (curl * ((Noise(mark * 0.16f, own, 1f) - 0.5f) * 2.4f + 0.45f * (float)Math.Cos(mark * 0.8f + age * 9f))) + y * (curl * ((Noise(mark * 0.16f, own, 7f) - 0.5f) * 2.4f + 0.45f * (float)Math.Sin(mark * 0.8f + age * 9f)));
                    float r = (0.035f + 0.17f * (float)Math.Sqrt(s) * (0.6f + 0.8f * Noise(mark * 0.5f, own, 5f))) * (core ? 0.5f : 1f), solid = Math.Min(1f, much * 1.5f) * Damp.Rise(0f, 0.02f, s) * (float)Math.Pow(1f - s, 1.3f) * (core ? 0.6f : 0.34f) * (0.5f + 0.9f * Noise(mark * 0.35f, own, 3f));
                    for (int j = 0; j <= Around; j++, n++) { double a = j * 2 * Math.PI / Around; var way = x * (float)Math.Cos(a) + y * (float)Math.Sin(a); Points[n] = at + way * r; Normals[n] = way; Solid[n] = Math.Min(0.85f, solid); }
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
