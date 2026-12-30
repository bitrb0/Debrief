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
        /// <summary>The first violent blow low over the ground, against a mast or a wind turbine for example. NaN when there was none before the crash itself.</summary>
        public float Blow = float.NaN;
        /// <summary>When the wreck has nearly come to rest.</summary>
        public float Rests;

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
            foreach (var d in all.Values) { d.Blow = FirstBlow(d); d.Rests = Settles(d.Track, d.T); }
            return all;
        }

        /// <summary>
        /// A crash often begins seconds before the wreck comes down hardest: a wing catches something, and the rest falls some hundred metres further on.
        /// That first blow is what one wants to see. A jolt high up in the air is a missile, and has a picture of its own.
        /// </summary>
        private static float FirstBlow(Downfall d)
        {
            var k = d.Track; float ground = k.At(k.LastSample).Pos.Y;
            for (float t = Math.Max(k.Start + 0.3f, k.DestroyedAt - 2.5f); t < Math.Min(d.T - 1f, k.DestroyedAt + 1.5f); t += 0.1f)
            {
                var before = k.At(t - 0.15f); var after = k.At(t + 0.15f);
                // A pilot can pull hard, but only something solid takes speed away like this.
                if (((after.Vel - before.Vel).Length > 34f || before.Vel.Length - after.Vel.Length > 10f) && before.Pos.Y - ground < 260f) return t;
            }
            return float.NaN;
        }

        private static float Settles(Track k, float from)
        {
            float last = from; for (float t = from; t < k.LastSample; t += 0.25f) if (k.At(t).Vel.Length > 14f) last = t + 0.25f;
            return last;
        }

        private static float Ease(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        private Vec3 Body(float t) => Track.At(Math.Max(Track.Start, Math.Min(Track.LastSample, t))).Pos;

        /// <summary>What to look at: the aircraft until it hits, then the place of the crash, a little towards where the pieces fly, and in the end the wreck where it lies.</summary>
        public Vec3 Aim(float t) { var at = Hull(t); return Track.Debris is Debris d ? at + (d.Aim(t, at) - at) * Stays(d, t) : at; }
        private bool? apart;
        /// <summary>When the hull comes down later and somewhere else than its pieces, the camera goes back to it in time to see that.</summary>
        private float Stays(Debris d, float t) { if (!float.IsNaN(d.Left) && d.Left < T) return 1f - Ease((t - d.Left) / 1.7f); if (apart == null) apart = T > d.From + 3.5f && Vec3.Distance(d.Aim(T, At), At) > 140f; return apart.Value ? 1f - Ease((t - T + 2.6f) / 1.7f) : 1f; }
        private Vec3 Hull(float t)
        {
            var body = Body(t); float u = Ease((t - T + 0.2f) / 1.5f); if (u <= 0f) return body;
            var off = (body - At) * 0.4f; if (off.Length > 80f) off = off.Normalized * 80f;
            Vec3 place = At + off + new Vec3(0, 6f, 0), lies = Soft(t) + new Vec3(0, 3f, 0); place = place + (lies - place) * Later(t);
            return body + (place - body) * u;
        }

        /// <summary>Where the wreck is, without its last hops.</summary>
        private Vec3 Soft(float t) { var sum = new Vec3(0, 0, 0); for (int i = 0; i < 8; i++) sum += Body(Math.Max(T, t + (i - 4) * 0.25f)); return sum * 0.125f; }

        /// <summary>From the place of the crash to the wreck itself. An empty field where something hit some seconds ago is not worth a look.</summary>
        private float Later(float t) => Ease((t - T - 1.6f) / Math.Max(2.2f, Math.Min(4f, Rests - T)));

        /// <summary>How many metres around it belong in the picture. It opens up shortly before the first blow, and closes in on the wreck in the end.</summary>
        public float Room(float t) => Math.Max(Alone(t), Track.Debris is Debris d ? d.Across(t) * Stays(d, t) : 0f);
        private float Alone(float t)
        {
            float wreck = Math.Max(34f, Track.Size * 2.6f), wide = 75f + Math.Min(170f, 1.2f * Vec3.Distance(Body(Math.Max(t, T)), At)), room = (wide + (wreck - wide) * Later(t)) * Ease((t - T + 1.2f) / 2.4f);
            // From the blow to the crash the falling wreck keeps as much room as the pieces around it need.
            return float.IsNaN(Blow) ? room : Math.Max(room, Math.Max(55f, Track.Size * 3.6f) * Ease((t - Blow + 1.1f) / 1.3f) * (1f - Ease((t - T - 1f) / 2f)));
        }
    }
}
