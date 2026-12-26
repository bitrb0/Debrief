using System;

namespace Debrief.Core
{
    /// <summary>
    /// How far something has rolled along the ground at each moment, so that its wheels stand the same way for the same moment,
    /// also in slow motion and backwards.
    /// </summary>
    public sealed class Rolling
    {
        private readonly Track track; private readonly float[] at;

        public Rolling(Track track)
        {
            this.track = track; at = new float[track.Samples.Count];
            for (int i = 1; i < at.Length; i++)
            {
                Sample a = track.Samples[i - 1], b = track.Samples[i]; float dt = b.T - a.T; var way = b.Pos - a.Pos;
                float ahead = Vec3.Dot(way, Quat.Slerp(a.Rot, b.Rot, 0.5f).Rotate(new Vec3(0, 0, 1)));
                at[i] = at[i - 1] + (OnGround(track, a, way, dt) ? ahead : 0f);
            }
        }

        /// <summary>An aircraft that climbs or comes down is in the air, where its wheels only hang.</summary>
        private static bool OnGround(Track k, Sample a, Vec3 way, float dt)
        {
            if (!k.IsFlyer) return true;
            if ((a.Flags & SampleFlags.GearDown) == 0 || dt <= 1e-4f) return false;
            float flat = (float)Math.Sqrt(way.X * way.X + way.Z * way.Z);
            return Math.Abs(way.Y) < 1.2f * dt + 0.02f * flat;
        }

        public float MetresAt(float t)
        {
            int i = track.IndexAt(t);
            if (i < 0) return 0f;
            if (i + 1 >= at.Length || t <= track.Samples[i].T) return at[i];
            float h = track.Samples[i + 1].T - track.Samples[i].T;
            return at[i] + (at[i + 1] - at[i]) * Math.Max(0f, Math.Min(1f, h > 1e-5f ? (t - track.Samples[i].T) / h : 1f));
        }
    }
}
