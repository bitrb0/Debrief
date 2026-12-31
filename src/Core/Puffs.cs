using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Debrief.Core
{
    /// <summary>One puff of smoke as the game has it.</summary>
    public struct Puff { public Vec3 Pos, Color; public float Size, Alpha, Age, Lives, Left; public uint Seed; public Vec3 Long; public float Glow; /// <summary>Smoke that wakes leave where it is.</summary>
        public bool Still; /// <summary>How much of the sun the clouds above take away, 0 to 1.</summary>
        public float Dim; /// <summary>How bright it burns, for a flame. 0 for smoke.</summary>
        public float Fire; /// <summary>A flame that is part of an explosion, not of a fire.</summary>
        public bool Ball; }

    /// <summary>
    /// Pictures of single puffs, made anew for the light and the direction of view of every picture. Each puff is a small cloud: light from the sun is
    /// followed through it, so it has a bright side and a shadow of its own, lumps when it is young and threads when it is old.
    /// </summary>
    public sealed class Billow
    {
        public const int Shapes = 5, Stages = 3, Levels = 6, Across = 10, Lit = Shapes * Stages * Levels, Burns = 4, Down = Lit / Across + 2 * Shapes * Burns / Across;
        private const int N = 40; private const float Reach = 1.18f;
        private readonly float[][] solid = new float[Shapes * Stages][], lit = new float[Shapes * Stages][], open = new float[Shapes * Stages][]; private Vec3 sun = new Vec3(0, 0, 0);
        public ushort[] Paint = new ushort[0]; public int Tile { get; private set; } public readonly float[] Mean = new float[Levels];
        private static readonly float[] thick = { 9f, 5.2f, 2.6f };
        /// <summary>How dense each puff is, for the graphics card: a cube of points for each shape and stage.</summary>
        internal float[][] Solid => solid;
        /// <summary>How many points across a puff are enough to find out how bright its picture is. It comes out within a quarter of a percent.</summary>
        private const int Rough = 24;
        private readonly float[][] rays = new float[Shapes * Stages][], softs = new float[Shapes * Stages][]; private readonly double[] mean = new double[Levels], sum = new double[Levels];

        /// <summary>From where the puffs are seen, and in which light.</summary>
        internal readonly struct Sight
        {
            public readonly Vec3 Ahead, Right, Up, Sun, Shine, High, Low; public readonly float Glow;
            public Sight(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low)
            {
                var right = Vec3.Cross(new Vec3(0, 1, 0), ahead); Ahead = ahead; Right = right.Length < 0.05f ? new Vec3(1, 0, 0) : right.Normalized; Up = Vec3.Cross(ahead, Right); Sun = toSun; Shine = shine; High = high; Low = low;
                // Smoke lets most light through forwards, so it glows around the sun.
                float cos = Vec3.Dot(ahead, toSun); Glow = 0.80f + 0.20f * Math.Min(5f, 0.64f / (float)Math.Pow(1.36f - 1.2f * cos, 1.5f));
            }
        }

        public Billow()
        {
            Grain.At(0f, 0f, 0f); Parallel.For(0, Shapes * Stages, k =>
            {
                int shape = k % Shapes, stage = k / Shapes; var d = new float[N * N * N]; float ox = shape * 7.31f + 0.4f, oy = shape * 3.17f, oz = shape * 11.9f; float soft = stage == 0 ? 0.13f : stage == 1 ? 0.30f : 0.55f;
                for (int z = 0; z < N; z++) for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float px = Spot(x), py = Spot(y), pz = Spot(z), r = (float)Math.Sqrt(px * px + py * py + pz * pz); if (r > 1.12f) continue;
                    // Round lumps with sharp folds between them, in three sizes.
                    float big = Grain.At(px * 0.9f + ox, py * 0.9f + oy, pz * 0.9f + oz), a = Lump(px * 1.7f + ox, py * 1.7f + oy, pz * 1.7f + oz), b = Lump(px * 3.6f - oy, py * 3.6f + oz, pz * 3.6f + ox), c = Grain.At(px * 5.5f + oz, py * 5.5f + ox, pz * 5.5f + oy);
                    float edge = 0.50f + 0.42f * (big - 0.5f) + 0.30f * (a - 0.4f) + 0.16f * (b - 0.4f) + 0.05f * (c - 0.5f), v = Damp.Rise(0f, 1f, (edge - r) / soft + 0.35f);
                    if (stage > 0) { float torn = Grain.At(px * 2.1f + oz, py * 2.1f + ox, pz * 2.1f + oy) * 0.6f + b * 0.4f; v *= Damp.Rise(stage == 1 ? 0.18f : 0.34f, stage == 1 ? 0.62f : 0.78f, torn); }
                    d[(z * N + y) * N + x] = v * Damp.Rise(1.10f, 0.86f, r);
                }
                solid[k] = d;
            });
        }
        private static float Spot(int i) => ((i + 0.5f) / N * 2f - 1f) * Reach;
        private static float Lump(float x, float y, float z) { float v = 2f * Grain.At(x, y, z) - 1f; return 1f - Math.Abs(v) * 1.6f; }
        private static float Look(float[] of, float x, float y, float z)
        {
            x = (x / Reach * 0.5f + 0.5f) * N - 0.5f; y = (y / Reach * 0.5f + 0.5f) * N - 0.5f; z = (z / Reach * 0.5f + 0.5f) * N - 0.5f; if (x < 0f || y < 0f || z < 0f || x >= N - 1 || y >= N - 1 || z >= N - 1) return 0f;
            int i = (int)x, j = (int)y, k = (int)z; float u = x - i, v = y - j, w = z - k; int o = (k * N + j) * N + i; float a = of[o] + (of[o + 1] - of[o]) * u, b = of[o + N] + (of[o + N + 1] - of[o + N]) * u, c = of[o + N * N] + (of[o + N * N + 1] - of[o + N * N]) * u, d = of[o + N * N + N] + (of[o + N * N + N + 1] - of[o + N * N + N]) * u; a += (b - a) * v; c += (d - c) * v; return a + (c - a) * w;
        }
        /// <summary>How the light gets through each puff. Only worked out again when the sun has moved.</summary>
        private void Shine(Vec3 toSun)
        {
            if (Vec3.Dot(toSun, sun) > 0.9998f) return; sun = toSun;
            Parallel.For(0, Shapes * Stages, k =>
            {
                float ext = thick[k / Shapes]; var d = solid[k]; var a = lit[k] ?? (lit[k] = new float[N * N * N]); var b = open[k] ?? (open[k] = new float[N * N * N]); const float step = 0.13f;
                for (int z = 0; z < N; z++) for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float px = Spot(x), py = Spot(y), pz = Spot(z), s = 0f, u = 0f; for (float q = 0.05f; q < 1.7f; q += step) { s += Look(d, px + toSun.X * q, py + toSun.Y * q, pz + toSun.Z * q); if (q < 1f) u += Look(d, px, py + q, pz); }
                    s *= ext * step; u *= ext * step; int o = (z * N + y) * N + x; a[o] = 0.62f * (float)Math.Exp(-s) + 0.26f * (float)Math.Exp(-0.33f * s) + 0.12f * (float)Math.Exp(-0.1f * s); b[o] = 0.35f + 0.65f * (float)Math.Exp(-0.55f * u);
                }
            });
        }

        /// <summary>Lays a picture out at twice the size. Every four points together are the one they came from, so from afar nothing changes, and from near it stays as soft.</summary>
        private void Spread(float[] from, int tile, int wide, int x0, int y0)
        {
            for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++) for (int c = 0; c < 4; c++)
            {
                int at = (y * tile + x) * 4 + c; float v = from[at], gx = (from[x + 1 < tile ? at + 4 : at] - from[x > 0 ? at - 4 : at]) * 0.125f, gy = (from[y + 1 < tile ? at + tile * 4 : at] - from[y > 0 ? at - tile * 4 : at]) * 0.125f;
                // Never below nothing, and never more than solid.
                float room = c == 3 ? Math.Min(v, 1f - v) : v, much = Math.Abs(gx) + Math.Abs(gy); if (much > room) { float k = Math.Max(0f, room) / much; gx *= k; gy *= k; }
                for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) Paint[((y0 + y * 2 + j) * wide + x0 + x * 2 + i) * 4 + c] = Mist.Half(v + (i == 0 ? -gx : gx) + (j == 0 ? -gy : gy));
            }
        }

        /// <summary>
        /// Paints the flames, once. Fire is a crumpled sheet of glowing soot around gas that is not burning yet: bright folds with dark holes between them,
        /// drawn upwards by its own heat, yellow where it is hottest and red where it goes out.
        /// </summary>
        private void Kindle(int tile)
        {
            int wide = tile * Across; bool finest = tile >= 256; Parallel.For(0, Shapes * Burns, k =>
            {
                int shape = k % Shapes, stage = k / Shapes, cell = Lit + k, x0 = cell % Across * tile, y0 = cell / Across * tile; float old = stage / (Burns - 1f), ox = shape * 5.3f + 0.7f, oy = shape * 9.1f - stage * 0.55f, oz = shape * 2.9f + stage * 0.35f; const int steps = 22;
                for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                {
                    float u = ((x + 0.5f) / tile * 2f - 1f) * 1.12f, v = ((y + 0.5f) / tile * 2f - 1f) * 1.12f, through = 1f, red = 0f, green = 0f, blue = 0f;
                    for (int i = 0; i < steps && through > 0.02f; i++)
                    {
                        float z = ((i + 0.5f) / steps * 2f - 1f) * 0.95f, sway = 0.55f * (0.35f + 0.65f * Math.Max(0f, v + 1f) * 0.5f), px = u + sway * (Grain.At(u * 1.1f + ox, v * 0.8f + oy, z + oz) - 0.5f), pz = z + sway * (Grain.At(u * 1.1f + oz, v * 0.8f + ox, z + oy) - 0.5f), top = Math.Max(0f, v), narrow = 1f + 0.75f * top * top, r = (float)Math.Sqrt((px * px + pz * pz) * narrow * narrow + v * v * 0.92f); if (r > 1.1f) continue;
                        float a = Grain.At(px * 1.7f + ox, v * 0.95f + oy, pz * 1.7f + oz), b = Grain.At(px * 3.7f + oz, v * 2.0f + oy * 1.7f, pz * 3.7f + ox), c = Grain.At(px * 8f + oy, v * 4.4f + ox, pz * 8f + oz), fold = 1f - Math.Abs(2f * a - 1f) * (1.55f + 0.5f * old), fine = 1f - Math.Abs(2f * b - 1f) * 1.7f, edge = 0.92f - 0.10f * old - r + 0.40f * (a - 0.5f) + 0.22f * (b - 0.5f) + 0.08f * (c - 0.5f); if (edge <= 0f) continue;
                        float thread = finest ? 0.16f * (Grain.At(px * 17f + ox, v * 9f + oz, pz * 17f + oy) - 0.5f) : 0f, sheet = Damp.Rise(0.34f + 0.20f * old, 0.98f, 0.62f * fold + 0.38f * fine + 0.10f * (c - 0.5f) + thread) * Damp.Rise(0f, 0.30f, edge); if (sheet < 0.01f) continue;
                        // How hot: hottest low down and deep inside, cooler where it thins out and as it gets older.
                        float heat = Math.Max(0f, Math.Min(1f, (0.10f + 0.80f * sheet + 0.42f * edge - 0.26f * (v + 0.4f) + 0.5f * (b - 0.5f)) * (1f - 0.38f * old))), stop = through * (1f - (float)Math.Exp(-sheet * (5.2f - 2.6f * old) * 2f * 0.95f / steps * 2.4f)); through -= stop;
                        red += stop * (0.07f + 1.75f * heat * heat); green += stop * (0.008f + 1.02f * heat * heat * heat * heat); blue += stop * (0.003f + 0.34f * (float)Math.Pow(heat, 9)); }
                    float cover = 1f - through, rim = Damp.Rise(1.12f, 0.98f, Math.Max(Math.Abs(u), Math.Abs(v))); int to = ((y0 + y) * wide + x0 + x) * 4; float one = cover > 0.002f ? 1f / cover : 0f; Paint[to] = Mist.Half(cover > 0.002f ? red * one : 0.7f); Paint[to + 1] = Mist.Half(cover > 0.002f ? green * one : 0.10f); Paint[to + 2] = Mist.Half(cover > 0.002f ? blue * one : 0.01f); Paint[to + 3] = Mist.Half(cover * rim);
                }
            });
        }

        /// <summary>
        /// Paints the balls of fire of an explosion, once. Fuel that goes up at one blow does not burn in tongues: it rolls outwards in round lumps, and soot
        /// forms on their cool outside, with the glow in the folds between them.
        /// </summary>
        private void Blast(int tile)
        {
            int wide = tile * Across; bool finest = tile >= 256; Parallel.For(0, Shapes * Burns, k =>
            {
                int shape = k % Shapes, stage = k / Shapes, cell = Lit + Shapes * Burns + k, x0 = cell % Across * tile, y0 = cell / Across * tile; float old = stage / (Burns - 1f), ox = shape * 6.1f + 2.3f, oy = shape * 3.7f + stage * 0.16f, oz = shape * 8.3f; const int steps = 26;
                for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                {
                    float u = ((x + 0.5f) / tile * 2f - 1f) * 1.10f, v = ((y + 0.5f) / tile * 2f - 1f) * 1.10f, through = 1f, red = 0f, green = 0f, blue = 0f;
                    for (int i = 0; i < steps && through > 0.02f; i++)
                    {
                        float z = 0.98f - (i + 0.5f) / steps * 1.6f, r = (float)Math.Sqrt(u * u + v * v + z * z); if (r > 1.08f) continue;
                        float a = Lump(u * 1.5f + ox, v * 1.5f + oy, z * 1.5f + oz), b = Lump(u * 3.3f + oz, v * 3.3f + ox, z * 3.3f + oy), c = Grain.At(u * 6.5f + oy, v * 6.5f + oz, z * 6.5f + ox), big = Grain.At(u * 0.9f + oz, v * 0.9f + oy, z * 0.9f + ox);
                        float edge = 0.60f + 0.34f * (big - 0.5f) + 0.34f * (a - 0.4f) + 0.17f * (b - 0.4f) + 0.07f * (c - 0.5f) - r; if (edge <= 0f) continue;
                        float full = Damp.Rise(0f, 0.10f + 0.16f * old, edge), stop = through * (1f - (float)Math.Exp(-full * (13f - 6f * old) * 1.6f / steps)); through -= stop;
                        // The lumps stand out and cool first. Deep in the folds it is still bright.
                        float grit = finest ? 0.14f * (Grain.At(u * 14f + oz, v * 14f + ox, z * 14f + oy) - 0.5f) : 0f, crust = Damp.Rise(0.62f - 0.34f * old, 1.05f - 0.30f * old, 0.60f * a + 0.34f * b + 0.28f * c + 0.16f * big + grit), heat = Math.Max(0f, Math.Min(1f, (0.62f + 1.3f * edge + 0.55f * (0.5f - b) + 0.35f * (0.5f - c)) * (1f - 0.94f * crust) * (1f - 0.40f * old)));
                        red += stop * (0.030f + 1.70f * heat * heat); green += stop * (0.020f + 0.98f * heat * heat * heat * heat); blue += stop * (0.015f + 0.34f * (float)Math.Pow(heat, 9)); }
                    float cover = 1f - through, rim = Damp.Rise(1.10f, 0.97f, Math.Max(Math.Abs(u), Math.Abs(v))); int to = ((y0 + y) * wide + x0 + x) * 4; float one = cover > 0.002f ? 1f / cover : 0f; Paint[to] = Mist.Half(cover > 0.002f ? red * one : 0.4f); Paint[to + 1] = Mist.Half(cover > 0.002f ? green * one : 0.08f); Paint[to + 2] = Mist.Half(cover > 0.002f ? blue * one : 0.01f); Paint[to + 3] = Mist.Half(cover * rim);
                }
            });
        }

        /// <summary>Draws all puffs into one picture, each in several degrees of shadow from other smoke.</summary>
        /// <param name="ahead">From the camera to the smoke.</param>
        /// <param name="fine">2 when flames are in the picture: they get twice as many points each way, and the smoke stays as it is.</param>
        public void Draw(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low, int tile, int fine = 1)
        {
            int big = tile * fine; if (Tile != big) { Tile = big; Paint = new ushort[big * Across * big * Down * 4]; Kindle(big); Blast(big); }
            Work(new Sight(ahead, toSun, shine, high, low), tile, fine, true);
        }

        /// <summary>Only finds out how bright the pictures would be, for when the graphics card paints them. Takes next to nothing, except when the sun has moved.</summary>
        public void Gauge(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low) => Work(new Sight(ahead, toSun, shine, high, low), Rough, 1, false);

        /// <param name="paint">Whether to paint at all, or only to work out Mean.</param>
        private void Work(Sight of, int tile, int fine, bool paint)
        {
            Shine(of.Sun); int big = tile * fine, wide = big * Across, n = tile * tile; Array.Clear(mean, 0, Levels); Array.Clear(sum, 0, Levels);
            Parallel.For(0, Shapes * Stages, k =>
            {
                Vec3 ahead = of.Ahead, right = of.Right, up = of.Up, shine = of.Shine, high = of.High, low = of.Low; float glow = of.Glow, ext = thick[k / Shapes]; const int steps = 30; const float len = 2.2f / steps; double ms = 0, mo = 0, mc = 0;
                // Three pictures in a row: how much sun and how much sky each point shows, and how solid it is.
                var ray = rays[k]; if (ray == null || ray.Length != 3 * n) rays[k] = ray = new float[3 * n]; else Array.Clear(ray, 0, ray.Length);
                for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                {
                    float u = ((x + 0.5f) / tile * 2f - 1f) * 1.14f, v = ((y + 0.5f) / tile * 2f - 1f) * 1.14f; if (u * u + v * v > 1.25f) continue; float through = 1f, sa = 0f, op = 0f; var p = right * u + up * v - ahead * 1.1f;
                    for (int i = 0; i < steps && through > 0.01f; i++) { float q = (i + 0.5f) * len, X = p.X + ahead.X * q, Y = p.Y + ahead.Y * q, Z = p.Z + ahead.Z * q, d = Look(solid[k], X, Y, Z); if (d < 0.004f) continue; float stop = 1f - (float)Math.Exp(-d * ext * len); stop *= through; sa += stop * Look(lit[k], X, Y, Z); op += stop * Look(open[k], X, Y, Z); through -= stop; }
                    float cover = 1f - through; int at = y * tile + x; if (cover > 0.002f) { ray[2 * n + at] = Math.Min(1f, cover * 1.01f); ray[at] = sa / cover; ray[n + at] = op / cover; ms += sa; mo += op; mc += cover; }
                }
                float As = (float)(ms / Math.Max(1e-6, mc)), Ao = (float)(mo / Math.Max(1e-6, mc));
                for (int l = 0; l < Levels; l++)
                {
                    float dark = l / (Levels - 1f), f = glow * (float)Math.Exp(-3.6f * dark * dark - 0.5f * dark), g = 1f - 0.45f * dark; int cell = l * Shapes * Stages + k, x0 = cell % Across * big, y0 = cell / Across * big; double seen = 0; float[] soft = null; if (paint && fine > 1) { soft = softs[k]; if (soft == null || soft.Length != n * 4) softs[k] = soft = new float[n * 4]; }
                    for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                    {
                        int at = y * tile + x, to = ((y0 + y) * wide + x0 + x) * 4; float a = ray[2 * n + at]; if (!paint && a <= 0f) continue; float S = (a > 0.002f ? ray[at] : As) * f, O = (a > 0.002f ? ray[n + at] : Ao) * g, w = Math.Max(0f, Math.Min(1f, (O - 0.35f) / 0.65f)); float r = shine.X * S + (low.X + (high.X - low.X) * w) * O, gr = shine.Y * S + (low.Y + (high.Y - low.Y) * w) * O, b = shine.Z * S + (low.Z + (high.Z - low.Z) * w) * O;
                        seen += a * (r + gr + b) / 3f; if (!paint) continue; if (soft != null) { at *= 4; soft[at] = r; soft[at + 1] = gr; soft[at + 2] = b; soft[at + 3] = a; } else { Paint[to] = Mist.Half(r); Paint[to + 1] = Mist.Half(gr); Paint[to + 2] = Mist.Half(b); Paint[to + 3] = Mist.Half(a); }
                    }
                    if (soft != null) Spread(soft, tile, wide, x0, y0);
                    lock (mean) { mean[l] += seen; sum[l] += mc; }
                }
            });
            for (int l = 0; l < Levels; l++) Mean[l] = (float)(mean[l] / Math.Max(1e-6, sum[l]));
        }
    }

    /// <summary>Turns the game's puffs into what a video shows: split where air is turning, sorted, shaded by one another, and laid out as squares.</summary>
    public sealed class Smoke
    {
        public const int Most = 24000;
        public Puff[] Of = new Puff[1024]; public int Count; private Puff[] next = new Puff[1024]; private float[] shade = new float[1024], stages = new float[1024]; private int[] order = new int[1024], order2 = new int[1024]; private uint[] keys = new uint[1024], keys2 = new uint[1024]; private byte[] many = new byte[1024]; private readonly int[] tally = new int[3 * 2048];
        public Vec3[] Points = new Vec3[0]; public float[] U = new float[0], V = new float[0]; public Vec3[] Tint = new Vec3[0]; public float[] Solid = new float[0]; public int Squares { get; private set; }
        /// <summary>Where the squares of every flame are, so that flames can move on without laying all the smoke anew.</summary>
        public readonly List<(uint Seed, int From, int Many)> Fires = new List<(uint, int, int)>();
        /// <summary>How many puffs were split up by an aircraft in the last picture.</summary>
        public int Split { get; private set; }

        public void Clear() => Count = 0;
        public void Add(in Puff p) { if (Count >= Most) return; if (Count == Of.Length) Array.Resize(ref Of, Count * 2); Of[Count++] = p; }

        private static readonly Comparer<Puff> earlier = Comparer<Puff>.Create((a, b) => a.Left.CompareTo(b.Left));
        /// <summary>Smoke that comes as a line of puffs too far apart to touch gets more of them in between.</summary>
        /// <param name="loose">For smoke that is not one ribbon: only puffs that left one after the other, and lie apart like pearls on a string.</param>
        public void Join(int from, bool loose = false)
        {
            int end = Count; if (end - from < 2) return; Array.Sort(Of, from, end - from, earlier);
            for (int i = from; i + 1 < end; i++)
            {
                var a = Of[i]; var b = Of[i + 1]; float gap = Vec3.Distance(a.Pos, b.Pos), size = Math.Max(0.05f, 0.5f * (a.Size + b.Size)), apart = b.Left - a.Left, sure = 1f; if (apart > 1.2f || gap > 280f || !loose && gap > size * 220f) continue;
                if (loose) { if (apart < 0.012f || gap > 6f * size) continue; sure = Math.Min(1f, 6f - gap / size); }
                // Every place between the two is halved, and halved again, as often as it takes. While the puffs grow, the last ones added fade away instead of all moving about.
                float want = gap / (size * (loose ? 0.50f : 0.36f)); if (want <= 1f) continue; int halved = Math.Min(5, (int)Math.Ceiling(Math.Log(want, 2.0))); int all = 1 << halved; float last = Math.Min(1f, want / (all >> 1) - 1f), real = gap / Math.Min(want, all), every = Math.Min(1f, real / size * 1.5f);
                // A fresh trail is thin, and what makes it left it at the speed of a missile. Its puffs are drawn out until they touch, or it would be a string of beads.
                float thin = Damp.Rise(0.30f, 0.9f, real / size), uneven = 1f - 0.75f * thin; var along = (b.Pos - a.Pos) * (1f / Math.Max(0.01f, gap)); var drawn = along * (Math.Max(0f, real - 0.25f * size) * 1.5f * thin); if (!loose || thin < 0.5f) { Of[i].Alpha = Of[i].Alpha + (Thin(a.Alpha, every) - Of[i].Alpha) * sure; Of[i].Long = drawn; }
                for (int k = 1; k < all; k++)
                {
                    float q = k / (float)all, much = (k & 1) == 1 ? last * sure : sure; if (much < 0.02f) continue; uint seed = Mix(a.Seed + (uint)(k * (32 / all)) * 7919u); var p = a; p.Seed = seed; p.Pos = a.Pos + (b.Pos - a.Pos) * q + Spread(seed) * (size * uneven * (0.08f + 0.14f * Grain.At(a.Left * 1.3f + q * apart * 1.3f, 2.2f, 9.4f))); p.Size = (a.Size + (b.Size - a.Size) * q) * (1f + 0.48f * uneven * (Part(seed, 3) - 0.5f)); p.Alpha = much * Thin(a.Alpha + (b.Alpha - a.Alpha) * q, every); p.Age = a.Age + (b.Age - a.Age) * q; p.Left = a.Left + apart * q; p.Color = a.Color + (b.Color - a.Color) * q; p.Glow = a.Glow + (b.Glow - a.Glow) * q; p.Long = drawn; Add(p);
                }
            }
        }

        /// <summary>Many puffs that cover each other must not be more solid together than the one ribbon that they replace.</summary>
        private static float Thin(float alpha, float share) => 1f - (float)Math.Pow(1f - Math.Max(0f, Math.Min(0.96f, alpha)), Math.Max(0.05f, share));

        /// <summary>Smoke that is blown at the ground spreads out over it and curls up again. The game lets it pass right through.</summary>
        /// <param name="floor">How high the ground is there.</param>
        public static Vec3 Land(Vec3 at, Vec3 flies, float size, uint seed, float floor)
        {
            if (floor < -9000f) return at; float deep = floor - at.Y; seed = Mix(seed + 977u);
            // It rests on the ground instead of being cut in half by it.
            float rests = floor + Math.Min(12f, size * (0.20f + 0.22f * Part(seed, 25))); if (deep <= 0f) return at.Y >= rests ? at : new Vec3(at.X, rests, at.Z); deep = Math.Min(deep, 80f);
            float a = Part(seed, 21) * 6.2831853f, wide = 0.25f + 0.55f * Part(seed, 22), flat = (float)Math.Sqrt(flies.X * flies.X + flies.Z * flies.Z); var along = flat > 0.05f ? new Vec3(flies.X / flat, 0, flies.Z / flat) : new Vec3(0, 0, 0);
            return new Vec3(at.X, rests, at.Z) + along * (deep * 0.6f) + new Vec3((float)Math.Cos(a), 0, (float)Math.Sin(a)) * (deep * wide) + new Vec3(0, Math.Min(deep, size * 2f) * (0.10f + 0.50f * Part(seed, 23) * Part(seed, 24)), 0);
        }

        private static uint Mix(uint s) { s ^= s >> 15; s *= 2246822519u; s ^= s >> 13; s *= 3266489917u; s ^= s >> 16; return s; }
        private static float Part(uint s, int k) => (Mix(s + (uint)k * 2654435761u) & 0xFFFF) / 65535f;
        private static Vec3 Spread(uint s) { float z = Part(s, 11) * 2f - 1f, a = Part(s, 12) * 6.2831853f, r = (float)Math.Sqrt(Math.Max(0f, 1f - z * z)), q = (float)Math.Pow(Part(s, 13), 0.3333); return new Vec3(r * (float)Math.Cos(a) * q, z * q, r * (float)Math.Sin(a) * q); }

        /// <summary>Where a piece of smoke was in the picture before.</summary>
        private struct Known { public uint Seed; public Vec3 Home, Pos; public float T, Mixed; }
        // In several drawers, so that they can be filled side by side.
        private const int Drawers = 16; private Dictionary<uint, Known>[] known = Empty(), fresh = Empty(); private static Dictionary<uint, Known>[] Empty() { var all = new Dictionary<uint, Known>[Drawers]; for (int i = 0; i < Drawers; i++) all[i] = new Dictionary<uint, Known>(); return all; }
        private Vec3 Carried(Mine m, uint seed, Vec3 home, float left, float t, Stir.Pass[] near, int n, out float mixed)
        {
            Vec3 pos; if (known[seed % Drawers].TryGetValue(seed, out var k) && t >= k.T && t - k.T < 0.2f && Vec3.Distance(home, k.Home) < 1f) { mixed = k.Mixed; pos = Stir.Onward(k.Pos + (home - k.Home), home, k.T, t, near, n, ref mixed); } else pos = Stir.Carry(home, left, t, near, n, out mixed);
            m.Know(new Known { Seed = seed, Home = home, Pos = pos, T = t, Mixed = mixed }); return pos;
        }

        private sealed class Mine
        {
            public Known[] Seen = new Known[128]; public int Seens; public void Know(in Known k) { if (Seens == Seen.Length) Array.Resize(ref Seen, Seens * 2); Seen[Seens++] = k; }
            public Puff[] Out = new Puff[256]; public int N; public int Split; public void Empty() => Seens = N = Split = 0; public void Put(in Puff p) { if (N == Out.Length) Array.Resize(ref Out, N * 2); Out[N++] = p; } }

        /// <summary>Carries all smoke through the wakes of aircraft. A puff that is caught falls into many small ones, and so lines of smoke wind up into spirals.</summary>
        private float room = 1f; private Mine[] made = new Mine[0];
        public void Wind(Stir air, float t)
        {
            Split = 0; if (air == null || Count == 0) return; int blocks = (Count + 63) / 64; if (made.Length < blocks) Array.Resize(ref made, blocks + blocks / 2); float may = Math.Min(1f, 9000f / Math.Max(1, Count)); if (may < room * 0.8f || may > room * 1.5f) room = may; float roomy = room;
            Parallel.For(0, blocks, () => new Stir.Pass[3], (b, state, near) =>
            {
                var m = made[b] ?? (made[b] = new Mine()); m.Empty();
                for (int i = b * 64, end = Math.Min(Count, i + 64); i < end; i++)
                {
                    var p = Of[i]; int n = air.Passes(p.Pos, p.Size * 0.5f, p.Left, t, near); if (n == 0) { m.Put(p); continue; }
                    // The smoke of tires lies on the runway, where the ground holds the wake back. The aircraft that made it only curls it a little.
                    if (p.Still) for (int k = 0; k < n; k++) { near[k].Sink = 0f; if (near[k].Own) near[k].Spin *= 0.3f; }
                    float half = 0f, first = float.MaxValue; bool own = true; for (int k = 0; k < n; k++) { half = Math.Max(half, near[k].Half); first = Math.Min(first, near[k].When); own &= near[k].Own; }
                    // A cloud much larger than the aircraft falls into more and smaller pieces, or a hole of the size of the aircraft could not show in it.
                    float big = Damp.Rise(2.5f, 6f, p.Size / half), since = t - Math.Max(first, p.Left), fine = Math.Max(0.075f * half, (0.14f - 0.05f * big) * p.Size); float pieces = own ? 1f : Math.Max(5f, Math.Min(46f + 74f * big, (float)Math.Pow(p.Size / fine, 1.8) * 1.6f) * (0.25f + 0.75f * roomy)); if (p.Fire > 0f) pieces = 1f; int parts = (int)Math.Ceiling(pieces);
                    // Smoke that the wake only shoves aside a little stays as it is.
                    var gone = Carried(m, Mix(p.Seed + 71u), p.Pos, p.Left, t, near, n, out float torn); float hit = Damp.Rise(0.06f, 0.42f, Vec3.Distance(gone, p.Pos) / p.Size + 0.30f * torn);
                    // The middle of a large cloud may lie far from where the aircraft went through. What counts is the part of it that was hit.
                    if (big > 0f && !own) for (int k = 0; k < n && hit < 1f; k++) { var to = near[k].Middle - p.Pos; float off = to.Length, inside = 0.42f * p.Size; if (off > inside + 0.8f * half) continue; var at = off > inside ? p.Pos + to * (inside / off) : near[k].Middle; at += near[k].Right * (0.5f * half); var there = Carried(m, Mix(p.Seed + 97u + (uint)k), at, p.Left, t, near, n, out float mixed); hit = Math.Max(hit, big * Damp.Rise(0.05f, 0.35f, Vec3.Distance(there, at) / (2f * half) + 0.2f * mixed)); }
                    if (hit > 0f) m.Split++;
                    if (p.Still && gone.Y != p.Pos.Y) gone = new Vec3(gone.X, Math.Max(p.Pos.Y - 0.1f, p.Pos.Y + (gone.Y - p.Pos.Y) * 0.6f), gone.Z);
                    if (parts < 2 || hit <= 0f) { p.Pos = gone; m.Put(p); continue; }
                    if (hit < 1f) { var old = p; old.Pos = gone; old.Alpha *= 1f - hit; m.Put(old); }
                    float small = Math.Max(fine, p.Size / (float)Math.Pow(pieces, 0.45)), over = p.Size * p.Size / (pieces * small * small), thin = 1f - (float)Math.Pow(1f - Math.Min(0.97f, p.Alpha), Math.Min(1f, over * 1.25f));
                    for (int k = 0; k < parts; k++)
                    {
                        uint seed = Mix(p.Seed + (uint)k * 40503u + 17u); var c = p; c.Seed = seed; var at = p.Pos + Spread(seed) * (p.Size * 0.36f); int which = 0; float close = float.MaxValue; for (int j = 0; j < n; j++) { float d = Vec3.Distance(at, near[j].Middle); if (d < close) { close = d; which = j; } }
                        // Two points side by side drift apart where the air turns at different speeds. That is how far this piece is drawn out.
                        ref var w = ref near[which]; float side = Vec3.Dot(at - w.Middle, w.Right), high = Vec3.Dot(at - w.Middle, w.Up), cx = side - (side < 0f ? -0.785f : 0.785f) * w.Half, len = Math.Max(0.01f, (float)Math.Sqrt(cx * cx + high * high)); var outward = (w.Right * (cx / len) + w.Up * (high / len)) * (small * 0.22f);
                        var end1 = Carried(m, seed, at, p.Left, t, near, n, out float mixed); var end2 = Carried(m, seed ^ 0x55555555u, at + outward, p.Left, t, near, n, out _); var pull = end2 - end1; float grow = 1f + 0.42f * mixed * (float)Math.Sqrt(Math.Min(9f, since)), s = small * grow, draw = Math.Min(2.8f * s, Math.Max(0f, pull.Length - small * 0.22f)); c.Pos = end1; c.Size = s; c.Long = draw > 0.02f * s ? pull.Normalized * draw : new Vec3(0, 0, 0);
                        c.Alpha = Math.Min(1f, pieces - k) * hit * thin * (1f - 0.38f * mixed * Damp.Rise(0.05f, 1.2f, since)) * (float)Math.Pow(grow, -1.1) * (float)Math.Pow(s / (s + draw), 0.6) * (1f - 0.35f * mixed * Damp.Rise(1.5f, 9f, since)); c.Age = Math.Max(p.Age, Math.Min(1f, 0.22f * mixed * Math.Min(2.6f, since) + 0.30f)); m.Put(c);
                    }
                }
                return near;
            }, _ => { });
            Parallel.For(0, Drawers, d => { var into = fresh[d]; into.Clear(); for (int b = 0; b < blocks; b++) { var m = made[b]; var seen = m.Seen; for (int i = 0; i < m.Seens; i++) if (seen[i].Seed % Drawers == d) into[seen[i].Seed] = seen[i]; } }); (known, fresh) = (fresh, known);
            int all = 0; for (int b = 0; b < blocks; b++) { all += made[b].N; Split += made[b].Split; } if (next.Length < all) next = new Puff[all + all / 4 + 1024]; int put = 0; for (int b = 0; b < blocks; b++) { var m = made[b]; Array.Copy(m.Out, 0, next, put, m.N); put += m.N; } (Of, next) = (next, Of); Count = put;
        }

        private readonly Dictionary<uint, (float Dark, float T)> shadows = new Dictionary<uint, (float, float)>(); private bool[] anew = new bool[0]; private float[] sideOf = new float[0], otherOf = new float[0], deepOf = new float[0], closeOf = new float[0], muchOf = new float[0];
        /// <summary>How much of the sun is held back by smoke in between, 0 to 1 for each puff.</summary>
        /// <param name="now">When this is, or NaN for a single picture. Shadows change slowly, so the passes of one picture share them.</param>
        public void Shade(Vec3 toSun, float dense = 1f, float now = float.NaN)
        {
            if (shade.Length < Count) shade = new float[Of.Length]; if (anew.Length < Count) anew = new bool[Of.Length]; var side = Math.Abs(toSun.Y) > 0.9f ? new Vec3(1, 0, 0) : Vec3.Cross(new Vec3(0, 1, 0), toSun).Normalized; var other = Vec3.Cross(toSun, side); 
            // With a lot of smoke only some of the puffs throw shadows, for all of them. Which ones follows from the puffs themselves, and they come and go little by little: otherwise all shadows would jump whenever one puff is added.
            float share = Math.Min(1f, 2600f / Math.Max(1, Count)); int casts = 0; if (sideOf.Length < Count) { int most = Of.Length; sideOf = new float[most]; otherOf = new float[most]; deepOf = new float[most]; closeOf = new float[most]; muchOf = new float[most]; }
            for (int i = 0; i < Count; i++)
            {
                ref readonly var p = ref Of[i]; if (p.Fire > 0f) continue; float much = share >= 1f ? 1f : Math.Min(1f, (share - Part(p.Seed, 31)) / (0.3f * share)); if (!(much > 0f)) continue; much = share >= 1f ? 1f : much / (0.85f * share);
                sideOf[casts] = Vec3.Dot(p.Pos, side); otherOf[casts] = Vec3.Dot(p.Pos, other); deepOf[casts] = Vec3.Dot(p.Pos, toSun); float s = Math.Max(0.05f, p.Size * 0.5f); closeOf[casts] = 1f / (s * s * 0.55f); muchOf[casts++] = p.Alpha * much * dense;
            }
            Parallel.For(0, (Count + 127) / 128, z =>
            {
                float[] a = sideOf, b = otherOf, c = deepOf, r = closeOf, q = muchOf; int m = casts;
                for (int i = z * 128, end = Math.Min(Count, i + 128); i < end; i++) { ref readonly var p = ref Of[i]; float x = Vec3.Dot(p.Pos, side), y = Vec3.Dot(p.Pos, other), d = Vec3.Dot(p.Pos, toSun), sum = 0f, earlier = -1f; anew[i] = true; if (!float.IsNaN(now)) { if (shadows.TryGetValue(p.Seed, out var was) && now >= was.T && now - was.T < 0.45f) { if (now - was.T < 0.024f) { shade[i] = was.Dark; anew[i] = false; continue; } earlier = was.Dark; } } for (int j = 0; j < m; j++) { float e = c[j] - d; if (e <= 0f) continue; float u = a[j] - x, v = b[j] - y, f = (u * u + v * v) * r[j]; if (f < 1f) { float near = e * e * r[j]; sum += q[j] * (1f - f) * (near < 1f ? near : 1f); } } shade[i] = 1f - (float)Math.Exp(-0.42f * sum); if (earlier >= 0f) shade[i] += (earlier - shade[i]) * 0.72f; }
            });
            if (float.IsNaN(now)) return; 
            // Only what is no longer there is forgotten. Forgetting everything meant working out all shadows anew again and again, just when there was most smoke.
            if (shadows.Count > Math.Max(60000, 3 * Count)) { var gone = new List<uint>(); foreach (var k in shadows) if (now < k.Value.T || now - k.Value.T > 0.45f) gone.Add(k.Key); foreach (uint k in gone) shadows.Remove(k); }
             for (int i = 0; i < Count; i++) if (anew[i]) shadows[Of[i].Seed] = (shade[i], now);
        }

        private int Flame(in Puff p, float dist, Vec3 right, Vec3 up, Vec3 fog, float haze, int squares)
        {
            float half = p.Size * 0.62f, stage = Math.Max(0f, Math.Min(Billow.Burns - 1.001f, p.Age * (Billow.Burns - 1))), alpha = Math.Min(1f, p.Alpha) * Damp.Rise(0.15f, 1.1f, dist / Math.Max(0.3f, p.Size)), gone = 1f - (float)Math.Exp(haze < 0f ? -(haze * dist) * (haze * dist) : -haze * dist); int first = (int)stage, shape = (int)(p.Seed % Billow.Shapes); float part = Damp.Rise(0f, 1f, stage - first), turn = Part(p.Seed, 41) > 0.5f ? 1f : -1f;
            // Flames lean where they are blown to, and are drawn out that way.
            float lx = Vec3.Dot(p.Long, right), ly = Vec3.Dot(p.Long, up), much = (float)Math.Sqrt(lx * lx + ly * ly); if (much > 1e-4f) { lx /= much; ly /= much; } else { lx = 0f; ly = 1f; } int kind = Billow.Lit; if (p.Ball) { float round = Part(p.Seed, 43) * 6.2832f; lx = (float)Math.Sin(round); ly = (float)Math.Cos(round); much = 0f; kind += Billow.Shapes * Billow.Burns; } var top = right * lx + up * ly; var side = right * ly - up * lx; var color = new Vec3(p.Fire, p.Fire, p.Fire) * (1f - gone) + fog * (gone * 0.5f);
            for (int s = 0; s < 2; s++)
            {
                float weight = s == 0 ? 1f - part : part; if (weight < 0.01f) continue; int cell = kind + (first + s) * Billow.Shapes + shape, o = squares++ * 4; float a = 1f - (float)Math.Pow(1f - Math.Min(0.995f, alpha), weight);
                for (int k = 0; k < 4; k++) { float x = (k & 1) * 2 - 1, y = (k >> 1) * 2 - 1; Points[o + k] = p.Pos + side * (x * half) + top * (y * half + (y > 0 ? much : 0f)); U[o + k] = (cell % Billow.Across + 0.5f + x * turn * 0.49f) / Billow.Across; V[o + k] = (cell / Billow.Across + 0.5f + y * 0.49f) / Billow.Down; Tint[o + k] = color; Solid[o + k] = a; }
            }
            return squares;
        }

        /// <param name="mean">How bright the pictures of the puffs are at each degree of shadow.</param>
        /// <param name="fog">The color of the haze. How dense it is comes next, below zero when it grows with the square of the distance.</param>
        /// <param name="floor">How high a place is above the ground, or null.</param>
        public void Lay(Vec3 eye, float[] mean, Vec3 fog, float haze, Vec3 fire, Func<Vec3, float> floor)
        {
            if (order.Length < Count) { int most = Of.Length; order = new int[most]; order2 = new int[most]; keys = new uint[most]; keys2 = new uint[most]; stages = new float[most]; many = new byte[most]; } Sort(eye);
            int need = Count * 2 * 4; if (Points.Length < need) { need += need / 2; Points = new Vec3[need]; U = new float[need]; V = new float[need]; Tint = new Vec3[need]; Solid = new float[need]; } int squares = 0, all = Count; Fires.Clear();
            // How many squares each puff needs is known at once. Then each has its own place, and all processor cores can lay them side by side. Only the few near the
            // ground wait for the end, because the ground may only be asked for from here.
            if (starts.Length < Count + 1) { starts = new int[Of.Length + 1]; } ground.Clear();
            Parallel.For(0, (all + 255) / 256, b =>
            {
                for (int n = b * 256, end = Math.Min(all, n + 256); n < end; n++)
                {
                    many[n] = 0; ref readonly var p = ref Of[order[n]]; if (p.Alpha < 0.004f || p.Size < 0.01f || Real(~keys[n]) < 0.3f) continue; float stage, part;
                    if (p.Fire > 0f) { stage = Math.Max(0f, Math.Min(Billow.Burns - 1.001f, p.Age * (Billow.Burns - 1))); part = Damp.Rise(0f, 1f, stage - (int)stage); } else { stage = Math.Min(1.999f, 2.1f * (float)Math.Pow(Math.Max(0f, Math.Min(1f, p.Age)), 0.85)); part = Damp.Rise(0.25f, 0.75f, stage - (int)stage); }
                    stages[n] = stage; many[n] = (byte)((1f - part < 0.01f ? 0 : 1) + (part < 0.01f ? 0 : 1));
                }
            });
            for (int n = 0; n < all; n++)
            {
                starts[n] = squares; int here = many[n]; if (here == 0) continue; squares += here; ref readonly var p = ref Of[order[n]];
                if (p.Fire > 0f) Fires.Add((p.Seed, squares - here, here)); else if (floor != null && floor(p.Pos) < p.Size * 1.2f) ground.Add(n);
            }
            starts[all] = squares; Parallel.For(0, (all + 255) / 256, b => { for (int n = b * 256, end = Math.Min(all, n + 256); n < end; n++) if (starts[n + 1] > starts[n]) One(n, starts[n], eye, mean, fog, haze, fire, null); });
            foreach (int n in ground) if (starts[n + 1] > starts[n]) One(n, starts[n], eye, mean, fog, haze, fire, floor);
            Squares = squares;
        }

        private static unsafe uint Bits(float v) => *(uint*)&v;
        private static unsafe float Real(uint b) => *(float*)&b;
        /// <summary>
        /// Puts the farthest puff first. The bits of a number that is not below zero grow with it, so whole numbers can be sorted instead, eleven bits at a
        /// time. Puffs that are equally far away stay in the order in which they came.
        /// </summary>
        private void Sort(Vec3 eye)
        {
            int n = Count; Array.Clear(tally, 0, tally.Length); for (int i = 0; i < n; i++) { uint k = ~Bits(Vec3.Distance(Of[i].Pos, eye)); order[i] = i; keys[i] = k; tally[k & 2047]++; tally[2048 + (k >> 11 & 2047)]++; tally[4096 + (k >> 22)]++; }
            for (int turn = 0; turn < 3; turn++)
            {
                int from = turn * 2048, down = turn * 11, sum = 0; for (int i = from; i < from + 2048; i++) { int here = tally[i]; tally[i] = sum; sum += here; }
                for (int i = 0; i < n; i++) { uint k = keys[i]; int to = tally[from + (int)(k >> down & 2047)]++; keys2[to] = k; order2[to] = order[i]; }
                (keys, keys2) = (keys2, keys); (order, order2) = (order2, order);
            }
        }

        private int[] starts = new int[1025]; private readonly List<int> ground = new List<int>();
        /// <summary>Lays one puff.</summary>
        /// <param name="floor">Only for a puff near the ground.</param>
        private void One(int n, int squares, Vec3 eye, float[] mean, Vec3 fog, float haze, Vec3 fire, Func<Vec3, float> floor)
        {
            bool low = floor != null;
            ref readonly var p = ref Of[order[n]]; var to = p.Pos - eye; float dist = to.Length; to = to * (1f / dist); var right = Vec3.Cross(new Vec3(0, 1, 0), to); right = right.Length < 0.02f ? new Vec3(1, 0, 0) : right.Normalized; var up = Vec3.Cross(to, right);
            if (p.Fire > 0f) { Flame(p, dist, right, up, fog, haze, squares); return; }
            float half = p.Size * 0.62f, stage = stages[n], part = stage - (int)stage, near = Damp.Rise(0.15f, 1.1f, dist / Math.Max(0.3f, p.Size)), alpha = Math.Min(1f, p.Alpha) * near; int first = (int)stage, shape = (int)(p.Seed % Billow.Shapes); part = Damp.Rise(0.25f, 0.75f, part);
            // A few steps of shadow are painted. How bright each puff is in the end lies in between, so that none jumps from one step to the next.
            float dark = Math.Max(0f, Math.Min(Billow.Levels - 1.001f, (1f - (1f - shade[order[n]]) * (1f - 0.6f * Of[order[n]].Dim)) * (Billow.Levels - 1))); int level = (int)(dark + 0.5f), under = (int)dark; float bright = Math.Max(1e-4f, mean[level]);
            float gone = 1f - (float)Math.Exp(haze < 0f ? -(haze * dist) * (haze * dist) : -haze * dist); var color = p.Color * ((1f - gone) * (mean[under] + (mean[under + 1] - mean[under]) * (dark - under)) / bright) + fog * (gone / bright) + fire * (p.Glow / bright);
            var longer = p.Long; float len = longer.Length; float lx = 0f, ly = 0f, much = 0f; if (len > 0f) { lx = Vec3.Dot(longer, right); ly = Vec3.Dot(longer, up); much = (float)Math.Sqrt(lx * lx + ly * ly); if (much > 1e-4f) { lx /= much; ly /= much; much = 0.5f * much / half; } else much = 0f; }
            
            for (int s = 0; s < 2; s++)
            {
                float weight = s == 0 ? 1f - part : part; if (weight < 0.01f) continue; int cell = level * Billow.Shapes * Billow.Stages + (first + s) * Billow.Shapes + shape, o = squares++ * 4; if (first + s >= Billow.Stages) cell -= Billow.Shapes; float a = 1f - (float)Math.Pow(1f - Math.Min(0.995f, alpha), weight);
                for (int k = 0; k < 4; k++)
                {
                    float x = (k & 1) * 2 - 1, y = (k >> 1) * 2 - 1, d = x * lx + y * ly; float X = x + lx * d * much, Y = y + ly * d * much; var at = p.Pos + right * (X * half) + up * (Y * half); Points[o + k] = at; U[o + k] = (cell % Billow.Across + 0.5f + x * 0.497f) / Billow.Across; V[o + k] = (cell / Billow.Across + 0.5f + y * 0.497f) / Billow.Down; Tint[o + k] = color; Solid[o + k] = a;
                    if (floor != null && low) { float h = floor(at); if (h < half * 0.5f) { Solid[o + k] = a * Damp.Rise(-half * 0.9f, half * 0.5f, h); } }
                }
            }
        }
    }
}
