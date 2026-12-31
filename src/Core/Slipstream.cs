using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// The air an aircraft flies through, as the aircraft sees it at one moment. The two directions across the flight path do not roll with the aircraft, and
    /// how far it has flown says which bit of air it is in. So a cloud that is painted with it belongs to the air.
    /// </summary>
    public struct Slipstream
    {
        /// <summary>The way it flies, two directions across it that do not roll, and up in the world.</summary>
        public Vec3 Ahead, Side, Over, Up;
        /// <summary>Metres flown since the start of the recording, and metres above the sea.</summary>
        public double Way; public float Height;
        /// <summary>0 for calm air, 1 when hard turns or quick rolls stir up the air around the aircraft.</summary>
        public float Rough;
        /// <summary>Metres the small shapes in the vapor have drifted back since the start of the recording. See <see cref="Drift"/>.</summary>
        public double Flow;
        /// <summary>
        /// How quickly the small shapes in vapor drift back over the aircraft, in metres per second. It follows from the air itself: a wing that carries more makes
        /// the air above it faster, and more so the closer it gets to the speed of sound, where a pocket of air in front of the shock goes beyond it. A small
        /// aircraft is passed sooner than a big one. The shapes cling to the skin, so they move at a fixed share of that speed.
        /// Always the same answer for the same flight. A live game only has to add this up, one number for every aircraft.
        /// </summary>
        /// <param name="speed">Metres per second.</param> <param name="load">In g.</param> <param name="height">Metres above the sea.</param> <param name="length">Of the aircraft, in metres.</param>
        public static float Drift(float speed, float load, float height, float length)
        {
            float mach = speed / Math.Max(290f, 340f - height * 0.004f), dense = 1.2f * (float)Math.Exp(-Math.Max(0f, height) / 9000f);
            // Lift for its size: weight on a square metre of wing against the push of the air. The top of the wing gets a quarter of it as extra speed.
            float lift = Math.Min(1.8f, Math.Abs(load) * 3900f / Math.Max(2000f, 0.5f * dense * speed * speed)), press = 1f / (float)Math.Sqrt(Math.Max(0.31f, 1f - mach * mach));
            float pocket = 0.25f * Damp.Rise(0.85f, 1f, mach) * (1f - Damp.Rise(1.05f, 1.3f, mach)), passed = Math.Max(0.65f, Math.Min(1.5f, 16f / Math.Max(1f, length)));
            return Share * speed * (1f + 0.25f * lift * press + pocket) * passed;
        }
        /// <summary>The share of the air's speed that shapes at the skin have.</summary>
        public const float Share = 0.189f;
        /// <summary>Straight and level at about the speed of sound.</summary>
        public static Slipstream Level(float time) => new Slipstream { Ahead = new Vec3(0, 0, 1), Side = new Vec3(1, 0, 0), Over = new Vec3(0, 1, 0), Up = new Vec3(0, 1, 0), Way = time * 335.0, Flow = time * (double)Drift(335f, 1f, 500f, 16f), Height = 500f };
    }

    /// <summary>Follows one aircraft along its path. The same moment always gives the same answer, also after rewinding.</summary>
    public sealed class Course
    {
        private const float Step = 0.1f; private readonly Track of; private readonly List<double> way = new List<double>(), flow = new List<double>(); private readonly List<Vec3> side = new List<Vec3>(); private Vec3 last;
        public Course(Track k) { of = k; last = Way(k.Start, new Vec3(0, 0, 1)); way.Add(0); flow.Add(0); side.Add(Across(new Vec3(1, 0, 0), last)); }
        private Vec3 Way(float t, Vec3 before) { var v = of.At(t).Vel; float n = v.Length; return n < 5f ? before : v * (1f / n); }
        private static Vec3 Across(Vec3 s, Vec3 ahead)
        {
            // What is left of the old direction after the turn. That turns with the path, but never around it.
            var q = s - ahead * Vec3.Dot(s, ahead); if (q.Length < 0.05f) { q = Math.Abs(ahead.X) < 0.8f ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1); q = q - ahead * Vec3.Dot(q, ahead); } return q.Normalized;
        }
        public Slipstream At(float t)
        {
            t = Math.Max(of.Start, t); int want = (int)((t - of.Start) / Step);
            while (way.Count <= want + 1) { float then = of.Start + way.Count * Step; last = Way(then, last); var mid = of.At(then - Step * 0.5f); way.Add(way[way.Count - 1] + mid.Vel.Length * Step); flow.Add(flow[flow.Count - 1] + Slipstream.Drift(mid.Vel.Length, of.LoadFactor(then - Step * 0.5f), mid.Pos.Y, of.Size > 6f && of.Size < 60f ? of.Size : 16f) * Step); side.Add(Across(side[side.Count - 1], last)); }
            var p = of.At(t); var back = new Quat(-p.Rot.X, -p.Rot.Y, -p.Rot.Z, p.Rot.W); var ahead = Way(t, p.Rot.Rotate(new Vec3(0, 0, 1))); var s = Across(side[want], ahead);
            // How quickly it rolls or turns, and how hard it pulls.
            float a = Math.Max(of.Start, t - 0.08f); var r = of.At(a).Rot; var u0 = r.Rotate(new Vec3(0, 1, 0)); var u1 = p.Rot.Rotate(new Vec3(0, 1, 0)); float turn = t - a > 0.01f ? (u1 - u0).Length / (t - a) : 0f;
            return new Slipstream { Ahead = back.Rotate(ahead), Side = back.Rotate(s), Over = back.Rotate(Vec3.Cross(ahead, s)), Up = back.Rotate(new Vec3(0, 1, 0)), Way = way[want] + p.Vel.Length * (t - of.Start - want * Step), Flow = flow[want] + (flow[want + 1] - flow[want]) * Math.Min(1f, (t - of.Start) / Step - want), Height = p.Pos.Y, Rough = Math.Min(1f, 0.35f * Damp.Rise(0.6f, 3.5f, turn) + 0.65f * Damp.Rise(2.5f, 7f, Math.Abs(of.LoadFactor(t)))) };
        }
    }
}
