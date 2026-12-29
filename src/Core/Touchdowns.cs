using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>The moments at which an aircraft comes down on its wheels, found in its path alone: it sinks with its gear out, and then it does not sink any more.</summary>
    public static class Touchdowns
    {
        public static List<float> Of(Track k)
        {
            var all = new List<float>(); if (!k.IsFlyer || k.Samples.Count < 3) return all; const float step = 0.05f; float last = -99f, end = Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt);
            for (float t = k.Start + 0.6f; t < end - 0.6f; t += step)
            {
                var v = k.At(t).Vel; if (v.Length < 24f || v.Length > 170f || t - last < 4f) continue;
                // Before it sinks, and for the next half second it hardly does. A glide path ends in the air too, when a pilot flares, so this only says where to look.
                float before = Fall(k, t - 0.5f, t), after = Fall(k, t, t + 0.5f); if (before > -0.35f || after < before * 0.35f - 0.12f) continue; if (!k.GearDown(t, out _)) continue; all.Add(t); last = t;
            }
            return all;
        }
        private static float Fall(Track k, float a, float b) => (k.At(b).Pos.Y - k.At(a).Pos.Y) / (b - a);
    }
}
