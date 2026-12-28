using System;

namespace Debrief.Core
{
    /// <summary>Where a pilot has to aim. The rules of the game's own gunsight and bomb sight.</summary>
    public static class Aim
    {
        private const float Half = 4.905f;

        /// <summary>The place at which a gun has to point to hit something that moves: ahead of it, and above it, because rounds fall.</summary>
        /// <param name="bore">Which way the gun points.</param>
        /// <param name="push">How the target speeds up or turns, in m/s².</param>
        public static bool Lead(Vec3 from, Vec3 own, Vec3 bore, float muzzle, Vec3 at, Vec3 vel, Vec3 push, out Vec3 point, out float seconds)
        {
            point = at; seconds = 0f; var way = at - from; float far = way.Length; if (muzzle <= 0f || far < 1f) return false;
            float closing = Vec3.Dot(own - vel + bore * muzzle, way * (1f / far)); if (closing < 20f) return false;
            seconds = far / closing; if (seconds > 20f) return false;
            // The round takes the speed of the aircraft with it, so only what is left of the difference has to be aimed off.
            point = at + (vel - own) * seconds + push * (0.5f * seconds * seconds) + new Vec3(0, Half * seconds * seconds, 0); return true;
        }

        /// <summary>How long something falls that is let go with this speed upward, from a height above the target.</summary>
        public static float Falls(float height, float climb) => height <= 0f ? 0f : (climb + (float)Math.Sqrt(climb * climb + 4f * Half * height)) / (2f * Half);

        /// <summary>Where a bomb comes down that is let go now. The ground is asked for at each step. Not found within a minute: false.</summary>
        public static bool Impact(Vec3 from, Vec3 vel, Func<Vec3, float> ground, out Vec3 at, out float seconds)
        {
            var last = from; at = from; seconds = 0f; const float step = 0.5f;
            for (float t = step; t <= 60f; t += step)
            {
                var next = from + vel * t - new Vec3(0, Half * t * t, 0); float floor = ground(next);
                if (next.Y <= floor)
                {
                    float before = last.Y - ground(last), after = next.Y - floor, u = before - after > 0.01f ? Math.Max(0f, Math.Min(1f, before / (before - after))) : 1f;
                    at = last + (next - last) * u; seconds = t - step + step * u; return true;
                }
                last = next;
            }
            return false;
        }

        /// <summary>Seconds until a bomb has to be let go to hit a target that stands still. Below zero: too late.</summary>
        public static float Release(Vec3 from, Vec3 vel, Vec3 target)
        {
            var way = target - from; float fall = Falls(-way.Y, vel.Y); way.Y = 0; var flat = vel; flat.Y = 0; float pace = Vec3.Dot(flat, way.Normalized);
            return pace < 5f ? float.NaN : way.Length / pace - fall;
        }

        /// <summary>Where something will be if it goes on as it does now, turn included. It stops turning after a few seconds, because nobody turns for ever.</summary>
        public static Vec3 Ahead(Vec3 at, Vec3 vel, Vec3 push, float seconds)
        {
            float turns = Math.Min(seconds, 3f); return at + vel * seconds + push * (0.5f * turns * turns + turns * (seconds - turns));
        }

        /// <summary>When and where a missile meets its target if both go on like this.</summary>
        public static float Meets(Vec3 from, float speed, Vec3 at, Vec3 vel, Vec3 push)
        {
            float t = Vec3.Distance(from, at) / Math.Max(speed, 50f); for (int i = 0; i < 6; i++) t = Math.Min(120f, Vec3.Distance(from, Ahead(at, vel, push, t)) / Math.Max(speed, 50f)); return t;
        }
    }
}
