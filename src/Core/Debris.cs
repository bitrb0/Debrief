using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// What is left of an aircraft that broke up, as one picture: where most of it is, and how many metres of that a camera has to show. It is not the middle
    /// of everything, because there is often nothing but sky: it is where the pieces are closest together, and one of them is always near the middle.
    /// </summary>
    public sealed class Debris
    {
        private const float Step = 0.2f, Most = 90f, Least = 20f; private const int Few = 5;
        private readonly Track track; private readonly float from; private readonly Vec3[] middle; private readonly float[] reach;
        /// <summary>From when on the picture goes from the pieces to the hull alone, because that has left them behind. NaN when it stays with them.</summary>
        public float Left { get; } = float.NaN;
        /// <summary>From when on there is a field, and not just an aircraft.</summary>
        public float From => from;

        /// <summary>Nothing when it did not break up, or when nobody recorded its pieces.</summary>
        public static Debris Of(Track k)
        {
            if (!k.IsFlyer || float.IsNaN(k.DestroyedAt) || k.Samples.Count < 2 || k.Pieces.Count(p => p.Path.Samples.Count > 1) < Few) return null;
            float first = k.Pieces.Where(p => p.Path.Samples.Count > 1).Select(p => p.Path.Start).OrderBy(t => t).ElementAt(Few - 1); float from = Math.Max(k.DestroyedAt - 0.5f, first); return from > k.LastSample + 20f ? null : new Debris(k, from);
        }

        private Debris(Track k, float from)
        {
            track = k; this.from = from; int n = (int)(Math.Max(4f, Math.Min(60f, k.Pieces.Max(p => p.Path.Samples.Count > 0 ? p.Path.LastSample : from) - from + 1f)) / Step); var raw = new Vec3[n]; var wide = new float[n]; var c = Body(from); var was = new Dictionary<Piece, Vec3>(); float full = Least, near = 14f + Math.Min(50f, k.Size) * 0.8f;
            for (int i = 0; i < n; i++)
            {
                float t = from + i * Step; var all = new List<(Vec3 At, float Weight)>(); var move = new Vec3(0, 0, 0); int moved = 0;
                foreach (var p in k.Pieces)
                {
                    if (p.Path.Samples.Count < 2 || p.Path.Start > t) continue; var s = p.StateAt(t); if (s.Burst || s.Gone) { was.Remove(p); continue; } var at = p.Path.At(Math.Min(t, p.Path.LastSample)).Pos; if (!at.IsFinite) continue; all.Add((at, 1f));
                    if (was.TryGetValue(p, out var old) && Vec3.Distance(old, c) < Most) { move += at - old; moved++; } was[p] = at;
                }
                // The hull counts like several pieces, because it is the largest and mostly on fire.
                all.Add((Body(t), Math.Max(2f, all.Count * 0.3f))); if (moved > 0) c += move * (1f / moved);
                // How crowded a place is. What is near counts fully, and what is far hardly at all.
                float Crowd(Vec3 at) { double w = 0; foreach (var (other, weight) in all) { float d = Vec3.Distance(other, at) / near; if (d < 3f) w += weight * Math.Exp(-d * d); } return (float)w; }
                // The most crowded place of all. The camera only leaves one crowd for another when that is clearly larger, or it would swing to and fro.
                float best = Crowd(c) * (i == 0 ? 1.05f : 1.4f); foreach (var (at, _) in all) if (Vec3.Distance(at, c) < 500f) { float crowd = Crowd(at); if (crowd > best) { best = crowd; c = at; } }
                // Then to the middle of that crowd, again and again until it stays there.
                for (int round = 0; round < 6; round++) { var sum = new Vec3(0, 0, 0); float w = 0f; foreach (var (at, weight) in all) { float d = Vec3.Distance(at, c) / near; if (d > 3f) continue; float g = weight * (float)Math.Exp(-d * d); sum += (at - c) * g; w += g; } if (w <= 1e-5f) { c = Body(t); break; } c += sum * (1f / w); }
                // Never at a gap between them: something is always close to the middle of the picture.
                var closest = c; float gap = float.MaxValue; foreach (var (at, _) in all) { float d = Vec3.Distance(at, c); if (d < gap) { gap = d; closest = at; } } if (gap > near * 0.3f) c += (closest - c) * (1f - near * 0.3f / gap);
                var far = all.Select(a => Vec3.Distance(a.At, c)).Where(d => d < Math.Min(Most, near * 2.2f)).OrderBy(d => d).ToList(); full = far.Count > 0 ? far[(int)((far.Count - 1) * 0.85f)] : full; raw[i] = c; wide[i] = Math.Max(Least, full + 6f);
            }
            // Pieces fall behind, and the burning hull flies on. When it is out of the crowd for good, the hull is what one wants to see, not a field of scraps far away.
            float apart = near * 2.3f; bool Falls(int i) { float t = from + i * Step; return t < k.LastSample && k.At(t).Vel.Length > 14f; }
            for (int i = 0; i + 4 < n; i++)
            {
                bool out4 = true; for (int j = i; j < i + 5 && out4; j++) out4 = Falls(j) && Vec3.Distance(raw[j], Body(from + j * Step)) > apart; if (!out4) continue;
                int leaves = Math.Max(0, i - 5); Left = from + leaves * Step; for (int j = leaves; j < n; j++) { float u = Ease((j - leaves) / 9f); raw[j] += (Body(from + j * Step) - raw[j]) * u; wide[j] += (Math.Max(Least, near) * 1.3f - wide[j]) * u; } break;
            }
            // Nobody jumps with a camera: both go softly.
            middle = new Vec3[n]; reach = new float[n]; for (int i = 0; i < n; i++) { var sum = new Vec3(0, 0, 0); float r = 0f, w = 0f; for (int j = Math.Max(0, i - 8); j <= Math.Min(n - 1, i + 8); j++) { float g = 0.5f + 0.5f * (float)Math.Cos(Math.PI * (j - i) / 9.0); sum += raw[j] * g; r += wide[j] * g; w += g; } middle[i] = sum * (1f / w); reach[i] = r / w; }
        }

        private Vec3 Body(float t) => track.At(Math.Max(track.Start, Math.Min(track.LastSample, t))).Pos;
        private static float Ease(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        private void Find(float t, out int i, out float u) { float at = Math.Max(0f, Math.Min(middle.Length - 1.001f, (t - from) / Step)); i = (int)at; u = at - i; }

        /// <summary>How far a camera has turned from the aircraft to all of its pieces, 0 to 1.</summary>
        public float Turned(float t) => Ease((t - from) / 1.4f);
        /// <summary>What to look at instead of what one would look at without the pieces.</summary>
        public Vec3 Aim(float t, Vec3 otherwise) { float turned = Turned(t); if (turned <= 0f) return otherwise; Find(t, out int i, out float u); var at = middle[i] + (middle[Math.Min(i + 1, middle.Length - 1)] - middle[i]) * u; return otherwise + (at - otherwise) * turned; }
        /// <summary>How many metres the picture has to show from its lower to its upper edge.</summary>
        public float Across(float t) { float turned = Turned(t); if (turned <= 0f) return 0f; Find(t, out int i, out float u); return (reach[i] + (reach[Math.Min(i + 1, reach.Length - 1)] - reach[i]) * u) * 1.75f * turned; }
    }
}
