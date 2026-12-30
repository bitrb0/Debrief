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
        /// <summary>One puff as it leaves: how solid it is, and its size, speed and lifetime (NaN means what the game's effect says).</summary>
        internal struct Puff { public float Alpha, Size, Speed, Life; public static Puff Of(float alpha) => new Puff { Alpha = alpha, Size = float.NaN, Speed = float.NaN, Life = float.NaN }; }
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
        private readonly Func<float, float, Puff> emit;   // time, chance 0..1
        private readonly Vector3 offset, direction;
        /// <summary>For smoke from a part that moves on the aircraft, like the tip of a wing that swings back: where that is at any moment, seen from the middle of the aircraft.</summary>
        public Func<float, Vector3> Reach { private get; set; }
        private Vector3 Off(float when) => Reach != null ? Reach(when) : offset;
        private readonly bool attached, carried, swept;
        private readonly bool spun; private readonly Quaternion facing, shape; private readonly float cone;
        private readonly float rate, longest;
        private readonly Left[] puffs;
        private readonly ParticleSystem.Particle[] shown;
        private readonly Span life, size, speed, turn;
        private readonly Color[] colors = new Color[17];
        private bool visible = true; private readonly int layer;
        /// <summary>
        /// Hot air bends a picture of what is behind it, and the game takes that picture before it draws the clouds: in front of a cloud it
        /// would show clear sky. So this is drawn before the clouds as well, and they cover it as they should.
        /// </summary>
        public bool Shimmers { private get; set; }
        /// <summary>Only the skin of the cone and not its inside, like the vapor around an aircraft near the speed of sound.</summary>
        public bool Hollow { set => hollow = value; }
        private bool hollow; private readonly bool isSmoke;
        public Filming.Veil Veil;
        /// <summary>
        /// When each puff leaves, for smoke that comes by the metre. The game draws such a trail as one long ribbon from puff to puff, each a little
        /// fainter or wider than the last. With the puffs only a few metres apart, those differences turn into stripes across the trail.
        /// </summary>
        private readonly float[] leaves;

        /// <param name="source">The effect on the look-alike. It is moved out of it, so that smoke outlives the aircraft.</param>
        /// <param name="attached">True for flames that stay with the aircraft, false for smoke that stays behind in the air.</param>
        /// <param name="carried">Smoke that leaves with the speed of the missile and is then slowed by the air.</param>
        public Plume(ParticleSystem source, Transform nozzle, Transform body, Transform air, Track track, float rate, bool attached, bool carried, Func<float, float, Puff> emit, bool swept = false, float gap = 0f)
            : this(source, nozzle, body, air, track.At, track.Start, Mathf.Min(track.LastSample, track.End), track.Index, rate, attached, carried, emit, 0f, swept, gap) { flown = track.Kind == Core.UnitKind.Missile && !attached && !carried; }
        /// <summary>Smoke of a missile's motor, which has to lie along the way that it flew.</summary>
        private readonly bool flown;
        /// <summary>For comparing in the test: blows that smoke along the body, as up to 0.15.2.</summary>
        public static bool Bodily;

        /// <param name="path">Where the thing that smokes is at any moment.</param>
        /// <param name="lasts">The longest a puff lives, when that is longer than the effect itself says.</param>
        /// <param name="swept">For vapor that the air carries off: the game points the effect against the way the aircraft flies, whichever way its nose points.</param>
        /// <param name="gap">Metres between two puffs, for smoke that does not come at a steady rate.</param>
        /// <param name="salt">Any number of its own, so that no two plumes look the same.</param>
        public Plume(ParticleSystem source, Transform nozzle, Transform body, Transform air, Func<float, Core.Pose> path, float from, float until, int salt, float rate, bool attached, bool carried, Func<float, float, Puff> emit, float lasts = 0f, bool swept = false, float gap = 0f)
        {
            this.path = path; this.from = from; this.until = until; this.salt = salt; this.emit = emit; this.attached = attached; this.carried = carried; this.swept = swept;
            offset = body.InverseTransformPoint(nozzle.position); direction = body.InverseTransformDirection(source.transform.forward);
            // The shape from which puffs leave is part of the effect: how wide they spread, and it can turn them right around.
            var form = source.shape; bool wide = form.enabled && form.shapeType == ParticleSystemShapeType.Cone;
            facing = Quaternion.Inverse(body.rotation) * source.transform.rotation; shape = form.enabled ? Quaternion.Euler(form.rotation) : Quaternion.identity; cone = wide ? Mathf.Clamp(form.angle, 0f, 89f) : 0f;
            source.transform.SetParent(air, true);
            system = source; layer = source.gameObject.layer;
            var main = system.main;
            life = new Span(main.startLifetime); size = new Span(main.startSize); speed = new Span(main.startSpeed); turn = new Span(main.startRotation);
            var tint = main.startColor;
            for (int i = 0; i < colors.Length; i++) colors[i] = tint.Evaluate(0, i / (colors.Length - 1f));
            longest = Mathf.Clamp(Mathf.Max(life.Most, lasts), 0.05f, 40f);
            this.rate = Mathf.Clamp(rate, 0.5f, Mathf.Min(200f, 1500f / longest));
            if (gap > 0f)
            {
                var times = new System.Collections.Generic.List<float> { from }; float gone = 0f; const float step = 0.02f;
                for (float t = from; t < until && times.Count < 2000; t += step) if ((gone += path(t).Vel.Length * step) >= gap) { gone = 0f; times.Add(t); }
                leaves = times.ToArray();
            }
            puffs = new Left[leaves != null ? leaves.Length + 1 : Mathf.CeilToInt(this.rate * longest) + 2];
            for (int i = 0; i < puffs.Length; i++) puffs[i].Number = int.MinValue;
            shown = new ParticleSystem.Particle[puffs.Length];
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = puffs.Length; main.playOnAwake = false;
            var emission = system.emission; emission.enabled = false;
            var collision = system.collision; collision.enabled = false;
            var drawn = system.GetComponent<ParticleSystemRenderer>(); drawn.enabled = true;
            // The game draws some smoke stretched along its speed. Smoke that hangs in the air has none, and each puff would shrink to a thin line.
            if (!attached && drawn.renderMode == ParticleSystemRenderMode.Stretch) { drawn.renderMode = ParticleSystemRenderMode.Billboard; drawn.alignment = ParticleSystemRenderSpace.View; spun = true; }
            isSmoke = Smog.IsSmoke(drawn);
            system.gameObject.SetActive(true);
            system.Play(false); system.Pause(false);
        }

        /// <summary>One of the directions within the cone, the same one every time for the same puff.</summary>
        private Vector3 Leaves(uint seed)
        {
            if (cone <= 0f) return Vector3.forward;
            float around = (seed >> 3 & 1023) / 1023f * 6.2831853f, tilt = cone * (hollow ? 0.82f + 0.18f * ((seed >> 13 & 1023) / 1023f) : Mathf.Sqrt((seed >> 13 & 1023) / 1023f)) * Mathf.Deg2Rad, off = Mathf.Sin(tilt);
            return new Vector3(Mathf.Cos(around) * off, Mathf.Sin(around) * off, Mathf.Cos(tilt));
        }

        public void Destroy() { if (system != null) UnityEngine.Object.Destroy(system.gameObject); }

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
            if (Shimmers) { int on = GameBridge.UnderClouds; if (on < 0) on = layer; if (system.gameObject.layer != on) system.gameObject.layer = on; }
            int newest = Mathf.FloorToInt(t * rate), oldest = Mathf.Max(0, Mathf.FloorToInt((t - longest) * rate) + 1), n = 0;
            if (leaves != null)
            {
                newest = Array.BinarySearch(leaves, t); if (newest < 0) newest = ~newest - 1;
                oldest = Array.BinarySearch(leaves, t - longest); if (oldest < 0) oldest = ~oldest;
            }
            Core.Pose now = attached ? path(t) : default; var stands = Quaternion.identity;
            if (attached) { var rot = U.Q(now.Rot); var flies = U.V(now.Vel); stands = (swept && flies.sqrMagnitude > 1f ? Quaternion.LookRotation(-flies, rot * Vector3.up) : rot * facing) * shape; }
            for (int k = oldest; k <= newest && n < shown.Length; k++)
            {
                float left = leaves != null ? leaves[k] : k / rate, age = t - left;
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
                        puff.Pos = U.V(p.Pos) + rot * Off(left); puff.Out = rot * direction; puff.Vel = U.V(p.Vel);
                    }
                }
                if (puff.Puff.Alpha <= 0.004f) continue;
                float lives = float.IsNaN(puff.Puff.Life) ? life.At(chance) : puff.Puff.Life;
                if (age >= lives) continue;
                float fast = float.IsNaN(puff.Puff.Speed) ? speed.At(chance2) : puff.Puff.Speed;
                Vector3 pos, vel;
                if (attached) { var rot = U.Q(now.Rot); vel = stands * Leaves(seed) * fast; pos = U.V(now.Pos) + rot * Off(t) + vel * age; }
                else if (carried)
                {
                    // Smoke leaves in all directions and the air stops it within a fraction of a second.
                    var spread = new Vector3((seed >> 3 & 255) / 127.5f - 1f, (seed >> 11 & 255) / 127.5f - 1f, (seed >> 19 & 255) / 127.5f - 1f) * fast;
                    const float stop = 0.15f; vel = spread * Mathf.Exp(-age / stop); pos = puff.Pos + (puff.Vel + spread) * (stop * (1f - Mathf.Exp(-age / stop)));
                }
                else
                {
                    // Blown out of the nozzle and stopped by the air right away. The game draws some of this smoke longer the faster it is,
                    // so a puff that kept its speed would be a thin line for as long as it lives.
                    const float stop = 0.2f; float slows = Mathf.Exp(-age / stop);
                    vel = puff.Out * (fast * slows); pos = puff.Pos + puff.Out * (fast * stop * (1f - slows));
                    // A missile in a hard turn does not point the way it flies. Blown along its body, this smoke became a second trail beside the first one. So it goes back
                    // along the flight path instead, to where the trail itself is: that is still carried along for a moment by the speed of the missile.
                    float quick = puff.Vel.magnitude; if (flown && quick > 20f && !Bodily)
                    {
                        const float drift = 0.15f; float ahead = drift * (1f - Mathf.Exp(-age / drift)), back = fast * stop * (1f - slows) / quick, then = Mathf.Max(from, left - back - ahead); var p = path(then); var line = U.V(p.Pos) + U.Q(p.Rot) * Off(then) + U.V(p.Vel) * ahead;
                        // What it was blown out before the missile had moved that far goes straight back from the start.
                        line += puff.Out * ((then - (left - back - ahead)) * quick); pos = Vector3.Lerp(pos, line, Mathf.InverseLerp(20f, 80f, quick));
                    }
                }
                float mixed = 0f; if (!attached && Filming.Stirs != null && !(isSmoke && Filming.Smokes)) { pos += U.V(Filming.Stirs.Moved(U.V(pos), left, t, out mixed)); }
                float shade = chance2 * (colors.Length - 1); int hue = Mathf.Min((int)shade, colors.Length - 2);
                Color c = Color.Lerp(colors[hue], colors[hue + 1], shade - hue); c.a *= Mathf.Clamp01(puff.Puff.Alpha) * (1f - 0.62f * mixed);
                shown[n++] = new ParticleSystem.Particle
                {
                    position = pos + origin, velocity = vel, startLifetime = lives, remainingLifetime = lives - age, startColor = c, randomSeed = seed | 1u,
                    startSize = (float.IsNaN(puff.Puff.Size) ? size.At(chance) : puff.Puff.Size) * (1f + 0.7f * mixed), rotation = spun ? chance2 * 360f : turn.At(chance2) * Mathf.Rad2Deg
                };
            }
            system.SetParticles(shown, n);
            system.Simulate(0f, false, false, false);   // makes Unity work out where the new particles are, without moving them
        }
    }
}
