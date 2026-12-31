using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>What this PC needs, learned from renders and kept between them. Seconds.</summary>
    public struct Costs
    {
        public double Frame;     // one update of the whole game world, without smoke
        public double Smoke;     // added to a frame for everything that smokes (times Load)
        public double Draw;      // the processor's part of drawing one pass
        public double Card;      // the graphics card's part of one pass, for one million points of the screen
        public double Picture;   // once for each picture, for one million points of the video
        public bool Learned;     // measured on this PC, not the usual ones
        /// <summary>Measured on an RTX 3080 and a Ryzen 5900X.</summary>
        public static readonly Costs Usual = new Costs { Frame = 0.020, Smoke = 0.0003, Draw = 0.0045, Card = 0.0022, Picture = 0.002 };
    }

    /// <summary>How a video is made. Frames: game frames for each picture. ScreenMP and FilmMP: millions of points of the screen and of the video.</summary>
    public struct Job { public int Fps, Passes, Frames; public double ScreenMP, FilmMP; }

    /// <summary>
    /// How long a video will take. What is known about this PC gives a first guess for every place of the film. Wherever a piece of it has really been
    /// rendered, the guess is set right by what that took, there the most and further away less.
    /// </summary>
    public sealed class Forecast
    {
        private const double Lingers = 15.0, Reach = 9000.0; private const float Always = 10f;   // vapor and shadows cost something even without smoke
        private const double Close = 3.0;       // seconds of film within which two places cost about the same
        private const double Elsewhere = 0.03;  // how much a measurement counts in another shot
        private const double Unlike = 15.0;     // places with other smoke count as if they were further apart, in seconds for a factor of e
        private const double Hiccup = 1.2;      // a measurement this far off (a factor of 3.3) from both its neighbours and the rest is hardly believed
        private const double Recent = 10.0, Carries = 0.0015;   // the pace of the last seconds of film counts everywhere, about like a measurement 13 seconds away in another shot
        private const double Edge = 0.3;        // seconds a trial keeps away from a cut
        private const double Longest = 86400.0; // when nobody said how long the film is

        /// <summary>A piece of the film that was measured. Everything after No is worked out in Weigh.</summary>
        private struct Piece { public double From, To, Seconds; public int No, Shot; public double Level, Log, Alone, Trust, Value; }

        private readonly float[] load; private readonly double each, film, wide; private readonly double[] cuts; private readonly Costs known; private readonly Job job; private float share = 1f;
        private readonly List<Piece> seen = new List<Piece>(); private int count, full = 600, streak; private double streakFrom, last = double.NegativeInfinity;
        private Piece[] pieces = new Piece[0]; private bool weighed; private double places, spread, pace, paceWeight;
        private double[] took = new double[0], doubt = new double[0];   // for every step of the film: seconds for a picture, and how unsure that is. Not a number: not worked out yet

        /// <param name="load">How much smokes in every step of the film, or empty when nobody knows.</param> <param name="each">Seconds of film in a step.</param> <param name="cuts">The seconds of the film where the shot changes.</param>
        public Forecast(float[] load, double each, double[] cuts, Costs known, Job job)
        {
            this.load = load ?? new float[0]; this.each = Real(each) && each > 0 ? each : 0.5; film = this.load.Length > 0 ? this.load.Length * this.each : Longest; this.cuts = Sorted(cuts); this.known = Whole(known); wide = Math.Log(known.Learned ? 1.5 : 2.0);
            job.Fps = Math.Max(1, job.Fps); job.Passes = Math.Max(1, job.Passes); job.Frames = Math.Max(1, job.Frames); job.ScreenMP = Real(job.ScreenMP) ? Math.Max(0, job.ScreenMP) : 0; job.FilmMP = Real(job.FilmMP) ? Math.Max(0, job.FilmMP) : 0; this.job = job;
        }

        /// <summary>In how many of the game frames the smoke is worked out anew. See ShareOf.</summary>
        public float Share { get => share; set { if (share == value) return; share = value; Forget(); } }
        /// <param name="frames">Game frames for each picture.</param> <param name="open">How long the shutter is open, as a share of a picture.</param> <param name="holds">For how many seconds of film smoke is kept.</param>
        public static float ShareOf(int fps, int frames, float open, float holds)
        {
            // The first frame of a picture always needs new smoke, and then the first one after each time it was kept.
            if (frames < 2) return 1f; double step = Math.Max(0.0, open) / fps / frames; double every = step * frames <= holds ? frames : Math.Max(1.0, Math.Ceiling(holds / step - 1e-6)); return (float)(Math.Ceiling(frames / every) / frames);
        }

        /// <summary>How much smokes at a second of the film.</summary>
        public float Load(double at) => load.Length == 0 ? 0f : load[Math.Min(load.Length - 1, (int)(Inside(at) / each))];

        /// <summary>Seconds for one picture, only from what is known about the PC. The processor and the graphics card work side by side.</summary>
        public double Prior(double at) => Math.Max(job.Frames * (known.Frame + known.Smoke * Load(at) * share) + job.Passes * known.Draw, job.Passes * known.Card * job.ScreenMP) + known.Picture * job.FilmMP;

        /// <summary>Measured: each picture between two seconds of the film took this long. The newest measurement of a place replaces older ones.</summary>
        public void Seen(double from, double to, double secondsEach)
        {
            if (!Real(from) || !Real(to) || !Real(secondsEach) || secondsEach <= 0) return; from = Inside(from); to = Inside(to); if (to - from < 1e-6) return; double least = 1.5 / job.Fps;
            for (int i = seen.Count - 1; i >= 0; i--)
            {
                var old = seen[i]; if (old.To <= from + 1e-6 || old.From >= to - 1e-6) continue; seen.RemoveAt(i);
                if (old.To - to > least) { var rest = old; rest.From = to; seen.Insert(i, rest); } if (from - old.From > least) { var rest = old; rest.To = from; seen.Insert(i, rest); }
            }
            count++; if (Math.Abs(from - last) > 0.25) { streak = count; streakFrom = from; } last = to;
            int at = seen.Count; while (at > 0 && seen[at - 1].From > from) at--; seen.Insert(at, new Piece { From = from, To = to, Seconds = secondsEach, No = count }); if (seen.Count > full) Shorten(); Forget();
        }

        /// <summary>Seconds for one picture at a second of the film, as far as is known by now.</summary>
        public double At(double at) { at = Inside(at); return Prior(at) * Ratio(at, out _); }

        /// <summary>Seconds for the pictures between two seconds of the film.</summary>
        public double Between(double from, double to)
        {
            if (!Part(ref from, ref to)) return 0; double all = 0; for (int i = (int)(from / each); i * each < to; i++) { double some = Math.Min(to, (i + 1) * each) - Math.Max(from, i * each); if (some <= 0) continue; Step(i); all += some * took[i]; } return all * job.Fps;
        }

        /// <summary>Between which two times the pictures of a part will most likely take. Wide as long as little of the film was measured, or when the measurements do not agree.</summary>
        public (double Low, double High) Range(double from, double to)
        {
            if (!Part(ref from, ref to)) return (0, 0); double all = 0, unsure = 0, squares = 0, group = 0; int shot = -1, ten = -1;
            for (int i = (int)(from / each); i * each < to; i++)
            {
                double some = Math.Min(to, (i + 1) * each) - Math.Max(from, i * each); if (some <= 0) continue; Step(i); double at = (i + 0.5) * each, cost = some * took[i]; int s = ShotAt(at), t = (int)(at / 10.0);
                if (s != shot || t != ten) { squares += group * group; group = 0; shot = s; ten = t; } group += cost; all += cost; unsure += cost * doubt[i];
            }
            // Errors in different places partly cancel out. What is wrong everywhere does not, and with few measurements that is most of it.
            squares += group * group; double same = 1.0 / (1.0 + places / 2.0), by = Math.Exp(Math.Max(0.04, Math.Sqrt(unsure / all * (same + (1.0 - same) * squares / (all * all))))); all *= job.Fps; return (all / by, all * by);
        }

        // ---- what the measurements say ----

        private void Forget() { weighed = false; for (int i = 0; i < took.Length; i++) took[i] = double.NaN; }
        private void Step(int i)
        {
            if (i >= took.Length) { int was = took.Length; Array.Resize(ref took, Math.Max(i + 1, was * 2)); Array.Resize(ref doubt, took.Length); for (int k = was; k < took.Length; k++) took[k] = double.NaN; }
            if (!double.IsNaN(took[i])) return; double at = Inside((i + 0.5) * each); took[i] = Prior(at) * Ratio(at, out doubt[i]);
        }

        /// <summary>How much a measurement says about a place of the film: all when it was taken right there.</summary>
        private static double Near(double at, double level, int shot, in Piece p) { double d = at < p.From ? p.From - at : at > p.To ? at - p.To : 0, s = Unlike * (level - p.Level); return (shot == p.Shot ? 1.0 : Elsewhere) / (1.0 + (d * d + s * s) / (Close * Close)); }
        private static double Belief(double off) { off /= Hiccup; off *= off; return 1.0 / (1.0 + off * off * off); }
        /// <summary>How unsure a place is, from 0.1 right at a measurement to 1 far away from all of them.</summary>
        private static double Unsure(double weight) => 0.1 + 0.9 / (1.0 + weight / 0.05);

        /// <summary>By how much the first guess is wrong at a place.</summary>
        private double Ratio(double at, out double unsure)
        {
            Weigh(); if (pieces.Length == 0) { unsure = spread; return 1.0; } double level = Math.Log(Prior(at)), weight = 0, sum = 0; int shot = ShotAt(at);
            for (int i = 0; i < pieces.Length; i++) { double w = pieces[i].Alone * pieces[i].Trust * Near(at, level, shot, in pieces[i]); weight += w; sum += w * pieces[i].Value; }
            unsure = spread * Unsure(weight); return Math.Exp((sum + paceWeight * pace) / (weight + paceWeight));
        }

        /// <summary>Decides how much every measurement counts, by letting the others foretell it.</summary>
        private void Weigh()
        {
            if (weighed) return; weighed = true; int n = seen.Count; places = pace = paceWeight = 0; spread = wide * wide; if (pieces.Length != n) pieces = new Piece[n]; if (n == 0) return; seen.CopyTo(pieces); var logs = new double[n + 1];
            for (int i = 0; i < n; i++) { ref var p = ref pieces[i]; double usual = PriorOver(p.From, p.To); p.Shot = ShotAt((p.From + p.To) / 2); p.Level = Math.Log(usual); p.Log = logs[i] = Math.Log(p.Seconds / usual); }
            // The first guess has a vote too: of a single measurement nobody knows whether it was a hiccup.
            Array.Sort(logs); double middle = logs[n / 2];
            for (int i = 0; i < n; i++) { ref var p = ref pieces[i]; double crowd = 0, mid = (p.From + p.To) / 2; for (int k = 0; k < n; k++) crowd += Near(mid, p.Level, p.Shot, in pieces[k]); p.Alone = 1.0 / crowd; p.Trust = Belief(p.Log - middle); }
            double squares = 0; const int rounds = 4;
            for (int round = 1; round <= rounds; round++) for (int i = 0; i < n; i++)
            {
                ref var p = ref pieces[i]; double weight = 0, sum = 0, mid = (p.From + p.To) / 2; for (int k = 0; k < n; k++) { if (k == i) continue; double w = pieces[k].Alone * pieces[k].Trust * Near(mid, p.Level, p.Shot, in pieces[k]); weight += w; sum += w * pieces[k].Log; }
                // Whoever agrees with the neighbours or with the middle of all is believed. A hiccup agrees with neither.
                double fromNear = p.Log - (sum + 1e-4 * middle) / (weight + 1e-4), fromAll = p.Log - middle, off = Math.Abs(fromNear) < Math.Abs(fromAll) ? fromNear : fromAll; p.Trust = Belief(off); p.Value = p.Log - off * (1.0 - p.Trust);
                if (round == rounds) { double w = p.Alone * p.Trust, likely = 1.6 * fromNear; places += w; squares += w * likely * likely / Unsure(weight); }
            }
            // What was assumed before counts like two places.
            if (n >= 3) spread = (squares + 2.0 * wide * wide) / (places + 2.0);
            double all = 0, some = 0; for (int i = 0; i < n; i++) if (pieces[i].No >= streak && pieces[i].To > last - Recent) { double w = pieces[i].Trust * (pieces[i].To - pieces[i].From); all += w; some += w * pieces[i].Value; }
            if (all > 0) { pace = some / all; paceWeight = Carries * Math.Max(0, Math.Min(1, (last - streakFrom - 0.75) / 3.0)); }   // a single trial is no pace yet
        }

        /// <summary>Puts old measurements next to each other together, so that a long film does not slow the estimate down. The middle ones count, so no hiccup gets in.</summary>
        private void Shorten()
        {
            var old = seen.ToArray(); seen.Clear(); var logs = new List<double>(4);
            for (int i = 0, k; i < old.Length; i = k)
            {
                int shot = ShotAt((old[i].From + old[i].To) / 2); for (k = i + 1; k < old.Length && k - i < 4 && old[k].No <= count - 40 && old[k].From - old[k - 1].To < 0.01 && old[k].To - old[i].From <= 12.0 && ShotAt((old[k].From + old[k].To) / 2) == shot;) k++;
                if (k - i < 3 || old[i].No > count - 40) { for (int q = i; q < k; q++) seen.Add(old[q]); continue; }
                logs.Clear(); int no = 0; for (int q = i; q < k; q++) { logs.Add(Math.Log(old[q].Seconds / PriorOver(old[q].From, old[q].To))); no = Math.Max(no, old[q].No); } logs.Sort(); double middle = (logs[(logs.Count - 1) / 2] + logs[logs.Count / 2]) / 2;
                seen.Add(new Piece { From = old[i].From, To = old[k - 1].To, Seconds = Math.Exp(middle) * PriorOver(old[i].From, old[k - 1].To), No = no });
            }
            full = Math.Max(600, seen.Count + 200);
        }

        private double PriorOver(double from, double to) { double all = 0; for (int i = (int)(from / each); i * each < to; i++) { double some = Math.Min(to, (i + 1) * each) - Math.Max(from, i * each); if (some > 0) all += some * Prior((i + 0.5) * each); } return all / (to - from); }
        private int ShotAt(double at) { int low = 0, high = cuts.Length; while (low < high) { int mid = (low + high) / 2; if (cuts[mid] <= at + 1e-6) low = mid + 1; else high = mid; } return low; }
        private double Inside(double at) => double.IsNaN(at) ? 0 : Math.Max(0, Math.Min(film, at));
        private bool Part(ref double from, ref double to) { from = Inside(from); to = Inside(to); return to - from > 1e-9; }
        private static bool Real(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        private static double[] Sorted(double[] cuts) { var all = new List<double>(); if (cuts != null) foreach (double c in cuts) if (Real(c) && c > 0) all.Add(c); all.Sort(); return all.ToArray(); }

        // ---- where to try the film out ----

        /// <summary>Where short trials tell the most: every shot gets one, the longest first when there are too many, long shots get several, in quiet and in smoky parts.</summary>
        public static double[] Places(float[] load, double each, double[] cuts, double from, double to, int most)
        {
            load = load ?? new float[0]; if (!Real(each) || each <= 0) each = 0.5; if (!Real(from) || !Real(to) || most < 1) return new double[0]; from = Math.Max(0, from); if (load.Length > 0) to = Math.Min(to, load.Length * each); if (to - from < 1e-3) return new double[0];
            var shots = new List<(double From, double To)>(); double start = from; foreach (double c in Sorted(cuts)) if (c > start + 1e-3 && c < to - 1e-3) { shots.Add((start, c)); start = c; } shots.Add((start, to));
            int allowed = (int)Math.Min(most, Math.Max(shots.Count, Math.Ceiling((to - from) / 2.0))), given = 0; var order = new int[shots.Count]; for (int i = 0; i < order.Length; i++) order[i] = i; var many = new int[shots.Count]; double Long(int i) => shots[i].To - shots[i].From;
            Array.Sort(order, (a, b) => { int by = Long(b).CompareTo(Long(a)); return by != 0 ? by : a.CompareTo(b); }); for (; given < Math.Min(allowed, order.Length); given++) many[order[given]] = 1;
            for (; given < allowed; given++) { int best = -1; double room = 1.0; for (int i = 0; i < many.Length; i++) { double r = (Long(i) - 2 * Edge) / (many[i] + 1); if (r >= room && (best < 0 || r > room)) { best = i; room = r; } } if (best < 0) break; many[best]++; }
            var all = new List<double>(); for (int i = 0; i < many.Length; i++) if (many[i] > 0) Spread(load, each, shots[i].From, shots[i].To, many[i], all); return all.ToArray();
        }

        /// <summary>Spreads some trials over one shot.</summary>
        private static void Spread(float[] load, double each, double from, double to, int many, List<double> into)
        {
            if (to - from <= 2 * Edge) { into.Add((from + to) / 2); return; } from += Edge; to -= Edge;
            // The shot is cut into as many parts as there are trials. In each of them the place counts that smokes as much as the part does on average, near its middle.
            const int fine = 33; int all = many * fine; double wide = (to - from) / all; var smokes = new double[all]; double least = double.MaxValue, highest = double.MinValue; double Where(int k) => from + (k + 0.5) * wide;
            for (int k = 0; k < all; k++) { double s = load.Length == 0 ? 0 : load[Math.Min(load.Length - 1, (int)(Where(k) / each))]; smokes[k] = s; least = Math.Min(least, s); highest = Math.Max(highest, s); }
            var picks = new int[many]; for (int i = 0; i < many; i++)
            {
                double mean = 0, best = double.MaxValue; for (int k = i * fine; k < (i + 1) * fine; k++) mean += smokes[k] / fine;
                for (int k = i * fine; k < (i + 1) * fine; k++) { double off = Math.Abs(smokes[k] - mean) / (Math.Abs(mean) + 1) + 0.1 * Math.Abs(k - i * fine - fine / 2) / fine; if (off < best) { best = off; picks[i] = k; } }
            }
            // When all of them ended up in the smoke, or all outside, one moves to the longest part of the other kind.
            if (many > 1 && highest > least * 1.25 + 1) { double half = (least + highest) / 2; int smoky = 0; foreach (int k in picks) if (smokes[k] > half) smoky++; if (smoky == 0 || smoky == many) { bool want = smoky == 0; int run = 0, longest = 0, end = 0; for (int k = 0; k < all; k++) { run = smokes[k] > half == want ? run + 1 : 0; if (run > longest) { longest = run; end = k; } } int mid = end - longest / 2; if (longest * 30 >= all) picks[mid / fine] = mid; } }
            double before = double.NegativeInfinity; foreach (int k in picks) { double at = Where(k); if (at - before < Edge) continue; into.Add(at); before = at; }
        }

        // ---- what this PC needs ----

        /// <summary>Mixes what a render has shown into what was known. Whatever was never measured before is replaced.</summary>
        /// <param name="weight">From 0 to 1, by how much was rendered.</param>
        public static Costs Learn(Costs old, Costs seen, double weight)
        {
            var all = Whole(old); if (!(weight > 0)) return all; weight = Math.Min(1.0, weight); bool any = false; var usual = Costs.Usual;
            double Mix(double was, double now, double first, double low, double high) { if (!Sane(now, low, high)) return was; any = true; return !old.Learned || Math.Abs(was / first - 1) < 1e-6 ? now : Math.Exp((1 - weight) * Math.Log(was) + weight * Math.Log(now)); }
            all.Frame = Mix(all.Frame, seen.Frame, usual.Frame, 0.0003, 3); all.Smoke = Mix(all.Smoke, seen.Smoke, usual.Smoke, 1e-7, 0.05); all.Draw = Mix(all.Draw, seen.Draw, usual.Draw, 0.00005, 1); all.Card = Mix(all.Card, seen.Card, usual.Card, 0.00002, 1); all.Picture = Mix(all.Picture, seen.Picture, usual.Picture, 0.00001, 1); all.Learned |= any; return all;
        }
        private static bool Sane(double x, double low, double high) => x >= low && x <= high;
        /// <summary>The same with the usual number wherever one is missing or makes no sense.</summary>
        private static Costs Whole(Costs c)
        {
            var u = Costs.Usual; if (!Sane(c.Frame, 0.0003, 3)) c.Frame = u.Frame; if (!Sane(c.Smoke, 1e-7, 0.05)) c.Smoke = u.Smoke; if (!Sane(c.Draw, 0.00005, 1)) c.Draw = u.Draw; if (!Sane(c.Card, 0.00002, 1)) c.Card = u.Card; if (!Sane(c.Picture, 0.00001, 1)) c.Picture = u.Picture; return c;
        }

        /// <summary>Counts what smokes near the camera's aircraft in every half second of a film: flares burn long after they are thrown, and a missile draws a long trail.</summary>
        public static float[] Loads(Recording rec, Edit edit, double each)
        {
            var all = new float[Math.Max(1, (int)Math.Ceiling(edit.Length / each))]; var missiles = new List<Track>(); foreach (var k in rec.Tracks) if (k.Kind == UnitKind.Missile) missiles.Add(k);
            for (int i = 0; i < all.Length; i++)
            {
                var (shot, into) = edit.At((float)((i + 0.5) * each)); if (shot < 0) continue; var s = edit.Shots[shot]; float t = s.Time(into), sum = Always; if (s.Unit < 0 || s.Unit >= rec.Tracks.Count) continue; var at = rec.Tracks[s.Unit].At(t).Pos;
                foreach (var f in rec.Flares) if (f.T <= t && f.T > t - Lingers && Vec3.Distance(f.From, at) < Reach) sum += 1f;
                int fires = 0; foreach (var f in rec.Fires) if (f.T <= t && f.T > t - 120f && f.Unit >= 0 && f.Unit < rec.Tracks.Count && ++fires <= 40) { if (Vec3.Distance(rec.Tracks[f.Unit].At(t).Pos, at) < Reach) sum += 1.5f; else fires--; }
                foreach (var m in missiles) { if (t < m.Start || t > m.Start + 60f) continue; bool flies = m.AliveAt(t); if (Vec3.Distance(m.At(t).Pos, at) < Reach) sum += flies ? 5f : 2f; }
                all[i] = sum;
            }
            return all;
        }
    }
}
