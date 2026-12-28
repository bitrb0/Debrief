using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// The end of an aircraft as a picture: where it hits something hard, and how much room the wreck, the fire and everything that
    /// is thrown about need. Without this a camera follows the largest piece as it tumbles away, and the crash is not in the picture.
    /// </summary>
    public sealed class Downfall
    {
        public Track Track; public float T; public Vec3 At;

        public static Dictionary<Track, Downfall> All(List<Crash> crashes)
        {
            var all = new Dictionary<Track, Downfall>(); var force = new Dictionary<Track, float>();
            foreach (var c in crashes)
            {
                // Pieces that a missile knocks off much earlier do not count, only what ends it.
                if (c.T < c.Track.DestroyedAt - 1.5f || c.Force < 15f || force.TryGetValue(c.Track, out float was) && was >= c.Force) continue;
                // One that only touches a hill and goes on for a kilometre has not come down yet.
                if (Vec3.Distance(c.Track.At(c.Track.LastSample).Pos, c.At) > 500f) continue;
                force[c.Track] = c.Force; all[c.Track] = new Downfall { Track = c.Track, T = c.T, At = c.At };
            }
            return all;
        }

        private static float Ease(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        private Vec3 Body(float t) => Track.At(Math.Max(Track.Start, Math.Min(Track.LastSample, t))).Pos;

        /// <summary>What to look at: the aircraft until it hits, and then the place of the crash, a little towards where the pieces fly.</summary>
        public Vec3 Aim(float t)
        {
            var body = Body(t); float u = Ease((t - T + 0.2f) / 1.5f); if (u <= 0f) return body;
            var off = (body - At) * 0.4f; if (off.Length > 80f) off = off.Normalized * 80f;
            return body + (At + off + new Vec3(0, 6f, 0) - body) * u;
        }

        /// <summary>How many metres around it belong in the picture. It opens up shortly before the crash.</summary>
        public float Room(float t) => (75f + Math.Min(170f, 1.2f * Vec3.Distance(Body(Math.Max(t, T)), At))) * Ease((t - T + 1.2f) / 2.4f);
    }
}
