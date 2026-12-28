using UnityEngine;

namespace Debrief
{
    /// <summary>Numbers in the units that the player chose in the game's own settings: feet, knots and nautical miles, or metres and km/h.</summary>
    internal static class Measure
    {
        private static float asked = -9f; private static bool imperial = true;
        public static bool Imperial { get { if (Mathf.Abs(Time.unscaledTime - asked) > 1f) { asked = Time.unscaledTime; imperial = GameBridge.ImperialUnits ?? true; } return imperial; } }

        public static float Fast(float ms) => ms * (Imperial ? 1.94384f : 3.6f);
        public static string FastName => Imperial ? "KT" : "KM/H";
        public static float High(float m) => Imperial ? m * 3.28084f : m;
        public static string HighName => Imperial ? "FT" : "M";

        public static string Speed(float ms) => float.IsNaN(ms) ? "?" : Fast(ms).ToString("0") + (Imperial ? " kt" : " km/h");
        public static string Height(float m) => float.IsNaN(m) ? "?" : High(m).ToString("#,0") + (Imperial ? " ft" : " m");
        public static string Climb(float ms) => (ms >= 0f ? "+" : "") + (Imperial ? (ms * 196.85f).ToString("#,0") + " fpm" : ms.ToString("0") + " m/s");
        /// <summary>As in the game: yards or metres when it is close, and nautical miles or kilometres from there on.</summary>
        public static string Range(float m)
        {
            if (float.IsNaN(m)) return "?"; if (!Imperial) return m < 1000f ? m.ToString("0") + " m" : (m / 1000f).ToString("0.0") + " km";
            float yards = m * 1.09361f; return yards < 1000f ? yards.ToString("0") + " yd" : (m / 1852f).ToString("0.0") + " nm";
        }
        /// <summary>The long unit in metres, for the squares of the map.</summary>
        public static float Long => Imperial ? 1852f : 1000f;
        public static string LongName => Imperial ? "nm" : "km";
    }
}
