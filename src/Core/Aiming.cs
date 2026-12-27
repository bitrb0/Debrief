using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// Where the turrets of a unit point. Recordings from 0.7.9 on hold the real angles. For older ones this is an estimate:
    /// towards what it fires at, and otherwise towards the nearest enemy that is close enough, no faster than the real turret turns.
    /// </summary>
    public sealed class Aiming
    {
        /// <summary>One turret, with the numbers of the game's own.</summary>
        public sealed class Mount
        {
            public int Number;
            /// <summary>How the turret sits on the unit when it is not turned.</summary>
            public Quat Rest = Quat.Identity;
            /// <summary>A gun under the nose rolls about its own axis instead of turning like that of a tank.</summary>
            public bool Rolls;
            public float Turn = 30f, Range = 360f, Lift = 20f, Lowest = -10f, Highest = 60f;
            internal readonly List<Step> Steps = new List<Step>(); internal int First;
        }
        internal struct Step { public float Side, Up; }

        private const float Pace = 0.25f;
        private readonly Recording rec; private readonly Track me; private readonly List<Shot> shots; private readonly List<Tracer> rounds;
        private float lookedAt = float.NaN; private Track enemy;

        public Aiming(Recording rec, Analysis analysis, Track me)
        {
            this.rec = rec; this.me = me; shots = analysis.Shots.Where(s => s.Shooter == me).ToList(); rounds = rec.Tracers.Where(r => r.Shooter == me.Index).ToList();
        }

        /// <summary>Degrees to the side and up (above zero is down, as in the game).</summary>
        public (float Side, float Up) At(Mount m, float t)
        {
            if (me.Turrets.TryGetValue(m.Number, out var real) && real.Count > 0) return Real(real, t);
            float end = float.IsNaN(me.DestroyedAt) ? Math.Max(rec.Duration, me.Start) : me.DestroyedAt, at = Math.Max(0f, (Math.Min(t, end) - me.Start) / Pace); int need = (int)at + 2;
            // Each step follows from the one before, so that turning takes time. Once worked out they stay.
            // After a long jump only the last seconds before it are worked out. With hundreds of turrets the whole way would stop the picture.
            if (need > m.First + m.Steps.Count + 60 || (int)at < m.First) { m.Steps.Clear(); m.First = Math.Max(0, need - 40); }
            while (m.First + m.Steps.Count < need) m.Steps.Add(Next(m, m.First + m.Steps.Count));
            var a = m.Steps[(int)at - m.First]; var b = m.Steps[(int)at + 1 - m.First]; float u = at - (int)at;
            return (a.Side + Around(b.Side - a.Side) * u, a.Up + (b.Up - a.Up) * u);
        }

        private static (float, float) Real(List<Turned> list, float t)
        {
            int lo = 0, hi = list.Count - 1; if (t <= list[0].T) return (list[0].Side, list[0].Up);
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (list[mid].T <= t) lo = mid; else hi = mid - 1; }
            var a = list[lo]; if (lo + 1 >= list.Count) return (a.Side, a.Up);
            // While it stands still nothing is written down, so after a long gap it only moved at the end.
            var b = list[lo + 1]; float from = Math.Max(a.T, b.T - 0.35f), u = t <= from ? 0f : (t - from) / Math.Max(1e-4f, b.T - from);
            return (a.Side + Around(b.Side - a.Side) * u, a.Up + (b.Up - a.Up) * u);
        }

        private Step Next(Mount m, int i)
        {
            var was = i > m.First ? m.Steps[i - 1 - m.First] : new Step { Up = Between(0f, -m.Highest, -m.Lowest) }; float t = me.Start + i * Pace;
            // With nothing to aim at it stays as it is.
            if (!(Wanted(t) is Vec3 way)) return was;
            var v = Back(m.Rest, Back(me.At(t).Rot, way)); float side, up;
            if (m.Rolls)
            {
                side = Degrees(Math.Atan2(-v.X, v.Y)); if (Math.Abs(Around(side - was.Side)) > 90f) side += 180f;
                double r = side * Math.PI / 180; up = Degrees(Math.Atan2(-(-v.X * Math.Sin(r) + v.Y * Math.Cos(r)), v.Z));
            }
            else { side = Degrees(Math.Atan2(v.X, v.Z)); up = Degrees(Math.Atan2(-v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z))); }
            float turn = Math.Max(5f, m.Turn) * Pace, lift = Math.Max(5f, m.Lift) * Pace, off = m.Range < 180f ? Between(side, -m.Range, m.Range) - was.Side : Around(side - was.Side);
            return new Step { Side = was.Side + Between(off, -turn, turn), Up = Between(was.Up + Between(Between(up, -m.Highest, -m.Lowest) - was.Up, -lift, lift), -m.Highest, -m.Lowest) };
        }

        /// <summary>The direction on the map that it wants to point in.</summary>
        private Vec3? Wanted(float t)
        {
            // Its own rounds show it best.
            int lo = 0, hi = rounds.Count; while (lo < hi) { int mid = (lo + hi) / 2; if (rounds[mid].Start < t) lo = mid + 1; else hi = mid; }
            if (lo < rounds.Count && rounds[lo].Start - t < 3f) return rounds[lo].Velocity.Normalized;
            if (lo > 0 && t - rounds[lo - 1].Start < 2f) return rounds[lo - 1].Velocity.Normalized;
            var here = me.At(t).Pos;
            foreach (var s in shots) if (s.Target != null && t > s.Launch - 5f && t < s.Launch + 2f && s.Target.ExistsAt(t)) return (s.Target.At(t).Pos - here).Normalized;
            float look = (float)Math.Floor(t / 3f); if (look != lookedAt) { lookedAt = look; enemy = Nearest(t, here); }
            if (enemy == null || !enemy.AliveAt(t)) return null;
            return (enemy.At(t).Pos + new Vec3(0, 1.5f, 0) - here).Normalized;
        }

        private Track Nearest(float t, Vec3 here)
        {
            Track found = null; float best = float.MaxValue; if (me.Side == "") return null;
            foreach (var k in rec.Tracks)
            {
                if (k.Side == "" || k.Side == me.Side || k.Kind == UnitKind.Missile || k.Kind == UnitKind.Building || !k.AliveAt(t)) continue;
                float far = Vec3.Distance(k.At(t).Pos, here); if (far < best && far < (k.IsFlyer ? 7000f : 4000f)) { best = far; found = k; }
            }
            return found;
        }

        private static Vec3 Back(Quat q, Vec3 v) => new Quat(-q.X, -q.Y, -q.Z, q.W).Rotate(v);
        private static float Degrees(double radians) => (float)(radians * 180 / Math.PI);
        private static float Around(float a) { a %= 360f; return a > 180f ? a - 360f : a < -180f ? a + 360f : a; }
        private static float Between(float x, float low, float high) => high < low ? low : Math.Max(low, Math.Min(high, x));
    }
}
