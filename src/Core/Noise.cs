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

        /// <summary>
        /// What a jet with its afterburner lit does to the air: a deep rumble, and over it single sharp shocks that come in clusters, like cloth that is
        /// torn. Each shock is a sudden push and a longer, softer swing back. The shocks have to stand far above the rest: a steady rush, or anything
        /// that presses the peaks down, turns it into the sound of wind.
        /// </summary>
        /// <param name="far">From some kilometres away: the sharpest edges are gone, and the clusters roll.</param>
        public static float[] Crackle(int rate, float seconds, bool far, int seed)
        {
            var chance = new Random(seed + 7); var deep = new Low(far ? 110f : 140f, rate); var deeper = new Low(far ? 130f : 180f, rate); var floor = new Low(32f, rate); var body = new Low(far ? 240f : 520f, rate); var under = new Low(90f, rate); var slow = new Low(far ? 1.6f : 2.6f, rate); var round = new Low(far ? 2100f : 9500f, rate);
            float push = 0f, swing = 0f, tail = (float)Math.Exp(-1.0 / (rate * (far ? 0.0021 : 0.00085))), back = (float)Math.Exp(-1.0 / (rate * (far ? 0.009 : 0.0042))), rush = 0f, calm = (float)Math.Exp(-1.0 / (rate * (far ? 0.06 : 0.035)));
            return Made(rate, seconds, seed, (white, t) =>
            {
                float wild = Math.Max(0.45f, Math.Min(1.5f, 0.95f + slow.Next(white) * (far ? 38f : 30f)));
                // A cluster begins, and for some hundredths of a second one shock follows the other.
                if (chance.NextDouble() < (far ? 6.0 : 11.0) * wild / rate) rush = 0.5f + 0.9f * (float)chance.NextDouble();
                rush *= calm;
                if (chance.NextDouble() < (6.0 + (far ? 130.0 : 300.0) * rush) / rate)
                {
                    // Most are small, a few are very big.
                    float hard = 0.16f * (float)Math.Min(3.4, Math.Pow(1.0 - chance.NextDouble(), -0.55)) * (0.75f + 0.25f * wild); push += hard; swing += hard * (far ? 0.23f : 0.2f);
                }
                push *= tail; swing *= back; float shocks = round.Next(push - swing); shocks *= 1.35f / (1f + 0.45f * Math.Abs(shocks));
                float d = deeper.Next(deep.Next(white)); d -= floor.Next(d); float b = body.Next(white); b -= under.Next(b);
                return shocks * (far ? 1.25f : 1f) + d * (far ? 1.5f : 0.85f) * (0.8f + 0.2f * wild) + b * (far ? 0.35f : 0.26f) * (0.7f + 0.5f * rush);
            });
        }

        /// <summary>The booster of a missile: a hard, hoarse tearing of the air with a low push under it.</summary>
        public static float[] Booster(int rate, float seconds, int seed)
        {
            var chance = new Random(seed + 7); var deep = new Low(120f, rate); var floor = new Low(38f, rate); var body = new Low(900f, rate); var under = new Low(170f, rate); var tear = new Low(4200f, rate); var slow = new Low(14f, rate); float push = 0f, tail = (float)Math.Exp(-1.0 / (rate * 0.0007));
            return Made(rate, seconds, seed, (white, t) =>
            {
                float wild = Math.Max(0.35f, Math.Min(1.5f, 0.85f + slow.Next(white) * 9f)); if (chance.NextDouble() < 420.0 * wild / rate) push += (float)Math.Pow(chance.NextDouble(), 2) * wild; push *= tail;
                float d = deep.Next(white); d -= floor.Next(d); float b = body.Next(white); b -= under.Next(b); return (float)Math.Tanh(1.6f * (push * 0.55f + d * 4f + b * 1.5f * wild + (tear.Next(white) - b) * 0.36f * wild));
            });
        }

        /// <summary>
        /// How loud a shore is at a moment, 0 to 1: waves of different sizes that never come at quite the same interval. A recording of water that swells
        /// with this sounds like a beach.
        /// </summary>
        /// <param name="wash">The water that runs back afterwards, which comes later and takes longer.</param>
        public static float Swell(float t, bool wash)
        {
            const float Every = 8.3f; int n = (int)Math.Floor(t / Every); float sum = 0f;
            for (int i = n - 2; i <= n + 1; i++) { var r = new Random(i * 7919 + 13); r.Next(); float age = t - (i + 0.45f * (float)r.NextDouble()) * Every - (wash ? 1.5f : 0f), size = 0.35f + 0.65f * (float)r.NextDouble(); if (age > 0f) sum += size * Hill(age, wash ? 2.4f : 2f, wash ? 3.4f : 2.1f); }
            return Math.Min(1f, 0.16f + 0.8f * sum);
        }

        /// <summary>What a television plays when there is no picture.</summary>
        public static float[] Static(int rate, float seconds, int seed)
        {
            var bright = new Low(9000f, rate); var floor = new Low(350f, rate);
            return Made(rate, seconds, seed, (white, t) => { float x = bright.Next(white); return (x - floor.Next(x)) * (0.85f + 0.1f * Wave(t, seconds, 7, 1f) + 0.05f * Wave(t, seconds, 31, 0f)); });
        }

        /// <summary>
        /// One breath through an oxygen mask, as the intercom carries it: nothing low and nothing high, only the narrow hiss of a hose. In opens with a
        /// click of the valve, holds, and stops at once. Out is lower and dies away, and the valve flutters in it. A breath that swells and falls softly
        /// over the whole range sounds like a wave on a beach.
        /// </summary>
        public static float[] Breathe(int rate, float seconds, bool inward, bool strained, int seed)
        {
            var random = new Random(seed); var made = new float[(int)(rate * seconds)]; float most = 0f; double turn = 0;
            var tones = inward ? new[] { new Ring(980f, 3.2f, rate), new Ring(1850f, 4.5f, rate), new Ring(2900f, 5f, rate) } : new[] { new Ring(520f, 2.6f, rate), new Ring(1380f, 4f, rate), new Ring(2350f, 4.5f, rate) };
            var parts = inward ? new[] { 0.75f, 1f, 0.62f } : new[] { 1f, 0.62f, 0.24f }; var valve = new Ring(inward ? 1500f : 900f, 5f, rate); var throat = new Ring(620f, 1.6f, rate); var floor = new Low(330f, rate); var floor2 = new Low(330f, rate); var top = new Low(3500f, rate);
            float open = strained ? 0.012f : inward ? 0.035f : 0.022f, shut = strained ? 0.05f : inward ? 0.045f : 0.12f;
            for (int i = 0; i < made.Length; i++)
            {
                float t = i / (float)rate, left = seconds - 0.05f - t, u = t / seconds, white = (float)(random.NextDouble() * 2 - 1), x = 0f;
                for (int n = 0; n < tones.Length; n++) x += tones[n].Next(white) * parts[n];
                float shape = Math.Min(1f, t / open) * Math.Max(0f, Math.Min(1f, left / shut));
                shape *= inward ? 0.85f + 0.15f * u : 0.22f + 0.78f * (float)Math.Exp(-u * (strained ? 1.4f : 3.1f));
                if (!inward && !strained) shape *= 1f - 0.42f * (0.5f + 0.5f * (float)Math.Sin(6.2831853 * t * (27f - 7f * u)));
                // The valve: it snaps open as the breath begins, and shut when it ends.
                float click = (t < 0.004f ? 1f - t / 0.004f : 0f) + (inward && left < 0f && left > -0.004f ? 0.8f : 0f), y = x * shape + valve.Next(white * click) * (inward ? 1.5f : 0.8f);
                // The voice of somebody who presses against a closed throat.
                if (strained && !inward) { turn += 2 * Math.PI * (112 - 24 * u) / rate; float voice = 0f; for (int n = 1; n <= 9; n++) voice += (float)Math.Sin(turn * n + n * 0.7) / n; y = y * 0.5f + throat.Next(voice) * 0.42f * shape; }
                // The microphone and its amplifier, which are pressed a little.
                y -= floor.Next(y); y -= floor2.Next(y); y = (float)Math.Tanh(top.Next(y) * 1.5f);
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

        /// <summary>Lets one pitch through and little around it, like a hose or a throat.</summary>
        private sealed class Ring
        {
            private readonly float b, a1, a2; private float x1, x2, y1, y2;
            public Ring(float hertz, float narrow, int rate) { double w = 2 * Math.PI * hertz / rate, alpha = Math.Sin(w) / (2 * narrow), all = 1 + alpha; b = (float)(alpha / all); a1 = (float)(-2 * Math.Cos(w) / all); a2 = (float)((1 - alpha) / all); }
            public float Next(float x) { float y = b * (x - x2) - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; }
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
