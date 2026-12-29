using System;

namespace Debrief.Core
{
    /// <summary>
    /// A person turns the focus ring by hand. Now and then the picture of a new shot is soft, the hand turns, goes a little too far and comes back.
    /// Which shots have this, and how it goes, follows from when the shot begins, so a replay always looks the same.
    /// </summary>
    public static class FocusPull
    {
        public const float Lasts = 2.1f;
        /// <param name="begins">When the shot begins, in the time of the recording.</param>
        /// <returns>Whether this shot begins out of focus: about two of five.</returns>
        public static bool Has(float begins, int unit) => Chance(begins, unit, 1) < 0.42f;

        /// <summary>How far out of focus it is, from 0 to 1, so many seconds into the shot.</summary>
        public static float At(float into, float begins, int unit)
        {
            if (into < 0f || into >= Lasts || !Has(begins, unit)) return 0f; float waits = 0.25f + 0.3f * Chance(begins, unit, 2), turns = 0.75f + 0.35f * Chance(begins, unit, 3), over = 0.16f + 0.14f * Chance(begins, unit, 4), full = 0.7f + 0.3f * Chance(begins, unit, 5);
            float x = (into - waits) / turns; if (x <= 0f) return full; if (x < 1f) { x = 1f - x; return full * x * x * (3f - 2f * x); }
            // Past the point, and back. The hand slows down towards both ends.
            float y = (into - waits - turns) / 0.55f; if (y >= 1f) return 0f; float s = (float)Math.Sin(Math.PI * y); return full * over * s * s;
        }

        /// <summary>The lens that has something so far away exactly that soft, without blurring what lies behind it more than it has to.</summary>
        /// <param name="soft">What the player asked for: strength of the blur of what is not at the distance of the subject.</param>
        /// <param name="strength">Strength of the blur, as the square of the focal length in millimeters divided by a thousand times the aperture.</param>
        public static float Distance(float away, float blur, ref float strength)
        {
            if (blur <= 0.002f) return away; strength = Math.Max(strength, Math.Min(90f, 0.02f * away)); return strength / (blur + strength / away);
        }

        private static float Chance(float begins, int unit, int salt) { uint h = (uint)(int)Math.Round(begins * 20f) * 2654435761u + (uint)unit * 40503u + (uint)salt * 668265263u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; }
    }
}
