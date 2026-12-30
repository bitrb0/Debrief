using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// Machinery that follows a wished value no faster than it can: an air brake, a wing that swings back. It moves in steps that lie at fixed moments of
    /// the recording, with the rest of the way worked out for the exact moment, so that it goes on a little in every single picture. Steps
    /// that moved along with the picture made it stand still in between and jump.
    /// </summary>
    public sealed class Servo
    {
        private const float Step = 1f / 30f; private const int Chunk = 60, Longest = 9000;
        private readonly List<float> done = new List<float>(); private int first; private float rate = -1f;

        /// <param name="rate">How much it can change in a second. 0: at once.</param>
        /// <param name="back">The same for the way back to nothing, where that is slower or faster.</param>
        /// <param name="most">Its whole range, which says how far back one has to look.</param>
        public float At(float t, float rate, float most, Func<float, float> wish, float back = 0f)
        {
            if (rate <= 0f) return wish(t); if (back <= 0f) back = rate;
            int n = (int)Math.Floor(t / Step);
            if (this.rate != rate || done.Count == 0 || n < first || n > first + done.Count + 300)
            {
                // Begun long enough before that it has arrived by then, and some way further back, because time may run backwards.
                this.rate = rate; done.Clear(); int warm = (int)(Math.Min(12f, most / Math.Min(rate, back) + 0.3f) / Step), from = n - Chunk - warm; float now = wish(from * Step);
                for (int i = from + 1; i <= n - Chunk; i++) now = Towards(now, wish(i * Step), rate * Step, back * Step);
                first = n - Chunk; done.Add(now);
            }
            while (first + done.Count <= n) done.Add(Towards(done[done.Count - 1], wish((first + done.Count) * Step), rate * Step, back * Step));
            float value = Towards(done[n - first], wish(t), rate * (t - n * Step), back * (t - n * Step));
            if (done.Count > Longest) { done.RemoveRange(0, Longest / 2); first += Longest / 2; }
            return value;
        }

        private static float Towards(float from, float to, float up, float down) => to >= from ? Math.Min(to, from + up) : Math.Max(to, from - down);
    }

    /// <summary>Wings that are folded when an aircraft appears, and open once. They never fold again.</summary>
    public static class Unfolding
    {
        // Faster than any ship that carries it, and slower than anything can fly.
        private const float Still = 40f;
        /// <param name="rate">Which part of the whole way it opens in a second.</param>
        /// <returns>0 folded, 1 open.</returns>
        public static float At(Track k, float t, float rate)
        {
            // One that is already in the air when the recording begins has opened them long ago.
            if (rate <= 0f || k.Samples.Count == 0 || k.At(k.Start + 0.05f).Vel.Length > Still) return 1f;
            return Math.Max(0f, Math.Min(1f, (t - k.Start) * rate));
        }
    }

    /// <summary>One for each unit, where several look-alikes share the same description of their parts.</summary>
    public sealed class Servos
    {
        private readonly Dictionary<Track, Servo> all = new Dictionary<Track, Servo>();
        public Servo this[Track k] { get { if (!all.TryGetValue(k, out var s)) all[k] = s = new Servo(); return s; } }
    }
}
