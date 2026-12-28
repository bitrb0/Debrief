using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>When something hit a unit: rounds that ended on it, and moments at which pieces of it were damaged.</summary>
    public static class Impacts
    {
        public struct Hit { public float T; /// <summary>0 for a bullet, 1 for something that tears off a wing.</summary>
            public float Force; public Vec3 At; /// <summary>Nothing hit it at this moment: a part that was damaged before is torn off by the air.</summary>
            public bool Torn; }

        private const float Sudden = 0.08f;

        /// <param name="crashes">All crashes of the recording, if they are known already. In a long battle, finding them takes a while.</param>
        public static List<Hit> On(Recording rec, Track k, IEnumerable<Crash> crashes = null)
        {
            var all = new List<Hit>(); if (k == null || k.Samples.Count == 0) return all;
            float last = Math.Min(k.End, k.LastSample); foreach (var c in crashes ?? Crash.All(rec)) if (c.Track == k && c.First) last = Math.Min(last, c.T - 0.15f);
            float near = k.Size * 0.6f + 4f;
            foreach (var r in rec.Tracers)
            {
                float t = r.Start + r.Seconds; if (r.Shooter == k.Index || t < k.Start || t > last) continue;
                var to = r.To - k.At(t).Pos; if (Math.Abs(to.X) > near || Math.Abs(to.Y) > near || Math.Abs(to.Z) > near || to.Length > near) continue;
                all.Add(new Hit { T = t, Force = Math.Min(0.6f, 0.1f + r.Size * 0.12f), At = r.To });
            }
            // Not every round glows, and fragments never do. What they did to the aircraft was recorded all the same.
            // Fire eats away at every part of it a little at a time. That makes no sound, so only a sudden loss counts.
            var hurt = new SortedDictionary<int, (float Hit, float Torn)>();
            foreach (var p in k.Pieces)
            {
                float was = 100f; bool loose = false;
                foreach (var s in p.States)
                {
                    float left = Math.Max(0f, s.Health), lost = (was - left) / 100f; was = left; bool off = s.Loose && !loose; loose |= s.Loose;
                    // After the end it is the ground that does the damage, and that has a sound of its own.
                    if (s.T > last || s.T > k.DestroyedAt + 0.2f || lost < Sudden && !off) continue;
                    int at = (int)(s.T * 10f); hurt.TryGetValue(at, out var sum); hurt[at] = (sum.Hit + (lost >= Sudden ? lost : 0f), sum.Torn + (off ? 0.4f : 0f));
                }
            }
            foreach (var h in hurt)
            {
                bool torn = h.Value.Hit <= 0f; float t = (h.Key + 0.5f) / 10f, force = Math.Min(1f, 0.15f + (h.Value.Hit + h.Value.Torn) * 0.6f); int same = all.FindIndex(x => Math.Abs(x.T - t) < 0.12f);
                if (same >= 0) { var x = all[same]; x.Force = Math.Max(x.Force, force); all[same] = x; } else all.Add(new Hit { T = t, Force = force, At = k.At(t).Pos, Torn = torn });
            }
            all.Sort((a, b) => a.T.CompareTo(b.T));
            return all;
        }
    }
}
