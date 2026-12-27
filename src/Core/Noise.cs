using System;

namespace Debrief.Core
{
    /// <summary>
    /// Wind and waves, made from random numbers, because the game has no recording of either that can be heard standing still.
    /// Each is a piece of sound whose end runs into its beginning, so it can be repeated without a seam.
    /// </summary>
    public static class Noise
    {
        /// <summary>Air that moves around a person who stands still: a soft, low rush that swells and falls.</summary>
        public static float[] Wind(int rate, float seconds, int seed)
        {
            var slow = new Low(260f, rate); var slower = new Low(520f, rate); var floor = new Low(45f, rate);
            return Made(rate, seconds, seed, (white, t) =>
            {
                float swell = 0.62f + 0.2f * Wave(t, seconds, 2, 0.4f) + 0.12f * Wave(t, seconds, 5, 2.1f) + 0.06f * Wave(t, seconds, 11, 4f);
                float x = slower.Next(slow.Next(white)); return (x - floor.Next(x)) * swell;
            });
        }

        /// <summary>Waves that run up a beach: each builds, breaks, and drains back with a hiss.</summary>
        public static float[] Surf(int rate, float seconds, int seed)
        {
            // No two waves are the same size or come at the same interval, and they overlap.
            var random = new Random(seed + 1); int count = Math.Max(2, (int)Math.Round(seconds / 4.3f)); var starts = new float[count]; var sizes = new float[count];
            for (int i = 0; i < count; i++) { starts[i] = (i + 0.35f * (float)random.NextDouble()) * seconds / count; sizes[i] = 0.5f + 0.5f * (float)random.NextDouble(); }
            var deep = new Low(180f, rate); var mid = new Low(900f, rate); var bright = new Low(5200f, rate); var cut = new Low(700f, rate);
            return Made(rate, seconds, seed, (white, t) =>
            {
                float roar = 0f, hiss = 0f;
                for (int i = 0; i < count; i++)
                {
                    float age = t - starts[i]; age -= (float)Math.Floor(age / seconds) * seconds;
                    if (age > 7f) continue;
                    roar += sizes[i] * Hill(age, 1.5f, 1.3f); hiss += sizes[i] * Hill(age, 2.1f, 2.2f);
                }
                float b = bright.Next(white);
                return deep.Next(white) * 2.6f * (0.12f + roar) + mid.Next(white) * 0.75f * (0.1f + roar) + (b - cut.Next(b)) * 0.17f * (0.12f + hiss);
            });
        }

        /// <summary>Water that laps against itself, away from any shore.</summary>
        public static float[] Lap(int rate, float seconds, int seed)
        {
            var low = new Low(420f, rate); var high = new Low(1500f, rate); var floor = new Low(90f, rate);
            return Made(rate, seconds, seed, (white, t) =>
            {
                float move = 0.45f + 0.25f * Wave(t, seconds, 7, 0f) + 0.2f * Wave(t, seconds, 12, 1.3f) + 0.1f * Wave(t, seconds, 19, 2.9f), l = low.Next(white);
                return (l - floor.Next(l)) * Math.Max(0.08f, move) + (high.Next(white) - l) * 0.12f * move * move;
            });
        }

        /// <summary>
        /// The blow of an explosion that is felt more than heard: a front of pressure, and air that swings back lower and lower. The game's recordings
        /// have the crack and the fire, but little of this.
        /// </summary>
        public static float[] Blow(int rate, float seconds, int seed)
        {
            var random = new Random(seed); var deep = new Low(110f, rate); var deeper = new Low(160f, rate); var body = new Low(420f, rate); var made = new float[(int)(rate * seconds)]; double turn = 0; float most = 0f;
            for (int i = 0; i < made.Length; i++)
            {
                float t = i / (float)rate, white = (float)(random.NextDouble() * 2 - 1); turn += 2 * Math.PI * (30 + 62 * Math.Exp(-t * 9)) / rate;
                float rumble = deeper.Next(deep.Next(white)) * 7f * (float)Math.Exp(-t * 2.2f / seconds * 1.6f), fade = Math.Min(1f, (seconds - t) / 0.25f);
                made[i] = Math.Min(1f, t * 400f) * fade * ((float)(Math.Sin(turn) * Math.Exp(-t * 3.4)) * 1.1f + rumble * 0.55f + body.Next(white) * 1.8f * (float)Math.Exp(-t * 16f)); most = Math.Max(most, Math.Abs(made[i]));
            }
            for (int i = 0; i < made.Length; i++) made[i] *= 0.97f / most;
            return made;
        }

        /// <summary>What a television plays when there is no picture.</summary>
        public static float[] Static(int rate, float seconds, int seed)
        {
            var bright = new Low(9000f, rate); var floor = new Low(350f, rate);
            return Made(rate, seconds, seed, (white, t) => { float x = bright.Next(white); return (x - floor.Next(x)) * (0.85f + 0.1f * Wave(t, seconds, 7, 1f) + 0.05f * Wave(t, seconds, 31, 0f)); });
        }

        /// <summary>One breath through an oxygen mask: air through a narrow hose and a valve. In is higher and has the click of the valve, out is lower.</summary>
        public static float[] Breathe(int rate, float seconds, bool inward, bool strained, int seed)
        {
            var random = new Random(seed); var top = new Low(inward ? 3600f : 1900f, rate); var top2 = new Low(inward ? 4200f : 2300f, rate); var floor = new Low(inward ? 750f : 330f, rate); var hollow = new Low(inward ? 1300f : 620f, rate); var throat = new Low(240f, rate);
            var made = new float[(int)(rate * seconds)]; float most = 0f; double turn = 0;
            for (int i = 0; i < made.Length; i++)
            {
                float t = i / (float)rate, u = t / seconds, white = (float)(random.NextDouble() * 2 - 1);
                float x = top2.Next(top.Next(white)); x -= floor.Next(x); x += hollow.Next(x) * 1.6f;
                float shape = strained ? Math.Min(1f, u * 25f) * (float)Math.Pow(1f - u, 1.6) : (float)Math.Pow(Math.Sin(Math.PI * Math.Pow(u, inward ? 0.7 : 0.5)), 1.3);
                float y = x * shape;
                // The valve that opens, and the voice of somebody who presses against a closed throat.
                if (inward && t < 0.02f) y += white * 0.12f * (1f - t / 0.02f);
                if (strained && !inward) { turn += 2 * Math.PI * (118 - 30 * u) / rate; float voice = (float)(Math.Sin(turn) + 0.6 * Math.Sin(2 * turn + 0.4) + 0.35 * Math.Sin(3 * turn + 1)); y += throat.Next(voice) * 0.16f * shape * Math.Min(1f, u * 12f); }
                made[i] = y; most = Math.Max(most, Math.Abs(y));
            }
            for (int i = 0; i < made.Length; i++) made[i] *= 0.9f / Math.Max(most, 1e-6f);
            return made;
        }

        private static float Wave(float t, float loop, int times, float shift) => (float)Math.Sin(t / loop * times * 6.28318530718 + shift);
        private static float Hill(float age, float rise, float fall) => age < rise ? age / rise * (age / rise) : (float)Math.Exp(-(age - rise) / fall);

        private static float[] Made(int rate, float seconds, int seed, Func<float, float, float> next)
        {
            var random = new Random(seed); int length = (int)(rate * seconds), blend = rate / 2; var raw = new float[length + blend];
            for (int i = 0; i < raw.Length; i++) raw[i] = next((float)(random.NextDouble() * 2.0 - 1.0), i / (float)rate);
            // What comes after the end is laid over the beginning, louder first and then softer.
            var made = new float[length]; Array.Copy(raw, made, length); float most = 0f;
            for (int i = 0; i < blend; i++) { double u = i / (double)blend * Math.PI / 2; made[i] = (float)(raw[i] * Math.Sin(u) + raw[length + i] * Math.Cos(u)); }
            foreach (float x in made) most = Math.Max(most, Math.Abs(x));
            if (most > 0f) for (int i = 0; i < length; i++) made[i] *= 0.9f / most;
            return made;
        }

        /// <summary>Lets only slow movement of the air through.</summary>
        private sealed class Low
        {
            private readonly float share; private float at;
            public Low(float hertz, int rate) { share = 1f - (float)Math.Exp(-6.28318530718 * hertz / rate); }
            public float Next(float x) => at += (x - at) * share;
        }
    }
}
