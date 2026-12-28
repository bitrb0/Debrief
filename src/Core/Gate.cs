using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// The door of a hangar, or the lift of a carrier. No recording says how far one was open, but the game opens it for one reason only:
    /// somebody appears inside. So everything follows from who appeared where, and when they had left, and a moment always looks the same.
    /// </summary>
    public sealed class Gate
    {
        /// <summary>One time that it was needed: when it began to open, and when it began to close again.</summary>
        public struct Visit { public float Opens, Closes; }
        public readonly List<Visit> Visits = new List<Visit>();
        private readonly float[] opening; private const float Step = 0.05f;

        /// <summary>How long the whole way takes, in seconds.</summary>
        public float Seconds => (opening.Length - 1) * Step;

        /// <param name="speed">The number the game gives this door.</param>
        public Gate(float speed)
        {
            // The movement of the game itself: slow at both ends, and never faster than its motor.
            var way = new List<float> { 0f }; speed = speed > 0.01f ? speed : 0.25f; float at = 0f, going = 0f, soft = 0.5f / speed, most = 0.2f / speed;
            for (float t = 0f; t < 120f && at < 1f; t += 0.02f)
            {
                float omega = 2f / soft, x = omega * 0.02f, decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x), off = Math.Max(-most * soft, Math.Min(most * soft, at - 1.05f)), goal = at - off, push = (going + omega * off) * 0.02f;
                going = (going - omega * push) * decay; at = goal + (off + push) * decay; if (t + 0.02f >= way.Count * Step) way.Add(Math.Min(1f, at));
            }
            way.Add(1f); opening = way.ToArray();
        }

        private float Way(float seconds) { if (seconds <= 0f) return 0f; float i = seconds / Step; int n = (int)i; return n + 1 >= opening.Length ? 1f : opening[n] + (opening[n + 1] - opening[n]) * (i - n); }

        /// <summary>How far it is open, 0 to 1.</summary>
        public float At(float t)
        {
            float most = 0f; foreach (var v in Visits) most = Math.Max(most, Math.Min(Way(t - v.Opens), 1f - Way(t - v.Closes)));
            return most;
        }

        /// <summary>Looks for everybody who appeared at this place.</summary>
        /// <param name="place">Where the hangar puts a new aircraft at a moment, on the map. A ship takes it along.</param>
        /// <param name="room">How far one has to go before it closes.</param>
        /// <param name="lift">Whether it first opens and only then lets somebody appear, as the lifts of the carriers do.</param>
        public void Watch(IEnumerable<Track> all, Func<float, Vec3> place, float room, bool lift)
        {
            foreach (var k in all)
            {
                if (!k.IsFlyer || k.Samples.Count == 0) continue; float from = k.Start; var at = k.Samples[0].Pos - place(from);
                if (Math.Sqrt(at.X * at.X + at.Z * at.Z) > Math.Max(6f, k.Size * 0.45f) || Math.Abs(at.Y) > 8f) continue;
                // Whoever was there when the recording began, came before it did.
                bool early = from < 0.6f; float opens = early ? from - 1000f : lift ? from - Seconds : from;
                if (lift) { Visits.Add(new Visit { Opens = opens, Closes = from }); continue; }
                float away = Math.Max(room, k.Size), leaves = float.PositiveInfinity, end = Math.Max(k.LastSample, float.IsNaN(k.RemovedAt) ? k.LastSample : k.RemovedAt);
                for (float t = Math.Max(from + 1f, early ? from : opens + Seconds); t <= k.LastSample; t += 0.25f) if (Vec3.Distance(k.At(t).Pos, place(t)) > away) { leaves = t; break; }
                if (float.IsPositiveInfinity(leaves) && !float.IsNaN(k.RemovedAt)) leaves = end;
                Visits.Add(new Visit { Opens = opens, Closes = leaves });
            }
        }
    }
}
