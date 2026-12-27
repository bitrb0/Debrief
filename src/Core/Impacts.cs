using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>When something hit a unit: rounds that ended on it, and moments at which pieces of it were damaged.</summary>
    public static class Impacts
    {
        public struct Hit { public float T; /// <summary>0 for a bullet, 1 for something that tears off a wing.</summary>
            public float Force; public Vec3 At; }

        public static List<Hit> On(Recording rec, Track k)
        {
            var all = new List<Hit>(); if (k == null || k.Samples.Count == 0) return all;
            float last = Math.Min(k.End, k.LastSample), near = k.Size * 0.6f + 4f;
            foreach (var r in rec.Tracers)
            {
                float t = r.Start + r.Seconds; if (r.Shooter == k.Index || t < k.Start || t > last) continue;
                var to = r.To - k.At(t).Pos; if (Math.Abs(to.X) > near || Math.Abs(to.Y) > near || Math.Abs(to.Z) > near || to.Length > near) continue;
                all.Add(new Hit { T = t, Force = Math.Min(0.6f, 0.1f + r.Size * 0.12f), At = r.To });
            }
            // Not every round glows, and fragments never do. What they did to the aircraft was recorded all the same.
            var hurt = new SortedDictionary<int, float>();
            foreach (var p in k.Pieces)
            {
                float was = 100f;
                foreach (var s in p.States)
                {
                    float lost = Math.Max(0f, was - Math.Max(0f, s.Health)) / 100f + (s.Loose ? 0.4f : 0f); was = Math.Max(0f, s.Health);
                    // After the end it is the ground that does the damage, and that has a sound of its own.
                    if (lost < 0.01f || s.T > last || s.T > k.DestroyedAt + 0.2f) continue;
                    int at = (int)(s.T * 10f); hurt.TryGetValue(at, out float sum); hurt[at] = sum + lost;
                }
            }
            foreach (var h in hurt)
            {
                float t = (h.Key + 0.5f) / 10f, force = Math.Min(1f, 0.15f + h.Value * 0.6f); int same = all.FindIndex(x => Math.Abs(x.T - t) < 0.12f);
                if (same >= 0) { var x = all[same]; x.Force = Math.Max(x.Force, force); all[same] = x; } else all.Add(new Hit { T = t, Force = force, At = k.At(t).Pos });
            }
            all.Sort((a, b) => a.T.CompareTo(b.T));
            return all;
        }
    }
}
