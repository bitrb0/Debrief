using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// How a pilot breathes in the mask, and what the load does to them. Worked out from the recorded flight alone, so a moment always
    /// sounds the same. Each sound is one whole round from a real recording, from one breath to the next, so the rhythm is real as well:
    /// slow and with a pause in quiet flight, quick while working, and in a hard turn a sharp gasp and then holding on until the next one.
    /// </summary>
    public sealed class Breath
    {
        /// <summary>How hard the pilot has to fight.</summary>
        public enum Kind { Calm, Work, Strain, Hard }
        /// <summary>One round: when it begins, for how long it lasts, how loud it is, 0 to 1, and which recording it is.</summary>
        public struct Puff { public float T, Length, Force; public Kind Kind; public int Clip; }

        /// <summary>How long the recordings in src/Sound last, "calm1.wav" and so on.</summary>
        public static readonly float[][] Lengths =
        {
            new[] { 2.55f, 2.7f, 2.45f, 3.5f, 1.95f, 2.05f },
            new[] { 1.28f, 1.38f, 1.48f, 1.48f, 1.38f, 1.28f, 1.88f, 1.68f, 1.68f, 1.38f },
            new[] { 2.88f, 1.78f, 2.58f, 2.28f, 1.48f, 1.78f, 1.68f, 2.48f, 1.78f, 1.48f },
            new[] { 1.38f, 1.58f, 1.48f, 3.08f, 2.18f, 1.28f, 1.38f, 1.58f }
        };

        public readonly List<Puff> Puffs = new List<Puff>();
        private readonly Track track;

        public Breath(Track k)
        {
            track = k; if (k.Samples.Count < 2) return;
            float end = Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt), t = k.Start + 0.4f, tired = 0f; var last = new[] { -1, -1, -1, -1 };
            while (t < end && Puffs.Count < 20000)
            {
                float load = Load(t + 0.3f), dice = Chance(Puffs.Count * 3 + k.Index * 31);
                // Whoever holds on for long gets worse at it, and is out of breath for half a minute afterwards.
                var kind = load > 6.6f - tired * 1.2f ? Kind.Hard : load > 4.2f ? Kind.Strain : load > 2.9f || tired > 0.34f ? Kind.Work : Kind.Calm;
                // Nobody pants on the ground or on the way home, whatever a bump in the runway does to the numbers.
                if (kind == Kind.Work && k.At(t).Vel.Length < 45f) kind = Kind.Calm;
                // Nobody does the same thing ten times in a row: a hard one slips in between, or an easier one.
                if (kind == Kind.Strain && dice < 0.15f + tired * 0.3f) kind = Kind.Hard; else if (kind == Kind.Hard && dice > 0.8f) kind = Kind.Strain;
                int n = Lengths[(int)kind].Length, clip = (int)(Chance(Puffs.Count * 7 + k.Index * 13 + 5) * n) % n; if (clip == last[(int)kind]) clip = (clip + 1) % n; last[(int)kind] = clip;
                float whole = Lengths[(int)kind][clip], lasts = whole;
                // A turn that begins in the middle of an easy breath does not wait for the end of it.
                if (kind < Kind.Strain) for (float u = 0.5f; u < whole; u += 0.1f) if (Load(t + u + 0.3f) > 4.2f) { lasts = u; break; }
                lasts = Math.Min(lasts, end - t);
                float force = kind == Kind.Calm ? 0.66f + 0.16f * dice : kind == Kind.Work ? 0.66f + 0.34f * Math.Max(tired, Share(load, 2.4f, 4.2f)) : kind == Kind.Strain ? 0.75f + 0.25f * Share(load, 4.2f, 6.6f) : 0.85f + 0.15f * Share(load, 6f, 9f);
                Puffs.Add(new Puff { T = t, Length = lasts, Force = force, Kind = kind, Clip = clip });
                tired = kind >= Kind.Strain ? Math.Min(1f, tired + whole * (kind == Kind.Hard ? 0.09f : 0.05f)) : tired * (float)Math.Exp(-whole / 14f);
                t += lasts + (lasts < whole || kind >= Kind.Strain ? 0.02f : kind == Kind.Work ? 0.25f * (1f - tired) * dice : 0.7f + 0.9f * dice);
            }
        }

        /// <summary>The load that is felt: the blood follows the stick with a delay, and a jolt of a tenth of a second does nothing.</summary>
        public float Load(float t)
        {
            float sum = 0f, all = 0f;
            for (int i = 0; i < 12; i++) { float ago = i * 0.2f, much = (float)Math.Exp(-ago * 0.9f); if (t - ago < track.Start) break; sum += much * Math.Max(-3f, Math.Min(12f, track.LoadFactor(t - ago))); all += much; }
            return all > 0f ? sum / all : 1f;
        }

        /// <summary>Slower than this a breath is only a growl, and it is left out.</summary>
        public const float Slowest = 0.2f;
        /// <summary>From this many seconds beside the picture on it starts anew instead of catching up.</summary>
        public const float Apart = 0.7f;
        /// <summary>How fast the recording runs so that it keeps up with the replay: as fast as that, and a few hundredths more or less while it is beside it.</summary>
        public static float Tempo(float pace, float ahead) => Math.Max(Slowest * 0.9f, Math.Min(2.3f, pace * (1f - Math.Max(-0.07f, Math.Min(0.07f, ahead * 0.35f)))));

        /// <summary>The round that is going on at this moment, or -1 between two of them.</summary>
        public int At(float t)
        {
            int lo = 0, hi = Puffs.Count; while (lo < hi) { int mid = (lo + hi) / 2; if (Puffs[mid].T <= t) lo = mid + 1; else hi = mid; }
            return lo > 0 && t < Puffs[lo - 1].T + Puffs[lo - 1].Length ? lo - 1 : -1;
        }

        /// <summary>How much of the sight goes, 0 to 1: grey and narrow from about five times the own weight on.</summary>
        public float Strain(float t) => t >= track.DestroyedAt || t < track.Start || t > track.LastSample ? 0f : Share(Load(t), 4.2f, 9f);

        private static float Share(float x, float from, float to) => Math.Max(0f, Math.Min(1f, (x - from) / (to - from)));
        private static float Chance(int n) { unchecked { n = (n << 13) ^ n; return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; } }
    }
}
