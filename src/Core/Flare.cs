using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>A flare that was thrown out against missiles. Only its start is recorded: from there it simply falls, by the game's own rule.</summary>
    public sealed class Flare
    {
        public float T;
        /// <summary>The track of the aircraft it came from, or -1.</summary>
        public int Unit = -1;
        public Vec3 From, Velocity;

        private const float Step = 0.05f;
        private List<Vec3> way, speed;
        /// <summary>When it lies on the ground, or NaN when it burns out in the air.</summary>
        public float LandsAt { get; private set; } = float.NaN;
        /// <summary>When it goes out.</summary>
        public float OutAt { get; private set; }

        /// <summary>Works out the whole fall.</summary>
        /// <param name="hit">Where the line between two places meets the ground, or nothing.</param>
        /// <param name="water">The height of the water at a place.</param>
        public void Fall(float burns, float drag, Vec3 wind, Func<Vec3, Vec3, Vec3?> hit, Func<Vec3, float> water)
        {
            way = new List<Vec3>(); speed = new List<Vec3>(); LandsAt = float.NaN; OutAt = T + burns;
            Vec3 p = From, v = Velocity;
            for (float age = 0; ; age += Step)
            {
                way.Add(p); speed.Add(v);
                if (age >= burns) return;
                // The air slows a fast flare within a blink, so that is done in finer steps.
                for (int i = 0; i < 5; i++)
                {
                    var air = v - wind; float dt = Step / 5f;
                    v = v - air * Math.Min(1f, air.Length * drag * dt) - new Vec3(0, 9.81f * dt, 0);
                }
                var next = p + v * Step;
                if (next.Y < water(next)) { OutAt = T + age; return; }
                if (hit(p, next) is Vec3 ground) { way.Add(ground); speed.Add(new Vec3(0, 0, 0)); LandsAt = T + age + Step; return; }
                p = next;
            }
        }

        public Pose At(float t)
        {
            if (way == null || way.Count == 0) return new Pose { Pos = From, Rot = Quat.Identity, Vel = Velocity };
            float at = Math.Max(0f, (t - T) / Step); int i = Math.Min((int)at, way.Count - 1), k = Math.Min(i + 1, way.Count - 1); float u = Math.Min(1f, at - i);
            return new Pose { Pos = way[i] + (way[k] - way[i]) * u, Vel = speed[i] + (speed[k] - speed[i]) * u, Rot = Quat.Identity };
        }
    }
}
