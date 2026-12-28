using System;
using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The life story of every puff of smoke in one of the game's effects. Unity can only play smoke forwards. So a mushroom cloud is
    /// played through once out of sight, quickly, and what every puff did is written down. After that any moment can be shown at once,
    /// in any order: that is how a cloud of minutes runs backwards as smoothly as forwards.
    /// </summary>
    internal sealed class Bake
    {
        private sealed class Puff { public ParticleSystem.Particle Like; public float Born, Life; public int First; public readonly List<Vector3> At = new List<Vector3>(24); public readonly List<float> Turn = new List<float>(24); }

        private readonly List<Puff> all = new List<Puff>();
        private Dictionary<uint, Puff> alive = new Dictionary<uint, Puff>(), next = new Dictionary<uint, Puff>();
        private readonly List<float> times = new List<float>();
        private ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[256];
        private float longest;
        public int Count => all.Count;

        /// <summary>Writes down where every puff is at this moment.</summary>
        public void Note(float t, ParticleSystem from)
        {
            int count = from.particleCount; if (buffer.Length < count) buffer = new ParticleSystem.Particle[count * 2];
            count = from.GetParticles(buffer); times.Add(t); next.Clear();
            for (int i = 0; i < count; i++)
            {
                ref var p = ref buffer[i]; uint who = p.randomSeed;
                if (!alive.TryGetValue(who, out var puff)) { all.Add(puff = new Puff { Like = p, Life = p.startLifetime, Born = t - (p.startLifetime - p.remainingLifetime), First = times.Count - 1 }); longest = Mathf.Max(longest, puff.Life); }
                puff.At.Add(p.position); puff.Turn.Add(p.rotation); next[who] = puff;
            }
            (alive, next) = (next, alive);
        }

        private float Time(int i) => times[Mathf.Clamp(i, 0, times.Count - 1)];

        /// <summary>Shows the smoke as it was at time t.</summary>
        public void Show(float t, ParticleSystem on)
        {
            int n = 0, k = times.BinarySearch(t); if (k < 0) k = ~k - 1; k = Mathf.Max(0, k);
            foreach (var p in all)
            {
                float age = t - p.Born; if (age < 0f || age >= p.Life) continue;
                if (n == buffer.Length) Array.Resize(ref buffer, n * 2);
                int j = k - p.First, last = p.At.Count - 1; Vector3 at; float turn;
                if (last == 0) { at = p.At[0] + p.Like.velocity * Mathf.Clamp(t - Time(p.First), -0.5f, 0.5f); turn = p.Turn[0]; }
                else
                {
                    // Before the first and after the last note it goes on as it went there.
                    j = Mathf.Clamp(j, 0, last - 1); float a = Time(p.First + j), h = Mathf.Max(1e-4f, Time(p.First + j + 1) - a), u = (t - a) / h; Vector3 from = p.At[j], to = p.At[j + 1];
                    turn = Mathf.LerpUnclamped(p.Turn[j], p.Turn[j + 1], u);
                    if (u < 0f || u > 1f) at = Vector3.LerpUnclamped(from, to, Mathf.Clamp(u, -2f, 3f));
                    else
                    {
                        Vector3 va = j > 0 ? (to - p.At[j - 1]) / (Time(p.First + j + 1) - Time(p.First + j - 1)) : (to - from) / h, vb = j + 2 <= last ? (p.At[j + 2] - from) / (Time(p.First + j + 2) - a) : (to - from) / h;
                        float u2 = u * u, u3 = u2 * u; at = from * (2 * u3 - 3 * u2 + 1) + va * ((u3 - 2 * u2 + u) * h) + to * (3 * u2 - 2 * u3) + vb * ((u3 - u2) * h);
                    }
                }
                var shown = p.Like; shown.position = at; shown.rotation = turn; shown.remainingLifetime = p.Life - age; buffer[n++] = shown;
            }
            on.SetParticles(buffer, n); on.Simulate(0f, false, false, false);
        }

        /// <summary>How long to wait until the next note: the first seconds matter most.</summary>
        public static float Step(float t) => t < 4f ? 0.1f : t < 20f ? 0.25f : 0.5f;
    }
}
