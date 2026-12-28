using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// Aircraft of one side that go the same way together, close to each other. The director shows them as one: the picture is made
    /// around all of them, and not only around the one it follows.
    /// </summary>
    public sealed class Formation
    {
        /// <summary>How far apart they may be, in metres, how different their speeds, in m/s, and how many are shown at most.</summary>
        private const float Close = 320f, Alike = 22f;
        private const int Most = 6;
        public readonly Track Lead; public readonly List<Track> Members;
        /// <summary>
        /// Whether a picture that holds all of them still shows more than dots. A small aircraft beside a big one, or two that are far apart, need so
        /// much room that the one it is about would be lost in it. Decided once for a whole shot, so that the picture never jumps.
        /// </summary>
        public readonly bool Tight;
        private const float Widest = 4f;
        private Formation(Track lead, List<Track> members, float[] times) { Lead = lead; Members = members; Tight = times.All(t => Radius(t) <= Widest * Math.Max(8f, lead.Size)); }

        /// <summary>Who flies with this aircraft during the whole of a shot. Nothing when it is alone.</summary>
        public static Formation Of(Recording rec, Track k, float from, float to)
        {
            if (k == null || !k.IsFlyer || k.Side == "" || !(to > from)) return null;
            var found = new List<(float Far, Track Other)>(); var times = new[] { from + 0.05f, from + (to - from) * 0.33f, from + (to - from) * 0.67f, to - 0.05f };
            foreach (var t in times) if (!Flies(k, t)) return null;
            foreach (var o in rec.Tracks)
            {
                if (o == k || !o.IsFlyer || o.Side != k.Side || o.Samples.Count < 2) continue;
                float far = 0f; bool with = true;
                foreach (float t in times)
                {
                    if (!Flies(o, t)) { with = false; break; }
                    var a = k.At(t); var b = o.At(t); float speed = a.Vel.Length; far = Math.Max(far, Vec3.Distance(a.Pos, b.Pos));
                    // In a turn the one on the outside is a little faster and already points somewhere else.
                    if (far > Close || (a.Vel - b.Vel).Length > Alike + speed * 0.08f || speed > 15f && Vec3.Dot(a.Vel.Normalized, b.Vel.Normalized) < 0.94f) { with = false; break; }
                }
                if (with) found.Add((far, o));
            }
            if (found.Count == 0) return null;
            var all = new List<Track> { k }; all.AddRange(found.OrderBy(f => f.Far).Take(Most - 1).Select(f => f.Other)); return new Formation(k, all, times);
        }

        // Two that are parked or roll beside each other are no formation, only neighbors.
        private static bool Flies(Track k, float t) => k.Samples.Count > 1 && t >= k.Start && t <= k.LastSample && k.AliveAt(t) && k.At(t).Vel.Length > 25f;

        /// <summary>The middle of all of them.</summary>
        public Vec3 Centre(float t) { var sum = new Vec3(0, 0, 0); foreach (var m in Members) sum += Place(m, t); return sum * (1f / Members.Count); }

        /// <summary>From the middle to the furthest wing tip, in metres.</summary>
        public float Radius(float t) { var c = Centre(t); float most = 0f; foreach (var m in Members) most = Math.Max(most, Vec3.Distance(Place(m, t), c) + m.Size * 0.5f); return most; }

        /// <summary>The one next to the leader.</summary>
        public Track Second => Members[1];
        private static Vec3 Place(Track k, float t) => k.At(Math.Max(k.Start, Math.Min(k.LastSample, t))).Pos;
    }
}
