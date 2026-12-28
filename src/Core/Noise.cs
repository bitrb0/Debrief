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
        /// One breath through an oxygen mask, as the microphone in it picks it up. What makes it sound alive is the flow: air that rushes is louder and
        /// brighter than air that creeps, it never flows evenly, and no two breaths are the same. In: the valve of the regulator gives way with a soft
        /// thump, and the air hisses down a hose that has a note of its own. Out: warm and lower, through an open throat, and the flap of the outlet
        /// rattles for a moment. Under load the pilot presses against a closed throat, lets go with a grunt, and gasps.
        /// </summary>
        public static float[] Breathe(int rate, float seconds, bool inward, bool strained, int seed)
        {
            var random = new Random(seed); float Dice(float low, float high) => low + (high - low) * (float)random.NextDouble(); var made = new float[(int)(rate * (seconds + 0.12f))]; float most = 0f;
            float body = Dice(0.93f, 1.08f), peak = inward ? strained ? 0.3f : Dice(0.18f, 0.32f) : strained ? 0.2f : Dice(0.1f, 0.2f);
            // How wide the throat and the mask are: this makes it a person and not a leak.
            float[] pitch = inward ? new[] { 430f, 1180f, 2250f, 3650f } : new[] { 510f, 1240f, 2380f, 3400f }, narrow = inward ? new[] { 1.8f, 2.6f, 3.2f, 3.6f } : new[] { 2.4f, 3f, 3.4f, 3.6f }, much = inward ? new[] { 0.45f, 1f, 0.8f, 0.42f } : new[] { 1f, 0.75f, 0.34f, 0.12f };
            var tones = new Ring[4]; for (int n = 0; n < 4; n++) tones[n] = new Ring(pitch[n] * body, narrow[n], rate);
            var gust = new Low(5f, rate); var flutter = new Low(17f, rate); var drift = new Low(1.7f, rate); var air = new Low(3000f, rate); var air2 = new Low(3000f, rate); var hum = new Low(150f, rate); var hum2 = new Low(120f, rate); var top = new Low(5200f, rate); var throat = new[] { new Ring(610f * body, 5f, rate), new Ring(1210f * body, 7f, rate), new Ring(2420f * body, 9f, rate) };
            // The hose sends part of the hiss back.
            var hose = new float[Math.Max(1, (int)(rate * Dice(0.0052f, 0.0061f)))]; float back = inward ? 0.42f : 0.2f, flap = 0f, rattles = 0f, turn = 0f, beat = 0f, press = 0f;
            for (int i = 0; i < made.Length; i++)
            {
                float t = i / (float)rate, u = Math.Min(1f, t / seconds), white = (float)(random.NextDouble() * 2 - 1);
                // Quickly up to the most, and slowly down: a push that a chest can make.
                float flow = u < peak ? (inward ? (float)Math.Pow(Math.Sin(Math.Min(1f, 0.02f + u / peak) * Math.PI / 2), 0.55) : (float)Math.Sin(u / peak * Math.PI / 2)) : (float)Math.Pow(Math.Cos((u - peak) / (1f - peak) * Math.PI / 2), inward ? 0.75 : 1.5);
                if (strained && !inward) flow *= 0.28f + 0.72f * Math.Max(0f, Math.Min(1f, (u - 0.34f) / 0.04f));   // held, and then let go
                flow = Math.Max(0f, flow * (1f + gust.Next(white) * 9f + flutter.Next(white) * 3.2f)); if (t > seconds) flow = 0f;
                if (i % 64 == 0) { float bend = drift.Next(white * 8f), opens = inward ? 0.9f + 0.16f * flow : 0.94f + 0.1f * flow; for (int n = 0; n < 4; n++) tones[n].Tune(pitch[n] * body * opens * (1f + 0.5f * Math.Max(-0.2f, Math.Min(0.2f, bend))), narrow[n], rate); }
                // Faster air is brighter air.
                air.Tune((inward ? 900f : 520f) + (inward ? 6200f : 2700f) * flow, rate); air2.Tune((inward ? 1500f : 800f) + (inward ? 6500f : 3300f) * flow, rate);
                float rush = air2.Next(air.Next(white)) * (float)Math.Pow(flow, 1.55) * (inward ? 1f : 1.35f), x = rush * 0.42f; for (int n = 0; n < 4; n++) x += tones[n].Next(rush) * much[n] * 1.5f;
                // The outlet flap does not hum like a motor, it rattles, and most while the breath pushes it open.
                if (!inward) { if (random.NextDouble() < 38.0 * flow * Math.Exp(-u * 4.5) / rate) rattles = Dice(0.35f, 1f); rattles *= 1f - 90f / rate; x *= 1f - 0.4f * rattles; }
                int slot = i % hose.Length; x += hose[slot] * back; hose[slot] = x;
                if (inward) { float age = t - 0.006f; if (age > 0f && age < 0.09f) x += (float)(Math.Sin(6.2831853 * (150f - 420f * age) * age) * Math.Exp(-age * 55f)) * 0.16f; if (t < 0.012f || t > seconds - 0.008f && t < seconds + 0.012f) flap = 0.09f; flap *= 1f - 420f / rate; x += white * flap; }
                if (strained && !inward)
                {
                    // A voice that is squeezed out is rough: every stroke of the cords comes a little early or late, and some hardly at all.
                    turn += (Math.Max(70f, 118f - 34f * u) + beat) / rate; if (turn >= 1f) { turn -= 1f; beat = Dice(-9f, 9f); press = Dice(0.55f, 1f); }
                    float stroke = turn < 0.42f ? (float)Math.Sin(turn / 0.42f * Math.PI) : turn < 0.5f ? -(0.5f - turn) * 7f : 0f, tight = u < 0.36f ? Math.Min(1f, u / 0.05f) * 0.8f : (float)Math.Exp(-(u - 0.36f) * 7f); float voice = stroke * press * tight, v = 0f;
                    v += throat[0].Next(voice) * 1.5f + throat[1].Next(voice) * 0.9f + throat[2].Next(voice) * 0.5f; x = x * (u < 0.36f ? 0.35f : 1f) + v * 1.7f;
                }
                x -= hum.Next(x); x -= hum2.Next(x) * 0.6f; x = top.Next(x); made[i] = x; most = Math.Max(most, Math.Abs(x));
            }
            // The amplifier of the intercom evens it out a little, which brings up the soft end of the breath.
            float loudest = 0f; for (int i = 0; i < made.Length; i++) { made[i] = (float)Math.Tanh(made[i] / Math.Max(most, 1e-6f) * 2.1f); loudest = Math.Max(loudest, Math.Abs(made[i])); }
            for (int i = 0; i < made.Length; i++) made[i] *= 0.9f / Math.Max(loudest, 1e-6f) * Math.Min(1f, (made.Length - i) / (rate * 0.01f));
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
            private float b, a1, a2, x1, x2, y1, y2;
            public Ring(float hertz, float narrow, int rate) => Tune(hertz, narrow, rate);
            public void Tune(float hertz, float narrow, int rate) { double w = 2 * Math.PI * hertz / rate, alpha = Math.Sin(w) / (2 * narrow), all = 1 + alpha; b = (float)(alpha / all); a1 = (float)(-2 * Math.Cos(w) / all); a2 = (float)((1 - alpha) / all); }
            public float Next(float x) { float y = b * (x - x2) - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; }
        }

        /// <summary>Lets only slow movement of the air through.</summary>
        private sealed class Low
        {
            private float share, at;
            public Low(float hertz, int rate) => Tune(hertz, rate);
            public void Tune(float hertz, int rate) { share = 1f - (float)Math.Exp(-6.28318530718 * hertz / rate); }
            public float Next(float x) => at += (x - at) * share;
        }
    }
}
