using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// How a pilot breathes in the mask, and what the load does to them. Worked out from the recorded flight alone, so a moment always
    /// sounds and looks the same. Quiet flight: one slow breath every four seconds. Under load it gets quicker, and in a hard turn they
    /// strain: hold it, let a little out, and gasp for the next one.
    /// </summary>
    public sealed class Breath
    {
        public enum Kind { In, Out, Strain, Gasp }
        /// <summary>One sound: when it begins, and how hard it is, 0 to 1.</summary>
        public struct Puff { public float T, Force; public Kind Kind; }

        public readonly List<Puff> Puffs = new List<Puff>();
        private readonly Track track;

        public Breath(Track k)
        {
            track = k; if (k.Samples.Count < 2) return;
            float end = Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt), t = k.Start + 0.4f, tired = 0f;
            while (t < end && Puffs.Count < 20000)
            {
                float load = Load(t + 0.3f);
                // Whoever has just pulled hard is out of breath for a while.
                tired = Math.Max(tired * 0.82f, Share(load, 2f, 7f));
                if (load > 4.5f)
                {
                    float hard = Share(load, 4f, 8f); Add(t, Kind.Gasp, 0.6f + 0.4f * hard); Add(t + 0.5f, Kind.Strain, 0.55f + 0.45f * hard); t += 2.7f; continue;
                }
                float whole = 4.3f - 2.2f * tired; Add(t, Kind.In, 0.6f + 0.35f * tired); Add(t + whole * 0.44f, Kind.Out, 0.5f + 0.35f * tired); t += whole * (0.94f + 0.12f * Chance(Puffs.Count + k.Index * 31));
            }
            void Add(float at, Kind kind, float force) { if (at < end) Puffs.Add(new Puff { T = at, Kind = kind, Force = Math.Min(1f, force) }); }
        }

        /// <summary>The load that is felt: the blood follows the stick with a delay, and a jolt of a tenth of a second does nothing.</summary>
        public float Load(float t)
        {
            float sum = 0f, all = 0f;
            for (int i = 0; i < 12; i++) { float ago = i * 0.2f, much = (float)Math.Exp(-ago * 0.9f); if (t - ago < track.Start) break; sum += much * Math.Max(-3f, Math.Min(12f, track.LoadFactor(t - ago))); all += much; }
            return all > 0f ? sum / all : 1f;
        }

        /// <summary>How much of the sight goes, 0 to 1: grey and narrow from about five times the own weight on.</summary>
        public float Strain(float t) => t >= track.DestroyedAt || t < track.Start || t > track.LastSample ? 0f : Share(Load(t), 4.2f, 9f);

        private static float Share(float x, float from, float to) => Math.Max(0f, Math.Min(1f, (x - from) / (to - from)));
        private static float Chance(int n) { unchecked { n = (n << 13) ^ n; return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; } }
    }
}
