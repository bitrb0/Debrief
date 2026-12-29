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
        /// <summary>Straight and level at about the speed of sound.</summary>
        public static Slipstream Level(float time) => new Slipstream { Ahead = new Vec3(0, 0, 1), Side = new Vec3(1, 0, 0), Over = new Vec3(0, 1, 0), Up = new Vec3(0, 1, 0), Way = time * 335.0, Height = 500f };
    }

    /// <summary>Follows one aircraft along its path. The same moment always gives the same answer, also after rewinding.</summary>
    public sealed class Course
    {
        private const float Step = 0.1f; private readonly Track of; private readonly List<double> way = new List<double>(); private readonly List<Vec3> side = new List<Vec3>(); private Vec3 last;
        public Course(Track k) { of = k; last = Way(k.Start, new Vec3(0, 0, 1)); way.Add(0); side.Add(Across(new Vec3(1, 0, 0), last)); }
        private Vec3 Way(float t, Vec3 before) { var v = of.At(t).Vel; float n = v.Length; return n < 5f ? before : v * (1f / n); }
        private static Vec3 Across(Vec3 s, Vec3 ahead)
        {
            // What is left of the old direction after the turn. That turns with the path, but never around it.
            var q = s - ahead * Vec3.Dot(s, ahead); if (q.Length < 0.05f) { q = Math.Abs(ahead.X) < 0.8f ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1); q = q - ahead * Vec3.Dot(q, ahead); } return q.Normalized;
        }
        public Slipstream At(float t)
        {
            t = Math.Max(of.Start, t); int want = (int)((t - of.Start) / Step);
            while (way.Count <= want) { float then = of.Start + way.Count * Step; last = Way(then, last); way.Add(way[way.Count - 1] + of.At(then - Step * 0.5f).Vel.Length * Step); side.Add(Across(side[side.Count - 1], last)); }
            var p = of.At(t); var back = new Quat(-p.Rot.X, -p.Rot.Y, -p.Rot.Z, p.Rot.W); var ahead = Way(t, p.Rot.Rotate(new Vec3(0, 0, 1))); var s = Across(side[want], ahead);
            // How quickly it rolls or turns, and how hard it pulls.
            float a = Math.Max(of.Start, t - 0.08f); var r = of.At(a).Rot; var u0 = r.Rotate(new Vec3(0, 1, 0)); var u1 = p.Rot.Rotate(new Vec3(0, 1, 0)); float turn = t - a > 0.01f ? (u1 - u0).Length / (t - a) : 0f;
            return new Slipstream { Ahead = back.Rotate(ahead), Side = back.Rotate(s), Over = back.Rotate(Vec3.Cross(ahead, s)), Up = back.Rotate(new Vec3(0, 1, 0)), Way = way[want] + p.Vel.Length * (t - of.Start - want * Step), Height = p.Pos.Y, Rough = Math.Min(1f, 0.35f * Damp.Rise(0.6f, 3.5f, turn) + 0.65f * Damp.Rise(2.5f, 7f, Math.Abs(of.LoadFactor(t)))) };
        }
    }
}
