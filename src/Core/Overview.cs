using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>How far back a camera has to stand so that several places fit into its picture.</summary>
    public static class Overview
    {
        /// <param name="wide">The share of the width that may be used, 0 to 1, and <paramref name="tall"/> the same for the height.</param>
        public static float Fit(IReadOnlyList<Vec3> points, Vec3 middle, Quat turn, float lens, float aspect, float wide, float tall)
        {
            var back = new Quat(-turn.X, -turn.Y, -turn.Z, turn.W); float t = (float)Math.Tan(lens * Math.PI / 360.0), far = 0f;
            foreach (var p in points) { var v = back.Rotate(p - middle); far = Math.Max(far, Math.Max(Math.Abs(v.X) / (t * aspect * wide), Math.Abs(v.Y) / (t * tall)) - v.Z); }
            return far;
        }
    }
}
