using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// When the voice in the cockpit says something. The rules are those of the game's own instruments, and everything is worked out from the
    /// recorded flight, so it also works for old recordings and for every aircraft, not only for the player's own.
    /// </summary>
    public sealed class Callouts
    {
        public enum Voice { Stall, Overspeed, RaiseGear, LowFuel, Engine }
        /// <summary>One message. For an engine, Number says which one.</summary>
        public struct Call { public float T; public Voice Voice; public int Number; }
        /// <summary>The limits of one type of aircraft, in degrees, metres a second and percent. NaN: it has no such warning.</summary>
        public sealed class Limits { public float StallAngle = float.NaN, StallSpeed = 10f, Overspeed = float.NaN, GearSpeed = float.NaN, Fuel = float.NaN, Fold = 4f, Takeoff = 60f; public readonly List<Engine> Engines = new List<Engine>(); }
        /// <summary>One engine, and the parts that it can't do without: what they are called, how much they count, and at which health it begins to suffer.</summary>
        public sealed class Engine
        {
            public readonly List<(string Part, float Weight, float Threshold)> Needs = new List<(string, float, float)>();
            /// <summary>Whether damage to several parts adds up. Otherwise one that falls below its threshold is enough.</summary>
            public bool Sums;
        }

        public readonly List<Call> Calls = new List<Call>();
        /// <summary>The times at which the stall horn sounds.</summary>
        public readonly List<(float From, float To)> Horn = new List<(float, float)>();

        public Callouts(Track k, Limits l)
        {
            if (k.Samples.Count < 3) return; const float step = 0.05f; float end = Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt);
            float horn = float.NaN, hornLast = -99f, fastLast = -99f; bool raised = false;
            for (float t = k.Start + 0.3f; t < end; t += step)
            {
                var p = k.At(t); float speed = p.Vel.Length;
                bool stalls = !float.IsNaN(l.StallAngle) && speed > l.StallSpeed && Attack(p) > l.StallAngle;
                if (stalls) { if (float.IsNaN(horn)) { horn = t; if (t - hornLast > 5f) Calls.Add(new Call { T = t, Voice = Voice.Stall }); } hornLast = t; }
                else if (!float.IsNaN(horn)) { Horn.Add((horn, t)); horn = float.NaN; }
                if (speed > l.Overspeed) { if (t - fastLast > 20f) Calls.Add(new Call { T = t, Voice = Voice.Overspeed }); fastLast = t; }
                bool down = k.GearDown(t, out float since) && since > l.Fold;
                if (down && speed > l.GearSpeed) { if (!raised) Calls.Add(new Call { T = t, Voice = Voice.RaiseGear }); raised = true; } else raised = false;
            }
            if (!float.IsNaN(horn)) Horn.Add((horn, end));
            bool low = false; foreach (var s in k.States) { if (s.Fuel < 0f || s.T >= end) continue; bool now = s.Fuel * 100f < l.Fuel; if (now && !low) Calls.Add(new Call { T = Math.Max(s.T, k.Start + 5f), Voice = Voice.LowFuel }); low = now; }
            for (int i = 0; i < l.Engines.Count; i++) { float dead = Dies(k, l.Engines[i]); if (dead < end) Calls.Add(new Call { T = dead, Voice = Voice.Engine, Number = i }); }
            Calls.Sort((a, b) => a.T.CompareTo(b.T));
        }

        /// <summary>The angle between the nose and the way it really goes, in degrees. Above zero when the nose is higher.</summary>
        public static float Attack(Pose p) => (float)(Math.Atan2(-Vec3.Dot(p.Vel, p.Rot.Rotate(new Vec3(0, 1, 0))), Vec3.Dot(p.Vel, p.Rot.Rotate(new Vec3(0, 0, 1)))) * 180 / Math.PI);

        /// <summary>When an engine is finished, or never.</summary>
        private static float Dies(Track k, Engine e)
        {
            float first = float.PositiveInfinity;
            if (!e.Sums)
            {
                foreach (var n in e.Needs) if (k.Pieces.Find(x => x.Name == n.Part) is Piece piece) foreach (var s in piece.States) if (s.Loose || s.Burst || s.Health <= n.Threshold) { first = Math.Min(first, s.T); break; }
                return first;
            }
            var moments = new SortedSet<float>(); foreach (var n in e.Needs) if (k.Pieces.Find(x => x.Name == n.Part) is Piece piece) foreach (var s in piece.States) moments.Add(s.T);
            foreach (float t in moments)
            {
                float left = 100f; foreach (var n in e.Needs) if (k.Pieces.Find(x => x.Name == n.Part) is Piece piece && t >= piece.States[0].T) { var s = piece.StateAt(t); left -= (s.Loose ? 100f : Math.Max(0f, n.Threshold - s.Health)) * n.Weight; }
                if (left <= 0f) return t;
            }
            return first;
        }

        /// <summary>What is said between two moments.</summary>
        public IEnumerable<Call> Between(float from, float to) { foreach (var c in Calls) if (c.T > from && c.T <= to) yield return c; }
        public bool Sounds(float t) { foreach (var h in Horn) if (t >= h.From && t < h.To) return true; return false; }
    }
}
