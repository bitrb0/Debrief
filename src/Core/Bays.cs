using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// When the doors of weapon bays and the cargo ramps were open. Recordings since 0.12.0 say so. For older ones it is worked out the way the game does it:
    /// a door springs open for a weapon that is about to leave, stays open for a set time and closes again.
    /// </summary>
    public static class Bays
    {
        private static readonly string[] haulers = { "CargoJet1", "QuadVTOL1", "UtilityHelo1" };

        /// <summary>Whether it is a transport aircraft.</summary>
        public static bool Hauls(Track k) => Array.Exists(haulers, h => k.ModelKey.StartsWith(h, StringComparison.Ordinal));

        /// <summary>The moments at which cargo left this aircraft: a vehicle or a container that appears right behind it.</summary>
        public static List<float> Drops(Recording rec, Track k)
        {
            var all = new List<float>(); if (!Hauls(k)) return all;
            foreach (var u in rec.Tracks)
            {
                if (u == k || u.IsFlyer || u.Kind == UnitKind.Missile || u.ModelKey.StartsWith("Pilot", StringComparison.OrdinalIgnoreCase) || u.Samples.Count == 0) continue;
                float t = u.Start; if (t < k.Start + 1f || t < 1f || t >= k.DestroyedAt || t > k.LastSample + 0.5f) continue;
                if (Vec3.Distance(u.Samples[0].Pos, k.At(t).Pos) < 45f) all.Add(t);
            }
            all.Sort(); return all;
        }

        /// <summary>From when to when a door was held open by the weapons behind it. Lead is how long each takes from the trigger until it is gone.</summary>
        public static List<(float From, float To)> Fired(Track k, IEnumerable<(int Weapon, float Lead)> weapons, float stays)
        {
            var all = new List<(float, float)>();
            foreach (var (weapon, lead) in weapons)
            {
                bool was = true;
                for (int i = 0; i < k.Spent.Count; i++)
                {
                    var bits = k.Spent[i].Value; bool gone = weapon / 8 < bits.Length && (bits[weapon / 8] >> weapon % 8 & 1) != 0;
                    if (gone && !was) { float fired = k.Spent[i].Key - 0.1f - lead; all.Add((fired, fired + stays)); }
                    was = gone;
                }
            }
            return Joined(all);
        }

        /// <summary>
        /// The ramp opens first and the cargo rolls out after that. The game leaves it open in the air until the pilot goes to nearly full power,
        /// because it cannot know whether more is to follow.
        /// </summary>
        /// <param name="ahead">So many seconds before the cargo is gone the ramp must be wide open.</param>
        public static List<(float From, float To)> Ramp(Track k, List<float> drops, float opens, float stays, float ahead = 2f)
        {
            var all = new List<(float, float)>();
            foreach (float t in drops)
            {
                float to = t + stays, last = Math.Min(k.LastSample, k.DestroyedAt);
                while (to < last && k.At(to).Vel.Length > 40f && k.ControlsAt(to, out var c) && c.Throttle < 0.9f) to += 0.25f;
                all.Add((t - ahead - opens, to));
            }
            return Joined(all);
        }

        /// <summary>
        /// What the recording says about a ramp, and what the cargo says. The ramp of somebody else's aircraft, or one whose script the game had put to sleep,
        /// is not always reported as open, and then vehicles rolled right through it.
        /// </summary>
        public static List<(float From, float To)> Sure(List<(float From, float To)> said, List<(float From, float To)> ramp) { var all = new List<(float, float)>(said); all.AddRange(ramp); return Joined(all); }

        /// <summary>What the recording itself says about one door.</summary>
        public static List<(float From, float To)> Said(Track k, int door)
        {
            var all = new List<(float, float)>(); float from = float.NaN;
            foreach (var s in k.Doors)
            {
                bool open = door / 8 < s.Value.Length && (s.Value[door / 8] >> door % 8 & 1) != 0;
                if (open && float.IsNaN(from)) from = s.Key; else if (!open && !float.IsNaN(from)) { all.Add((from, s.Key)); from = float.NaN; }
            }
            if (!float.IsNaN(from)) all.Add((from, float.PositiveInfinity)); return all;
        }

        public static bool Within(List<(float From, float To)> spans, float t) { foreach (var s in spans) if (t >= s.From && t < s.To) return true; return false; }

        private static List<(float, float)> Joined(List<(float From, float To)> all)
        {
            all.Sort((a, b) => a.From.CompareTo(b.From)); var one = new List<(float From, float To)>();
            foreach (var s in all) if (one.Count > 0 && s.From <= one[one.Count - 1].To) one[one.Count - 1] = (one[one.Count - 1].From, Math.Max(one[one.Count - 1].To, s.To)); else one.Add(s);
            return one;
        }
    }
}
