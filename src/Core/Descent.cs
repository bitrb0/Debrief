using System;

namespace Debrief.Core
{
    /// <summary>
    /// What a pilot who left the aircraft goes through: thrown out, seat away, parachute open, down on the ground. The game does not
    /// tell when, but it goes by the pilot's speed and height, which are recorded.
    /// </summary>
    public sealed class Descent
    {
        /// <summary>Climbed out of an aircraft that stood still, without a seat.</summary>
        public readonly bool OnFoot;
        /// <summary>When the parachute opens, the seat falls away, and the feet touch the ground. Infinity when that never happens.</summary>
        public readonly float Opens = float.PositiveInfinity, SeatGone = float.PositiveInfinity, Lands = float.PositiveInfinity;
        private readonly Track pilot;

        /// <summary>When somebody climbed out of an aircraft that stood on the ground, or NaN.</summary>
        public static float LeavesOnGround(Recording rec, Track k)
        {
            float first = float.NaN;
            foreach (var p in rec.Tracks)
            {
                if (p.Kind != UnitKind.Other || p.Samples.Count == 0 || p.Start <= k.Start || p.Start > k.End || !(float.IsNaN(first) || p.Start < first)) continue;
                var at = k.At(p.Start); if (at.Vel.Length < 2.5f && Vec3.Distance(at.Pos, p.At(p.Start).Pos) < k.Size + 4f) first = p.Start;
            }
            return first;
        }

        /// <param name="height">How high a place is above the ground or the water.</param>
        public Descent(Track pilot, Func<Vec3, float> height)
        {
            this.pilot = pilot; float start = pilot.Start, end = Math.Min(pilot.LastSample, pilot.End);
            float most = 0; for (float t = start; t <= Math.Min(end, start + 1.5f); t += 0.1f) most = Math.Max(most, pilot.At(t).Vel.Length);
            OnFoot = most < 10f;
            if (OnFoot) { SeatGone = start; Lands = start; return; }
            for (float t = start + 0.2f; t <= end; t += 0.1f)
            {
                var p = pilot.At(t);
                if (!(p.Vel.Length > 10f && p.Vel.Y < 0f) || height(p.Pos) > 1000f) continue;
                if (float.IsPositiveInfinity(Opens)) Opens = t;
                if (t > start + 2f) { SeatGone = t; break; }
            }
            // On the ground once it stays at the same height. What does not move is not recorded again, so look a little past the last sample.
            float rest = Math.Min(pilot.End, pilot.LastSample + 1.5f);
            float still = float.NaN;
            for (float t = float.IsPositiveInfinity(Opens) ? start + 2f : Opens + 0.5f; t <= rest; t += 0.1f)
            {
                if (Math.Abs(pilot.At(t).Vel.Y) >= 1f) { still = float.NaN; continue; }
                if (float.IsNaN(still)) still = t;
                if (t - still >= 0.4f) { Lands = still; break; }
            }
            if (SeatGone > Lands) SeatGone = Lands;
        }

        /// <summary>From 0 (packed) to 1 (fully open), and back when it lies on the ground.</summary>
        public float Open(float t, float rate)
        {
            if (t <= Opens) return 0f;
            float open = 0f; const float step = 0.05f;
            for (float s = Opens; s < Math.Min(t, Lands) && open < 1f; s += step) open += Math.Min(pilot.At(s).Vel.Length * 0.03f, rate) * step;
            return Math.Min(1f, open) * (t > Lands ? (float)Math.Exp(-0.5f * (t - Lands)) : 1f);
        }
        /// <summary>The game takes the parachute away a few seconds after the landing.</summary>
        public bool Shows(float t) => t > Opens && t < Lands + 5f;
    }
}
