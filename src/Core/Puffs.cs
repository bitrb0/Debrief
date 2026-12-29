using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Debrief.Core
{
    /// <summary>One puff of smoke as the game has it.</summary>
    public struct Puff { public Vec3 Pos, Color; public float Size, Alpha, Age, Lives, Left; public uint Seed; public Vec3 Long; public float Glow; }

    /// <summary>
    /// Pictures of single puffs, made anew for the light and the direction of view of every picture. Each puff is a small cloud: light from the sun is
    /// followed through it, so it has a bright side and a shadow of its own, lumps when it is young and threads when it is old.
    /// </summary>
    public sealed class Billow
    {
        public const int Shapes = 5, Stages = 3, Levels = 6, Across = 10, Down = 9;
        private const int N = 40; private const float Reach = 1.18f;
        private readonly float[][] solid = new float[Shapes * Stages][], lit = new float[Shapes * Stages][], open = new float[Shapes * Stages][]; private Vec3 sun = new Vec3(0, 0, 0);
        public ushort[] Paint = new ushort[0]; public int Tile { get; private set; } public readonly float[] Mean = new float[Levels];
        private static readonly float[] thick = { 9f, 5.2f, 2.6f };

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

        /// <summary>Draws all puffs into one picture, each in several degrees of shadow from other smoke.</summary>
        /// <param name="ahead">From the camera to the smoke.</param>
        public void Draw(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low, int tile)
        {
            Shine(toSun); var right = Vec3.Cross(new Vec3(0, 1, 0), ahead); right = right.Length < 0.05f ? new Vec3(1, 0, 0) : right.Normalized; var up = Vec3.Cross(ahead, right); int wide = tile * Across; if (Tile != tile) { Tile = tile; Paint = new ushort[wide * tile * Down * 4]; }
            // Smoke lets most light through forwards, so it glows around the sun.
            float cos = Vec3.Dot(ahead, toSun), glow = 0.80f + 0.20f * Math.Min(5f, 0.64f / (float)Math.Pow(1.36f - 1.2f * cos, 1.5f)); var mean = new double[Levels]; var sum = new double[Levels]; var guard = new object();
            Parallel.For(0, Shapes * Stages, k =>
            {
                float ext = thick[k / Shapes]; const int steps = 30; const float len = 2.2f / steps; var s = new float[tile * tile]; var o = new float[tile * tile]; var c = new float[tile * tile]; double ms = 0, mo = 0, mc = 0;
                for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                {
                    float u = ((x + 0.5f) / tile * 2f - 1f) * 1.14f, v = ((y + 0.5f) / tile * 2f - 1f) * 1.14f; if (u * u + v * v > 1.25f) continue; float through = 1f, sa = 0f, op = 0f; var p = right * u + up * v - ahead * 1.1f;
                    for (int i = 0; i < steps && through > 0.01f; i++) { float q = (i + 0.5f) * len, X = p.X + ahead.X * q, Y = p.Y + ahead.Y * q, Z = p.Z + ahead.Z * q, d = Look(solid[k], X, Y, Z); if (d < 0.004f) continue; float stop = 1f - (float)Math.Exp(-d * ext * len); stop *= through; sa += stop * Look(lit[k], X, Y, Z); op += stop * Look(open[k], X, Y, Z); through -= stop; }
                    float cover = 1f - through; int at = y * tile + x; if (cover > 0.002f) { c[at] = Math.Min(1f, cover * 1.01f); s[at] = sa / cover; o[at] = op / cover; ms += sa; mo += op; mc += cover; }
                }
                float As = (float)(ms / Math.Max(1e-6, mc)), Ao = (float)(mo / Math.Max(1e-6, mc));
                for (int l = 0; l < Levels; l++)
                {
                    float dark = l / (Levels - 1f), f = glow * (float)Math.Exp(-3.6f * dark * dark - 0.5f * dark), g = 1f - 0.45f * dark; int cell = l * Shapes * Stages + k, x0 = cell % Across * tile, y0 = cell / Across * tile; double seen = 0;
                    for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
                    {
                        int at = y * tile + x, to = ((y0 + y) * wide + x0 + x) * 4; float a = c[at], S = (a > 0.002f ? s[at] : As) * f, O = (a > 0.002f ? o[at] : Ao) * g, w = Math.Max(0f, Math.Min(1f, (O - 0.35f) / 0.65f)); float r = shine.X * S + (low.X + (high.X - low.X) * w) * O, gr = shine.Y * S + (low.Y + (high.Y - low.Y) * w) * O, b = shine.Z * S + (low.Z + (high.Z - low.Z) * w) * O;
                        Paint[to] = Mist.Half(r); Paint[to + 1] = Mist.Half(gr); Paint[to + 2] = Mist.Half(b); Paint[to + 3] = Mist.Half(a); seen += a * (r + gr + b) / 3f;
                    }
                    lock (guard) { mean[l] += seen; sum[l] += mc; }
                }
            });
            for (int l = 0; l < Levels; l++) Mean[l] = (float)(mean[l] / Math.Max(1e-6, sum[l]));
        }
    }

    /// <summary>Turns the game's puffs into what a video shows: split where air is turning, sorted, shaded by one another, and laid out as squares.</summary>
    public sealed class Smoke
    {
        public const int Most = 24000;
        public Puff[] Of = new Puff[1024]; public int Count; private Puff[] next = new Puff[1024]; private float[] shade = new float[1024], far = new float[1024]; private int[] order = new int[1024];
        public Vec3[] Points = new Vec3[0]; public float[] U = new float[0], V = new float[0]; public Vec3[] Tint = new Vec3[0]; public float[] Solid = new float[0]; public int Squares { get; private set; }
        /// <summary>How many puffs were split up by an aircraft in the last picture.</summary>
        public int Split { get; private set; }

        public void Clear() => Count = 0;
        public void Add(in Puff p) { if (Count >= Most) return; if (Count == Of.Length) Array.Resize(ref Of, Count * 2); Of[Count++] = p; }

        /// <summary>Smoke that comes as a line of puffs too far apart to touch gets more of them in between.</summary>
        /// <param name="loose">For smoke that is not one ribbon: only puffs that left one after the other, and lie apart like pearls on a string.</param>
        public void Join(int from, bool loose = false)
        {
            int end = Count; if (end - from < 2) return; Array.Sort(Of, from, end - from, System.Collections.Generic.Comparer<Puff>.Create((a, b) => a.Left.CompareTo(b.Left)));
            for (int i = from; i + 1 < end; i++)
            {
                var a = Of[i]; var b = Of[i + 1]; float gap = Vec3.Distance(a.Pos, b.Pos), size = 0.5f * (a.Size + b.Size); if (gap > 90f || gap > size * 25f || b.Left - a.Left > 1.2f) continue; if (loose && (b.Left - a.Left < 0.012f || gap < 0.55f * size || gap > 5f * size)) continue; int more = Math.Min(24, (int)(gap / Math.Max(0.3f, size * 0.34f))); float every = Math.Min(1f, gap / (more + 1f) / Math.Max(0.05f, size) * 1.5f); Of[i].Alpha = Thin(a.Alpha, every);
                for (int k = 1; k <= more; k++) { float q = k / (more + 1f); uint seed = Mix(a.Seed + (uint)k * 7919u); var p = a; p.Seed = seed; p.Pos = a.Pos + (b.Pos - a.Pos) * q + Spread(seed) * (size * (0.10f + 0.16f * Grain.At(a.Left * 1.3f + q * (b.Left - a.Left) * 1.3f, 2.2f, 9.4f))); p.Size = (a.Size + (b.Size - a.Size) * q) * (0.68f + 0.62f * Part(seed, 3)); p.Alpha = Thin(a.Alpha + (b.Alpha - a.Alpha) * q, every); p.Age = a.Age + (b.Age - a.Age) * q; p.Left = a.Left + (b.Left - a.Left) * q; p.Color = a.Color + (b.Color - a.Color) * q; Add(p); }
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
        private Dictionary<uint, Known> known = new Dictionary<uint, Known>(), fresh = new Dictionary<uint, Known>();
        private Vec3 Carried(Mine m, uint seed, Vec3 home, float left, float t, Stir.Pass[] near, int n, out float mixed)
        {
            Vec3 pos; if (known.TryGetValue(seed, out var k) && t >= k.T && t - k.T < 0.2f && Vec3.Distance(home, k.Home) < 1f) { mixed = k.Mixed; pos = Stir.Onward(k.Pos + (home - k.Home), home, k.T, t, near, n, ref mixed); } else pos = Stir.Carry(home, left, t, near, n, out mixed);
            m.Know(new Known { Seed = seed, Home = home, Pos = pos, T = t, Mixed = mixed }); return pos;
        }

        private sealed class Mine
        {
            public Known[] Seen = new Known[128]; public int Seens; public void Know(in Known k) { if (Seens == Seen.Length) Array.Resize(ref Seen, Seens * 2); Seen[Seens++] = k; }
            public Stir.Pass[] Near = new Stir.Pass[3]; public Puff[] Out = new Puff[256]; public int N; public int Split; public void Put(in Puff p) { if (N == Out.Length) Array.Resize(ref Out, N * 2); Out[N++] = p; } }

        /// <summary>Carries all smoke through the wakes of aircraft. A puff that is caught falls into many small ones, and so lines of smoke wind up into spirals.</summary>
        public void Wind(Stir air, float t)
        {
            Split = 0; if (air == null || Count == 0) return; int blocks = (Count + 63) / 64; var made = new Mine[blocks]; float room = Math.Min(1f, 9000f / Math.Max(1, Count));
            Parallel.For(0, blocks, () => new Stir.Pass[3], (b, state, near) =>
            {
                var m = made[b] = new Mine();
                for (int i = b * 64, end = Math.Min(Count, i + 64); i < end; i++)
                {
                    var p = Of[i]; int n = air.Passes(p.Pos, p.Size * 0.5f, p.Left, t, near); if (n == 0) { m.Put(p); continue; }
                    float half = 0f, first = float.MaxValue; bool own = true; for (int k = 0; k < n; k++) { half = Math.Max(half, near[k].Half); first = Math.Min(first, near[k].When); own &= near[k].Own; }
                    float since = t - Math.Max(first, p.Left), fine = Math.Max(0.075f * half, 0.14f * p.Size); int parts = own ? 1 : (int)Math.Max(4f, Math.Min(44f, (float)Math.Pow(p.Size / fine, 1.8) * 1.5f) * (0.25f + 0.75f * room));
                    // Smoke that the wake only shoves aside a little stays as it is.
                    var gone = Carried(m, Mix(p.Seed + 71u), p.Pos, p.Left, t, near, n, out float torn); float hit = Damp.Rise(0.12f, 0.7f, Vec3.Distance(gone, p.Pos) / p.Size + 0.25f * torn); if (hit > 0f) m.Split++;
                    if (parts < 2 || hit <= 0f) { p.Pos = gone; m.Put(p); continue; }
                    if (hit < 1f) { var old = p; old.Pos = gone; old.Alpha *= 1f - hit; m.Put(old); }
                    float small = Math.Max(fine, p.Size / (float)Math.Pow(parts, 0.45)), over = p.Size * p.Size / (parts * small * small), thin = 1f - (float)Math.Pow(1f - Math.Min(0.97f, p.Alpha), Math.Min(1f, over * 1.25f));
                    for (int k = 0; k < parts; k++)
                    {
                        uint seed = Mix(p.Seed + (uint)k * 40503u + 17u); var c = p; c.Seed = seed; var at = p.Pos + Spread(seed) * (p.Size * 0.36f); int which = 0; float close = float.MaxValue; for (int j = 0; j < n; j++) { float d = Vec3.Distance(at, near[j].Middle); if (d < close) { close = d; which = j; } }
                        // Two points side by side drift apart where the air turns at different speeds. That is how far this piece is drawn out.
                        ref var w = ref near[which]; float side = Vec3.Dot(at - w.Middle, w.Right), high = Vec3.Dot(at - w.Middle, w.Up), cx = side - (side < 0f ? -0.785f : 0.785f) * w.Half, len = Math.Max(0.01f, (float)Math.Sqrt(cx * cx + high * high)); var outward = (w.Right * (cx / len) + w.Up * (high / len)) * (small * 0.22f);
                        var end1 = Carried(m, seed, at, p.Left, t, near, n, out float mixed); var end2 = Carried(m, seed ^ 0x55555555u, at + outward, p.Left, t, near, n, out _); var pull = end2 - end1; float grow = 1f + 0.42f * mixed * (float)Math.Sqrt(Math.Min(9f, since)), s = small * grow, draw = Math.Min(1.7f * s, Math.Max(0f, pull.Length - small * 0.22f)); c.Pos = end1; c.Size = s; c.Long = draw > 0.02f * s ? pull.Normalized * draw : new Vec3(0, 0, 0);
                        c.Alpha = hit * thin * (float)Math.Pow(grow, -1.1) * (float)Math.Pow(s / (s + draw), 0.6) * (1f - 0.35f * mixed * Damp.Rise(1.5f, 9f, since)); c.Age = Math.Max(p.Age, Math.Min(1f, 0.22f * mixed * Math.Min(2.6f, since) + 0.30f)); m.Put(c);
                    }
                }
                return near;
            }, _ => { });
            fresh.Clear(); foreach (var m in made) for (int i = 0; i < m.Seens; i++) fresh[m.Seen[i].Seed] = m.Seen[i]; (known, fresh) = (fresh, known);
            int all = 0; foreach (var m in made) { all += m.N; Split += m.Split; } if (next.Length < all) next = new Puff[all + 1024]; int put = 0; foreach (var m in made) { Array.Copy(m.Out, 0, next, put, m.N); put += m.N; } (Of, next) = (next, Of); Count = put;
        }

        private readonly Dictionary<uint, (float Dark, float T)> shadows = new Dictionary<uint, (float, float)>(); private bool[] anew = new bool[0];
        /// <summary>How much of the sun is held back by smoke in between, 0 to 1 for each puff.</summary>
        /// <param name="now">When this is, or NaN for a single picture. Shadows change slowly, so the passes of one picture share them.</param>
        public void Shade(Vec3 toSun, float dense = 1f, float now = float.NaN)
        {
            if (shade.Length < Count) shade = new float[Of.Length]; if (anew.Length < Count) anew = new bool[Of.Length]; int skip = Math.Max(1, Count / 2600); var side = Math.Abs(toSun.Y) > 0.9f ? new Vec3(1, 0, 0) : Vec3.Cross(new Vec3(0, 1, 0), toSun).Normalized; var other = Vec3.Cross(toSun, side); int m = (Count + skip - 1) / skip; var a = new float[m]; var b = new float[m]; var c = new float[m]; var r = new float[m]; var q = new float[m];
            for (int i = 0; i < m; i++) { var p = Of[i * skip]; a[i] = Vec3.Dot(p.Pos, side); b[i] = Vec3.Dot(p.Pos, other); c[i] = Vec3.Dot(p.Pos, toSun); float s = Math.Max(0.05f, p.Size * 0.5f); r[i] = 1f / (s * s * 0.55f); q[i] = p.Alpha * skip * dense; }
            Parallel.For(0, (Count + 127) / 128, z =>
            {
                for (int i = z * 128, end = Math.Min(Count, i + 128); i < end; i++) { var p = Of[i]; float x = Vec3.Dot(p.Pos, side), y = Vec3.Dot(p.Pos, other), d = Vec3.Dot(p.Pos, toSun), sum = 0f, earlier = -1f; anew[i] = true; if (!float.IsNaN(now)) { if (shadows.TryGetValue(p.Seed, out var was) && now >= was.T && now - was.T < 0.45f) { if (now - was.T < 0.024f) { shade[i] = was.Dark; anew[i] = false; continue; } earlier = was.Dark; } } for (int j = 0; j < m; j++) { float e = c[j] - d; if (e <= 0f) continue; float u = a[j] - x, v = b[j] - y, f = (u * u + v * v) * r[j]; if (f < 1f) { float near = e * e * r[j]; sum += q[j] * (1f - f) * (near < 1f ? near : 1f); } } shade[i] = 1f - (float)Math.Exp(-0.42f * sum); if (earlier >= 0f) shade[i] += (earlier - shade[i]) * 0.4f; }
            });
            if (float.IsNaN(now)) return; if (shadows.Count > 80000) shadows.Clear(); for (int i = 0; i < Count; i++) if (anew[i]) shadows[Of[i].Seed] = (shade[i], now);
        }

        /// <param name="mean">How bright the pictures of the puffs are at each degree of shadow.</param>
        /// <param name="fog">The color of the haze. How dense it is comes next, below zero when it grows with the square of the distance.</param>
        /// <param name="floor">How high a place is above the ground, or null.</param>
        public void Lay(Vec3 eye, float[] mean, Vec3 fog, float haze, Vec3 fire, Func<Vec3, float> floor)
        {
            if (order.Length < Count) { order = new int[Of.Length]; far = new float[Of.Length]; } for (int i = 0; i < Count; i++) { order[i] = i; far[i] = -Vec3.Distance(Of[i].Pos, eye); } Array.Sort(far, order, 0, Count);
            int need = Count * 2 * 4; if (Points.Length < need) { Points = new Vec3[need]; U = new float[need]; V = new float[need]; Tint = new Vec3[need]; Solid = new float[need]; } int squares = 0;
            for (int n = 0; n < Count; n++)
            {
                var p = Of[order[n]]; if (p.Alpha < 0.004f || p.Size < 0.01f) continue; var to = p.Pos - eye; float dist = to.Length; if (dist < 0.3f) continue; to = to * (1f / dist); var right = Vec3.Cross(new Vec3(0, 1, 0), to); right = right.Length < 0.02f ? new Vec3(1, 0, 0) : right.Normalized; var up = Vec3.Cross(to, right);
                float half = p.Size * 0.62f, stage = Math.Min(1.999f, 2.1f * (float)Math.Pow(Math.Max(0f, Math.Min(1f, p.Age)), 0.85)), part = stage - (int)stage, near = Damp.Rise(0.15f, 1.1f, dist / Math.Max(0.3f, p.Size)), alpha = Math.Min(1f, p.Alpha) * near; int first = (int)stage, shape = (int)(p.Seed % Billow.Shapes); part = Damp.Rise(0.25f, 0.75f, part);
                // A few steps of shadow are painted. Neighbours fall on different sides of a step, so it is not seen.
                float dark = Math.Max(0f, Math.Min(Billow.Levels - 1.001f, shade[order[n]] * (Billow.Levels - 1) + (Part(p.Seed, 5) - 0.5f) * 0.6f)); int level = (int)(dark + 0.5f); float bright = Math.Max(1e-4f, mean[level]);
                float gone = 1f - (float)Math.Exp(haze < 0f ? -(haze * dist) * (haze * dist) : -haze * dist); var color = p.Color * (1f - gone) + fog * (gone / bright) + fire * (p.Glow / bright);
                var longer = p.Long; float len = longer.Length; float lx = 0f, ly = 0f, much = 0f; if (len > 0f) { lx = Vec3.Dot(longer, right); ly = Vec3.Dot(longer, up); much = (float)Math.Sqrt(lx * lx + ly * ly); if (much > 1e-4f) { lx /= much; ly /= much; much = 0.5f * much / half; } else much = 0f; }
                bool low = floor != null && floor(p.Pos) < p.Size * 1.2f;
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
            Squares = squares;
        }
    }
}
