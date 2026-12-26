using System;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// One of the game's own particle effects (smoke, vapor, flame, heat shimmer), drawn for an exact moment. Each puff is worked
    /// out from when it left the aircraft, so the same moment always looks the same, also in slow motion and backwards.
    /// </summary>
    internal sealed class Plume
    {
        /// <summary>One puff as it leaves: how solid it is, and its size, speed and lifetime (NaN means what the game's effect says). Shorten divides the lifetime when above 1.</summary>
        internal struct Puff { public float Alpha, Size, Speed, Life, Shorten; public static Puff Of(float alpha) => new Puff { Alpha = alpha, Size = float.NaN, Speed = float.NaN, Life = float.NaN }; }
        private struct Left { public int Number; public Vector3 Pos, Out, Vel; public Puff Puff; }

        /// <summary>
        /// The effect's own range for a number, copied out once. Unity's curves and gradients point straight into the memory of the
        /// effect they came from, so using them after that effect is gone crashes the whole game.
        /// </summary>
        private readonly struct Span
        {
            private readonly float low, high;
            public Span(ParticleSystem.MinMaxCurve c) { low = c.Evaluate(0, 0); high = c.Evaluate(0, 1); }
            public float At(float chance) => low + (high - low) * chance;
            public float Most => Mathf.Max(low, high);
        }

        private readonly ParticleSystem system;
        private readonly Func<float, Core.Pose> path;
        private readonly float from, until; private readonly int salt;
        private readonly Vector3 push, pull;   // steady movement and acceleration of rising smoke
        private readonly Func<float, float, Puff> emit;   // time, chance 0..1
        private readonly Vector3 offset, direction;
        private readonly bool attached, carried;
        private readonly float rate, longest;
        private readonly Left[] puffs;
        private readonly ParticleSystem.Particle[] shown;
        private readonly Span life, size, speed, turn;
        private readonly Color[] colors = new Color[17];
        private readonly float spread;
        private bool visible = true;

        public Plume(ParticleSystem source, Transform nozzle, Transform body, Transform air, Track track, float rate, bool attached, bool carried, Func<float, float, Puff> emit)
            : this(source, nozzle, body, air, track.At, track.Start, Mathf.Min(track.LastSample, track.End), track.Index, rate, attached, carried, false, emit) { }

        /// <param name="source">The effect on the look-alike. It is moved out of it, so that smoke outlives the aircraft.</param>
        /// <param name="attached">True for flames that stay with the aircraft, false for smoke that stays behind in the air.</param>
        /// <param name="carried">Smoke that leaves with the speed of the missile and is then slowed by the air.</param>
        public Plume(ParticleSystem source, Transform nozzle, Transform body, Transform air, Func<float, Core.Pose> path, float from, float until, int salt, float rate, bool attached, bool carried, bool rises, Func<float, float, Puff> emit)
        {
            this.path = path; this.from = from; this.until = until; this.salt = salt; this.emit = emit; this.attached = attached; this.carried = carried;
            offset = body.InverseTransformPoint(nozzle.position); direction = body.InverseTransformDirection(source.transform.forward);
            source.transform.SetParent(air, true);
            system = source;
            var main = system.main;
            life = new Span(main.startLifetime); size = new Span(main.startSize); speed = new Span(main.startSpeed); turn = new Span(main.startRotation);
            var tint = main.startColor;
            for (int i = 0; i < colors.Length; i++) colors[i] = tint.Evaluate(0, i / (colors.Length - 1f));
            longest = Mathf.Clamp(life.Most, 0.05f, 40f);
            this.rate = Mathf.Clamp(rate, 0.5f, Mathf.Min(200f, 1500f / longest));
            puffs = new Left[Mathf.CeilToInt(this.rate * longest) + 2];
            for (int i = 0; i < puffs.Length; i++) puffs[i].Number = int.MinValue;
            shown = new ParticleSystem.Particle[puffs.Length];
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = puffs.Length; main.playOnAwake = false;
            var emission = system.emission; emission.enabled = false;
            if (rises)
            {
                var v = system.velocityOverLifetime; var a = system.forceOverLifetime;
                if (v.enabled) push = new Vector3(v.x.Evaluate(0.3f, 0.5f), v.y.Evaluate(0.3f, 0.5f), v.z.Evaluate(0.3f, 0.5f));
                if (a.enabled) pull = new Vector3(a.x.Evaluate(0.3f, 0.5f), a.y.Evaluate(0.3f, 0.5f), a.z.Evaluate(0.3f, 0.5f));
                pull += Vector3.down * 9.81f * main.gravityModifier.Evaluate(0, 0.5f);
                spread = 0.35f;
            }
            var collision = system.collision; collision.enabled = false;
            system.GetComponent<ParticleSystemRenderer>().enabled = true;
            system.gameObject.SetActive(true);
            system.Play(false); system.Pause(false);
        }

        public bool Uses(GameObject g) => system != null && system.gameObject == g;

        public void Hide()
        {
            if (!visible || system == null) return;
            visible = false; system.gameObject.SetActive(false);
        }

        public void Show(float t, Vector3 origin)
        {
            if (system == null) return;
            float end = until;
            if (t < from || t > end + longest) { Hide(); return; }
            if (!visible) { visible = true; system.gameObject.SetActive(true); }
            int newest = Mathf.FloorToInt(t * rate), oldest = Mathf.Max(0, Mathf.FloorToInt((t - longest) * rate) + 1), n = 0;
            Core.Pose now = attached ? path(t) : default;
            for (int k = oldest; k <= newest && n < shown.Length; k++)
            {
                float left = k / rate, age = t - left;
                if (left < from || left > end) continue;
                uint seed = (uint)k * 2654435761u + (uint)salt * 40503u; seed ^= seed >> 15; seed *= 2246822519u; seed ^= seed >> 13;
                float chance = (seed & 0xFFFF) / 65535f, chance2 = (seed >> 16) / 65535f;
                ref var puff = ref puffs[k % puffs.Length];
                if (puff.Number != k)
                {
                    puff.Number = k; puff.Puff = emit(left, chance);
                    if (puff.Puff.Alpha > 0.004f && !attached)
                    {
                        var p = path(left); var rot = U.Q(p.Rot);
                        puff.Pos = U.V(p.Pos) + rot * offset; puff.Out = rot * direction; puff.Vel = U.V(p.Vel);
                    }
                }
                if (puff.Puff.Alpha <= 0.004f) continue;
                float lives = float.IsNaN(puff.Puff.Life) ? life.At(chance) : puff.Puff.Life;
                if (puff.Puff.Shorten > 1f) lives /= puff.Puff.Shorten;
                if (age >= lives) continue;
                float fast = float.IsNaN(puff.Puff.Speed) ? speed.At(chance2) : puff.Puff.Speed;
                Vector3 pos, vel;
                if (attached) { var rot = U.Q(now.Rot); vel = rot * direction * fast; pos = U.V(now.Pos) + rot * offset + vel * age; }
                else if (carried)
                {
                    // Smoke leaves in all directions and the air stops it within a fraction of a second.
                    var spread = new Vector3((seed >> 3 & 255) / 127.5f - 1f, (seed >> 11 & 255) / 127.5f - 1f, (seed >> 19 & 255) / 127.5f - 1f) * fast;
                    const float stop = 0.15f; vel = spread; pos = puff.Pos + (puff.Vel + spread) * (stop * (1f - Mathf.Exp(-age / stop)));
                }
                else
                {
                    vel = puff.Out * fast;
                    if (spread > 0) vel += new Vector3((seed >> 3 & 255) / 127.5f - 1f, (seed >> 11 & 255) / 127.5f - 1f, (seed >> 19 & 255) / 127.5f - 1f) * (fast * spread);
                    // Smoke stops speeding up after a while: the air holds it back.
                    float early = Mathf.Min(age, 2.5f);
                    pos = puff.Pos + (vel + push) * age + pull * (early * (age - early * 0.5f));
                }
                float shade = chance2 * (colors.Length - 1); int hue = Mathf.Min((int)shade, colors.Length - 2);
                Color c = Color.Lerp(colors[hue], colors[hue + 1], shade - hue); c.a *= Mathf.Clamp01(puff.Puff.Alpha);
                shown[n++] = new ParticleSystem.Particle
                {
                    position = pos + origin, velocity = vel, startLifetime = lives, remainingLifetime = lives - age, startColor = c, randomSeed = seed | 1u,
                    startSize = float.IsNaN(puff.Puff.Size) ? size.At(chance) : puff.Puff.Size, rotation = turn.At(chance2) * Mathf.Rad2Deg
                };
            }
            system.SetParticles(shown, n);
            system.Simulate(0f, false, false, false);   // makes Unity work out where the new particles are, without moving them
        }
    }
}
