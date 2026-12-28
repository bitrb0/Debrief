using System;

namespace Debrief.Core
{
    /// <summary>
    /// Paints one square of the map from measured ground heights: shaded relief, height lines and a clear coast. It is pure
    /// arithmetic, so it runs beside the game, and the lines stay sharp because they are worked out for every pixel.
    /// </summary>
    internal static class Relief
    {
        /// <summary>Extra measurements around the square, so that neighbours fit together without a seam.</summary>
        public const int Apron = 2;
        /// <summary>Height to use where there is no ground at all, which is open sea.</summary>
        public const float NoGround = -120f;
        public static int Side(int cells) => cells + 1 + 2 * Apron;

        private static readonly float[] steps = { 10, 20, 50, 100, 200, 500, 1000 };
        // Red, green and blue for heights in metres, in the grey-blue of the rest of the screen.
        private static readonly float[] heights = { 0, 150, 600, 1400, 2600 };
        private static readonly float[,] land = { { 50, 66, 68 }, { 62, 78, 77 }, { 88, 98, 95 }, { 124, 130, 130 }, { 186, 194, 200 } };

        /// <param name="ground">Heights in rows from south to north, each from west to east, Side(cells) to a row.</param>
        /// <param name="cell">Metres between two heights.</param>
        /// <returns>Red, green, blue and alpha for size x size pixels, from the south-west corner on.</returns>
        public static byte[] Paint(float[] ground, int cells, float cell, int size)
        {
            int side = Side(cells); if (ground.Length != side * side) throw new ArgumentException("wrong number of heights");
            float pixel = cell * cells / size, step = steps[steps.Length - 1];
            foreach (float s in steps) if (s >= pixel * 2.2f) { step = s; break; }
            // The same for every row and column: which four heights count, how much, and how fast that changes.
            var first = new int[size]; var weight = new float[size, 4]; var slope = new float[size, 4];
            for (int i = 0; i < size; i++)
            {
                float at = (i + 0.5f) * cells / size, f = at - (int)at, g = 1 - f; first[i] = (int)at + Apron - 1;
                weight[i, 0] = g * g * g / 6; weight[i, 1] = (3 * f * f * f - 6 * f * f + 4) / 6; weight[i, 2] = (3 * g * g * g - 6 * g * g + 4) / 6; weight[i, 3] = f * f * f / 6;
                slope[i, 0] = -g * g / 2; slope[i, 1] = (3 * f * f - 4 * f) / 2; slope[i, 2] = -(3 * g * g - 4 * g) / 2; slope[i, 3] = f * f / 2;
            }
            var picture = new byte[size * size * 4]; float steep = 1.2f + Math.Min(1.8f, pixel / 40f);
            for (int y = 0, o = 0; y < size; y++)
                for (int x = 0; x < size; x++, o += 4)
                {
                    float h = 0, east = 0, north = 0;
                    for (int j = 0; j < 4; j++)
                    {
                        int row = (first[y] + j) * side + first[x]; float across = 0, change = 0;
                        for (int i = 0; i < 4; i++) { float v = ground[row + i]; across += v * weight[x, i]; change += v * slope[x, i]; }
                        h += across * weight[y, j]; east += change * weight[y, j]; north += across * slope[y, j];
                    }
                    east /= cell; north /= cell; float tilt = (float)Math.Sqrt(east * east + north * north);
                    float r, g, b;
                    if (h > 0)
                    {
                        int k = 0; while (k < heights.Length - 2 && h > heights[k + 1]) k++;
                        float u = Math.Min(1f, (h - heights[k]) / (heights[k + 1] - heights[k]));
                        r = land[k, 0] + (land[k + 1, 0] - land[k, 0]) * u; g = land[k, 1] + (land[k + 1, 1] - land[k, 1]) * u; b = land[k, 2] + (land[k + 1, 2] - land[k, 2]) * u;
                        // Light from the north-west, as on printed maps. Flat ground keeps its colour.
                        float ex = east * steep, ny = north * steep, light = (0.5f * ex - 0.5f * ny + 0.7071f) / (float)Math.Sqrt(ex * ex + ny * ny + 1) / 0.7071f;
                        light = light < 1 ? Math.Max(0.35f, 1 - (1 - light) * 0.75f) : 1 + (light - 1) * 0.9f;
                        r *= light; g *= light; b *= light;
                        Line(h, step, tilt, pixel, 0.09f, ref r, ref g, ref b); Line(h, step * 5, tilt, pixel, 0.16f, ref r, ref g, ref b);
                    }
                    else { float u = Math.Min(1f, -h / 100f); u = (float)Math.Sqrt(u); r = 30 - 14 * u; g = 52 - 26 * u; b = 68 - 30 * u; }
                    // The coast, about a pixel and a half wide.
                    float shore = Math.Abs(h) / Math.Max(tilt * pixel, 0.01f), a = Math.Max(0, Math.Min(1, 1.4f - shore)) * 0.75f * Math.Min(1, tilt * 200f);
                    r += (128 - r) * a; g += (190 - g) * a; b += (214 - b) * a;
                    picture[o] = Byte(r); picture[o + 1] = Byte(g); picture[o + 2] = Byte(b); picture[o + 3] = 255;
                }
            return picture;
        }

        private static void Line(float h, float step, float tilt, float pixel, float strength, ref float r, ref float g, ref float b)
        {
            if (h < step * 0.5f) return;
            float off = Math.Abs(h - step * (float)Math.Round(h / step)), rise = tilt * pixel;
            // On nearly level ground a line would spread out into a blot, and on a cliff the lines would merge into one.
            float a = Math.Max(0, Math.Min(1, 1.1f - off / Math.Max(rise, 1e-4f))) * strength * Math.Min(1, rise / step * 40f) * Math.Max(0, 1 - rise / step * 1.6f);
            r += (225 - r) * a; g += (235 - g) * a; b += (240 - b) * a;
        }

        private static byte Byte(float v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v + 0.5f);
    }
}
