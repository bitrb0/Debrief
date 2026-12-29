using System;
using System.Threading.Tasks;

namespace Debrief.Core
{
    /// <summary>Soft noise that repeats, worked out once and then only looked up. Much quicker than <see cref="Vapor.Noise"/>.</summary>
    internal static class Grain
    {
        private const int N = 64, M = N - 1; private static readonly float[] all = Make();
        private static float[] Make()
        {
            // Smoothed random numbers in two sizes, spread evenly from 0 to 1.
            var o = new float[N * N * N];
            float H(int a, int b, int c, int n) { a &= n - 1; b &= n - 1; c &= n - 1; uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u + (uint)n * 97u; h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
            float S(float x, float y, float z, int n) { int i = (int)x, j = (int)y, k = (int)z; float u = x - i, v = y - j, w = z - k; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w); float L(float a, float b, float q) => a + (b - a) * q; return L(L(L(H(i, j, k, n), H(i + 1, j, k, n), u), L(H(i, j + 1, k, n), H(i + 1, j + 1, k, n), u), v), L(L(H(i, j, k + 1, n), H(i + 1, j, k + 1, n), u), L(H(i, j + 1, k + 1, n), H(i + 1, j + 1, k + 1, n), u), v), w); }
            /* One after the other: other threads would wait for this class, and this class for them. */ for (int z = 0; z < N; z++) { for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float a = S(x * 0.25f, y * 0.25f, z * 0.25f, 16), b = S(x * 0.5f, y * 0.5f, z * 0.5f, 32); o[(z * N + y) * N + x] = Math.Max(0f, Math.Min(1f, 0.5f + (a * 0.68f + b * 0.32f - 0.5f) * 1.45f)); } }
            return o;
        }
        /// <summary>0 to 1. One lump is about one long.</summary>
        public static float At(float x, float y, float z)
        {
            x = x * 4f + 4096f; y = y * 4f + 4096f; z = z * 4f + 4096f; int i = (int)x, j = (int)y, k = (int)z; float u = x - i, v = y - j, w = z - k; int i1 = (i + 1) & M; i &= M; int a = (j & M) * N, b = ((j + 1) & M) * N, c = (k & M) * N * N, d = ((k + 1) & M) * N * N;
            float p = all[c + a + i], q = all[c + b + i], r = all[d + a + i], s = all[d + b + i]; p += (all[c + a + i1] - p) * u; q += (all[c + b + i1] - q) * u; r += (all[d + a + i1] - r) * u; s += (all[d + b + i1] - s) * u; p += (q - p) * v; r += (s - r) * v; return p + (r - p) * w;
        }
    }

    /// <summary>
    /// Vapor as a volume. Air that speeds up over a wing gets thinner and colder, and its water turns to droplets wherever it gets cold enough. How far up that
    /// reaches follows from how quickly the low pressure fades away from the wing. The droplets are gone again where the pressure comes back: slowly behind a
    /// slow wing, and within centimetres at a shock.
    /// </summary>
    public sealed class Mist
    {
        private const int Wide = 112, Deep = 176, Along = 128, Steps = 6, Lx = 44, Ly = 22, Lz = 44;
        private readonly float[] strong = new float[2 * Wide * Deep], grain = new float[2 * Wide * Deep], tall = new float[Wide], floor = new float[Wide], shade = new float[Lx * Ly * Lz], above = new float[Lx * Ly * Lz];
        private readonly float[] rx = new float[2 * Along], ry = new float[2 * Along], rr = new float[2 * Along], rs = new float[2 * Along], rc = new float[2 * Along], rn = new float[2 * Along], rb = new float[2 * Along];
        private float x1, za, zb, sheet, ropeFrom, ropeFar, rope, cone, size, thick, rear, egg, puff, puffAt, puffHigh, puffSize, tail, tailAt, tailSize, t, own;
        private float bx, by0, by1, bz0, bz1;
        /// <summary>The noise has to be there before several threads ask for it at once, or they may wait for each other forever.</summary>
        public Mist() { Grain.At(0f, 0f, 0f); }
        public bool Any { get; private set; }
        /// <summary>The box around it, seen from the aircraft.</summary>
        public Vec3 Low => new Vec3(-bx, by0, bz0);
        public Vec3 High => new Vec3(bx, by1, bz1);

        private static float Rise(float a, float b, float x) { x = (x - a) / (b - a); return x <= 0f ? 0f : x >= 1f ? 1f : x * x * (3f - 2f * x); }

        /// <summary>Works out where the droplets are at one moment.</summary>
        public void Make(Outline o, Damp d, float time, int seed)
        {
            t = time % 4096f; own = (seed * 7.31f) % 61f; sheet = d.Sheet < 0.01f ? 0f : d.Sheet; rope = d.Rope < 0.01f ? 0f : d.Rope; cone = d.Cone < 0.01f ? 0f : d.Cone * (1f - 0.35f * d.Sheet); Any = sheet > 0f || rope > 0f || cone > 0f; if (!Any) return;
            int last = o.X.Length - 1; x1 = o.X[last] + 0.5f; za = float.MinValue; zb = float.MaxValue; float y0 = 0f, y1 = 0f, root = o.Front[0] - o.Rear[0]; for (int i = 0; i <= last; i++) { za = Math.Max(za, o.Front[i]); zb = Math.Min(zb, o.Rear[i]); y0 = Math.Min(y0, o.Y[i]); y1 = Math.Max(y1, o.Y[i]); }
            za += 0.1f; zb -= 0.35f * Math.Min(root, 6f); if (sheet > 0f) Parallel.For(0, 2, s => Sheets(o, d, s));
            bx = 0.5f; by0 = y0 - 0.2f; by1 = y1 + 0.5f; bz0 = 0f; bz1 = 0f; if (sheet > 0f) { bx = x1; by1 = y1 + 0.42f * Math.Min(root, 6f) + 0.3f; bz0 = zb; bz1 = za; }
            if (rope > 0f) { Ropes(o); bx = Math.Max(bx, o.X[0] + 2.6f); by1 = Math.Max(by1, y1 + 3f); by0 = Math.Min(by0, y0 - 0.6f); bz0 = Math.Min(bz0, ropeFrom - ropeFar); bz1 = Math.Max(bz1, ropeFrom + 0.2f); }
            if (cone > 0f)
            {
                // Photographs show everything between a thin disc with a pointed rim and a thick white egg. It depends on how damp the air is.
                egg = (seed * 0.6180340f + 0.35f) % 1f; size = o.Length * (0.25f + 0.25f * cone) * (1f - 0.12f * egg); thick = size * (0.52f + 0.40f * egg); rear = o.At(0.2f).Rear - 0.02f * o.Length; puff = 0.5f * cone * Rise(0.35f, 0.9f, cone); puffAt = o.Nose - 0.36f * o.Length; puffHigh = 0.015f * o.Length; puffSize = 0.105f * o.Length; tail = cone * 0.6f * Rise(0.5f, 1f, cone); tailAt = o.Tail + 0.015f * o.Length; tailSize = 0.19f * o.Length;
                bx = Math.Max(bx, size * 1.1f); by0 = Math.Min(by0, -size * 1.1f); by1 = Math.Max(by1, size * 1.1f); bz0 = Math.Min(bz0, Math.Min(rear, tailAt) - 0.3f); bz1 = Math.Max(bz1, Math.Max(rear + 1.1f * thick, puffAt + 1.8f * puffSize));
            }
        }

        private void Sheets(Outline o, Damp d, int s)
        {
            float far = o.X[o.X.Length - 1], root = o.X[0], quick = d.Swift, much = sheet, mine = own + s * 13.7f, pulse = 0.94f + 0.12f * Grain.At(t * 1.9f, mine, 2f);
            for (int i = 0; i < Wide; i++)
            {
                float x = x1 * i / (Wide - 1f), u = (x - root) / (far - root); var (_, front, back, y) = o.At(u); float chord = Math.Max(0.3f, front - back); if (s == 0) { floor[i] = y; tall[i] = 0.24f * Math.Min(chord, 5.5f); }
                // Lift is strongest inside and goes to nothing at the tip. Along the body the flow is slower.
                float lift = u >= 1f ? 0f : (float)Math.Pow(1f - Math.Max(0f, u) * Math.Max(0f, u), 0.42f) * (0.62f + 0.38f * Rise(-0.02f, 0.16f, u)); if (x < root) lift *= Rise(root - 0.5f, root, x);
                float slow = 0.10f * (Grain.At(x * 0.75f, t * 1.3f, mine) - 0.5f) + 0.07f * (Grain.At(x * 2.1f, t * 2.9f, mine + 5f) - 0.5f);
                for (int j = 0; j < Deep; j++)
                {
                    float z = zb + (za - zb) * j / (Deep - 1f), c = (front - z) / chord; int n = (s * Wide + i) * Deep + j; if (c <= 0f || lift <= 0f) { strong[n] = 0f; grain[n] = 0f; continue; }
                    // Slow: strong right behind the front edge, easing off to the rear one. Near the speed of sound: strong all the way to the shock.
                    float e = c + slow, soft = Rise(0f, 0.13f, e) * (1f - 0.52f * Rise(0.12f, 0.95f, e)) * (1f - Rise(0.86f, 1.12f, e)), stand = 0.70f + 0.24f * much, hard = Rise(0f, 0.22f, e) * (0.82f + 0.18f * e) * (1f - Rise(stand - 0.02f, stand + 0.05f, e)), press = soft + (hard - soft) * quick;
                    float line = Grain.At(x * 2.3f, z * 0.13f + t * 2.1f, mine + 3f), fine = Grain.At(x * 6.5f, z * 0.24f + t * 5.3f, mine + 9f);
                    strong[n] = (0.75f + 2.9f * much) * lift * press * pulse * (0.86f + 0.20f * line + 0.08f * fine); grain[n] = (0.45f + 0.75f * line + 0.35f * fine) * (0.35f + 0.65f * Rise(0f, 0.38f, c));
                }
            }
        }

        /// <summary>The whirls that start where the wing meets the body: a bright thread in a widening funnel, until the whirl bursts.</summary>
        private void Ropes(Outline o)
        {
            var (x0, front, back, y0) = o.At(0f); float chord = front - back; ropeFrom = front + 0.10f * chord; ropeFar = (ropeFrom - o.Tail) * (0.85f + 0.45f * rope);
            for (int s = 0; s < 2; s++) for (int i = 0; i < Along; i++)
            {
                float v = i / (Along - 1f), b = v * ropeFar, mine = own + s * 17f, burst = ropeFar * (0.92f - 0.38f * rope) + 0.8f * (Grain.At(t * 1.6f, mine, 0f) - 0.5f), wild = Rise(burst - 0.5f, burst + 2.6f, b); int n = s * Along + i; float turn = b * 1.35f - t * 15f, swing = 0.03f + 0.22f * wild;
                rx[n] = x0 * 0.80f + 0.105f * b + swing * (1.5f * (Grain.At(b * 0.3f - t * 2f, mine, 4f) - 0.5f) + 0.55f * (float)Math.Cos(turn)); ry[n] = y0 + 0.16f + 0.075f * b + swing * (1.5f * (Grain.At(b * 0.3f - t * 2f, mine, 11f) - 0.5f) + 0.55f * (float)Math.Sin(turn));
                rr[n] = 0.05f + 0.052f * b + 0.24f * wild; rb[n] = 1f - wild; rs[n] = (float)Math.Sin(turn * 1.6f); rc[n] = (float)Math.Cos(turn * 1.6f);
                rn[n] = rope * Rise(0f, 0.035f, v) * (1f - 0.80f * wild) * (1f - Rise(0.62f + 0.12f * rope, 1f, v)) * (0.65f + 0.7f * Grain.At(b * 0.55f - t * 6f, mine, 21f));
            }
        }

        /// <summary>How much light is lost on one metre through the droplets at a place, as the aircraft sees it.</summary>
        /// <param name="fine">With the small shapes. Shadows do without.</param>
        public float Thick(float x, float y, float z, bool fine)
        {
            float sum = 0f; int s = x < 0f ? 0 : 1; float ax = Math.Abs(x);
            if (sheet > 0f && ax < x1 && z > zb && z < za)
            {
                float fx = ax / x1 * (Wide - 1), fz = (z - zb) / (za - zb) * (Deep - 1); int i = (int)fx, j = (int)fz; if (i > Wide - 2) i = Wide - 2; if (j > Deep - 2) j = Deep - 2; float u = fx - i, v = fz - j, high = y - (floor[i] + (floor[i + 1] - floor[i]) * u), scale = tall[i] + (tall[i + 1] - tall[i]) * u;
                if (high > 0f && high < scale * 1.75f)
                {
                    int n = (s * Wide + i) * Deep + j, m = n + Deep; float a = strong[n] + (strong[n + 1] - strong[n]) * v, b = strong[m] + (strong[m + 1] - strong[m]) * v, power = a + (b - a) * u;
                    if (power > 0.9f)
                    {
                        // The pressure comes back with the distance from the wing. Right on the skin the air is slowed down and warm.
                        float need = 1f; if (fine) need += 0.42f * (Grain.At(x * 0.95f + own, high * 1.5f - t * 0.8f, z * 0.42f + t * 1.7f) - 0.5f) + 0.30f * (Grain.At(x * 3.1f, high * 3.6f + own, z * 1.05f + t * 4.1f) - 0.5f);
                        float extra = power * (float)Math.Exp(-high / scale) - need;
                        if (extra > 0f) { float p = grain[n] + (grain[n + 1] - grain[n]) * v, q = grain[m] + (grain[m + 1] - grain[m]) * v; sum += 2.7f * Math.Min(1f, extra * 1.35f) * (p + (q - p) * u) * Rise(0.01f, 0.10f, high) * (0.55f + 0.45f * sheet); }
                    }
                }
            }
            if (rope > 0f)
            {
                float f = (ropeFrom - z) / ropeFar * (Along - 1);
                if (f > 0f && f < Along - 1)
                {
                    int i = (int)f, n = s * Along + i; f -= i; float dx = ax - (rx[n] + (rx[n + 1] - rx[n]) * f), dy = y - (ry[n] + (ry[n + 1] - ry[n]) * f), r = rr[n] + (rr[n + 1] - rr[n]) * f, q = (dx * dx + dy * dy) / (r * r);
                    if (q < 5f)
                    {
                        float body = (float)Math.Exp(-q * 1.1f), whole = rb[n]; if (fine) { float a = (dx * rc[n] + dy * rs[n]) / r, b = (dy * rc[n] - dx * rs[n]) / r; body *= Math.Max(0f, 0.15f + 1.7f * Grain.At(a * 1.1f + own, b * 1.1f, z * 0.35f + t * 3f) - 0.35f * (1f - whole)); }
                        sum += (rn[n] + (rn[n + 1] - rn[n]) * f) * (2.6f * body + 5.5f * whole * (float)Math.Exp(-q * 11f)) * Math.Min(1.6f, 0.45f / (0.12f + r));
                    }
                }
            }
            if (cone > 0f)
            {
                sum += (0.36f + 1.10f * egg) * cone * Disc(x, y, z, rear, size, thick, 0f, fine); if (puff > 0f && z > puffAt - 0.2f && z < bz1) sum += 1.5f * puff * Disc(x, y - puffHigh, z, puffAt, puffSize, puffSize * 1.7f, 1f, fine); if (tail > 0f && z < tailAt + tailSize) sum += 0.8f * tail * Disc(x, y, z, tailAt, tailSize, tailSize * 0.6f, 0f, fine);
            }
            return sum;
        }

        /// <summary>Air that turns to mist along slanted lines in front, and is cut off by a shock that stands almost upright.</summary>
        private float Disc(float x, float y, float z, float back, float wide, float deep, float upper, bool fine)
        {
            float a = z - back; if (a < -0.12f * wide || a > deep) return 0f; float r = (float)Math.Sqrt(x * x + y * y); if (r > wide * 1.1f) return 0f; float cx = r > 0.01f ? x / r : 1f, cy = r > 0.01f ? y / r : 0f;
            float lobe = Grain.At(cx * 0.8f + own, cy * 0.8f, t * 0.9f), reach = wide * (0.97f + 0.07f * (lobe - 0.5f) + (fine ? 0.05f * (Grain.At(cx * 3f, cy * 3f + own, t * 2.2f) - 0.5f) : 0f)), v = r / reach; if (v >= 1f) return 0f;
            a -= (0.012f + 0.16f * egg * v) * wide * v * v + (fine ? 0.02f * wide * (Grain.At(x * 0.45f, y * 0.45f + own, t * 1.6f) - 0.5f) : 0f); if (a <= 0f) return 0f;
            float front = deep * (float)Math.Pow(1f - v, 1.28f - 0.62f * egg) + 0.008f * wide, w = a / front; if (w >= 1f) return 0f;
            // Droplets grow on the way back, so the front is thin and the back is full.
            float solid = Rise(0f, 0.017f * wide, a) * Rise(0f, 0.55f, 1f - w) * Rise(0f, 0.05f + 0.13f * egg, 1f - v) * (0.72f + 0.28f * (1f - w)) * (1f + 1.6f * (1f - egg) * v * v * v) * (0.80f + 0.40f * lobe); if (fine) solid *= 0.30f + 0.95f * Grain.At(cx * 2.6f + own, cy * 2.6f, a * 0.5f + t * 1.4f) + 0.45f * Grain.At(cx * 8f, cy * 8f + own, r * 0.12f + t * 3f);
            return upper > 0f ? solid * Rise(-0.35f, 0.55f, cy) : solid;
        }

        /// <summary>How much mist lies between every place and the sun, and between it and the sky.</summary>
        public void Shade(Vec3 sun, Vec3 up)
        {
            if (!Any) return; float dx = 2f * bx / (Lx - 1), dy = (by1 - by0) / (Ly - 1), dz = (bz1 - bz0) / (Lz - 1);
            Parallel.For(0, Lz, k =>
            {
                for (int j = 0; j < Ly; j++) for (int i = 0; i < Lx; i++)
                {
                    float x = -bx + i * dx, y = by0 + j * dy, z = bz0 + k * dz, a = 0f, b = 0f, at = 0.1f, step = 0.16f; for (int n = 0; n < 9; n++) { float m = at + step * 0.5f; a += step * Thick(x + sun.X * m, y + sun.Y * m, z + sun.Z * m, false); if ((n & 1) == 0) b += 2f * step * Thick(x + up.X * m, y + up.Y * m, z + up.Z * m, false); at += step; step *= 1.42f; }
                    int q = (k * Ly + j) * Lx + i; shade[q] = a; above[q] = b;
                }
            });
        }
        private void Shaded(float x, float y, float z, out float sun, out float sky)
        {
            float fx = Math.Max(0f, Math.Min(Lx - 1.001f, (x + bx) / (2f * bx) * (Lx - 1))), fy = Math.Max(0f, Math.Min(Ly - 1.001f, (y - by0) / (by1 - by0) * (Ly - 1))), fz = Math.Max(0f, Math.Min(Lz - 1.001f, (z - bz0) / (bz1 - bz0) * (Lz - 1))); int i = (int)fx, j = (int)fy, k = (int)fz, n = (k * Ly + j) * Lx + i, up = Lx, far = Lx * Ly; fx -= i; fy -= j; fz -= k;
            float L(float[] g) { float a = g[n] + (g[n + 1] - g[n]) * fx, b = g[n + up] + (g[n + up + 1] - g[n + up]) * fx, c = g[n + far] + (g[n + far + 1] - g[n + far]) * fx, d = g[n + far + up] + (g[n + far + up + 1] - g[n + far + up]) * fx; a += (b - a) * fy; c += (d - c) * fy; return a + (c - a) * fz; }
            sun = L(shade); sky = L(above);
        }

        /// <summary>Light as it falls on the mist, already without any encoding. All directions are as the aircraft sees them.</summary>
        public struct Glow { public Vec3 ToSun, Up; public Vec3 Sun, High, Low; }

        /// <summary>
        /// Cuts the volume into flat slices that face the camera, the farthest first, and paints each one. Drawn over each other they are the volume again, and
        /// whatever solid stands between them hides the ones behind it.
        /// </summary>
        /// <param name="eye">The camera, and its three directions, as the aircraft sees them.</param>
        /// <param name="tile">Points across one slice.</param> <param name="across">Slices in one row of the picture.</param>
        /// <param name="paint">Four 16 bit numbers for every point: red, green, blue, and how solid.</param>
        /// <param name="corners">Four corners for every slice.</param>
        /// <returns>The distance between two slices.</returns>
        public float Cut(Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, Glow g, int tile, int across, int slices, ushort[] paint, Vec3[] corners)
        {
            float l0 = 1e9f, l1 = -1e9f, h0 = 1e9f, h1 = -1e9f, d0 = 1e9f, d1 = -1e9f; for (int i = 0; i < 8; i++) { var p = new Vec3((i & 1) == 0 ? -bx : bx, (i & 2) == 0 ? by0 : by1, (i & 4) == 0 ? bz0 : bz1) - eye; float a = Vec3.Dot(p, right), b = Vec3.Dot(p, over), c = Vec3.Dot(p, ahead); l0 = Math.Min(l0, a); l1 = Math.Max(l1, a); h0 = Math.Min(h0, b); h1 = Math.Max(h1, b); d0 = Math.Min(d0, c); d1 = Math.Max(d1, c); }
            d0 = Math.Max(0.15f, d0); d1 = Math.Max(d0 + 0.5f, d1); float gap = (d1 - d0) / slices, wide = (l1 - l0) / (tile - 3), high = (h1 - h0) / (tile - 3); int row = tile * across; l0 -= wide; h0 -= high;
            Vec3 toward = g.ToSun; ushort er = Half(g.High.X * 0.6f + g.Sun.X * 0.3f), eg = Half(g.High.Y * 0.6f + g.Sun.Y * 0.3f), eb = Half(g.High.Z * 0.6f + g.Sun.Z * 0.3f);
            Parallel.For(0, slices * 8, job =>
            {
                int s = job / 8, part = job % 8; float d = d1 - (s + 0.5f) * gap, reach = gap / d; int left = s % across * tile, low = s / across * tile;
                if (part == 0) for (int i = 0; i < 4; i++) corners[s * 4 + i] = eye + ahead * d + right * (l0 + ((i & 1) == 0 ? 0f : tile * wide)) + over * (h0 + ((i & 2) == 0 ? 0f : tile * high));
                for (int y = tile * part / 8; y < tile * (part + 1) / 8; y++)
                {
                    var from = eye + ahead * d + over * (h0 + (y + 0.5f) * high) + right * (l0 + 0.5f * wide); int at = ((low + y) * row + left) * 4;
                    for (int x = 0; x < tile; x++, at += 4)
                    {
                        // Several steps along the line of sight for every slice, so that thin mist seen at a slant has no steps in it.
                        float px = from.X + right.X * wide * x, py = from.Y + right.Y * wide * x, pz = from.Z + right.Z * wide * x, solid = 0f, lie = 0f, sx = (px - eye.X) * reach, sy = (py - eye.Y) * reach, sz = (pz - eye.Z) * reach;
                        if (x > 0 && y > 0 && x < tile - 1 && y < tile - 1) { for (int n = 0; n < Steps; n++) { float m = (n + 0.5f) / Steps - 0.5f, qx = px + sx * m, qy = py + sy * m, qz = pz + sz * m; if (qx > -bx && qx < bx && qy > by0 && qy < by1 && qz > bz0 && qz < bz1) { float q = Thick(qx, qy, qz, true); solid += q; lie += q * m; } } if (solid > 0f) { lie /= solid; px += sx * lie; py += sy * lie; pz += sz * lie; } solid /= Steps; }
                        if (solid < 0.004f) { paint[at] = er; paint[at + 1] = eg; paint[at + 2] = eb; paint[at + 3] = 0; continue; }
                        Shaded(px, py, pz, out float ts, out float tu); float wx = px - eye.X, wy = py - eye.Y, wz = pz - eye.Z, len = 1f / (float)Math.Sqrt(wx * wx + wy * wy + wz * wz + 1e-6f), cos = (wx * toward.X + wy * toward.Y + wz * toward.Z) * len;
                        // Droplets throw most light onward, so mist glows against the sun. Light that bounces around inside reaches deeper than straight light.
                        float glow = 0.62f + 0.38f * Math.Min(5f, 0.64f / (float)Math.Pow(1.36f - 1.2f * cos, 1.5f)), sun = 0.47f * glow * (0.58f * (float)Math.Exp(-0.9f * ts) + 0.28f * (float)Math.Exp(-0.30f * ts) + 0.14f * (float)Math.Exp(-0.09f * ts)), open = (float)Math.Exp(-0.55f * tu), sky = 0.34f + 0.44f * open, down = 0.34f * (1f - 0.6f * open);
                        float r = g.Sun.X * sun + g.High.X * sky + g.Low.X * down, gr = g.Sun.Y * sun + g.High.Y * sky + g.Low.Y * down, b = g.Sun.Z * sun + g.High.Z * sky + g.Low.Z * down;
                        // Thin and even droplets near the sun split the light into faint colors.
                        float play = 0.10f * Rise(0.80f, 0.97f, cos) * (float)Math.Exp(-1.2f * solid); if (play > 0.002f) { float w = solid * 5f + cos * 26f; r *= 1f + play * (float)Math.Sin(w); gr *= 1f + play * (float)Math.Sin(w + 2.1f); b *= 1f + play * (float)Math.Sin(w + 4.2f); }
                        paint[at] = Half(r); paint[at + 1] = Half(gr); paint[at + 2] = Half(b); paint[at + 3] = Half(1f - (float)Math.Exp(-solid * gap));
                    }
                }
            });
            return gap;
        }

        /// <summary>A number in 16 bits, for the graphics card. Only for numbers from 0 to 65000.</summary>
        public static ushort Half(float v) { if (!(v > 6.2e-5f)) return 0; if (v > 65000f) v = 65000f; var b = new Bits { F = v }; int i = b.I; return (ushort)(((i >> 13) & 0x3FF) | ((((i >> 23) & 0xFF) - 112) << 10)); }
        public static float Whole(ushort h) { if (h == 0) return 0f; return new Bits { I = ((h & 0x3FF) << 13) | (((h >> 10) + 112) << 23) }.F; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)] private struct Bits { [System.Runtime.InteropServices.FieldOffset(0)] public float F; [System.Runtime.InteropServices.FieldOffset(0)] public int I; }
    }
}
