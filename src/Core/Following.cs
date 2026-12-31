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

        /// <summary>The same with more places on the way. The camera goes through every one of them in one swing, without stopping there.</summary>
        public static View Path(View a, EditShot.Stop[] stops, View b, Follow how, Track k, float from, float to, float t, float u)
        {
            bool alone = how == Follow.Off || k == null || k.Samples.Count == 0; int n = stops.Length + 2; var at = new Vec3[n]; var turn = new Quat[n]; var lens = new float[n]; var far = new float[n]; var when = new float[n]; bool round = how == Follow.Along && !alone; u = Math.Max(0f, Math.Min(1f, u));
            for (int i = 0; i < n; i++)
            {
                var v = i == 0 ? a : i == n - 1 ? b : stops[i - 1].View; when[i] = i == 0 ? 0f : i == n - 1 ? 1f : stops[i - 1].U; lens[i] = (float)Math.Log(v.Lens); at[i] = v.At; turn[i] = v.Turn;
                if (!alone) { var p = Where(k, i == 0 ? from : i == n - 1 ? to : stops[i - 1].T); turn[i] = Times(Back(Look(p - v.At)), v.Turn); if (how == Follow.Along) at[i] = v.At - p; }
                if (round) { float l = at[i].Length; if (l < 0.5f) round = false; else far[i] = (float)Math.Log(l); }
                if (i > 0 && turn[i].X * turn[i - 1].X + turn[i].Y * turn[i - 1].Y + turn[i].Z * turn[i - 1].Z + turn[i].W * turn[i - 1].W < 0f) turn[i] = new Quat(-turn[i].X, -turn[i].Y, -turn[i].Z, -turn[i].W);
            }
            int s = 0; while (s < n - 2 && u >= when[s + 1]) s++;
            float Through(Func<int, float> x)
            {
                float Slope(int i) { if (i == 0 || i == n - 1) return 0f; float d0 = when[i] - when[i - 1], d1 = when[i + 1] - when[i]; return ((x(i) - x(i - 1)) / d0 * d1 + (x(i + 1) - x(i)) / d1 * d0) / (d0 + d1); }
                float h = Math.Max(1e-5f, when[s + 1] - when[s]), q = (u - when[s]) / h, q2 = q * q, q3 = q2 * q; return x(s) * (2 * q3 - 3 * q2 + 1) + Slope(s) * h * (q3 - 2 * q2 + q) + x(s + 1) * (3 * q2 - 2 * q3) + Slope(s + 1) * h * (q3 - q2);
            }
            Vec3 place;
            if (round)
            {
                // Around the unit and not through it: the way and the distance each on their own.
                var way = new Vec3(Through(i => at[i].X / at[i].Length), Through(i => at[i].Y / at[i].Length), Through(i => at[i].Z / at[i].Length)); if (way.Length < 0.05f) way = way + new Vec3(0, 0.3f, 0); place = way.Normalized * (float)Math.Exp(Through(i => far[i]));
            }
            else place = new Vec3(Through(i => at[i].X), Through(i => at[i].Y), Through(i => at[i].Z));
            var spin = new Quat(Through(i => turn[i].X), Through(i => turn[i].Y), Through(i => turn[i].Z), Through(i => turn[i].W)).Normalized; float wide = Math.Max(1f, Math.Min(120f, (float)Math.Exp(Through(i => lens[i])))); if (alone) return new View { At = place, Turn = spin, Lens = wide };
            var here = Where(k, t); if (how == Follow.Along) place = here + place; return new View { At = place, Turn = Times(Look(here - place), spin).Normalized, Lens = wide };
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
