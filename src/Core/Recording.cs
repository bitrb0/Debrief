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

    /// <summary>What the pilot was doing with the controls. Everything is -1 to 1 or 0 to 1.</summary>
    public struct Controls
    {
        public float T, Pitch, Roll, Yaw, Throttle, Brake, Axis;
        internal static Controls Mix(Controls a, Controls b, float u) => new Controls
        {
            T = a.T + (b.T - a.T) * u, Pitch = a.Pitch + (b.Pitch - a.Pitch) * u, Roll = a.Roll + (b.Roll - a.Roll) * u, Yaw = a.Yaw + (b.Yaw - a.Yaw) * u,
            Throttle = a.Throttle + (b.Throttle - a.Throttle) * u, Brake = a.Brake + (b.Brake - a.Brake) * u, Axis = a.Axis + (b.Axis - a.Axis) * u
        };
    }

    /// <summary>The angles of a turret from one moment on, in degrees.</summary>
    public struct Turned { public float T, Side, Up; }

    /// <summary>What the pilot had selected, and what was left, from one moment on. Numbers below zero are not known.</summary>
    public struct Status { public float T, Fuel; public string Weapon; public int Rounds, Flares; }

    /// <summary>One visible gun round, from muzzle to where it ended.</summary>
    public struct Tracer
    {
        public float Start, Seconds, Size, R, G, B;
        public int Shooter;
        public Vec3 From, Velocity, To;
        /// <summary>The curve that leaves the muzzle at the recorded speed and ends where the round ended.</summary>
        public Vec3 At(float t)
        {
            float a = t - Start, u = Seconds > 1e-4f ? a / Seconds : 1f;
            return From + Velocity * a + (To - From - Velocity * Seconds) * (u * u);
        }
    }

    /// <summary>A piece of a unit that was damaged or broke off. Pieces that never were are not recorded.</summary>
    public sealed class Piece
    {
        public struct State { public float T, Health; public bool Loose, Burst, Gone; }
        public string Name = "";
        public readonly List<State> States = new List<State>();
        /// <summary>Where it went after it came loose. Only the samples of this track are used.</summary>
        public readonly Track Path = new Track();

        /// <summary>Full health before the first change.</summary>
        public State StateAt(float t)
        {
            int lo = 0, hi = States.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (States[mid].T <= t) lo = mid + 1; else hi = mid; }
            return lo == 0 ? new State { Health = 100f } : States[lo - 1];
        }
        public bool FliesAt(float t) => Path.Samples.Count > 0 && t >= Path.Start && StateAt(t).Loose;
    }

    /// <summary>A fire, smoke or burst that the game started, on a unit (perhaps on one piece of it) or in the open.</summary>
    public sealed class Burning
    {
        public float T;
        public int Unit = -1, Piece = -1;
        /// <summary>The name of the game's effect.</summary>
        public string Effect = "";
        /// <summary>From the piece or unit it sits on.</summary>
        public Vec3 Offset; public Quat Turn = Quat.Identity;
        /// <summary>On the map.</summary>
        public Vec3 Place;
    }

    /// <summary>A warhead that went off exactly here, as the game told every player in the match. Only in recordings from 0.9.0 on.</summary>
    public struct Detonation { public float T; /// <summary>The track of the missile or bomb, or -1.</summary>
        public int Missile; public Vec3 Place, Normal; public bool Armed, HitArmor, HitGround; }

    /// <summary>
    /// A laser weapon at one moment: whose, which of them, how strong (0 when it goes off), whom it is aimed at, and where the beam ends. That place is
    /// seen from the middle of the target, turned with it, or on the map when there is no target. Hits: whether it touches something there.
    /// </summary>
    public struct Beam { public float T, Power; public int Unit, Number, Target; public bool Hits; public Vec3 End; }

    /// <summary>One of the houses that belong to the map and to nobody, and when it came down.</summary>
    public struct Razed { public float T; public Vec3 Place; }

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
        /// <summary>Whether a building lies in ruins. They can be repaired, and then stand again.</summary>
        public bool LiesAt(float t)
        {
            if (!(t >= DestroyedAt)) return false;
            for (int i = Samples.Count - 1; i >= 0 && Samples[i].T > DestroyedAt + 1f; i--) if (Samples[i].T <= t) return (Samples[i].Flags & SampleFlags.Disabled) != 0;
            return true;
        }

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

        /// <summary>Stick and throttle over time. Empty for old recordings.</summary>
        public readonly List<Controls> Inputs = new List<Controls>();
        /// <summary>The weapons it took off with: "set,hardpoint,mount;" for each.</summary>
        public string Loadout = "";
        /// <summary>Which of those weapons were gone, one bit each, from each moment on.</summary>
        public readonly List<KeyValuePair<float, byte[]>> Spent = new List<KeyValuePair<float, byte[]>>();
        /// <summary>Which bay doors and cargo ramps were being held open, one bit each, from each moment on. Empty for recordings from before 0.12.0.</summary>
        public readonly List<KeyValuePair<float, byte[]>> Doors = new List<KeyValuePair<float, byte[]>>();

        /// <summary>Parts that a mod moves. Empty for recordings from before 0.17.0.</summary>
        public readonly List<PartTrack> Parts = new List<PartTrack>();
        public readonly List<Piece> Pieces = new List<Piece>();
        private Debris debris; private bool looked;
        /// <summary>Its pieces as one picture, or nothing when it did not break up. Worked out when somebody asks for the first time.</summary>
        public Debris Debris { get { if (!looked) { debris = Debris.Of(this); looked = true; } return debris; } }
        /// <summary>By the number of the turret. Empty for recordings from before 0.7.9.</summary>
        public readonly Dictionary<int, List<Turned>> Turrets = new Dictionary<int, List<Turned>>();
        /// <summary>In order of time. Empty for recordings from before 0.7.9.</summary>
        public readonly List<Status> States = new List<Status>();
        public Status? StatusAt(float t)
        {
            int lo = 0, hi = States.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (States[mid].T <= t) lo = mid + 1; else hi = mid; }
            return States.Count == 0 ? (Status?)null : States[Math.Max(0, lo - 1)];
        }

        /// <summary>Whom its pilot had selected from each moment on: the index of a track, or -1 for nobody.</summary>
        public readonly List<KeyValuePair<float, int>> Aims = new List<KeyValuePair<float, int>>();
        public int AimAt(float t)
        {
            int lo = 0, hi = Aims.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (Aims[mid].Key <= t) lo = mid + 1; else hi = mid; }
            return lo == 0 ? -1 : Aims[lo - 1].Value;
        }

        /// <summary>Everybody the pilot had selected from each moment on, in the order in which they were selected. Empty for recordings from before 0.10.0, which only know the first.</summary>
        public readonly List<KeyValuePair<float, int[]>> Picks = new List<KeyValuePair<float, int[]>>();
        public int[] PicksAt(float t)
        {
            int lo = 0, hi = Picks.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (Picks[mid].Key <= t) lo = mid + 1; else hi = mid; }
            return lo == 0 ? new int[0] : Picks[lo - 1].Value;
        }

        /// <summary>For missiles: whom they really steered at from each moment on, -1 for nobody. Empty for recordings from before 0.9.2, which only know the last one.</summary>
        public readonly List<KeyValuePair<float, int>> Locks = new List<KeyValuePair<float, int>>();
        /// <summary>Whether this missile steers at somebody at this moment. Nothing when the recording does not say.</summary>
        public bool? LockedOn(int target, float t)
        {
            if (Locks.Count == 0) return null;
            int now = -1; foreach (var l in Locks) { if (l.Key > t) break; now = l.Value; }
            return now == target;
        }

        internal Motion Motion;   // only while a file is being read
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

        /// <summary>
        /// A missile that was shot down before its warhead was ready does not explode: what is left of it flies on and falls. One
        /// that did explode is not seen moving again.
        /// </summary>
        public bool FellUnexploded => Kind == UnitKind.Missile && LastSample > DestroyedAt + 0.3f && Vec3.Distance(At(DestroyedAt).Pos, At(LastSample).Pos) > 5f;

        /// <summary>
        /// When a burnt-out hulk takes the place of a destroyed vehicle. The game waits five seconds or more with that, so a dead
        /// vehicle on fire suddenly changes its look. Here it happens inside the flash of the explosion. NaN when it was not destroyed.
        /// </summary>
        public float WreckAt()
        {
            if (Kind != UnitKind.Vehicle || float.IsNaN(DestroyedAt)) return float.NaN;
            return DestroyedAt + 0.08f;
        }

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
            p.Rot = Turning(i, u, h, p.Rot);
            return p;
        }

        /// <summary>
        /// The same kind of curve for the rotation. Straight from one sample to the next, a turn changes its speed twenty times a second,
        /// and that is felt in the pilot's seat as a stutter.
        /// </summary>
        private Quat Turning(int i, float u, float h, Quat straight)
        {
            Quat a = Samples[i].Rot, b = Near(Samples[i + 1].Rot, a);
            // Something that tumbles this fast has no smooth way to follow.
            if (a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W < 0.94f) return straight;
            Quat Slope(int k, Quat at)
            {
                int from = k > 0 && Samples[k].T - Samples[k - 1].T < 0.5f ? k - 1 : k, to = k + 1 < Samples.Count && Samples[k + 1].T - Samples[k].T < 0.5f ? k + 1 : k;
                float dt = Samples[to].T - Samples[from].T; if (dt < 1e-4f) return new Quat(0, 0, 0, 0);
                Quat x = Near(Samples[from].Rot, at), y = Near(Samples[to].Rot, at); float s = h / dt; return new Quat((y.X - x.X) * s, (y.Y - x.Y) * s, (y.Z - x.Z) * s, (y.W - x.W) * s);
            }
            Quat m = Slope(i, a), n = Slope(i + 1, b); float u2 = u * u, u3 = u2 * u, c0 = 2 * u3 - 3 * u2 + 1, c1 = u3 - 2 * u2 + u, c2 = 3 * u2 - 2 * u3, c3 = u3 - u2;
            float Mix(float p, float q, float r, float s) => p * c0 + q * c1 + r * c2 + s * c3;
            var f = new Quat(Mix(a.X, m.X, b.X, n.X), Mix(a.Y, m.Y, b.Y, n.Y), Mix(a.Z, m.Z, b.Z, n.Z), Mix(a.W, m.W, b.W, n.W));
            float length = (float)Math.Sqrt(f.X * f.X + f.Y * f.Y + f.Z * f.Z + f.W * f.W); if (length < 0.5f) return straight;
            return new Quat(f.X / length, f.Y / length, f.Z / length, f.W / length);
        }
        private static Quat Near(Quat q, Quat to) => q.X * to.X + q.Y * to.Y + q.Z * to.Z + q.W * to.W < 0f ? new Quat(-q.X, -q.Y, -q.Z, -q.W) : q;

        /// <summary>Stick and throttle at a moment. False when they were not recorded.</summary>
        public bool ControlsAt(float t, out Controls c)
        {
            c = default;
            int lo = 0, hi = Inputs.Count - 1;
            if (hi < 0) return false;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Inputs[mid].T <= t) lo = mid; else hi = mid - 1; }
            c = Inputs[lo];
            if (t <= c.T || lo + 1 >= Inputs.Count) return true;
            var next = Inputs[lo + 1];
            // Unchanged controls are not written down, so a long gap means they moved only at its end.
            float from = Math.Max(c.T, next.T - 0.1f);
            if (t > from) c = Controls.Mix(c, next, (t - from) / Math.Max(1e-4f, next.T - from));
            return true;
        }

        /// <summary>Weapons that were found again as a missile: which one, when it was written down as gone, and when it really left.</summary>
        public readonly List<(int Weapon, float Said, float Real)> Left = new List<(int, float, float)>();
        internal static bool Has(byte[] bits, int weapon) => weapon / 8 < bits.Length && (bits[weapon / 8] >> weapon % 8 & 1) != 0;
        public bool IsSpent(int weapon, float t)
        {
            bool spent = false;
            foreach (var s in Spent) { if (s.Key > t) break; spent = Has(s.Value, weapon); }
            foreach (var l in Left) if (l.Weapon == weapon) { if (t >= l.Real && t < l.Said) return true; if (t >= l.Said && t < l.Real) return false; }
            return spent;
        }

        private List<KeyValuePair<float, bool>> gear;

        /// <summary>Whether the landing gear is down, and how long ago that last changed (infinity if it never did).</summary>
        public bool GearDown(float t, out float since)
        {
            if (gear == null)
            {
                // Finished first and then handed over, because two threads may ask at the same time.
                var made = new List<KeyValuePair<float, bool>>();
                foreach (var s in Samples)
                {
                    bool d = (s.Flags & SampleFlags.GearDown) != 0;
                    if (made.Count == 0 || made[made.Count - 1].Value != d) made.Add(new KeyValuePair<float, bool>(s.T, d));
                }
                gear = made;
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

    /// <summary>Time of day and weather at one moment.</summary>
    public struct Sky
    {
        public float T;
        /// <summary>0 to 24.</summary>
        public float Hour;
        /// <summary>0 is clear, 1 is a storm.</summary>
        public float Clouds;
        public float CloudHeight, CloudX, CloudZ, Turbulence;
        public Vec3 Wind;
        /// <summary>Its day, 0 to 28. NaN when there is none.</summary>
        public float Moon;

        public static Sky Mix(Sky a, Sky b, float u)
        {
            float Between(float x, float y) => x + (y - x) * u;
            // Midnight and new moon are in the middle of a step, not the end of the world.
            float Around(float x, float y, float turn) { float d = y - x; if (d < -turn / 2) d += turn; else if (d > turn / 2) d -= turn; return ((x + d * u) % turn + turn) % turn; }
            return new Sky
            {
                T = Between(a.T, b.T), Hour = Around(a.Hour, b.Hour, 24f), Clouds = Between(a.Clouds, b.Clouds), CloudHeight = Between(a.CloudHeight, b.CloudHeight), CloudX = Between(a.CloudX, b.CloudX), CloudZ = Between(a.CloudZ, b.CloudZ),
                Turbulence = Between(a.Turbulence, b.Turbulence), Wind = a.Wind + (b.Wind - a.Wind) * u, Moon = float.IsNaN(a.Moon) || float.IsNaN(b.Moon) ? a.Moon : Around(a.Moon, b.Moon, 28f)
            };
        }
    }

    /// <summary>What the player wants in the sky instead of what was recorded. What is empty stays as it was.</summary>
    public struct Mood
    {
        public float? Hour, Clouds, Height;
        public bool Any => Hour.HasValue || Clouds.HasValue || Height.HasValue;
        /// <summary>An hour of the player's own stands still, so that shots from different times of a battle have the same light.</summary>
        public Sky Over(Sky s) { if (Hour is float h) s.Hour = (h % 24f + 24f) % 24f; if (Clouds is float c) s.Clouds = Math.Max(0f, Math.Min(1f, c)); if (Height is float y) s.CloudHeight = Math.Max(300f, Math.Min(6000f, y)); return s; }
    }

    public sealed class Recording
    {
        public string Map = "", Mission = "", ModVersion = "", LocalPlayer = "";
        public DateTime StartedUtc = DateTime.UtcNow;
        public readonly List<Track> Tracks = new List<Track>();
        /// <summary>In order of time.</summary>
        public readonly List<Tracer> Tracers = new List<Tracer>();
        public readonly List<Burning> Fires = new List<Burning>();
        /// <summary>Rockets that push an aircraft and stay on it, each as the moment at which it was lit.</summary>
        public readonly List<Burning> Rockets = new List<Burning>();
        /// <summary>Which version of the file it came from.</summary>
        public int Format = ReplayFile.FormatVersion;
        /// <summary>In order of time. From format 9 on every explosion of a warhead is in here, and before that none.</summary>
        public readonly List<Detonation> Detonations = new List<Detonation>();
        public readonly List<Razed> Razed = new List<Razed>();
        /// <summary>Every moment of every laser weapon, in order of time. Empty for recordings from before 0.9.2.</summary>
        public readonly List<Beam> Beams = new List<Beam>();
        /// <summary>In order of time. Empty for recordings from before 0.7.5.</summary>
        public readonly List<Flare> Flares = new List<Flare>();
        /// <summary>In order of time. Empty for recordings from before 0.7.4.</summary>
        public readonly List<Sky> Skies = new List<Sky>();
        /// <summary>Not part of the file: how the sky is shown just now.</summary>
        public Mood Mood;
        public Sky SkyAt(float t) => Mood.Over(RecordedSky(t));
        public Sky RecordedSky(float t)
        {
            int n = Skies.Count, i = Skies.FindIndex(s => s.T > t);
            if (i < 0) return Skies[n - 1];
            return i == 0 ? Skies[0] : Sky.Mix(Skies[i - 1], Skies[i], (t - Skies[i - 1].T) / (Skies[i].T - Skies[i - 1].T));
        }
        public float Duration;
        /// <summary>False when the game stopped before the file was finished. Everything up to then still plays.</summary>
        public bool Complete;
    }
}
