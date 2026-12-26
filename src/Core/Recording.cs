using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    public enum UnitKind : byte { Other = 0, Aircraft = 1, Helicopter = 2, Missile = 3, Ship = 4, Vehicle = 5, Building = 6 }

    [Flags]
    public enum SampleFlags : byte { None = 0, Disabled = 1, GearDown = 2 }

    public struct Sample
    {
        public float T;
        public Vec3 Pos;
        public Quat Rot;
        public SampleFlags Flags;
    }

    public struct Pose
    {
        public Vec3 Pos;
        public Quat Rot;
        public Vec3 Vel;
        public SampleFlags Flags;
    }

    /// <summary>One recorded thing: who it was and everywhere it went.</summary>
    public sealed class Track
    {
        public int Index;
        public uint GameId;
        public UnitKind Kind;
        public string Name = "", TypeName = "", Code = "", ModelKey = "", Side = "", Player = "";
        public float Size = 10f;
        /// <summary>Index of the shooter's track and the target's track (missiles), or -1.</summary>
        public int Owner = -1, Target = -1;
        public readonly List<Sample> Samples = new List<Sample>();
        /// <summary>When it was destroyed or disabled, or NaN.</summary>
        public float DestroyedAt = float.NaN;
        /// <summary>When it left the world, or NaN if it was still there at the end.</summary>
        public float RemovedAt = float.NaN;

        private int hint;

        public string Label => !string.IsNullOrEmpty(Player) ? Player + " (" + TypeLabel + ")" : !string.IsNullOrEmpty(Name) ? Name : TypeLabel;
        public string TypeLabel => !string.IsNullOrEmpty(TypeName) ? TypeName : !string.IsNullOrEmpty(Code) ? Code : Kind.ToString();
        public bool IsFlyer => Kind == UnitKind.Aircraft || Kind == UnitKind.Helicopter;
        public float Start => Samples.Count > 0 ? Samples[0].T : 0;
        public float LastSample => Samples.Count > 0 ? Samples[Samples.Count - 1].T : 0;
        /// <summary>The time after which it should no longer be drawn.</summary>
        public float End => !float.IsNaN(RemovedAt) ? RemovedAt : float.PositiveInfinity;

        public bool ExistsAt(float t) => Samples.Count > 0 && t >= Start && t <= End;
        public bool AliveAt(float t) => ExistsAt(t) && !(t >= DestroyedAt);

        /// <summary>Last sample at or before t (0 when t is before the first).</summary>
        public int IndexAt(float t)
        {
            int n = Samples.Count;
            if (n == 0) return -1;
            // Playback asks for nearly the same time every frame, so try the last answer first.
            int h = hint;
            if (h < n && Samples[h].T <= t)
            {
                if (h + 1 >= n || Samples[h + 1].T > t) return h;
                if (h + 2 >= n || Samples[h + 2].T > t) return hint = h + 1;
            }
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Samples[mid].T <= t) lo = mid; else hi = mid - 1;
            }
            return hint = lo;
        }

        private Vec3 SampleVelocity(int i)
        {
            int a = i, b = i;
            // A long gap next to a sample means it sat still, so do not measure across it.
            if (i > 0 && Samples[i].T - Samples[i - 1].T < 2f) a = i - 1;
            if (i + 1 < Samples.Count && Samples[i + 1].T - Samples[i].T < 2f) b = i + 1;
            float dt = Samples[b].T - Samples[a].T;
            return dt > 1e-4f ? (Samples[b].Pos - Samples[a].Pos) * (1f / dt) : new Vec3(0, 0, 0);
        }

        /// <summary>Position, rotation and speed at any moment, smoothed between samples.</summary>
        public Pose At(float t)
        {
            int i = IndexAt(t);
            if (i < 0) return new Pose { Rot = Quat.Identity };
            Sample a = Samples[i];
            if (t <= a.T || i + 1 >= Samples.Count)
                return new Pose { Pos = a.Pos, Rot = a.Rot, Vel = t > a.T + 0.5f ? new Vec3(0, 0, 0) : SampleVelocity(i), Flags = a.Flags };
            Sample b = Samples[i + 1];
            float h = b.T - a.T, u = h > 1e-5f ? (t - a.T) / h : 1f;
            Vec3 line = (b.Pos - a.Pos) * (h > 1e-5f ? 1f / h : 0f);
            Pose p = new Pose { Rot = Quat.Slerp(a.Rot, b.Rot, u), Flags = a.Flags };
            if (h >= 2f) { p.Pos = a.Pos + (b.Pos - a.Pos) * u; p.Vel = line; return p; }
            // Curve through the samples (cubic Hermite), so turns stay round in slow motion.
            Vec3 va = SampleVelocity(i), vb = SampleVelocity(i + 1);
            float u2 = u * u, u3 = u2 * u;
            p.Pos = a.Pos * (2 * u3 - 3 * u2 + 1) + va * ((u3 - 2 * u2 + u) * h) + b.Pos * (-2 * u3 + 3 * u2) + vb * ((u3 - u2) * h);
            p.Vel = va + (vb - va) * u;
            return p;
        }

        private List<KeyValuePair<float, bool>> gear;

        /// <summary>Whether the landing gear is down, and how long ago that last changed (infinity if it never did).</summary>
        public bool GearDown(float t, out float since)
        {
            if (gear == null)
            {
                gear = new List<KeyValuePair<float, bool>>();
                foreach (var s in Samples)
                {
                    bool d = (s.Flags & SampleFlags.GearDown) != 0;
                    if (gear.Count == 0 || gear[gear.Count - 1].Value != d) gear.Add(new KeyValuePair<float, bool>(s.T, d));
                }
            }
            since = float.PositiveInfinity;
            bool down = gear.Count > 0 && gear[0].Value;
            for (int i = 1; i < gear.Count && gear[i].Key <= t; i++) { down = gear[i].Value; since = t - gear[i].Key; }
            return down;
        }

        /// <summary>Estimated load factor (G) felt along the aircraft's up axis.</summary>
        public float LoadFactor(float t)
        {
            const float d = 0.2f;
            if (t - d < Start || t + d > LastSample) return 1f;
            Vec3 acc = (At(t + d).Vel - At(t - d).Vel) * (1f / (2 * d));
            acc.Y += 9.81f;
            return Vec3.Dot(acc, At(t).Rot.Rotate(new Vec3(0, 1, 0))) / 9.81f;
        }
    }

    public sealed class Recording
    {
        public string Map = "", Mission = "", ModVersion = "", LocalPlayer = "";
        public DateTime StartedUtc = DateTime.UtcNow;
        public readonly List<Track> Tracks = new List<Track>();
        public float Duration;
        /// <summary>False when the game stopped before the file was finished. Everything up to then still plays.</summary>
        public bool Complete;
    }
}
