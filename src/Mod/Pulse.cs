using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The clock of everything that moves by itself in a replay: the shake of the hand, blinking lights, wheels that run out. It is the real one, except
    /// while a film is rendered: then a second of the film takes as long as it takes, and all of this has to go by the film.
    /// </summary>
    internal static class Pulse
    {
        private static float shift, now, delta;
        /// <summary>Whether a film is rendered. Then nothing is left out for the sake of speed.</summary>
        public static bool Rendering { get; private set; }
        public static float Now => Rendering ? now : Time.unscaledTime + shift;
        public static float Delta => Rendering ? delta : Time.unscaledDeltaTime;

        public static void Begin() { now = Now; delta = 0f; Rendering = true; }
        public static void Step(float seconds) { delta = Mathf.Max(0f, seconds); now += delta; }
        // It never goes back, or whatever waits for a moment would wait too long.
        public static void End() { if (!Rendering) return; Rendering = false; shift = Mathf.Max(shift, now - Time.unscaledTime); }
    }
}
