using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// How long a video will take. A pass costs a fixed time, and more for everything that smokes in view. Both numbers are learned from every
    /// second of film that is rendered, so the guess gets better while it runs, and the next one starts with what was learned.
    /// </summary>
    public sealed class Forecast
    {
        public const double UsualPass = 0.015, UsualSmoke = 0.0025;
        private const double Lingers = 15.0, Reach = 9000.0; private const float Always = 10f;   // vapor and shadows cost something even without smoke
        private readonly float[] load; private readonly double each; private double n, sx, sy, sxx, sxy; private readonly double pass0, smoke0;
        /// <summary>Seconds for each pass, without smoke and for every thing that smokes.</summary>
        public double Pass { get; private set; } public double Smoke { get; private set; }

        /// <param name="load">How much smokes in every step of the film.</param> <param name="each">Seconds of film in a step.</param>
        public Forecast(float[] load, double each, double pass, double smoke) { this.load = load; this.each = each; Pass = pass0 = pass > 0 ? pass : UsualPass; Smoke = smoke0 = smoke > 0 ? smoke : UsualSmoke; }
        public float Load(double film) => load.Length == 0 ? 0f : Share * load[(int)Math.Max(0, Math.Min(load.Length - 1, film / each))];
        /// <summary>In how many of the passes the smoke is worked out. In the best quality that is about every fourth, in the lower ones every single one.</summary>
        public float Share = 1f;
        /// <param name="open">How long the shutter is open, as a share of a picture.</param> <param name="holds">For how many seconds of film smoke is kept.</param>
        public static float ShareOf(int fps, int passes, float open, float holds) => passes < 2 ? 1f : Math.Min(1f, ((float)Math.Floor(open / fps / holds) + 1f) / passes);

        /// <summary>What a pass took at a second of the film.</summary>
        public void Learn(double film, double seconds)
        {
            // What it knew before counts like a few steps of film, once without and once with a lot of smoke.
            if (n == 0) foreach (double x0 in new[] { 0.0, 60.0 }) Add(x0, pass0 + smoke0 * x0, 1.5);
            Add(Load(film), seconds, 1); double d = n * sxx - sx * sx; if (d < 1e-6) return; double b = (n * sxy - sx * sy) / d; b = Math.Max(0.00002, Math.Min(0.02, b)); Smoke = b; Pass = Math.Max(0.002, (sy - b * sx) / n);
        }
        private void Add(double x, double y, double w) { n += w; sx += w * x; sy += w * y; sxx += w * x * x; sxy += w * x * y; }

        /// <summary>Seconds for the pictures between two seconds of the film.</summary>
        public double Between(double from, double to, int fps, int passes, double passExtra, double picture)
        {
            double all = 0; for (double t = from; t < to - 1e-9;) { double next = Math.Min(to, (Math.Floor(t / each + 1e-6) + 1) * each); all += (next - t) * fps * (passes * (Pass + Smoke * Load(t) + passExtra) + picture); t = next; } return all;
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
