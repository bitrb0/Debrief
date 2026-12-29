using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// What aircraft do to smoke they fly through. Behind an aircraft the air is blown back, pressed down, and rolls up behind both wing tips. This
    /// says how far that has carried a puff, from the time alone.
    /// </summary>
    public sealed class Stir
    {
        private struct Leg { public Track Who; public float From, To, Half; public Vec3 A, B; }
        private const float Cell = 160f, Step = 0.4f, Reach = 26f;
        private readonly Dictionary<(int, int), List<Leg>> legs = new Dictionary<(int, int), List<Leg>>();
        private static int In(float x) => (int)Math.Floor(x / Cell);
        public int Count { get; private set; }

        /// <param name="half">Half the span of an aircraft in metres.</param>
        public Stir(Recording rec, float from, float to, Func<Track, float> half)
        {
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Aircraft) continue; float end = Math.Min(to, Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? float.MaxValue : k.DestroyedAt)), t = Math.Max(from, k.Start); if (end <= t) continue; float h = Math.Max(3f, Math.Min(25f, half(k))); var a = k.At(t).Pos;
                for (; t < end; t += Step)
                {
                    float next = Math.Min(end, t + Step); var b = k.At(next).Pos; float far = Vec3.Distance(a, b); if (next - t < 0.05f) break;
                    // Parked and taxiing aircraft leave the air as it is.
                    if (far > 30f * (next - t) && far < 900f * (next - t))
                    {
                        var leg = new Leg { Who = k, From = t, To = next, A = a, B = b, Half = h }; float r = Reach + h; Count++;
                        for (int x = In(Math.Min(a.X, b.X) - r); x <= In(Math.Max(a.X, b.X) + r); x++) for (int z = In(Math.Min(a.Z, b.Z) - r); z <= In(Math.Max(a.Z, b.Z) + r); z++) { if (!legs.TryGetValue((x, z), out var l)) legs[(x, z)] = l = new List<Leg>(); l.Add(leg); }
                    }
                    a = b;
                }
            }
            foreach (var l in legs.Values) l.Sort((a, b) => a.From.CompareTo(b.From));
        }

        private static float Gone(float since, float slow) => 1f - (float)Math.Exp(-since / slow);

        /// <summary>How far a puff has been carried since it left.</summary>
        /// <param name="left">When it left. What happened up to a moment after that was the aircraft it came from.</param>
        /// <param name="mixed">0 to 1: how much of it has been torn apart.</param>
        public Vec3 Moved(Vec3 pos, float left, float t, out float mixed)
        {
            var sum = new Vec3(0, 0, 0); mixed = 0f; if (!legs.TryGetValue((In(pos.X), In(pos.Z)), out var all)) return sum; float since = left + 0.6f;
            int low = 0, high = all.Count; while (low < high) { int mid = (low + high) / 2; if (all[mid].From + Step < since) low = mid + 1; else high = mid; }
            for (int i = low; i < all.Count && all[i].From < t; i++) if (Passes(all[i], pos, out float when, out float side, out float over, out var ahead, out var right, out var up) && when > since && when < t) sum += Swirl(side, over, all[i].Half, t - when, ahead, right, up, ref mixed);
            mixed = Math.Min(1f, mixed); return sum;
        }

        /// <summary>For smoke that is played on step by step: how far the air carries it in one step.</summary>
        public Vec3 Pushed(Vec3 pos, float t, float step)
        {
            var sum = new Vec3(0, 0, 0); if (!legs.TryGetValue((In(pos.X), In(pos.Z)), out var all)) return sum; float none = 0f;
            int low = 0, high = all.Count; while (low < high) { int mid = (low + high) / 2; if (all[mid].From < t - 8f) low = mid + 1; else high = mid; }
            for (int i = low; i < all.Count && all[i].From < t; i++) if (Passes(all[i], pos, out float when, out float side, out float over, out var ahead, out var right, out var up) && when < t) sum += Swirl(side, over, all[i].Half, t - when, ahead, right, up, ref none) - Swirl(side, over, all[i].Half, Math.Max(0f, t - step - when), ahead, right, up, ref none);
            return sum;
        }

        /// <summary>Whether an aircraft has been here in the last seconds, so that most smoke need not be looked at.</summary>
        public bool Near(Vec3 pos, float wide, float t)
        {
            for (int x = In(pos.X - wide); x <= In(pos.X + wide); x++) for (int z = In(pos.Z - wide); z <= In(pos.Z + wide); z++) if (legs.TryGetValue((x, z), out var all)) foreach (var l in all) { if (l.From > t) break; if (l.From > t - 8f && Vec3.Distance(l.A, pos) < wide + Reach + l.Half + Vec3.Distance(l.A, l.B)) return true; }
            return false;
        }

        private static bool Passes(Leg l, Vec3 pos, out float when, out float side, out float over, out Vec3 ahead, out Vec3 right, out Vec3 up)
        {
            when = side = over = 0f; right = up = default; var way = l.B - l.A; float far = way.Length; ahead = way * (1f / Math.Max(0.01f, far)); float along = Vec3.Dot(pos - l.A, ahead); if (along < 0f || along >= far) return false;
            var off = pos - l.A - ahead * along; if (off.Length > Reach + l.Half) return false; when = l.From + (l.To - l.From) * along / far; var rot = l.Who.At(when).Rot; up = rot.Rotate(new Vec3(0, 1, 0)); up = (up - ahead * Vec3.Dot(up, ahead)).Normalized; right = Vec3.Cross(up, ahead); side = Vec3.Dot(off, right); over = Vec3.Dot(off, up); return true;
        }

        private static Vec3 Swirl(float side, float over, float half, float since, Vec3 ahead, Vec3 right, Vec3 up, ref float mixed)
        {
            float w = (float)Math.Exp(-(side * side / (1.7f * half * half) + over * over / (0.9f * half * half))), big = Math.Min(2.2f, half / 6f);
            // Back and down between the wings.
            var move = ahead * (-11f * big * w * Gone(since, 0.6f)) + up * (-12f * big * w * Gone(since, 2.2f));
            // It tears a hole: whatever is right in the way is thrown aside.
            float hole = 0.9f * (float)Math.Exp(-(side * side + over * over) / (1.3f * half * half)) * Gone(since, 0.18f); move += right * (side * hole) + up * (over * hole);
            // And around behind the tips: down on the inside, up on the outside.
            float which = side < 0f ? -1f : 1f, x = side - which * 0.8f * half, near = x * x + over * over, share = (float)Math.Exp(-near / (2.6f * half * half)) * Damp.Rise(0f, 0.35f * half, Math.Abs(side));
            double angle = which * share * Math.Min(14f, 85f * big / (near + 3f)) * Gone(since, 2.6f); float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            move += right * (x * c - over * s - x) + up * (x * s + over * c - over); mixed += w * Gone(since, 1.2f); return move;
        }
    }
}
