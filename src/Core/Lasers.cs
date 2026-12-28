using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>The laser weapons of a recording: when each of them was on, how strong, and where its beam ended.</summary>
    public sealed class Lasers
    {
        /// <summary>One time that a laser was on.</summary>
        public sealed class Burst { public float From, To; public readonly List<Beam> Steps = new List<Beam>(); }
        private readonly Dictionary<(int, int), List<Burst>> all = new Dictionary<(int, int), List<Burst>>();
        private readonly Recording rec; private const float Longest = 0.6f;   // without news for so long, it was off

        public Lasers(Recording rec)
        {
            this.rec = rec;
            foreach (var b in rec.Beams)
            {
                if (!all.TryGetValue((b.Unit, b.Number), out var list)) all[(b.Unit, b.Number)] = list = new List<Burst>();
                var last = list.Count > 0 ? list[list.Count - 1] : null; bool goes = last != null && last.Steps[last.Steps.Count - 1].Power > 0f && b.T - last.To <= Longest;
                if (b.Power > 0f) { if (!goes) list.Add(last = new Burst { From = b.T }); last.Steps.Add(b); last.To = b.T; }
                else if (goes) { last.To = b.T; var end = last.Steps[last.Steps.Count - 1]; end.T = b.T; end.Power = 0f; last.Steps.Add(end); }
            }
        }

        public bool Has(Track k) => all.Keys.Any(n => n.Item1 == k.Index);
        public List<Burst> Of(Track k, int number) => all.TryGetValue((k.Index, number), out var list) ? list : null;
        /// <summary>All lasers of a unit together.</summary>
        public IEnumerable<Burst> Of(Track k) => all.Where(n => n.Key.Item1 == k.Index).SelectMany(n => n.Value);

        /// <summary>Whether it is on, how strong, and where its beam ends on the map.</summary>
        public bool At(Track k, int number, float t, out float power, out Vec3 end, out bool hits, out Burst burst)
        {
            power = 0f; end = default; hits = false; burst = null; var list = Of(k, number); if (list == null) return false;
            foreach (var b in list)
            {
                if (t < b.From) break; if (t >= b.To) continue;
                int i = b.Steps.Count - 1; while (i > 0 && b.Steps[i].T > t) i--; var a = b.Steps[i]; var next = b.Steps[Math.Min(i + 1, b.Steps.Count - 1)]; float share = next.T > a.T ? Math.Min(1f, (t - a.T) / (next.T - a.T)) : 0f;
                // The last step only says that it went off, so the beam does not fade towards it.
                power = next.Power > 0f ? a.Power + (next.Power - a.Power) * share : a.Power; hits = a.Hits; var at = next.Target == a.Target ? a.End + (next.End - a.End) * share : a.End;
                if (a.Target >= 0 && a.Target < rec.Tracks.Count && rec.Tracks[a.Target].Samples.Count > 0) { var p = rec.Tracks[a.Target].At(t); at = p.Pos + p.Rot.Rotate(at); }
                end = at; burst = b; return power > 0.01f;
            }
            return false;
        }
    }
}
