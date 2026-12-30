using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Debrief.Core
{
    /// <summary>Where a camera is, which way it looks and how wide: on the map, or as the aircraft that it is fixed to sees it.</summary>
    public struct View
    {
        public Vec3 At; public Quat Turn; public float Lens;
        /// <summary>Between two views, u from 0 to 1, with a soft start and a soft end.</summary>
        public static View Between(View a, View b, float u)
        {
            u = Math.Max(0f, Math.Min(1f, u)); u = u * u * u * (u * (u * 6f - 15f) + 10f);
            // By its logarithm, so that a zoom goes at an even pace for the eye.
            return new View { At = a.At + (b.At - a.At) * u, Turn = Quat.Slerp(a.Turn, b.Turn, u), Lens = (float)Math.Exp(Math.Log(a.Lens) + (Math.Log(b.Lens) - Math.Log(a.Lens)) * u) };
        }
    }

    /// <summary>One shot of an edit: a piece of the recording, seen by one camera.</summary>
    public sealed class EditShot
    {
        /// <summary>The piece of the recording, in its own seconds.</summary>
        public float From, To;
        public CameraKind Camera; public int Unit = -1, Look = -1; public bool Together;
        /// <summary>How fast it plays at its beginning and at its end. 1 is as fast as it was.</summary>
        public float Pace = 1f, PaceTo = 1f;
        /// <summary>For cameras that follow: how the player had turned them and zoomed.</summary>
        public float Yaw, Pitch, Zoom = 1f;
        /// <summary>For the free and for custom cameras: where it is, and where it goes until the end, if it moves.</summary>
        public View? View, Goal;
        /// <summary>Track Following: which unit the camera stays with on its way, and the times for which its two places were set.</summary>
        public Follow Follow; public int Tracked = -1; public float TrackFrom, TrackTo;
        /// <summary>Where a camera is that goes from its first place to its second one.</summary>
        public View Seen(float film, Func<int, Track> unit)
        {
            var from = View ?? default; if (!(Goal is View to)) return from; float u = Length > 0f ? film / Length : 0f;
            return Follow == Follow.Off ? Core.View.Between(from, to, u) : Following.At(from, to, Follow, unit(Tracked), TrackFrom, TrackTo, Time(film), u);
        }
        /// <summary>The time that the camera was planned for. Trimming does not change it, so the crew on the ground stays where it was.</summary>
        public float PlanFrom, PlanTo;
        /// <summary>The name of a custom camera, only to show it.</summary>
        public string Named = "";

        public const float Shortest = 0.3f, Slowest = 0.1f, Fastest = 4f;
        /// <summary>Places in between with a speed of their own: a time in the recording, and how fast it plays there. In order of time, never changed in place.</summary>
        public (float T, float Pace)[] Points = new (float, float)[0];

        /// <summary>Pieces of the shot in which the speed changes evenly.</summary>
        private IEnumerable<(float From, float To, float Pace, float PaceTo)> Pieces()
        {
            float at = From, pace = Pace;
            foreach (var p in Points) { if (p.T <= at + 0.001f || p.T >= To - 0.001f) continue; yield return (at, p.T, pace, p.Pace); at = p.T; pace = p.Pace; }
            yield return (at, To, pace, PaceTo);
        }
        private static float Lasts(float l, float a, float b) => l <= 0f ? 0f : Math.Abs(b - a) < 0.001f ? l / a : l * (float)Math.Log(b / a) / (b - a);
        /// <summary>How long it is in the finished film.</summary>
        public float Length { get { if (Points.Length == 0) return Lasts(To - From, Pace, PaceTo); float all = 0f; foreach (var p in Pieces()) all += Lasts(p.To - p.From, p.Pace, p.PaceTo); return all; } }
        /// <summary>The time in the recording, so many seconds of film after the beginning of the shot.</summary>
        public float Time(float film)
        {
            if (To <= From) return From;
            foreach (var p in Pieces())
            {
                float l = p.To - p.From, lasts = Lasts(l, p.Pace, p.PaceTo); if (film > lasts) { film -= lasts; continue; }
                float d = p.PaceTo - p.Pace, at = Math.Abs(d) < 0.001f ? film * p.Pace : l * p.Pace * ((float)Math.Exp(film * d / l) - 1f) / d;
                return Math.Max(p.From, Math.Min(p.To, p.From + at));
            }
            return To;
        }
        /// <summary>The other way round: how many seconds of film after its beginning a time of the recording is shown.</summary>
        public float Film(float time)
        {
            float all = 0f;
            foreach (var p in Pieces()) { if (time >= p.To) { all += Lasts(p.To - p.From, p.Pace, p.PaceTo); continue; } if (time <= p.From) return all; float u = (time - p.From) / (p.To - p.From); return all + Lasts(time - p.From, p.Pace, p.Pace + (p.PaceTo - p.Pace) * u); }
            return all;
        }
        public float PaceAt(float time)
        {
            if (To <= From) return Pace;
            foreach (var p in Pieces()) if (time <= p.To) return p.Pace + (p.PaceTo - p.Pace) * Math.Max(0f, Math.Min(1f, (time - p.From) / (p.To - p.From)));
            return PaceTo;
        }
        /// <summary>Normal speed, slow around one moment, and normal again.</summary>
        public void SlowAround(float moment, float pace = 0.3f)
        {
            Points = new[] { (moment - 1.1f, 1f), (moment - 0.5f, pace), (moment + 0.9f, pace), (moment + 1.6f, 1f) }; Pace = PaceTo = 1f;
            // A shot that begins or ends inside the slow part does so slowly.
            if (From > Points[0].T) Pace = Bend(From); if (To < Points[3].T) PaceTo = Bend(To);
        }
        private float Bend(float t) { for (int i = 1; i < Points.Length; i++) if (t <= Points[i].T && t >= Points[i - 1].T) return Points[i - 1].Pace + (Points[i].Pace - Points[i - 1].Pace) * (t - Points[i - 1].T) / (Points[i].T - Points[i - 1].T); return 1f; }
        public EditShot Copy() => (EditShot)MemberwiseClone();
    }

    /// <summary>
    /// A film made out of a recording: which pieces of it, in which order, from which cameras. It only refers to the recording, so it is a
    /// small text file. Where everything is at any second of the film follows from the file alone.
    /// </summary>
    public sealed class Edit
    {
        public const string Extension = ".edit"; public const int Format = 1;
        public string Name = "", Recording = "", Print = "", Version = "";
        public readonly List<EditShot> Shots = new List<EditShot>();

        public float Length => Shots.Sum(s => s.Length);
        /// <summary>When a shot begins in the film.</summary>
        public float Start(int shot) { float t = 0f; for (int i = 0; i < shot && i < Shots.Count; i++) t += Shots[i].Length; return t; }

        /// <summary>Which shot is on the screen at a second of the film, and how far into it. -1 for an empty edit.</summary>
        public (int Shot, float Into) At(float film)
        {
            film = Math.Max(0f, film);
            for (int i = 0; i < Shots.Count; i++) { float l = Shots[i].Length; if (film < l || i == Shots.Count - 1) return (i, Math.Min(film, l)); film -= l; }
            return (-1, 0f);
        }

        /// <summary>Tells one recording from another, whatever its file is called.</summary>
        public static string PrintOf(Recording r)
        {
            uint h = 2166136261; void Add(string s) { foreach (char c in s) { h ^= c; h *= 16777619; } h ^= 31; h *= 16777619; }
            string N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            Add(r.Map); Add(N(r.Duration)); Add(r.Tracks.Count.ToString(CultureInfo.InvariantCulture)); foreach (var k in r.Tracks.Take(200)) { Add(k.ModelKey); Add(N(k.Start)); }
            return h.ToString("x8");
        }

        public void Save(string path)
        {
            // First beside the old file and then in its place, so that a crash does not cost anybody their work.
            Directory.CreateDirectory(Path.GetDirectoryName(path)); string next = path + ".new"; File.WriteAllLines(next, Write(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path); File.Move(next, path);
        }
        public static Edit Load(string path) => Read(File.ReadAllLines(path));

        public string[] Write()
        {
            string N(float v) => v.ToString("0.######", CultureInfo.InvariantCulture); string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            string See(string what, View v) => string.Join("\t", what, N(v.At.X), N(v.At.Y), N(v.At.Z), N(v.Turn.X), N(v.Turn.Y), N(v.Turn.Z), N(v.Turn.W), N(v.Lens));
            var all = new List<string> { "debrief edit\t" + Format, "made with\t" + Clean(Version), "name\t" + Clean(Name), "recording\t" + Clean(Recording), "print\t" + Clean(Print) };
            foreach (var s in Shots)
            {
                all.Add("shot\t" + N(s.From) + "\t" + N(s.To)); all.Add("camera\t" + s.Camera + "\t" + Clean(s.Named)); all.Add("unit\t" + s.Unit + "\t" + s.Look); all.Add("speed\t" + N(s.Pace) + "\t" + N(s.PaceTo) + string.Concat(s.Points.Select(p => "\t" + N(p.T) + "\t" + N(p.Pace))));
                all.Add("planned\t" + N(s.PlanFrom) + "\t" + N(s.PlanTo) + "\tNone\t" + (s.Together ? 1 : 0)); all.Add("turned\t" + N(s.Yaw) + "\t" + N(s.Pitch) + "\t" + N(s.Zoom));
                if (s.View is View v) all.Add(See("view", v)); if (s.Goal is View g) { all.Add(See("goal", g)); if (s.Follow != Follow.Off) all.Add("track\t" + s.Follow + "\t" + s.Tracked + "\t" + N(s.TrackFrom) + "\t" + N(s.TrackTo)); }
            }
            return all.ToArray();
        }

        public static Edit Read(IEnumerable<string> lines)
        {
            Edit e = null; EditShot s = null;
            foreach (var line in lines)
            {
                var p = line.Split('\t'); string S(int i) => i < p.Length ? p[i].Trim() : "";
                float F(int i, float other = 0f) => float.TryParse(S(i), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsNaN(v) && !float.IsInfinity(v) ? v : other;
                int I(int i, int other) => int.TryParse(S(i), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : other;
                if (e == null)
                {
                    if (S(0) != "debrief edit") throw new InvalidDataException("This is not a Debrief cinematic."); if (I(1, 0) > Format) throw new InvalidDataException("It was made with a newer version of Debrief.");
                    e = new Edit(); continue;
                }
                View See() { var q = new Quat(F(4), F(5), F(6), F(7)); return new View { At = new Vec3(F(1), F(2), F(3)), Turn = q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W < 0.5f ? Quat.Identity : q.Normalized, Lens = Math.Max(5f, Math.Min(100f, F(8, 50f))) }; }
                float Pace(int i) => Math.Max(EditShot.Slowest, Math.Min(EditShot.Fastest, F(i, 1f)));
                switch (S(0))
                {
                    case "made with": e.Version = S(1); break;
                    case "name": e.Name = S(1); break;
                    case "recording": e.Recording = S(1); break;
                    case "print": e.Print = S(1); break;
                    case "shot": s = new EditShot { From = Math.Max(0f, F(1)) }; s.To = Math.Max(s.From + EditShot.Shortest, F(2)); s.PlanFrom = s.From; s.PlanTo = s.To; e.Shots.Add(s); break;
                    case "camera": if (s != null) { if (Enum.TryParse(S(1), out CameraKind k) && Enum.IsDefined(typeof(CameraKind), k)) s.Camera = k == CameraKind.Movie ? CameraKind.TV : k; s.Named = S(2); } break;
                    case "unit": if (s != null) { s.Unit = I(1, -1); s.Look = I(2, -1); } break;
                    case "speed": if (s != null) { s.Pace = Pace(1); s.PaceTo = Pace(2); var all = new List<(float T, float Pace)>(); for (int i = 3; i + 1 < p.Length && i < 40; i += 2) if (F(i, -1f) is float t && t >= 0f && (all.Count == 0 || t > all[all.Count - 1].T)) all.Add((t, Pace(i + 1))); s.Points = all.ToArray(); } break;
                    case "planned": if (s != null) { s.PlanFrom = F(1, s.From); s.PlanTo = Math.Max(s.PlanFrom + EditShot.Shortest, F(2, s.To)); s.Together = S(4) == "1"; } break;
                    case "turned": if (s != null) { s.Yaw = F(1); s.Pitch = F(2); s.Zoom = Math.Max(0.02f, F(3, 1f)); } break;
                    case "view": if (s != null) s.View = See(); break;
                    case "goal": if (s != null) s.Goal = See(); break;
                    case "track": if (s != null && Enum.TryParse(S(1), out Follow f) && Enum.IsDefined(typeof(Follow), f)) { s.Follow = f; s.Tracked = I(2, -1); s.TrackFrom = F(3, s.From); s.TrackTo = F(4, s.To); } break;
                }
            }
            if (e == null) throw new InvalidDataException("The file is empty."); return e;
        }
    }
}
