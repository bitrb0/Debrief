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
        /// <summary>The whole table, for the graphics card. Only to be read.</summary>
        internal static float[] Table => all;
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
        private const int Wide = 112, Deep = 176, Along = 128, Lx = 44, Ly = 22, Lz = 44;
        private readonly float[] strong = new float[2 * Wide * Deep], grain = new float[2 * Wide * Deep], tall = new float[Wide], floor = new float[Wide], lead = new float[Wide], trail = new float[Wide], under = new float[Wide], shade = new float[Lx * Ly * Lz], above = new float[Lx * Ly * Lz];
        private readonly float[] rx = new float[2 * Along], ry = new float[2 * Along], rr = new float[2 * Along], rs = new float[2 * Along], rc = new float[2 * Along], rn = new float[2 * Along], rb = new float[2 * Along];
        private float x1, za, zb, sheet, ropeFrom, ropeFar, rope, cone, size, thick, rear, egg, tail, tailAt, tailSize, t, own;
        private Slipstream air; private float wet, layerWay, lumpWay, wispWay, shake, tear, lift, most, cold;
        private float bx, by0, by1, bz0, bz1;
        /// <summary>The noise has to be there before several threads ask for it at once, or they may wait for each other forever.</summary>
        public Mist() { Grain.At(0f, 0f, 0f); }
        public bool Any { get; private set; }
        /// <summary>The box around it, seen from the aircraft.</summary>
        public Vec3 Low => new Vec3(-bx, by0, bz0);
        public Vec3 High => new Vec3(bx, by1, bz1);

        /// <summary>How much quicker than the first version everything in the mist moves. Air over a wing passes it in a tenth of a second.</summary>
        public const float Pace = 2f;
        /// <summary>How fast the shapes drifted at 240 m/s when the pace of the small streaks was chosen.</summary>
        private const double Usual = 31.2;
        private static float Rise(float a, float b, float x) { x = (x - a) / (b - a); return x <= 0f ? 0f : x >= 1f ? 1f : x * x * (3f - 2f * x); }

        /// <summary>Works out where the droplets are at one moment, in calm and level flight.</summary>
        public void Make(Outline o, Damp d, float time, int seed) => Make(o, d, time, seed, Slipstream.Level(time));
        /// <summary>Works out where the droplets are at one moment.</summary>
        public void Make(Outline o, Damp d, float time, int seed, Slipstream stream)
        {
            air = stream; t = (float)(stream.Flow / Usual * Pace % 4096.0); own = (seed * 7.31f) % 61f; sheet = d.Sheet < 0.01f ? 0f : d.Sheet; rope = d.Rope < 0.01f ? 0f : d.Rope; cone = d.Cone < 0.01f ? 0f : d.Cone * (1f - 0.35f * d.Sheet); Any = sheet > 0f || rope > 0f || cone > 0f; if (!Any) return;
            int last = o.X.Length - 1; x1 = o.X[last] + 0.5f; za = float.MinValue; zb = float.MaxValue; float y0 = 0f, y1 = 0f, root = o.Front[0] - o.Rear[0]; for (int i = 0; i <= last; i++) { za = Math.Max(za, o.Front[i]); zb = Math.Min(zb, o.Rear[i]); y0 = Math.Min(y0, o.Y[i]); y1 = Math.Max(y1, o.Y[i]); }
            ropeSkin = y0; ropeTail = o.Tail; za += 0.1f; zb -= 0.35f * Math.Min(root, 6f); if (sheet > 0f || cone > 0f) Weather(); if (sheet > 0f) Parallel.For(0, 2, s => Sheets(o, d, s));
            bx = 0.5f; by0 = y0 - 0.2f; by1 = y1 + 0.5f; bz0 = 0f; bz1 = 0f; if (sheet > 0f) { bx = x1; by1 = y1 + 0.42f * Math.Min(root, 6f) + 0.3f; bz0 = zb; bz1 = za; }
            if (rope > 0f) { Ropes(o); bx = Math.Max(bx, o.X[0] + 2.6f); by1 = Math.Max(by1, y1 + 3f); by0 = Math.Min(by0, y0 - 0.6f); bz0 = Math.Min(bz0, ropeFrom - ropeFar); bz1 = Math.Max(bz1, ropeFrom + 0.2f); }
            if (cone > 0f)
            {
                size = o.Length * (0.31f + 0.14f * cone); thick = size * (0.62f + 0.34f * egg); rear = o.At(0.2f).Rear - 0.02f * o.Length + shake * 0.012f * o.Length; lift = 0.34f * d.Lift; cold = (float)Math.Pow(cone, 0.62f);
                tail = Rise(0.45f, 1f, cone) * Rise(-0.05f, 0.18f, wet); tailAt = o.Tail + 0.015f * o.Length; tailSize = 0.19f * o.Length;
                float lean = (float)Math.Sqrt(Math.Max(0f, 1f - air.Ahead.Z * air.Ahead.Z)) * size, wide = size + 0.6f * lean; bx = Math.Max(bx, wide); by0 = Math.Min(by0, -wide); by1 = Math.Max(by1, wide); bz0 = Math.Min(bz0, Math.Min(rear, tailAt) - 0.3f - lean); bz1 = Math.Max(bz1, rear + 1.1f * thick + lean);
            }
        }

        private void Sheets(Outline o, Damp d, int s)
        {
            float far = o.X[o.X.Length - 1], root = o.X[0], quick = d.Swift, much = sheet, mine = own + s * 13.7f, pulse = 0.94f + 0.12f * Grain.At(t * 1.9f, mine, 2f), way = s == 0 ? -1f : 1f;
            for (int i = 0; i < Wide; i++)
            {
                float x = x1 * i / (Wide - 1f), u = (x - root) / (far - root); var (_, front, back, y) = o.At(u); float chord = Math.Max(0.3f, front - back); if (s == 0) { floor[i] = y; under[i] = o.Under == null ? y - 9f : o.Under[Math.Max(0, Math.Min(o.Under.Length - 1, (int)(u * (o.Under.Length - 1) + 0.5f)))]; tall[i] = 0.215f * Math.Min(chord, 5.5f); lead[i] = front; trail[i] = back; }
                // Lift is strongest inside and goes to nothing at the tip. Along the body the flow is slower.
                float lift = u >= 1f ? 0f : (float)Math.Pow(1f - Math.Max(0f, u) * Math.Max(0f, u), 0.42f) * (0.62f + 0.38f * Rise(-0.02f, 0.16f, u)); if (x < root) lift *= Rise(root - 0.5f, root, x);
                float slow = 0.13f * tear * (Grain.At(x * 0.75f, t * 1.3f, mine) - 0.5f) + 0.10f * tear * (Grain.At(x * 2.1f, t * 2.9f, mine + 5f) - 0.5f);
                for (int j = 0; j < Deep; j++)
                {
                    float z = zb + (za - zb) * j / (Deep - 1f), c = (front - z) / chord; int n = (s * Wide + i) * Deep + j; if (c <= 0f || lift <= 0f) { strong[n] = 0f; grain[n] = 0f; continue; }
                    // Slow: strong right behind the front edge, easing off to the rear one. Near the speed of sound: strong all the way to the shock.
                    float e = c + slow, soft = Rise(0f, 0.13f, e) * (1f - 0.52f * Rise(0.12f, 0.95f, e)) * (1f - Rise(0.86f, 1.12f, e)), stand = 0.70f + 0.24f * much, hard = Rise(0f, 0.22f, e) * (0.82f + 0.18f * e) * (1f - Rise(stand - 0.02f, stand + 0.05f, e)), press = soft + (hard - soft) * quick;
                    float line = Grain.At(x * 2.3f, z * 0.13f + t * 2.1f, mine + 3f), fine = Grain.At(x * 6.5f, z * 0.24f + t * 5.3f, mine + 9f);
                    // The same damp and dry air as in the cloud near the speed of sound: patches, layers and small lumps drift back over the wing. Where it is dry
                    // the layer thins out, tears open, or is gone for a moment. The harder the turn, the more of the dry air is still cooled enough.
                    float w = way * x, side = w * air.Side.X + y * air.Side.Y + z * air.Side.Z, over = w * air.Over.X + y * air.Over.Y + z * air.Over.Z, high = w * air.Up.X + y * air.Up.Y + z * air.Up.Z, ahead = w * air.Ahead.X + y * air.Ahead.Y + z * air.Ahead.Z;
                    float layer = Grain.At(side / 17f + own, high / 9f + air.Height % 880f / 55f, layerWay) - 0.5f, lump = Grain.At(side / 3.0f + own, over / 3.0f, lumpWay + ahead / 4.2f) - 0.5f, wisp = Grain.At(side / 1.1f, over / 1.1f + own, wispWay + ahead / 1.5f) - 0.5f;
                    float damp = Math.Max(0f, Math.Min(1.1f, 0.70f + 0.17f * much + 0.70f * wet + 0.80f * layer + tear * (0.80f * lump + 0.62f * wisp)));
                    strong[n] = (0.75f + 2.9f * much) * lift * press * pulse * damp * (0.86f + 0.20f * line + 0.08f * fine); grain[n] = (0.35f + 0.65f * Math.Min(1f, damp)) * (0.45f + 0.75f * line + 0.35f * fine) * (0.35f + 0.65f * Rise(0f, 0.38f, c));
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
        public float Thick(float x, float y, float z, bool fine, bool bare = false)
        {
            float sum = 0f; int s = x < 0f ? 0 : 1; float ax = Math.Abs(x);
            if (sheet > 0f && !bare && ax < x1 && z > zb && z < za)
            {
                float fx = ax / x1 * (Wide - 1), fz = (z - zb) / (za - zb) * (Deep - 1); int i = (int)fx, j = (int)fz; if (i > Wide - 2) i = Wide - 2; if (j > Deep - 2) j = Deep - 2; float u = fx - i, v = fz - j, high = y - (floor[i] + (floor[i + 1] - floor[i]) * u), scale = tall[i] + (tall[i + 1] - tall[i]) * u;
                if (high > 0f && high < scale * 1.75f && y > under[i])
                {
                    int n = (s * Wide + i) * Deep + j, m = n + Deep; float a = strong[n] + (strong[n + 1] - strong[n]) * v, b = strong[m] + (strong[m + 1] - strong[m]) * v, power = a + (b - a) * u;
                    if (power > 0.9f)
                    {
                        // The pressure comes back with the distance from the wing. Right on the skin the air is slowed down and warm.
                        float need = 1f; if (fine) need += 0.42f * (Grain.At(x * 0.95f + own, high * 1.5f - t * 0.8f, z * 0.42f + t * 1.7f) - 0.5f) + 0.30f * (Grain.At(x * 3.1f, high * 3.6f + own, z * 1.05f + t * 4.1f) - 0.5f);
                        float extra = power * (float)Math.Exp(-high / scale) - need;
                        if (extra > 0f) { float p = grain[n] + (grain[n + 1] - grain[n]) * v, q = grain[m] + (grain[m + 1] - grain[m]) * v; sum += 1.75f * Math.Min(1f, extra * 1.35f) * (p + (q - p) * u) * Rise(0.01f, 0.10f, high) * (0.55f + 0.45f * sheet); }
                    }
                }
            }
            // The ropes lie on top as well. They swell on their way back, and without this they came out below the wing and hung in front of the belly.
            if (rope > 0f && !(bare && z > ropeTail))
            {
                float f = (ropeFrom - z) / ropeFar * (Along - 1);
                if (f > 0f && f < Along - 1)
                {
                    int i = (int)f, n = s * Along + i; f -= i; float dx = ax - (rx[n] + (rx[n + 1] - rx[n]) * f), dy = y - (ry[n] + (ry[n + 1] - ry[n]) * f), r = rr[n] + (rr[n + 1] - rr[n]) * f, q = (dx * dx + dy * dy) / (r * r);
                    if (q < 5f)
                    {
                        float body = (float)Math.Exp(-q * 1.1f), whole = rb[n]; if (fine) { float a = (dx * rc[n] + dy * rs[n]) / r, b = (dy * rc[n] - dx * rs[n]) / r; body *= Math.Max(0f, 0.15f + 1.7f * Grain.At(a * 1.1f + own, b * 1.1f, z * 0.35f + t * 3f) - 0.35f * (1f - whole)); }
                        sum += (rn[n] + (rn[n + 1] - rn[n]) * f) * (2.6f * body + 5.5f * whole * (float)Math.Exp(-q * 11f)) * Math.Min(1.6f, 0.45f / (0.12f + r)) * Topside(y, z);
                    }
                }
            }
            if (cone > 0f)
            {
                sum += Cloud(x, y, z - rear, size, thick, cold, 0.50f, fine); if (tail > 0f && z < tailAt + tailSize) sum += Cloud(x, y, z - tailAt, tailSize, tailSize * 0.8f, 0.8f, 0.75f * tail, fine);
            }
            return sum;
        }

        private float ropeSkin, ropeTail;
        /// <summary>1 above the wing, 0 below it. Behind the aircraft nothing is in the way any more.</summary>
        private float Topside(float y, float z) { float up = Rise(0f, 0.32f, y - ropeSkin); return z > ropeTail ? up : up + (1f - up) * Rise(0f, 4f, ropeTail - z); }

        /// <summary>
        /// What the air is like where the aircraft is now. Air is damp in patches of every size: patches of hundreds of metres make a cone come and go, layers a few
        /// metres high leave it only above or only below the aircraft, and small lumps tear it.
        /// </summary>
        private void Weather()
        {
            // The noise repeats after 16 lumps. Cutting whole rounds off keeps the numbers small and exact.
            float Lap(double lumps) => (float)(lumps - Math.Floor(lumps / 16.0) * 16.0); double w = air.Way;
            float slow = Grain.At(Lap(w / 540.0), own, 1.3f) - 0.5f, middle = Grain.At(Lap(w / 190.0), own, 6.1f) - 0.5f, quick = Grain.At(Lap(w / 45.0), own, 11.7f) - 0.5f;
            wet = 0.62f * slow + 0.46f * middle + 0.16f * quick; if (wet > 0f) wet *= 0.5f; layerWay = Lap(w / 300.0); lumpWay = Lap(air.Flow / 4.2); wispWay = Lap(air.Flow / 1.5);
            // The damper the air, the fuller the cloud. The shock behind it never stands quite still.
            egg = Rise(-0.10f, 0.22f, wet); shake = 2f * (Grain.At(Lap(w / 60.0), own, 3.9f) - 0.5f); tear = 0.75f + 0.95f * air.Rough; most = 0.525f + 0.17f * tear;
        }

        /// <summary>
        /// The cloud in front of one shock. Air that gets faster around the aircraft gets colder, most of all right before the shock and close to the aircraft.
        /// There is mist wherever that is enough for how damp the air is there, and more of it the more it is enough. The shock behind it ends it.
        /// </summary>
        /// <param name="z">Metres in front of the shock.</param> <param name="cold">How strong the cooling is, 0 to 1.</param> <param name="much">Light lost on one metre where the mist is thickest.</param>
        private float Cloud(float x, float y, float z, float wide, float deep, float cold, float much, bool fine)
        {
            float a = x * air.Ahead.X + y * air.Ahead.Y + z * air.Ahead.Z; if (a < -0.16f * wide || a > deep * 1.1f) return 0f; float r = (float)Math.Sqrt(Math.Max(0f, x * x + y * y + z * z - a * a)), v = r / wide; if (v >= 1f) return 0f;
            float bowl = (0.14f * egg * v - 0.035f) * wide * v * v; if (a - bowl < -0.04f * wide) return 0f;
            // The suction of a lifting wing is above it, so in a hard turn the cloud is fuller there.
            float power = cold * (float)Math.Pow(1f - v, 1.05f - 0.42f * egg) + lift * y / wide * (1f - v) - 0.88f * Math.Max(0f, a - bowl) / deep + wet - 0.18f; if (power + most <= 0f) return 0f;
            float p = x * air.Side.X + y * air.Side.Y + z * air.Side.Z, q = x * air.Over.X + y * air.Over.Y + z * air.Over.Z, high = x * air.Up.X + y * air.Up.Y + z * air.Up.Z;
            power += 1.05f * (Grain.At(p / 17f + own, high / 9f + air.Height % 880f / 55f, layerWay) - 0.5f); float lump = Grain.At(p / 4.2f + own, q / 4.2f, lumpWay + a / 4.2f) - 0.5f; power += 0.24f * tear * lump; if (fine) power += 0.10f * tear * (Grain.At(p / 1.5f, q / 1.5f + own, wispWay + a / 1.5f) - 0.5f); if (power <= 0f) return 0f;
            float edge = Rise(0f, (0.030f + 0.03f * v) * wide, a - bowl + 0.035f * wide * tear * lump); if (edge <= 0f) return 0f;
            // Few droplets at first, then more and more, and in the end all the water there is.
            float solid = much * edge * Rise(0f, 0.30f, 1f - v) * power * power / (power * power + 0.11f) * (0.25f + 0.75f * Math.Min(1f, power * 1.8f)); return solid;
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

        /// <summary>Which part of the picture the mist takes up: how far to the left, right, bottom and top on one metre ahead, and the nearest and farthest of it.</summary>
        /// <param name="wide">Half the width of the whole picture on one metre ahead.</param>
        /// <returns>False when none of it is in the picture.</returns>
        public bool Frame(Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, float wide, float high, out Window w)
        {
            w = default; if (!Any) return false; float l0 = 1e9f, l1 = -1e9f, h0 = 1e9f, h1 = -1e9f, d0 = 1e9f, d1 = -1e9f; bool behind = false;
            for (int i = 0; i < 8; i++) { var p = new Vec3((i & 1) == 0 ? -bx : bx, (i & 2) == 0 ? by0 : by1, (i & 4) == 0 ? bz0 : bz1) - eye; float c = Vec3.Dot(p, ahead); d0 = Math.Min(d0, c); d1 = Math.Max(d1, c); if (c < 0.2f) { behind = true; continue; } float a = Vec3.Dot(p, right) / c, b = Vec3.Dot(p, over) / c; l0 = Math.Min(l0, a); l1 = Math.Max(l1, a); h0 = Math.Min(h0, b); h1 = Math.Max(h1, b); }
            if (d1 < 0.3f) return false; wide *= 1.1f; high *= 1.1f; if (behind) { l0 = -wide; l1 = wide; h0 = -high; h1 = high; } l0 = Math.Max(l0, -wide); l1 = Math.Min(l1, wide); h0 = Math.Max(h0, -high); h1 = Math.Min(h1, high); if (l1 - l0 < 1e-6f || h1 - h0 < 1e-6f) return false;
            // An empty rim, or the edge of the picture would be smeared outwards.
            float mx = (l1 - l0) * 0.02f, my = (h1 - h0) * 0.02f; w = new Window { L = l0 - mx, R = l1 + mx, B = h0 - my, T = h1 + my, Near = Math.Max(0.25f, d0), Far = Math.Max(0.6f, d1) }; return true;
        }
        public struct Window { public float L, R, B, T, Near, Far; }

        /// <summary>
        /// Follows the line of sight through the mist for every point of the picture, and makes two pictures of it side by side: on the left the mist behind the
        /// aircraft, on the right the mist in front of it. The aircraft itself then goes between the two, so nothing shows through it and nothing has steps.
        /// </summary>
        /// <param name="solid">How far ahead the aircraft is at every point, or a huge number where it is not. Empty for not known.</param>
        /// <param name="paint">Four 16 bit numbers for every point: red, green, blue, and how solid.</param>
        public void March(Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, Window w, Glow g, int tile, float[] solid, ushort[] paint)
        {
            int all = tile * tile, row = tile * 2; const float None = 1e8f, huge = 1e9f; if (split == null || split.Length != all) { split = new float[all]; both = new bool[all]; nearby = new float[all]; free = new bool[all]; far = new float[all]; share = new float[all]; } bool known = solid != null && solid.Length == all; int Rim = RimOf(tile);
            // Right beside the aircraft the mist is parted where it is on the aircraft itself, so that its outline has no bright or dark seam. The rim is wide enough
            // for an aircraft that rolls a little further before the mist is painted again. First along the rows, then along the columns.
            if (known) Parallel.For(0, tile, y =>
            {
                for (int x = 0; x < tile; x++) { float d = huge, off = huge; bool open = false; for (int i = Math.Max(0, x - Rim), end = Math.Min(tile - 1, x + Rim); i <= end; i++) { float q = solid[y * tile + i]; if (q >= None) { open = true; continue; } if (q < d) d = q; off = Math.Min(off, Math.Abs(i - x)); } nearby[y * tile + x] = d; free[y * tile + x] = open; far[y * tile + x] = off; }
            });
            Parallel.For(0, tile, y =>
            {
                for (int x = 0; x < tile; x++)
                {
                    int n = y * tile + x; if (!known) { split[n] = None; both[n] = true; continue; } float d = solid[n]; bool sky = d >= None, edge = sky; float off = sky ? huge : 0f; for (int v = Math.Max(0, y - Rim), end = Math.Min(tile - 1, y + Rim); v <= end; v++) { int m = v * tile + x; if (free[m]) edge = true; if (!sky || nearby[m] >= None) continue; if (nearby[m] < d) d = nearby[m]; off = Math.Min(off, (float)Math.Sqrt(far[m] * far[m] + (v - y) * (v - y))); }
                    split[n] = d; both[n] = edge; share[n] = off <= 0f ? 1f : Parted(off, Rim); if (share[n] <= 0f) split[n] = None;
                }
            });
            if (known && (sheet > 0f || rope > 0f)) Faces(eye, right, over, ahead, w, tile, solid, Rim);
            ushort er = Half(g.High.X * 0.6f + g.Sun.X * 0.3f), eg = Half(g.High.Y * 0.6f + g.Sun.Y * 0.3f), eb = Half(g.High.Z * 0.6f + g.Sun.Z * 0.3f); float dx = (w.R - w.L) / tile, dy = (w.T - w.B) / tile, fine = sheet > 0f ? 0.055f : rope > 0f ? 0.07f : 0.12f, coarse = fine * 3f;
            Parallel.For(0, tile, y =>
            {
                var from = ahead + over * (w.B + (y + 0.5f) * dy); for (int x = 0; x < tile; x++)
                {
                    int n = y * tile + x, back = (y * row + x) * 4, front = back + tile * 4; paint[back] = paint[front] = er; paint[back + 1] = paint[front + 1] = eg; paint[back + 2] = paint[front + 2] = eb; paint[back + 3] = paint[front + 3] = 0; if (x == 0 || y == 0 || x == tile - 1 || y == tile - 1) continue;
                    var way = from + right * (w.L + (x + 0.5f) * dx); float len = way.Length, a = 0.2f, b = 1e9f; Clip(eye.X, way.X, -bx, bx, ref a, ref b); Clip(eye.Y, way.Y, by0, by1, ref a, ref b); Clip(eye.Z, way.Z, bz0, bz1, ref a, ref b); if (b <= a) continue; float cut = split[n]; if (!both[n]) b = Math.Min(b, cut); if (b <= a) continue;
                    float cos = Vec3.Dot(way, g.ToSun) / len;
                    // Droplets throw most light onward, so mist glows against the sun. Light that bounces around inside reaches deeper than straight light.
                    float glow = 0.47f * (0.62f + 0.38f * Math.Min(5f, 0.64f / (float)Math.Pow(1.36f - 1.2f * cos, 1.5f)));
                    // Seen from below, the wing hides what lies on it. Where exactly its skin is, is only known to a hand's breadth, so there nothing of the layer on top counts.
                    var skin = eye + way * cut; bool below = cut < None && way.Y > 0f && Over(skin.X, skin.Y, skin.Z) < 0.45f, hidden = Through(eye, way); if (cut < None && (sheet > 0f || rope > 0f)) below |= Belly(face[n], way.Y / len, Over(skin.X, skin.Y, skin.Z));
                    // Right beside the aircraft nothing hides the mist, so it must reach all the way to the outline. It goes behind the aircraft, or it would spill onto the belly.
                    bool beside = known && solid[n] >= None && (below || hidden); if (beside) { below = hidden = false; if (cut < None) cut = 0f; }
                    // A different start for every line, or all lines would have their steps at the same places.
                    float start = 52.9829189f * ((0.06711056f * x + 0.00583715f * y) % 1f); start -= (float)Math.Floor(start);
                    float ds = fine / len, step = coarse / len, s = a - start * step, r = 0f, gr = 0f, bl = 0f, left = 1f; int empty = 0; bool parted = cut <= 0f, dense = false; float fr = 0f, fg = 0f, fb = 0f, fl = 1f; int limit = 900; if ((b - a) / ds > 420f) { ds = (b - a) / 420f; step = ds * 3f; }
                    while (s < b && limit-- > 0)
                    {
                        float now = dense ? ds : step, to = s + now; if (!parted && to >= cut) to = cut; if (to > b) to = b; float mid = Math.Max(a, (s + to) * 0.5f), part = (to - Math.Max(s, a)) * len;
                        if (part > 0f)
                        {
                            float px = eye.X + way.X * mid, py = eye.Y + way.Y * mid, pz = eye.Z + way.Z * mid, q = Thick(px, py, pz, true, hidden || below && !parted);
                            if (q > 0f && !dense) { dense = true; empty = 0; s = Math.Max(s - step + ds, a - ds); if (parted && s < cut) s = cut; continue; }
                            if (q > 0f)
                            {
                                empty = 0; Shaded(px, py, pz, out float ts, out float tu); float sun = glow * Lit(px, py, pz, g.ToSun) * (0.58f * (float)Math.Exp(-0.9f * ts) + 0.28f * (float)Math.Exp(-0.30f * ts) + 0.14f * (float)Math.Exp(-0.09f * ts)), open = (float)Math.Exp(-0.55f * tu), sky = 0.34f + 0.44f * open, down = 0.34f * (1f - 0.6f * open), take = left * (1f - (float)Math.Exp(-q * part));
                                r += take * (g.Sun.X * sun + g.High.X * sky + g.Low.X * down); gr += take * (g.Sun.Y * sun + g.High.Y * sky + g.Low.Y * down); bl += take * (g.Sun.Z * sun + g.High.Z * sky + g.Low.Z * down); left -= take; if (left < 0.004f && !both[n]) break;
                            }
                            else if (dense && ++empty > 5) dense = false;
                        }
                        s = to; if (!parted && s >= cut) { fr = r; fg = gr; fb = bl; fl = left; r = gr = bl = 0f; left = 1f; parted = true; }
                    }
                    if (cut >= None) { Put(paint, back, r, gr, bl, 1f - left, cos); continue; } if (!parted) { fr = r; fg = gr; fb = bl; fl = left; r = gr = bl = 0f; left = 1f; }
                    // Away from the aircraft the front half hands over to the back half little by little. Going over all at once left a thin line there, because the
                    // graphics card mixes neighbouring points, and half of one and half of the other let more through than either.
                    if (share[n] < 1f && fl < 0.999f)
                    {
                        float whole = Math.Max(fl, 1e-4f), now = (float)Math.Pow(whole, share[n]), part = (1f - now) / (1f - whole), rest = 1f - part;
                        r = (fr * rest + whole * r) / now; gr = (fg * rest + whole * gr) / now; bl = (fb * rest + whole * bl) / now; left = whole * left / now; fr *= part; fg *= part; fb *= part; fl = now;
                    }
                    Put(paint, front, fr, fg, fb, 1f - fl, cos); Put(paint, back, r, gr, bl, 1f - left, cos);
                }
            });
        }
        /// <summary>
        /// Whether the aircraft shows its underside at a point. The wing's height is measured on its outer part, so beside deep intakes the layer on top of the wing
        /// may start below the skin. Whatever shows a downward side to the eye hides that layer, no matter how high the skin is there.
        /// </summary>
        private static bool Belly(float facing, float rising, float high) => facing < -0.2f || rising > 0.25f && facing < 0.35f && high < 1.6f;
        private float[] face, faceSum; private int[] faceCount;
        /// <summary>Which way the skin faces at every point, from -1 for straight down to 1 for straight up, as the aircraft sees it. Beside the aircraft it is that of the skin nearby.</summary>
        private void Faces(Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, Window w, int tile, float[] solid, int rim)
        {
            const float None = 1e8f; int all = tile * tile; if (face == null || face.Length != all) { face = new float[all]; faceSum = new float[all]; faceCount = new int[all]; } float dx = (w.R - w.L) / tile, dy = (w.T - w.B) / tile; var raw = face;
            Parallel.For(0, tile, y =>
            {
                float sum = 0f; int count = 0; var own = new float[tile]; for (int x = 0; x < tile; x++)
                {
                    own[x] = 2f; int n = y * tile + x; float d = solid[n]; if (d >= None) continue; float near = d * (dx + dy) * 6f + 0.12f; int a = x >= 2 && Math.Abs(solid[n - 2] - d) < near ? -2 : 0, b = x < tile - 2 && Math.Abs(solid[n + 2] - d) < near ? 2 : 0, c = y >= 2 && Math.Abs(solid[n - 2 * tile] - d) < near ? -2 : 0, e = y < tile - 2 && Math.Abs(solid[n + 2 * tile] - d) < near ? 2 : 0; if (a == b || c == e) continue;
                    Vec3 P(int i, int j) => (ahead + right * (w.L + (x + i + 0.5f) * dx) + over * (w.B + (y + j + 0.5f) * dy)) * solid[n + i + j * tile]; var q = Vec3.Cross(P(b, 0) - P(a, 0), P(0, e) - P(0, c)); float len = q.Length; if (len < 1e-9f) continue; if (Vec3.Dot(q, P(0, 0)) > 0f) len = -len; own[x] = q.Y / len;
                }
                for (int x = 0; x < Math.Min(tile, rim); x++) if (own[x] <= 1f) { sum += own[x]; count++; }
                for (int x = 0; x < tile; x++) { int i = x + rim, j = x - rim - 1; if (i < tile && own[i] <= 1f) { sum += own[i]; count++; } if (j >= 0 && own[j] <= 1f) { sum -= own[j]; count--; } faceSum[y * tile + x] = sum; faceCount[y * tile + x] = count; }
                for (int x = 0; x < tile; x++) raw[y * tile + x] = own[x];
            });
            var wide = new float[all]; Parallel.For(0, tile, x =>
            {
                float sum = 0f; int count = 0; for (int y = 0; y < Math.Min(tile, rim); y++) { sum += faceSum[y * tile + x]; count += faceCount[y * tile + x]; }
                for (int y = 0; y < tile; y++) { int i = y + rim, j = y - rim - 1; if (i < tile) { sum += faceSum[i * tile + x]; count += faceCount[i * tile + x]; } if (j >= 0) { sum -= faceSum[j * tile + x]; count -= faceCount[j * tile + x]; } wide[y * tile + x] = count > 0 ? sum / count : 1f; }
            });
            // On the aircraft itself a small neighbourhood counts, so that single edges and panels make no specks.
            Parallel.For(0, tile, y => { for (int x = 0; x < tile; x++) { int n = y * tile + x; if (solid[n] >= None) continue; float sum = 0f; int count = 0; for (int v = Math.Max(0, y - 2); v <= Math.Min(tile - 1, y + 2); v++) for (int u = Math.Max(0, x - 2); u <= Math.Min(tile - 1, x + 2); u++) { float q = raw[v * tile + u]; if (q <= 1f) { sum += q; count++; } } if (count > 2) wide[n] = sum / count; } }); face = wide;
        }
        /// <summary>How much of the mist in front is still in front, by how many points it is away from the aircraft: all of it close by, nothing at the end of the rim.</summary>
        public static float Parted(float off, int rim) { float t = (off - rim * 0.45f) / (rim * 0.55f + 1f); if (t <= 0f) return 1f; if (t >= 1f) return 0f; return 1f - t * t * (3f - 2f * t); }
        /// <summary>How far around the aircraft's outline the mist is parted. In quick rolls the outline drifts up to 1/130 of the picture before it is painted again.</summary>
        public static int RimOf(int tile) => Math.Max(6, tile / 48);
        private float[] split, nearby, far, share; private bool[] both, free;
        private static void Clip(float at, float way, float low, float high, ref float a, ref float b)
        {
            if (Math.Abs(way) < 1e-7f) { if (at < low || at > high) b = -1f; return; } float p = (low - at) / way, q = (high - at) / way; if (p > q) { float o = p; p = q; q = o; } if (p > a) a = p; if (q < b) b = q;
        }
        private static void Put(ushort[] paint, int at, float r, float g, float b, float solid, float cos)
        {
            if (solid < 0.002f) return; r /= solid; g /= solid; b /= solid;
            // Thin and even droplets near the sun split the light into faint colors.
            float play = 0.10f * Rise(0.80f, 0.97f, cos) * (1f - solid); if (play > 0.002f) { float w = solid * 5f + cos * 26f; r *= 1f + play * (float)Math.Sin(w); g *= 1f + play * (float)Math.Sin(w + 2.1f); b *= 1f + play * (float)Math.Sin(w + 4.2f); }
            paint[at] = Half(r); paint[at + 1] = Half(g); paint[at + 2] = Half(b); paint[at + 3] = Half(solid);
        }
        /// <summary>How much of a place on the wing's plane is wing, from 0 beside it to 1.</summary>
        /// <param name="soft">Metres over which the edge fades.</param>
        private float Wing(float x, float z, float soft)
        {
            float ax = Math.Abs(x); if (sheet <= 0f || ax >= x1) return 0f; float f = ax / x1 * (Wide - 1); int i = Math.Min(Wide - 2, (int)f); f -= i; float front = lead[i] + (lead[i + 1] - lead[i]) * f, back = trail[i] + (trail[i + 1] - trail[i]) * f;
            return Rise(-soft, soft, Math.Min(front - z, z - back)) * Rise(0f, soft, x1 - 0.5f + soft - ax);
        }
        /// <summary>How much sun reaches a place in the layer on top of the wing. With the sun on the other side of the wing it lies in its shadow.</summary>
        private float Lit(float x, float y, float z, Vec3 sun)
        {
            if (sheet <= 0f || sun.Y >= -0.01f) return 1f; float high = Over(x, y, z); if (high > 1e8f) return 1f; float far = Math.Max(0f, high) / -sun.Y, scale = tall[Math.Min(Wide - 1, (int)(Math.Abs(x) / x1 * (Wide - 1)))];
            return 1f - 0.95f * Wing(x + sun.X * far, z + sun.Z * far, 0.12f + 0.06f * far) * (1f - Rise(2.2f, 5f, high / scale));
        }
        /// <summary>Whether a line of sight from below goes through the wing. What the aircraft's drawn parts leave open there, the wing's outline still closes.</summary>
        private bool Through(Vec3 eye, Vec3 way)
        {
            if (sheet <= 0f || way.Y <= 1e-4f) return false; float level = floor[0]; for (int n = 0; n < 3; n++) { float d = (level - eye.Y) / way.Y; if (d <= 0f) return false; float x = eye.X + way.X * d, z = eye.Z + way.Z * d; if (n == 2) return Wing(x, z, 0.02f) > 0.5f; if (Math.Abs(x) >= x1) return false; level = floor[Math.Min(Wide - 1, (int)(Math.Abs(x) / x1 * (Wide - 1)))]; }
            return false;
        }
        /// <summary>How far above the wing a place is, or a huge number when no wing is there.</summary>
        private float Over(float x, float y, float z) { float ax = Math.Abs(x); if (sheet <= 0f || ax >= x1) return 1e9f; float f = ax / x1 * (Wide - 1); int i = Math.Min(Wide - 2, (int)f); return y - (floor[i] + (floor[i + 1] - floor[i]) * (f - i)); }

        /// <summary>
        /// What the graphics card has to know to do the work of Shade and March itself, see shaders/Assets/Mist.compute. The two tables are this mist's own ones and only
        /// there to be looked at. What belongs to a part of the mist that is off means nothing.
        /// </summary>
        internal struct Facts
        {
            /// <summary>For both wings, <see cref="Spots"/> numbers each: how strong it is, and its grain.</summary>
            public float[] Strong, Grain;
            public float Half, Front, Back, Sheet, Rope, Cone, RopeFrom, RopeFar, RopeSkin, RopeTail, Moment, Own, Size, Thick, Rear, Egg, Tail, TailAt, TailSize, Wet, Layer, LayerWay, LumpWay, WispWay, Tear, Lift, Most, Cold; public Slipstream Air;
        }
        internal Facts State => new Facts
        {
            Strong = strong, Grain = grain, Half = x1, Front = za, Back = zb, Sheet = sheet, Rope = rope, Cone = cone, RopeFrom = ropeFrom, RopeFar = ropeFar, RopeSkin = ropeSkin, RopeTail = ropeTail, Moment = t, Own = own, Size = size, Thick = thick, Rear = rear, Egg = egg,
            Tail = tail, TailAt = tailAt, TailSize = tailSize, Wet = wet, Layer = air.Height % 880f / 55f, LayerWay = layerWay, LumpWay = lumpWay, WispWay = wispWay, Tear = tear, Lift = lift, Most = most, Cold = cold, Air = air
        };
        /// <summary>How many numbers there are in the tables: on the wings, along the wings and ropes, and in the volume of light.</summary>
        internal const int Spots = 2 * Wide * Deep, Lengths = 5 * Wide + 7 * 2 * Along, Cells = Lx * Ly * Lz;
        /// <summary>Everything along the wings and along the ropes in one row, in the order in which the shader looks it up.</summary>
        internal void Lines(float[] into)
        {
            int at = 0; void Add(float[] of) { Array.Copy(of, 0, into, at, of.Length); at += of.Length; } Add(tall); Add(floor); Add(lead); Add(trail); Add(under); Add(rx); Add(ry); Add(rr); Add(rs); Add(rc); Add(rn); Add(rb);
        }

        /// <summary>A number in 16 bits, for the graphics card. Only for numbers from 0 to 65000.</summary>
        public static ushort Half(float v) { if (!(v > 6.2e-5f)) return 0; if (v > 65000f) v = 65000f; var b = new Bits { F = v }; int i = b.I; return (ushort)(((i >> 13) & 0x3FF) | ((((i >> 23) & 0xFF) - 112) << 10)); }
        public static float Whole(ushort h) { if (h == 0) return 0f; return new Bits { I = ((h & 0x3FF) << 13) | (((h >> 10) + 112) << 23) }.F; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)] private struct Bits { [System.Runtime.InteropServices.FieldOffset(0)] public float F; [System.Runtime.InteropServices.FieldOffset(0)] public int I; }
    }
}
