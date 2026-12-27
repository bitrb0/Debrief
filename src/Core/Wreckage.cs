using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// What the game makes of an aircraft that breaks up on the ground looks odd in a replay. It counts as destroyed only seconds later, and
    /// its middle part slides on for hundreds of metres, spinning, while everything that broke off has long come to rest. For the picture the
    /// end is the moment of the crash, and the middle part slows down like the rest. The file is not changed.
    /// </summary>
    public static class Wreckage
    {
        /// <summary>The part of the pieces that has to come off within this many seconds.</summary>
        private const float Most = 0.5f, Within = 1.5f;

        /// <returns>How many aircraft it was needed for.</returns>
        public static int Settle(Recording rec)
        {
            int n = 0;
            foreach (var c in Crash.All(rec).Where(c => c.First).ToList())
            {
                var k = c.Track; if (k.Pieces.Count < 4 || Broke(k, c.T - 0.1f, c.T + Within) < Most * k.Pieces.Count) continue;
                bool late = k.DestroyedAt > c.T + 0.05f, slows = Slow(k, c.T); if (late) k.DestroyedAt = c.T;
                if (!late && !slows) continue;
                n++;
                // The blast belongs to the moment at which it hits. The game sets it off with the first part whose strength runs out.
                if (late && rec.Fires.Count > 0) rec.Fires.Add(new Burning { T = c.T, Unit = k.Index, Effect = k.Size > 22f ? "fireball_huge" : "fireball_large", Place = c.At });
            }
            if (n > 0) rec.Fires.Sort((a, b) => a.T.CompareTo(b.T));
            return n;
        }

        private static int Broke(Track k, float from, float to) => k.Pieces.Count(p => { var first = p.States.FirstOrDefault(s => s.Loose); return first.Loose && first.T >= from && first.T < to; });

        /// <summary>The usual speed of the pieces that lie or slide around at a moment. NaN when there are too few.</summary>
        private static float Usual(Track k, float from, float t)
        {
            var all = new List<float>();
            foreach (var p in k.Pieces)
                if (p.Path.Samples.Count > 1 && p.Path.Start >= from - 0.1f && p.Path.Start < from + Within && t >= p.Path.Start) all.Add(t > p.Path.LastSample ? 0f : p.Path.At(t).Vel.Length);
            if (all.Count < 4) return float.NaN; all.Sort(); return all[all.Count / 2];
        }

        /// <summary>Lets the main body take the same way, only slower and slower.</summary>
        private static bool Slow(Track k, float hit)
        {
            float last = k.LastSample, from = hit + 0.5f; if (last < from + 2f) return false;
            // Something that is thrown into the air or over a cliff falls as fast as ever.
            for (float t = from; t < last; t += 0.1f) if (Math.Abs(k.At(t).Vel.Y) > 12f) return false;
            float check = Math.Min(last - 0.2f, hit + 4f), usual = Usual(k, hit, check); if (float.IsNaN(usual) || k.At(check).Vel.Length < usual * 1.4f + 5f) return false;
            var made = new List<Sample>(); float now = from, pace = 1f; const float Step = 0.05f;
            for (float t = from; t <= last && pace > 0.004f; t += Step)
            {
                var p = k.At(now); made.Add(new Sample { T = t, Pos = p.Pos, Rot = p.Rot, Flags = p.Flags });
                float own = Math.Max(1f, p.Vel.Length), like = Usual(k, hit, t), want = float.IsNaN(like) ? 1f : Math.Min(1f, like * 1.15f / own);
                pace = Math.Min(pace, pace + (want - pace) * Step / 0.4f); now += Step * pace;
            }
            k.Samples.RemoveAll(s => s.T >= from); k.Samples.AddRange(made);
            return true;
        }
    }
}
