using System;

namespace Debrief.Core
{
    /// <summary>Plain vector so the recording and analysis code can be tested without Unity. x east, y up, z north, metres.</summary>
    public struct Vec3
    {
        public float X, Y, Z;
        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, float k) => new Vec3(a.X * k, a.Y * k, a.Z * k);
        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);
        public Vec3 Normalized { get { float l = Length; return l < 1e-6f ? new Vec3(0, 0, 0) : this * (1f / l); } }
        public static float Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public bool IsFinite => !(float.IsNaN(X) || float.IsNaN(Y) || float.IsNaN(Z) || float.IsInfinity(X) || float.IsInfinity(Y) || float.IsInfinity(Z));
    }

    /// <summary>Rotation with Unity's component order and conventions (left-handed, z forward, y up).</summary>
    public struct Quat
    {
        public float X, Y, Z, W;
        public Quat(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
        public static readonly Quat Identity = new Quat(0, 0, 0, 1);
        public static float Dot(Quat a, Quat b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;

        public Quat Normalized
        {
            get
            {
                float l = (float)Math.Sqrt(Dot(this, this));
                return l < 1e-6f || float.IsNaN(l) ? Identity : new Quat(X / l, Y / l, Z / l, W / l);
            }
        }

        public Vec3 Rotate(Vec3 v)
        {
            float tx = 2 * (Y * v.Z - Z * v.Y), ty = 2 * (Z * v.X - X * v.Z), tz = 2 * (X * v.Y - Y * v.X);
            return new Vec3(v.X + W * tx + (Y * tz - Z * ty), v.Y + W * ty + (Z * tx - X * tz), v.Z + W * tz + (X * ty - Y * tx));
        }

        public static float AngleDegrees(Quat a, Quat b)
        {
            float d = Math.Min(1f, Math.Abs(Dot(a, b)));
            return (float)(2 * Math.Acos(d) * 180 / Math.PI);
        }

        public static Quat Slerp(Quat a, Quat b, float t)
        {
            float d = Dot(a, b);
            if (d < 0) { b = new Quat(-b.X, -b.Y, -b.Z, -b.W); d = -d; }
            float ka, kb;
            if (d > 0.9995f) { ka = 1 - t; kb = t; }
            else
            {
                double th = Math.Acos(d), s = Math.Sin(th);
                ka = (float)(Math.Sin((1 - t) * th) / s); kb = (float)(Math.Sin(t * th) / s);
            }
            return new Quat(a.X * ka + b.X * kb, a.Y * ka + b.Y * kb, a.Z * ka + b.Z * kb, a.W * ka + b.W * kb).Normalized;
        }

        /// <summary>Pitch (nose up +), roll (right +) and heading (clockwise from north, 0-360), in degrees.</summary>
        public void ToAttitude(out float pitch, out float roll, out float heading)
        {
            Vec3 f = Rotate(new Vec3(0, 0, 1)), r = Rotate(new Vec3(1, 0, 0)), u = Rotate(new Vec3(0, 1, 0));
            const double deg = 180 / Math.PI;
            pitch = (float)(Math.Asin(Math.Max(-1, Math.Min(1, f.Y))) * deg);
            heading = (float)(Math.Atan2(f.X, f.Z) * deg);
            if (heading < 0) heading += 360;
            roll = (float)(Math.Atan2(-r.Y, u.Y) * deg);
        }
    }
}
