using System;
using System.Threading.Tasks;

namespace Debrief.Core
{
    /// <summary>The finishing touches to a rendered picture. All of it is worked out by the processor, on the finished picture.</summary>
    public sealed class Grade
    {
        public float Exposure, Contrast, Saturation, Warmth;   // all -1 to 1, 0 changes nothing
        public float Glow, Grain, Corners;                     // 0 to 1
        /// <summary>Width divided by height of the picture between the black bars. 0 for none.</summary>
        public float Bars;
        public FilmLook Look;
    }
    public enum FilmLook { Natural, Cinema, Golden, Cold, Noir, OldFilm }

    /// <summary>What a grade comes down to in numbers. The processor and the graphics card both finish pictures by these.</summary>
    public struct Recipe
    {
        public float Red, Green, Blue, Tinge, Corners, Grain, Shine; public bool Cinema;   // tinge: how much color, 1 changes nothing
        /// <summary>How many rows are black above and below.</summary>
        public int Bar;
    }

    /// <summary>
    /// Puts one picture of a film together from many pictures of the game, each taken a tiny bit to the side of the others and a tiny bit later. That gives
    /// more detail than the screen has, smooth edges, and the motion blur of a real camera. Rows of the incoming pictures go from the bottom up.
    /// </summary>
    public sealed unsafe class Darkroom
    {
        public readonly int InW, InH, W, H, Passes;
        private readonly int[][] col, row; private readonly float[][] across, down; private readonly float[] sum, share; private readonly (float X, float Y)[] offsets;
        private static readonly float[] light = Light();
        private readonly float left, bottom, pitch;   // which part of the incoming picture is used, in its pixels

        public Darkroom(int inW, int inH, int w, int h, int passes)
        {
            InW = inW; InH = inH; W = w & ~1; H = h & ~1; Passes = Math.Max(1, passes); sum = new float[W * H * 3]; share = new float[W * H];
            // The largest part of the screen with the shape of the film.
            pitch = Math.Min(inW / (float)W, inH / (float)H); left = (inW - W * pitch) / 2f; bottom = (inH - H * pitch) / 2f;
            offsets = new (float, float)[Passes]; col = new int[Passes][]; row = new int[Passes][]; across = new float[Passes][]; down = new float[Passes][]; float wide = Math.Max(pitch * 0.75f, 0.35f);
            for (int p = 0; p < Passes; p++)
            {
                var (x, y) = Spread(p, Passes); offsets[p] = (x, y); var (tx, ty) = Spread((p * 5 + 3) % Passes, Passes); float over = Math.Max(0f, pitch - 1f);
                (col[p], across[p]) = Line(W, left, InW, x, tx * over, wide); (row[p], down[p]) = Line(H, bottom, InH, y, ty * over, wide);
            }
            Parallel.For(0, H, oy => { for (int p = 0; p < Passes; p++) { float d = down[p][oy]; var a = across[p]; int o = oy * W; for (int ox = 0; ox < W; ox++) share[o + ox] += a[ox] * d; } });
            for (int i = 0; i < share.Length; i++) share[i] = 1f / share[i];
        }

        private (int[], float[]) Line(int count, float from, int have, float offset, float reach, float wide)
        {
            var at = new int[count]; var weight = new float[count];
            for (int o = 0; o < count; o++)
            {
                float u = from + (o + 0.5f) * pitch; int i = Math.Max(0, Math.Min(have - 1, (int)Math.Floor(u + reach - offset))); float d = Math.Abs(i + 0.5f + offset - u);
                at[o] = i; weight[o] = Math.Max(0.02f, 1f - d / wide);
            }
            return (at, weight);
        }

        /// <summary>For a pass: which column of the incoming picture every column of the film takes, and how much it counts.</summary>
        public (int[] At, float[] Weight) Across(int pass) => (col[pass], across[pass]);
        /// <summary>The same for the rows, from the bottom up.</summary>
        public (int[] At, float[] Weight) Down(int pass) => (row[pass], down[pass]);
        /// <summary>Which part of the incoming picture is used, in its pixels, and how many of them one pixel of the film is wide.</summary>
        public (float Left, float Bottom, float Pitch) Window => (left, bottom, pitch);

        /// <summary>By how much of a pixel of the screen the camera looks to the right and up for a pass, -0.5 to 0.5.</summary>
        public (float X, float Y) Offset(int pass) => offsets[pass];

        /// <summary>Points that cover a square evenly however many there are, and in an order that has nothing to do with time.</summary>
        private static (float, float) Spread(int i, int of)
        {
            if (of <= 1) return (0f, 0f); uint a = 0, b = 0; uint v = 1u << 31;
            for (uint n = (uint)i, bit = 1u << 31; n != 0; n >>= 1, bit >>= 1, v ^= v >> 1) if ((n & 1) != 0) { a ^= bit; b ^= v; }
            float half = 0.5f / Size(of); return ((float)(a / 4294967296.0) + half - 0.5f, (float)(b / 4294967296.0) + half - 0.5f);
        }
        private static int Size(int of) { int s = 1; while (s < of) s *= 2; return s; }

        private static float[] Light() { var l = new float[256]; for (int i = 0; i < 256; i++) l[i] = Linear(i / 255f); return l; }
        private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);

        /// <summary>Adds the picture of one pass: red, green, blue and one byte that does not count.</summary>
        public void Add(byte[] rgba, int pass)
        {
            var xs = col[pass]; var ys = row[pass]; var wx = across[pass]; var wy = down[pass]; int bands = 16;
            Parallel.For(0, bands, band =>
            {
                fixed (byte* src = rgba) fixed (float* to = sum) fixed (float* lit = light) fixed (int* cx = xs) fixed (float* ax = wx)
                    for (int oy = H * band / bands; oy < H * (band + 1) / bands; oy++)
                    {
                        byte* line = src + (long)ys[oy] * InW * 4; float* o = to + (long)oy * W * 3; float w0 = wy[oy];
                        for (int x = 0; x < W; x++, o += 3) { byte* p = line + cx[x] * 4; float w = w0 * ax[x]; o[0] += lit[p[0]] * w; o[1] += lit[p[1]] * w; o[2] += lit[p[2]] * w; }
                    }
            });
        }

        // ---- finishing ----

        private float[] glow, spare; private int glowW, glowH;
        private float[] curve; private string curveKey;
        private const int Fine = 4095;

        /// <summary>The way back from light to the numbers of a screen, with contrast in it. By the square root, so that dark tones get enough steps.</summary>
        public float[] Curve(Grade g)
        {
            string key = g.Contrast + "/" + g.Look; if (curve != null && key == curveKey) return curve; curveKey = key; curve = new float[Fine + 2];
            float bite = g.Contrast + (g.Look == FilmLook.Cinema ? 0.22f : g.Look == FilmLook.Noir ? 0.4f : g.Look == FilmLook.OldFilm ? -0.18f : g.Look == FilmLook.Golden || g.Look == FilmLook.Cold ? 0.08f : 0f);
            for (int i = 0; i < curve.Length; i++)
            {
                float l = i / (float)Fine; l *= l; float c = l <= 0.0031308f ? l * 12.92f : 1.055f * (float)Math.Pow(l, 1 / 2.4) - 0.055f;
                // An S that leaves black, white and the middle where they are.
                float s = c * c * (3f - 2f * c); c += (s - c) * bite; if (g.Look == FilmLook.OldFilm) c = 0.05f + c * 0.9f; curve[i] = Math.Max(0f, Math.Min(1f, c));
            }
            return curve;
        }

        public Recipe Of(Grade g)
        {
            float gain = (float)Math.Pow(2.0, g.Exposure * 2f), warm = g.Warmth * 0.18f + (g.Look == FilmLook.Golden ? 0.13f : g.Look == FilmLook.Cold ? -0.13f : g.Look == FilmLook.OldFilm ? 0.08f : 0f);
            return new Recipe
            {
                Red = gain * (1f + warm), Green = gain * (1f + warm * 0.1f), Blue = gain * (1f - warm), Tinge = Math.Max(0f, 1f + g.Saturation) * (g.Look == FilmLook.Noir ? 0f : g.Look == FilmLook.OldFilm ? 0.45f : g.Look == FilmLook.Cinema ? 1.06f : 1f),
                Corners = Math.Max(g.Corners, g.Look == FilmLook.OldFilm ? 0.45f : g.Look == FilmLook.Noir ? 0.3f : 0f), Grain = Math.Max(g.Grain, g.Look == FilmLook.OldFilm ? 0.45f : g.Look == FilmLook.Noir ? 0.25f : 0f) * 0.09f,
                Shine = g.Glow > 0.01f ? g.Glow * 0.55f : 0f, Cinema = g.Look == FilmLook.Cinema, Bar = g.Bars > W / (float)H ? (int)((H - W / g.Bars) / 2f) : 0
            };
        }

        /// <summary>
        /// Turns what was added into a finished picture and starts afresh. The result is in the format that video encoders want: brightness for every pixel,
        /// then the color of every four pixels, from the top down.
        /// </summary>
        /// <param name="over">Instruments to draw over it, as big as the incoming pictures: their light, and in the fourth byte how much they cover. Or nothing.</param>
        /// <param name="number">Which picture of the film it is, for the grain.</param>
        /// <param name="bright">0 for black, 1 as it is.</param>
        public void Finish(byte[] nv12, Grade g, long number, byte[] over = null, float bright = 1f)
        {
            var mix = Of(g); float r0 = mix.Red, g0 = mix.Green, b0 = mix.Blue, sat = mix.Tinge, corners = mix.Corners, grain = mix.Grain, shine = mix.Shine; bool cinema = mix.Cinema; int bar = mix.Bar;
            if (shine > 0f) Blur(g.Glow); var c = Curve(g); uint seed = (uint)(number * 2654435761L);
            int half = H / 2; var free = over; int bands = 16;
            Parallel.For(0, bands, band =>
            {
                var cb = new float[W / 2]; var cr = new float[W / 2]; uint rnd = seed ^ (uint)(band * 747796405 + 1) | 1u;
                fixed (float* from = sum) fixed (float* part = share) fixed (float* curve = c) fixed (byte* to = nv12)
                    for (int pair = half * band / bands; pair < half * (band + 1) / bands; pair++)
                    {
                        Array.Clear(cb, 0, cb.Length); Array.Clear(cr, 0, cr.Length);
                        for (int k = 0; k < 2; k++)
                        {
                            int y = pair * 2 + k, oy = H - 1 - y; float* p = from + (long)oy * W * 3; float* w = part + (long)oy * W; byte* o = to + (long)y * W; float dy = (y + 0.5f) / H * 2f - 1f; bool black = y < bar || y >= H - bar;
                            if (black) { for (int x = 0; x < W; x++) o[x] = 16; new Span(p, W * 3).Clear(); continue; }
                            float gy = 0f; int g1 = 0, g2 = 0; if (shine > 0f) { gy = (oy + 0.5f) / 8f - 0.5f; g1 = Math.Max(0, Math.Min(glowH - 1, (int)Math.Floor(gy))); g2 = Math.Min(glowH - 1, g1 + 1); gy = Math.Max(0f, Math.Min(1f, gy - g1)); }
                            for (int x = 0; x < W; x++, p += 3)
                            {
                                float n = w[x], r = p[0] * n, gr = p[1] * n, b = p[2] * n; p[0] = p[1] = p[2] = 0f;
                                if (shine > 0f)
                                {
                                    float gx = (x + 0.5f) / 8f - 0.5f; int h1 = gx < 0f ? 0 : (int)gx, h2 = h1 + 1 < glowW ? h1 + 1 : h1; if (h1 >= glowW) h1 = h2 = glowW - 1; gx = gx < 0f ? 0f : gx - h1; int a = (g1 * glowW + h1) * 3, d = (g1 * glowW + h2) * 3, e = (g2 * glowW + h1) * 3, f = (g2 * glowW + h2) * 3;
                                    float q1 = (1f - gx) * (1f - gy) * shine, q2 = gx * (1f - gy) * shine, q3 = (1f - gx) * gy * shine, q4 = gx * gy * shine;
                                    r += glow[a] * q1 + glow[d] * q2 + glow[e] * q3 + glow[f] * q4; gr += glow[a + 1] * q1 + glow[d + 1] * q2 + glow[e + 1] * q3 + glow[f + 1] * q4; b += glow[a + 2] * q1 + glow[d + 2] * q2 + glow[e + 2] * q3 + glow[f + 2] * q4;
                                }
                                r *= r0; gr *= g0; b *= b0;
                                if (corners > 0f) { float dx = (x + 0.5f) / W * 2f - 1f, far = (dx * dx + dy * dy) * 0.5f, dark = 1f - corners * 0.85f * far * far; r *= dark; gr *= dark; b *= dark; }
                                float y1 = r * 0.2126f + gr * 0.7152f + b * 0.0722f; if (sat != 1f) { r = y1 + (r - y1) * sat; gr = y1 + (gr - y1) * sat; b = y1 + (b - y1) * sat; }
                                // Cool shadows and warm lights, as most films have them.
                                if (cinema) { float t = y1 / (y1 + 0.18f), cold = 1f - t; r *= 1f - 0.10f * cold + 0.05f * t; b *= 1f + 0.12f * cold - 0.07f * t; }
                                r = Tone(curve, r); gr = Tone(curve, gr); b = Tone(curve, b);
                                if (free != null) Cover(free, x, oy, ref r, ref gr, ref b);
                                if (bright < 1f) { r *= bright; gr *= bright; b *= bright; }
                                rnd ^= rnd << 13; rnd ^= rnd >> 17; rnd ^= rnd << 5; float noise = (rnd & 0xFFFF) / 65535f - 0.5f;
                                float l = r * 0.2126f + gr * 0.7152f + b * 0.0722f; cb[x >> 1] += (b - l) / 1.8556f; cr[x >> 1] += (r - l) / 1.5748f;
                                // The least bit of noise also hides steps in the sky.
                                if (grain > 0f) { float mid = 1f - (2f * l - 1f) * (2f * l - 1f) * 0.6f; rnd ^= rnd << 13; rnd ^= rnd >> 17; rnd ^= rnd << 5; l += (noise + (rnd & 0xFFFF) / 65535f - 0.5f) * grain * mid * bright; }
                                float v = 16f + 219f * l + 0.5f + noise * 0.8f; o[x] = v <= 16f ? (byte)16 : v >= 235f ? (byte)235 : (byte)v;
                            }
                        }
                        byte* uv = to + (long)W * H + (long)pair * W; for (int x = 0; x < W / 2; x++) { uv[2 * x] = Color(cb[x] * 0.25f); uv[2 * x + 1] = Color(cr[x] * 0.25f); }
                    }
            });
        }
        private struct Span { private readonly float* at; private readonly int count; public Span(float* at, int count) { this.at = at; this.count = count; } public void Clear() { for (int i = 0; i < count; i++) at[i] = 0f; } }
        private static byte Color(float c) { float v = 128f + 224f * c + 0.5f; return v < 16f ? (byte)16 : v > 240f ? (byte)240 : (byte)v; }
        private static float Tone(float* curve, float l) { if (l <= 0f) return curve[0]; if (l >= 1f) return curve[Fine]; float at = (float)Math.Sqrt(l) * Fine; int i = (int)at; return curve[i] + (curve[i + 1] - curve[i]) * (at - i); }

        private void Cover(byte[] over, int x, int oy, ref float r, ref float g, ref float b)
        {
            float u = left + (x + 0.5f) * pitch - 0.5f, v = bottom + (oy + 0.5f) * pitch - 0.5f; int x1 = Math.Max(0, Math.Min(InW - 1, (int)u)), y1 = Math.Max(0, Math.Min(InH - 1, (int)v)), x2 = Math.Min(InW - 1, x1 + 1), y2 = Math.Min(InH - 1, y1 + 1);
            int a = (y1 * InW + x1) * 4, c = (y1 * InW + x2) * 4, d = (y2 * InW + x1) * 4, e = (y2 * InW + x2) * 4; if (over[a + 3] == 0 && over[c + 3] == 0 && over[d + 3] == 0 && over[e + 3] == 0) return;
            float fx = Math.Max(0f, Math.Min(1f, u - x1)), fy = Math.Max(0f, Math.Min(1f, v - y1)), q1 = (1 - fx) * (1 - fy), q2 = fx * (1 - fy), q3 = (1 - fx) * fy, q4 = fx * fy;
            float solid = (over[a + 3] * q1 + over[c + 3] * q2 + over[d + 3] * q3 + over[e + 3] * q4) / 255f;
            r = On(r, solid, light[over[a]] * q1 + light[over[c]] * q2 + light[over[d]] * q3 + light[over[e]] * q4); g = On(g, solid, light[over[a + 1]] * q1 + light[over[c + 1]] * q2 + light[over[d + 1]] * q3 + light[over[e + 1]] * q4); b = On(b, solid, light[over[a + 2]] * q1 + light[over[c + 2]] * q2 + light[over[d + 2]] * q3 + light[over[e + 2]] * q4);
        }
        private static float On(float screen, float solid, float own) { float l = Math.Min(1f, Linear(screen) * (1f - solid) + own); return l <= 0.0031308f ? l * 12.92f : 1.055f * (float)Math.Pow(l, 1 / 2.4) - 0.055f; }

        /// <summary>
        /// Works out how much instruments cover from two pictures of them, one drawn on black and one on white. What is the same on both covers fully, what
        /// follows the background does not cover at all. The first picture gets the answer in its fourth byte. False when there is nothing at all.
        /// </summary>
        public static bool Layer(byte[] black, byte[] white)
        {
            bool any = false;
            for (int i = 0; i < black.Length; i += 4)
            {
                float seen = (light[white[i]] - light[black[i]] + light[white[i + 1]] - light[black[i + 1]] + light[white[i + 2]] - light[black[i + 2]]) / 3f; float solid = 1f - Math.Max(0f, Math.Min(1f, seen)); int a = (int)(solid * 255f + 0.5f);
                // Lines that only add light cover nothing, but they are there.
                if (a == 0 && (black[i] | black[i + 1] | black[i + 2]) > 2) a = 1; black[i + 3] = (byte)a; any |= a != 0;
            }
            return any;
        }

        /// <summary>The light of very bright spots, spread out softly.</summary>
        private void Blur(float amount)
        {
            glowW = (W + 7) / 8; glowH = (H + 7) / 8; glow = glow ?? new float[glowW * glowH * 3]; spare = spare ?? new float[glow.Length];
            Parallel.For(0, glowH, gy =>
            {
                for (int gx = 0; gx < glowW; gx++)
                {
                    float r = 0, g = 0, b = 0; int n = 0; for (int y = gy * 8; y < Math.Min(H, gy * 8 + 8); y += 2) for (int x = gx * 8; x < Math.Min(W, gx * 8 + 8); x += 2) { int i = y * W + x; float s = share[i]; r += sum[i * 3] * s; g += sum[i * 3 + 1] * s; b += sum[i * 3 + 2] * s; n++; }
                    r /= n; g /= n; b /= n; float top = Math.Max(r, Math.Max(g, b)), keep = Math.Max(0f, top - 0.55f) / Math.Max(0.001f, top); keep = Math.Min(1f, keep * 1.6f); int o = (gy * glowW + gx) * 3; glow[o] = r * keep; glow[o + 1] = g * keep; glow[o + 2] = b * keep;
                }
            });
            // Three times a plain average is as good as a soft lens. A small one for the core and a wide one for the shine around it.
            int near = Math.Max(1, glowW / 160); for (int k = 0; k < 2; k++) Smear(near); var core = (float[])glow.Clone(); int wide = Math.Max(2, glowW / 28); for (int k = 0; k < 3; k++) Smear(wide);
            for (int i = 0; i < glow.Length; i++) glow[i] = core[i] * 0.45f + glow[i] * 0.9f;
        }
        private void Smear(int r)
        {
            float part = 1f / (2 * r + 1);
            Parallel.For(0, glowH, y => { for (int c = 0; c < 3; c++) { int o = y * glowW * 3 + c; float s = 0; for (int x = -r; x <= r; x++) s += glow[o + Math.Max(0, Math.Min(glowW - 1, x)) * 3]; for (int x = 0; x < glowW; x++) { spare[o + x * 3] = s * part; s += glow[o + Math.Min(glowW - 1, x + r + 1) * 3] - glow[o + Math.Max(0, x - r) * 3]; } } });
            Parallel.For(0, glowW, x => { for (int c = 0; c < 3; c++) { int o = x * 3 + c, step = glowW * 3; float s = 0; for (int y = -r; y <= r; y++) s += spare[o + Math.Max(0, Math.Min(glowH - 1, y)) * step]; for (int y = 0; y < glowH; y++) { glow[o + y * step] = s * part; s += spare[o + Math.Min(glowH - 1, y + r + 1) * step] - spare[o + Math.Max(0, y - r) * step]; } } });
        }
    }

    /// <summary>Which moments a film is made of: every picture of it takes several passes, spread over the time that the shutter is open.</summary>
    public struct Shutter
    {
        public int Fps, Passes; public float Open;   // open: 0 to 1 of the time between two pictures
        /// <summary>How many passes one frame of the game draws. 0: worked out from how fast they follow each other.</summary>
        public int Set;
        /// <summary>For how many seconds of film the world of the game may stand still while the camera and everything that flies go on.</summary>
        public const double Hold = 0.0012;
        /// <summary>The most passes in one frame of the game.</summary>
        public const int Most = 8;
        /// <summary>How many passes one frame of the game draws at most. They all belong to one picture.</summary>
        public int Group
        {
            get
            {
                int all = Math.Max(1, Passes); if (Set > 0) return Math.Min(all, Math.Min(Set, Most));
                double step = Math.Max(0.0, Open) / (all * (double)Math.Max(1, Fps)); int fit = step * Most <= Hold ? Most : Math.Max(1, (int)(Hold / step + 1e-6)); fit = Math.Min(all, fit); int frames = (all + fit - 1) / fit; return (all + frames - 1) / frames;
            }
        }
        /// <summary>How many frames of the game one picture takes, when no cut comes in between.</summary>
        public int Frames { get { int most = Group; return (Math.Max(1, Passes) + most - 1) / most; } }
        /// <summary>The first pass that does not belong to the same frame of the game any more. The passes of a picture are shared out evenly.</summary>
        public int End(int pass) { int all = Math.Max(1, Passes), frames = Frames; return all * (((pass + 1) * frames - 1) / all + 1) / frames; }
        /// <summary>The second of the film that a pass shows.</summary>
        public double At(long picture, int pass) => (picture + (Passes > 1 ? ((pass + 0.5) / Passes - 0.5) * Open : 0.0)) / Fps;
    }
}
