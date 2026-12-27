using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// A moment at which an aircraft, or what is left of it, hits the ground or the water. The recording does not name it, but
    /// nothing else changes the speed of something that heavy so suddenly.
    /// </summary>
    public sealed class Crash
    {
        public Track Track; public float T; public Vec3 At;
        /// <summary>How much speed it takes away, in m/s.</summary>
        public float Force;
        /// <summary>The first time it touches, and not one of the bounces afterwards.</summary>
        public bool First;

        /// <summary>The loss of speed within a quarter of a second that counts as a first hit, and later as one more bounce, in m/s.</summary>
        private const float Hard = 14f, Bounce = 5f;
        /// <summary>The game counts an aircraft as destroyed only some time after it came down, so the first hit can be this much earlier, in seconds.</summary>
        private const float Before = 8f;

        public static List<Crash> All(Recording rec)
        {
            var all = new List<Crash>();
            foreach (var k in rec.Tracks)
            {
                if (!k.IsFlyer || float.IsNaN(k.DestroyedAt)) continue;
                float quiet = float.NegativeInfinity; bool down = false;
                for (int i = 1; i < k.Samples.Count; i++)
                {
                    float t = k.Samples[i].T; if (t < k.DestroyedAt - Before || t < quiet) continue;
                    var before = k.At(t - 0.15f).Vel; var after = k.At(t + 0.15f).Vel; float force = (after - before).Length;
                    // Only on the way down: a missile also knocks an aircraft about, but it does not stop it from falling.
                    if (force < (down ? Bounce : Hard) || before.Y > (down ? -1.5f : -3f) || after.Y < before.Y * 0.5f) continue;
                    all.Add(new Crash { Track = k, T = t, At = k.At(t).Pos, Force = force, First = !down }); down = true; quiet = t + (force > Hard ? 0.7f : 0.45f);
                }
            }
            return all;
        }

        /// <summary>How much a unit slides over the ground, 0 to 1: it has come down, is still fast, and no longer moves up or down.</summary>
        /// <param name="down">When it first hit the ground. Without a hit, it is when it was destroyed.</param>
        public static float Slides(Track k, float t, float down = float.NaN)
        {
            if (!(t >= (float.IsNaN(down) ? k.DestroyedAt : down)) || t > k.LastSample) return 0f;
            var v = k.At(t).Vel; float flat = (float)Math.Sqrt(v.X * v.X + v.Z * v.Z); if (flat < 3f || Math.Abs(v.Y) > 2f + flat * 0.12f) return 0f;
            // The same a little earlier and later, so that the top of an arc in the air does not count.
            foreach (float s in new[] { t - 0.4f, t + 0.4f }) { if (s > k.LastSample) continue; var w = k.At(s).Vel; if (Math.Abs(w.Y) > 2.5f + flat * 0.12f) return 0f; }
            return Math.Min(1f, flat / 25f);
        }
    }
}
