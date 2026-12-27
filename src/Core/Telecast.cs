using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// A television crew on the ground. It stands somewhere with a free view, finds the aircraft with a wide lens and zooms in on it.
    /// When something is fired it swings over to that and stays with it until it hits, if the place of the hit can be seen from a
    /// place where a crew could stand. Where it stands and what it films follows from the recording alone, so every moment always
    /// looks the same, also paused or backwards.
    /// </summary>
    public sealed class Telecast
    {
        /// <summary>What the crew needs to know about the map.</summary>
        public sealed class Land
        {
            /// <summary>The height of whatever one can stand on.</summary>
            public Func<float, float, float> Height = (x, z) => 0f;
            /// <summary>Whether nothing is between a camera and a place. The last number is how close to that place no longer matters.</summary>
            public Func<Vec3, Vec3, float, bool> Sees = (from, to, near) => true;
            /// <summary>Flat roofs of buildings, which make good places to stand.</summary>
            public List<Vec3> Roofs = new List<Vec3>();
            /// <summary>Whether a camera cannot stand here.</summary>
            public Func<Vec3, bool> Taken = at => false;
        }

        /// <summary>One place to stand, for some time. With a shot it also looks at what was fired.</summary>
        public sealed class Stand
        {
            public float From, To; public Track Subject; public Shot Shot;
            /// <summary>Whether it starts with whoever fires, and whether it stays until the hit.</summary>
            public bool Launch, Hit;
            /// <summary>What else arrives at the same place while the crew is still there, in order of time.</summary>
            public List<Shot> More = new List<Shot>();
            public Vec3 Place;
            /// <summary>How much of what happens can be seen from here, 0 to 1. With too little of it another camera is better.</summary>
            public float Seen;
            public bool Works => Seen >= 0.34f;
        }

        /// <summary>A stretch of time, planned before anybody looks for a place to stand.</summary>
        public struct Piece { public float From, To; public Shot Shot; public bool Launch, Hit; }

        /// <summary>One picture: from where, which way, and what is filmed there.</summary>
        public struct View { public Stand Stand; public Vec3 Place, Way; public float Lens, Distance; public Track Main; public Vec3 At; }

        /// <summary>A flight up to this long is followed all the way. Of a longer one the start and the end are shown.</summary>
        public const float Whole = 20f;
        private const float Before = 2.5f, Start = 5.5f, Last = 8f, Tallest = 1.8f, Narrowest = 0.4f, Widest = 60f;
        private readonly Recording rec; private readonly Analysis analysis; private readonly Func<Shot, Strike> strikeOf; private readonly Land land;
        private readonly Dictionary<Track, List<Piece>> plans = new Dictionary<Track, List<Piece>>();
        private readonly Dictionary<(Track, float, float, Shot), List<Stand>> stands = new Dictionary<(Track, float, float, Shot), List<Stand>>();

        public Telecast(Recording rec, Analysis analysis, Func<Shot, Strike> strikeOf, Land land) { this.rec = rec; this.analysis = analysis; this.strikeOf = strikeOf; this.land = land; }

        // ---- when ----

        private float Ends(Shot s) => Math.Min(s.End, s.Weapon.LastSample);

        /// <summary>What to film of a unit from beginning to end: what it fires, and its own way in between.</summary>
        public List<Piece> Plan(Track k)
        {
            if (plans.TryGetValue(k, out var done)) return done;
            var wanted = new List<Piece>();
            foreach (var s in analysis.Shots)
            {
                if (s.Shooter != k && s.Weapon != k || s.Weapon.Samples.Count < 2) continue;
                float hit = Ends(s); var strike = strikeOf(s);
                if (s.Weapon == k) { if (strike != null) wanted.Add(new Piece { From = Math.Max(s.Launch, hit - Last), To = strike.To, Shot = s, Hit = true }); continue; }
                if (strike != null && hit - s.Launch <= Whole) wanted.Add(new Piece { From = s.Launch - Before, To = strike.To, Shot = s, Launch = true, Hit = true });
                else
                {
                    wanted.Add(new Piece { From = s.Launch - Before, To = Math.Min(s.Launch + Start, hit + 1f), Shot = s, Launch = true });
                    if (strike != null) wanted.Add(new Piece { From = hit - Last, To = strike.To, Shot = s, Hit = true });
                }
            }
            // Several at the same target are one event. The crew stays with that place until the last one is in, and does not hurry
            // back into the sky for each of them.
            for (int i = 0; i < wanted.Count; i++) if (wanted[i].Hit) { var w = wanted[i]; w.To = Salvo(w.Shot, w.To).Item2; wanted[i] = w; }
            var plan = new List<Piece>(); float from = Math.Max(0f, k.Start), at = from, end = Math.Max(rec.Duration, from + 1f);
            foreach (var w in wanted.OrderBy(w => w.From))
            {
                var p = w;
                if (p.From < at)
                {
                    // Still busy with the one before. A launch that is only just missed the start of can begin late; of any other the hit may still come.
                    if (p.Launch && p.Shot.Launch - 0.6f >= at) p.From = at;
                    else if (p.Hit && Ends(p.Shot) - 3f >= at) { p.Launch = false; p.From = Math.Max(at, Ends(p.Shot) - Last); }
                    else continue;
                }
                Quiet(plan, ref at, p.From); p.From = at; plan.Add(p); at = p.To;
            }
            Quiet(plan, ref at, end);
            return plans[k] = plan;
        }

        /// <summary>What else hits the same place shortly after a shot, and until when that lasts.</summary>
        private (List<Shot>, float) Salvo(Shot first, float until)
        {
            var more = new List<Shot>(); var one = strikeOf(first); if (one == null) return (more, until);
            float at = Ends(first);
            foreach (var s in analysis.Shots.OrderBy(Ends))
            {
                float hit = s.Weapon.Samples.Count < 2 ? 0f : Ends(s);
                if (s == first || hit < at || hit > until + 3f || s.Shooter != first.Shooter && s.Target != first.Target) continue;
                var other = strikeOf(s); if (other == null || s.Target != first.Target && Vec3.Distance(other.Middle(hit), one.Middle(hit)) > 220f) continue;
                more.Add(s); until = Math.Max(until, other.To);
            }
            return (more, until);
        }

        /// <summary>Nothing is fired: a new place every now and then.</summary>
        private static void Quiet(List<Piece> plan, ref float at, float until)
        {
            float gap = until - at; if (gap <= 0.01f) return;
            // Too short to find anything: the piece before lasts a little longer.
            if (gap < 2.5f && plan.Count > 0) { var p = plan[plan.Count - 1]; p.To = until; plan[plan.Count - 1] = p; at = until; return; }
            int n = Math.Max(1, (int)Math.Round(gap / 12f)); float each = gap / n;
            for (int i = 0; i < n; i++) plan.Add(new Piece { From = at + i * each, To = i == n - 1 ? until : at + (i + 1) * each });
            at = until;
        }

        // ---- where ----

        /// <summary>Who stands where at a moment of the unit's own plan.</summary>
        public Stand At(Track k, float t)
        {
            var plan = Plan(k); int lo = 0, hi = plan.Count - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (plan[mid].From <= t) lo = mid; else hi = mid - 1; }
            return Of(Cover(k, plan[lo]), t);
        }

        /// <summary>The same for one shot of the director.</summary>
        public Stand At(Track k, float t, float from, float to, Shot shot) =>
            Of(Cover(k, new Piece { From = from, To = to, Shot = shot, Launch = shot != null && shot.Launch >= from, Hit = shot != null && strikeOf(shot) != null && Ends(shot) < to }), t);

        private static Stand Of(List<Stand> all, float t) { for (int i = all.Count - 1; i > 0; i--) if (t >= all[i].From) return all[i]; return all[0]; }

        private List<Stand> Cover(Track k, Piece p)
        {
            var key = (k, p.From, p.To, p.Shot); if (stands.TryGetValue(key, out var done)) return done;
            var all = new List<Stand>();
            if (p.Shot == null) all.Add(Along(k, p.From, p.To));
            else
            {
                float launch = p.Shot.Launch, hit = Ends(p.Shot);
                if (p.Launch && p.Hit)
                {
                    // One place that sees it all, or else one for each end of the flight.
                    var one = Watch(k, p.Shot, p.From, p.To, true, true);
                    if (one != null) all.Add(one);
                    else
                    {
                        float split = Math.Max(launch + 2f, hit - 7f); var second = hit - split > 1.5f ? Watch(k, p.Shot, split, p.To, false, true) : null;
                        if (second != null) { all.Add(Watch(k, p.Shot, p.From, split, true, false)); all.Add(second); }
                        else Leave(all, k, p);
                    }
                }
                else if (p.Hit) all.Add(Watch(k, p.Shot, p.From, p.To, false, true) ?? Along(k, p.From, p.To));
                else all.Add(Watch(k, p.Shot, p.From, p.To, true, false));
            }
            return stands[key] = all;
        }

        /// <summary>The hit cannot be seen from anywhere: the launch, and then back to whoever fired.</summary>
        private void Leave(List<Stand> all, Track k, Piece p)
        {
            float until = Math.Min(p.To, p.Shot.Launch + 4.5f); all.Add(Watch(k, p.Shot, p.From, until, true, false));
            if (p.To - until < 2.5f) { all[0].To = p.To; return; }
            int n = Math.Max(1, (int)Math.Round((p.To - until) / 12f)); float each = (p.To - until) / n;
            for (int i = 0; i < n; i++) all.Add(Along(k, until + i * each, until + (i + 1) * each));
        }

        private struct Spot { public Vec3 At; public float Near, Weight; public bool Must; }

        /// <summary>Beside the way of a unit.</summary>
        private Stand Along(Track k, float from, float to)
        {
            var spots = new List<Spot>(); float near = k.Size * 0.6f + 3f;
            for (int i = 0; i < 7; i++) spots.Add(new Spot { At = Up(k, from + (to - from) * i / 6f), Near = near, Weight = 1f });
            float speed = Vec3.Distance(spots[0].At, spots[6].At) / Math.Max(1f, to - from), room = Math.Max(35f, Math.Min(450f, k.Size * 4f + speed * 1.1f));
            var s = new Stand { From = from, To = to, Subject = k };
            Search(s, spots, new[] { spots[3].At, spots[4].At, spots[2].At }, room, Math.Max(Math.Max(20f, k.Size * 2f), speed * 0.7f), default, 0f, float.PositiveInfinity);
            return s;
        }

        /// <summary>For something that is fired. Nothing when the hit is wanted and cannot be seen.</summary>
        private Stand Watch(Track k, Shot s, float from, float to, bool launch, bool hit)
        {
            var spots = new List<Spot>(); var w = s.Weapon; var shooter = s.Shooter ?? w; float near = shooter.Size * 0.6f + 3f, end = Ends(s); var strike = hit ? strikeOf(s) : null;
            Vec3 fired = Up(shooter, s.Launch), arrives = hit ? strike.Middle(end) + new Vec3(0, 2, 0) : Up(w, Math.Min(end, to)); float room;
            float first = launch ? s.Launch : from, last = hit ? end : Math.Min(end, to);
            if (launch) { spots.Add(new Spot { At = Up(shooter, Math.Max(from, s.Launch - 1.5f)), Near = near, Weight = 1f }); spots.Add(new Spot { At = fired, Near = near, Weight = 2f }); }
            foreach (float u in new[] { 0.15f, 0.4f, 0.7f, 0.95f }) spots.Add(new Spot { At = w.At(first + (last - first) * u).Pos, Near = 4f, Weight = 1f });
            var made = new Stand { From = from, To = to, Subject = k, Shot = s, Launch = launch, Hit = hit };
            if (hit) made.More = Salvo(s, strike.To).Item1.Where(x => Ends(x) < to).ToList();
            Vec3[] around;
            if (hit)
            {
                spots.Add(new Spot { At = arrives, Near = (s.Target?.Size ?? 5f) * 0.6f + 5f, Weight = 3f, Must = true });
                float apart = launch ? Vec3.Distance(fired, arrives) : 0f; room = Math.Max(strike.Room * 1.6f, launch ? Math.Min(2500f, apart * 0.35f) : 350f);
                around = launch ? new[] { arrives, (fired + arrives) * 0.5f, fired } : new[] { arrives };
                Search(made, spots, around, room, 25f, arrives, strike.Room * 1.15f, launch ? 7000f : float.PositiveInfinity);
                return made.Seen > 0f ? made : null;
            }
            float speed = shooter.At(s.Launch).Vel.Length; room = Math.Max(45f, Math.Min(450f, shooter.Size * 4f + speed * 1.1f));
            Search(made, spots, new[] { fired, spots[2].At }, room, Math.Max(Math.Max(20f, shooter.Size * 2f), speed * 0.7f), default, 0f, float.PositiveInfinity);
            return made;
        }

        private static Vec3 Up(Track k, float t) => k.At(t).Pos + new Vec3(0, Math.Max(1f, Math.Min(4f, k.Size * 0.12f)), 0);

        /// <summary>Tries many places around some middles, best looking first, and takes the one from where most can be seen.</summary>
        /// <param name="blast">Where something explodes, and how far away from it to stay.</param>
        /// <param name="reach">How far away anything may be, on top of its height.</param>
        private void Search(Stand s, List<Spot> spots, Vec3[] around, float room, float least, Vec3 blast, float clear, float reach)
        {
            var tries = new List<(float Score, Vec3 At)>(); int seed = (int)(s.From * 7f) + s.Subject.Index * 13;
            var going = (spots[spots.Count - 1].At - spots[0].At); going.Y = 0; going = going.Normalized;
            for (int c = 0; c < around.Length; c++)
                foreach (float far in new[] { 0.6f, 1f, 1.8f, 3.5f })
                    for (int i = 0; i < 16; i++)
                    {
                        double a = (i + 0.5 * (c & 1)) * Math.PI / 8; float x = around[c].X + (float)Math.Sin(a) * room * far, z = around[c].Z + (float)Math.Cos(a) * room * far;
                        float ground = land.Height(x, z); var at = new Vec3(x, Math.Max(0f, ground) + Tallest, z);
                        if (clear > 0f && Vec3.Distance(at, blast) < clear || land.Taken(at)) continue;
                        float nearest = float.MaxValue, sum = 0f, steep = 0f, tall = 0f; bool ok = true;
                        for (int n = 0; n < spots.Count; n++)
                        {
                            var p = spots[n]; if (n > 0) nearest = Math.Min(nearest, Passes(at, spots[n - 1].At, p.At));
                            float d = Vec3.Distance(at, p.At), up = Math.Max(0f, p.At.Y - at.Y); nearest = Math.Min(nearest, d); sum += (float)Math.Log(Math.Max(1f, d)); steep = Math.Max(steep, up / Math.Max(1f, d)); tall = Math.Max(tall, up);
                            if (d > reach + 1.2f * up) ok = false;
                        }
                        if (!ok || nearest < least) continue;
                        // Neither far away nor right below it. It is best to see it come, and then go past.
                        float score = -Math.Abs(sum / spots.Count - (float)Math.Log(Math.Sqrt(room * room + tall * tall)));
                        if (steep > 0.9f) score -= (steep - 0.9f) * 12f;
                        score += 0.5f * Vec3.Dot((at - spots[0].At).Normalized, going) + (ground <= 0.01f ? -0.6f : 0f) + 0.35f * Chance(seed + i * 31 + c * 7 + (int)(far * 10f));
                        tries.Add((score, at));
                    }
            // From up there one looks over the trees and the houses.
            var middle = around[0];
            foreach (var r in land.Roofs)
            {
                var at = r + new Vec3(0, Tallest, 0); float dx = r.X - middle.X, dz = r.Z - middle.Z, away = (float)Math.Sqrt(dx * dx + dz * dz); if (away > room * 4f + 150f || away < least) continue;
                if (clear > 0f && Vec3.Distance(at, blast) < clear || land.Taken(at)) continue;
                float nearest = float.MaxValue; bool ok = true;
                for (int n = 0; n < spots.Count; n++) { if (n > 0) nearest = Math.Min(nearest, Passes(at, spots[n - 1].At, spots[n].At)); if (Vec3.Distance(at, spots[n].At) > reach + 1.2f * Math.Max(0f, spots[n].At.Y - at.Y)) ok = false; }
                if (ok && nearest >= least) tries.Add((0.6f - 0.5f * Math.Abs((float)Math.Log(Math.Max(1f, away) / room)), at));
            }
            s.Seen = 0f; float best = float.MinValue, all = spots.Sum(p => p.Weight); int looked = 0;
            foreach (var (score, at) in tries.OrderByDescending(x => x.Score))
            {
                if (score + 6f <= best || ++looked > 60) break;
                float seen = 0f; bool must = true;
                for (int i = spots.Count - 1; i >= 0; i--) if (land.Sees(at, spots[i].At, spots[i].Near)) seen += spots[i].Weight; else if (spots[i].Must) { must = false; break; }
                if (!must || score + 6f * seen / all <= best) continue;
                best = score + 6f * seen / all; s.Place = at; s.Seen = seen / all;
            }
        }

        /// <summary>How close something comes that goes straight from one place to another.</summary>
        private static float Passes(Vec3 at, Vec3 a, Vec3 b) { var way = b - a; float l = Vec3.Dot(way, way); return Vec3.Distance(at, a + way * (l < 0.01f ? 0f : Math.Max(0f, Math.Min(1f, Vec3.Dot(at - a, way) / l)))); }
        private static float Chance(int n) { unchecked { n = (n << 13) ^ n; return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; } }

        // ---- how ----

        private static float Ease(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        private static float Lerp(float a, float b, float u) => a + (b - a) * u;
        private static float Angle(Vec3 a, Vec3 b) => (float)(Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vec3.Dot(a, b)))) * 180 / Math.PI);
        private static Vec3 Turn(Vec3 from, Vec3 to, float most) { float a = Angle(from, to); return a <= most || a < 1e-4f ? to : (from + (to - from) * (most / a)).Normalized; }

        /// <summary>How much of the way from the shooter to the weapon the operator has turned.</summary>
        private static float Swung(Stand s, float t) => s.Shot == null ? 0f : !s.Launch || s.Shot.Shooter == null ? 1f : Ease((t - s.Shot.Launch - 0.35f) / 0.9f);

        /// <summary>
        /// How far the operator has gone on to a later hit of a salvo, 0 to 1. That takes two seconds, and if there is time for it the
        /// picture is there when it is hit. The hit before that is looked at for a moment first, however quickly they follow.
        /// </summary>
        private float Moved(Stand s, int number, float t)
        {
            float begins = Ends(s.Shot) - 1.2f;
            for (int i = 0; i <= number; i++) begins = Math.Max(begins + 2f, Ends(s.More[i]) - 2.2f);
            return Ease((t - begins) / 2f);
        }

        /// <summary>What the crew looks at after the hit: the target, and with several close together the one that is hit next.</summary>
        private Vec3 Focus(Stand s, float t)
        {
            var at = strikeOf(s.Shot).Middle(t);
            for (int i = 0; i < s.More.Count; i++) { float u = Moved(s, i, t); if (u > 0f) { var there = strikeOf(s.More[i]).Middle(t); at = at + (there - at) * u; } }
            return at;
        }

        private Vec3 Direction(Stand s, float t)
        {
            var me = (Up(s.Shot != null && s.Shot.Shooter != null ? s.Shot.Shooter : s.Subject, t) - s.Place).Normalized; float swung = Swung(s, t); if (swung <= 0f) return me;
            float end = Ends(s.Shot); var it = s.Shot.Weapon.At(Math.Min(t, end)).Pos;
            if (s.Hit) { var after = Focus(s, t) + new Vec3(0, 1.5f, 0); it = it + (after - it) * Ease((t - end + 0.25f) / 0.6f); }
            var there = (it - s.Place).Normalized; return (me + (there - me) * swung).Normalized;
        }

        /// <summary>The height of the picture in metres, at the distance of what is filmed.</summary>
        private float Tall(Stand s, float t)
        {
            var who = s.Shot != null && s.Shot.Shooter != null ? s.Shot.Shooter : s.Subject; float own = Math.Max(5f, Math.Min(who.Size, 150f)) * (who.IsFlyer ? 2f : 2.6f); float swung = Swung(s, t); if (swung <= 0f) return own;
            float it = Math.Max(16f, s.Shot.Weapon.Size * 5f), end = Ends(s.Shot);
            if (s.Hit)
            {
                // Open up before it arrives, so that the target and the whole explosion are in the picture.
                float big = strikeOf(s.Shot).Room; for (int i = 0; i < s.More.Count; i++) big = Lerp(big, Math.Max(big, strikeOf(s.More[i]).Room), Moved(s, i, t)); big *= 0.85f; it = (float)Math.Exp(Lerp((float)Math.Log(it), (float)Math.Log(Math.Max(it, big)), Ease((t - end + 2.6f) / 2.4f))) * (1f + 0.7f * Ease((t - end) / 5f));
            }
            return Lerp(own, it, swung);
        }

        /// <summary>The picture of a moment. The hands of the operator are not in it yet.</summary>
        public View Show(Stand s, float t)
        {
            // A little late, and smoother than what it follows.
            var sum = new Vec3(0, 0, 0); for (int i = -4; i <= 1; i++) sum += Direction(s, t + i * 0.08f);
            var now = Direction(s, t); float swung = Swung(s, t), end = s.Shot != null ? Ends(s.Shot) : 0f;
            var main = s.Shot == null ? s.Subject : swung < 0.5f ? s.Shot.Shooter ?? s.Shot.Weapon : t < end || s.Shot.Target == null || !s.Hit ? s.Shot.Weapon : s.Shot.Target;
            Vec3 at = s.Hit && t >= end ? Focus(s, t) : main.At(main == s.Shot?.Weapon ? Math.Min(t, end) : t).Pos; float far = Math.Max(3f, Vec3.Distance(at, s.Place));
            float lens = (float)(2 * Math.Atan(Tall(s, t) * 0.5f / far) * 180 / Math.PI);
            // Whatever crosses quickly cannot be held with a long lens.
            lens = Math.Max(lens, Math.Min(50f, Angle(Direction(s, t - 0.15f), Direction(s, t + 0.15f)) / 0.3f * 0.3f));
            // While turning from one to the other, both are in the picture.
            if (s.Launch && s.Shot.Shooter != null && t > s.Shot.Launch && t < s.Shot.Launch + 2.4f)
            {
                float apart = Angle((Up(s.Shot.Shooter, t) - s.Place).Normalized, (s.Shot.Weapon.At(Math.Min(t, end)).Pos - s.Place).Normalized), open = Ease((t - s.Shot.Launch) / 0.4f) * (1f - Ease((t - s.Shot.Launch - 1.2f) / 1.2f));
                lens = Math.Max(Narrowest, lens); lens = (float)Math.Exp(Lerp((float)Math.Log(lens), (float)Math.Log(Math.Max(lens, Math.Min(45f, apart * 1.6f))), open));
            }
            lens = Math.Max(Narrowest, Math.Min(Widest, lens));
            // It finds its subject with a wide lens, and then zooms in, a touch too far at first.
            float since = t - s.From, find = Ease((since - 0.45f) / 1.5f), wide = Math.Max(lens, Math.Min(48f, Math.Max(20f, lens * 6f)));
            lens = (float)Math.Exp(Lerp((float)Math.Log(wide), (float)Math.Log(lens), find)) * (1f - 0.1f * Bump((since - 1.5f) / 1.3f));
            var way = Turn(now, sum.Normalized, lens * 0.2f);
            return new View { Stand = s, Place = s.Place, Way = way, Lens = lens, Distance = far, Main = main, At = at };
        }

        private static float Bump(float x) => x <= 0f || x >= 1f ? 0f : (float)Math.Sin(x * Math.PI);
    }
}
