using System;

namespace Debrief.Core
{
    /// <summary>What a camera does with a unit between its two places: nothing, turn towards it, or fly along with it.</summary>
    public enum Follow { Off, Along, Turn }

    /// <summary>
    /// A camera of a cinematic that goes from one place to another while the unit that it films moves on. The unit keeps the place in the picture
    /// that it was given at the start and at the end, whatever it does in between.
    /// </summary>
    public static class Following
    {
        /// <param name="a">The camera at the start, set when the time was <paramref name="from"/>.</param>
        /// <param name="b">The camera at the end, set when the time was <paramref name="to"/>.</param>
        /// <param name="u">How much of the shot has passed, 0 to 1.</param>
        public static View At(View a, View b, Follow how, Track k, float from, float to, float t, float u)
        {
            if (how == Follow.Off || k == null || k.Samples.Count == 0) return View.Between(a, b, u);
            u = Math.Max(0f, Math.Min(1f, u)); u = u * u * u * (u * (u * 6f - 15f) + 10f); Vec3 p0 = Where(k, from), p1 = Where(k, to), p = Where(k, t);
            Vec3 at = how == Follow.Along ? p + Round(a.At - p0, b.At - p1, u) : a.At + (b.At - a.At) * u;
            // How far the unit is from the middle of the picture, at both ends and now.
            var off = Quat.Slerp(Times(Back(Look(p0 - a.At)), a.Turn), Times(Back(Look(p1 - b.At)), b.Turn), u);
            return new View { At = at, Turn = Times(Look(p - at), off).Normalized, Lens = (float)Math.Exp(Math.Log(a.Lens) + (Math.Log(b.Lens) - Math.Log(a.Lens)) * u) };
        }

        /// <summary>The camera at the end if nobody moves it: as far from the unit as at the start, and with the unit at the same place in the picture.</summary>
        public static View Same(View a, Follow how, Track k, float from, float to)
        {
            if (how == Follow.Off || k == null || k.Samples.Count == 0) return a; Vec3 p0 = Where(k, from), p1 = Where(k, to), at = how == Follow.Along ? a.At + (p1 - p0) : a.At;
            return new View { At = at, Turn = Times(Look(p1 - at), Times(Back(Look(p0 - a.At)), a.Turn)).Normalized, Lens = a.Lens };
        }

        private static Vec3 Where(Track k, float t) => k.At(Math.Max(k.Start, Math.Min(k.End, t))).Pos;

        /// <summary>From one place beside the unit to another, around it and not through it.</summary>
        private static Vec3 Round(Vec3 a, Vec3 b, float u)
        {
            float la = a.Length, lb = b.Length; if (la < 0.5f || lb < 0.5f) return a + (b - a) * u;
            float far = (float)Math.Exp(Math.Log(la) + (Math.Log(lb) - Math.Log(la)) * u); Vec3 x = a * (1f / la), y = b * (1f / lb); float cos = Math.Max(-1f, Math.Min(1f, Vec3.Dot(x, y)));
            if (cos > 0.9999f) return (x + (y - x) * u).Normalized * far;
            // To the exact other side there is no shortest way, so it goes over the top.
            var side = cos < -0.999f ? new Vec3(0, 1, 0) - x * x.Y : y - x * cos; if (side.Length < 1e-4f) side = new Vec3(1, 0, 0); side = side.Normalized; double angle = Math.Acos(cos) * u; return (x * (float)Math.Cos(angle) + side * (float)Math.Sin(angle)) * far;
        }

        private static Quat Look(Vec3 way)
        {
            if (way.Length < 1e-4f) return Quat.Identity; way = way.Normalized; double yaw = Math.Atan2(way.X, way.Z), pitch = -Math.Asin(Math.Max(-1f, Math.Min(1f, way.Y)));
            return Times(new Quat(0, (float)Math.Sin(yaw / 2), 0, (float)Math.Cos(yaw / 2)), new Quat((float)Math.Sin(pitch / 2), 0, 0, (float)Math.Cos(pitch / 2)));
        }
        private static Quat Back(Quat q) => new Quat(-q.X, -q.Y, -q.Z, q.W);
        private static Quat Times(Quat a, Quat b) => new Quat(a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y, a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X, a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W, a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
    }
}
