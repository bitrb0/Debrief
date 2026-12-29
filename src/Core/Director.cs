using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    public sealed class DirectorOptions
    {
        public readonly HashSet<CameraKind> Angles = new HashSet<CameraKind> { CameraKind.Flyby, CameraKind.Nose, CameraKind.Wing, CameraKind.Front, CameraKind.TV, CameraKind.Canopy };
        /// <summary>Cameras of the player's own. One is only used on the type of aircraft that it was made on, because on another one it may be inside the hull.</summary>
        public readonly List<Mount> Own = new List<Mount>();
        internal List<Mount> Fitting(Track k) => !Angles.Contains(CameraKind.Mount) || k == null ? none : Own.FindAll(m => m.MadeOn != "" && m.MadeOn == k.TypeLabel);
        private static readonly List<Mount> none = new List<Mount>();
        /// <summary>How to ride along with a missile: behind it, or without the chase camera from its nose.</summary>
        internal CameraKind Ride => Angles.Contains(CameraKind.Chase) || !Angles.Contains(CameraKind.Nose) ? CameraKind.Chase : CameraKind.Nose;
        public bool Launches = true, Missiles = true, Kills = true, Flying = true, PlayersOnly = false, Impact = false;
        /// <summary>Choose what to look at: targets and enemies close by.</summary>
        public bool Aims = true;
        public float ShotLength = 9f;
        /// <summary>Choose the length of each shot by what happens in it, instead of ShotLength.</summary>
        public bool Dynamic;
        /// <summary>Stay with this unit and what it fires. Nothing: the whole battle.</summary>
        public Track Star;
        /// <summary>The wished angle if it is allowed, otherwise any allowed one.</summary>
        internal CameraKind Pick(CameraKind wish)
        {
            if (Angles.Count == 0 || Angles.Contains(wish)) return wish;
            foreach (var k in new[] { CameraKind.Chase, CameraKind.Flyby, CameraKind.Front, CameraKind.Wing, CameraKind.TV, CameraKind.Nose }) if (Angles.Contains(k)) return k;
            return wish;   // with only film moves left, Moves below turns this into one where that is possible
        }
    }

    /// <summary>Plans the automatic "Ace Combat" edit: who to watch, when, from where, and what else belongs in the picture.</summary>
    public static class Director
    {
        // Something to look at that is nearer is in the way of the camera.
        private const float Near = 120f;
        /// <summary>Further away than this it is only a dot, and the picture would be of empty sky.</summary>
        private static float Far(Track k) => Math.Max(2500f, Math.Min(12000f, k.Size * 250f));

        /// <summary>Film moves are something special, so they get at most this part of the film.</summary>
        public const float MovieShare = 0.1f;
        /// <summary>With only a few angles to choose from, a fair share is more than that, and with nothing else it is all of it.</summary>
        internal static float Share(DirectorOptions o) { int others = o.Angles.Count(a => a != CameraKind.Movie); return others == 0 ? 1f : Math.Max(MovieShare, 1f / (others + 1)); }
        private static bool Only(DirectorOptions o) => o.Angles.Count == 1 && o.Angles.Contains(CameraKind.Movie);
        private static float Moving(List<Cut> cuts) => cuts.Where(c => c.Camera == CameraKind.Movie).Sum(c => c.End - c.Start);

        public static List<Cut> Plan(Recording rec, Analysis analysis, DirectorOptions options = null)
        {
            var o = options ?? new DirectorOptions();
            // A player who was shot down comes back as a new unit, and that is still them.
            bool Star(Track k) => k != null && (k == o.Star || o.Star.Player != "" && k.Player == o.Star.Player);
            var cuts = new List<Cut>();
            float busyUntil = 0; int fired = 0;
            // How a shot is told is left to chance, but the same way every time the plan is made, and never the same three times running.
            Told last = Told.Skip, before2 = Told.Skip;
            Told Roll(Track k, float t, bool matters)
            {
                float dice = Chance((int)(t * 10f) + k.Index * 131 + fired++ * 17); bool crew = o.Angles.Contains(CameraKind.TV) && o.Kills;
                var told = dice < 0.56f ? Told.Crew : dice < 0.72f ? Told.Ride : dice < 0.93f || matters ? Told.Hit : Told.Skip;
                for (int i = 0; i < 4 && (told == Told.Crew && !crew || told == Told.Ride && !o.Missiles || told == Told.Hit && !o.Kills || told == Told.Skip && matters || told == last && (told == before2 || told != Told.Hit)); i++) told = (Told)(((int)told + 1) % 4);
                before2 = last; return last = told;
            }
            // Without missile and kill shots there is nothing to plan around, so the gaps fill everything.
            foreach (var e in analysis.Events.Where(e => e.Kind != EventKind.Launch && (o.Launches || o.Missiles || o.Kills))
                         .OrderBy(e => e.T).ThenByDescending(e => Interest(e)))
            {
                if (e.Subject.Kind == UnitKind.Building) continue;
                var s = e.Shot;
                if (s == null)
                {
                    // Shot down by guns, or flown into the ground. The star is on screen then anyway.
                    if (o.Star != null || !o.Kills || !e.Subject.IsFlyer || o.PlayersOnly && e.Subject.Player == "") continue;
                    float before = Math.Max(Math.Max(busyUntil, e.Subject.Start), e.T - 3f);
                    if (before > e.T - 1f) continue;
                    busyUntil = Math.Min(rec.Duration, e.T + 4f);
                    cuts.Add(new Cut { Start = before, End = busyUntil, Camera = o.Angles.Contains(CameraKind.TV) && Roll(e.Subject, e.T, true) == Told.Crew ? CameraKind.TV : o.Pick(CameraKind.Chase), Subject = e.Subject });
                    continue;
                }
                bool own = o.Star == null || Star(s.Shooter);
                if (!own && !Star(e.Subject)) continue;
                float impact = Math.Min(s.End, e.T);
                if (e.T < busyUntil && cuts.Count > 0 && cuts[cuts.Count - 1].Camera == CameraKind.TV) continue;   // part of a salvo that the crew is filming
                // Without a fixed length a long flight gets a longer look than a short one.
                float ride = Math.Max(s.Launch, impact - (o.Dynamic ? Math.Max(4f, Math.Min(9f, (impact - s.Launch) * 0.35f)) : 7f));
                float open = s.Launch < ride - 0.5f || s.Shooter == null ? ride : Math.Max(0, s.Launch - 3f);
                // The camera behind the missile would fly through whoever fired it, so stay with them until there is room.
                bool roomy = Math.Max(ride, s.Clear) < impact - 2f;
                ride = Math.Max(ride, roomy ? s.Clear : impact - 1.5f);
                // When the star is the one that is hit, there is no need to visit whoever fired.
                if (!own) open = ride = Math.Max(ride, impact - (o.Impact ? Strike.Lead : 1.5f));
                if (open < busyUntil) continue;
                if (o.PlayersOnly && o.Star == null && e.Subject.Player == "" && (s.Shooter == null || s.Shooter.Player == "")) continue;
                // Something is coming for the star: from in front of it, looking back at what is behind it.
                if (!own && s.Weapon.Samples.Count > 1 && o.Angles.Contains(CameraKind.Movie) && e.Subject.IsFlyer && e.Subject.At(impact - 2f).Vel.Length > 40f)
                {
                    float seen = Math.Max(Math.Max(busyUntil, s.Launch + 0.5f), open - 5f);
                    if (open - seen > 2.5f && Moving(cuts) + open - seen < rec.Duration * Share(o) * 0.5f) { cuts.Add(new Cut { Start = seen, End = open, Camera = CameraKind.Movie, Subject = e.Subject, Shot = s, Framing = new Framing { Move = Move.Away } }); busyUntil = open; }
                }
                var told = Roll(s.Weapon, s.Launch, !own || e.Subject.IsFlyer || e.Subject.Player != "" || e.Subject.Size > 60f);
                // Not every missile is worth following. The picture stays with whoever fired it.
                if (told == Told.Skip) continue;
                bool crew = told == Told.Crew, rides = told == Told.Ride;
                bool taken = crew || rides && o.Angles.Contains(CameraKind.TV) && fired % 2 == 0; float early = taken ? 3f : o.Impact ? Strike.Lead : 1.5f;
                // A ride that is over before one knows what it is, is none: then the picture stays with whoever fired until the hit.
                if (rides && impact - early - ride < Analysis.ShortestRide) rides = false;
                // From the launch to the hit when the flight is short, and otherwise from shortly before the hit.
                if (crew && own && s.Shooter != null && o.Launches && s.Launch - 1f >= busyUntil && impact - s.Launch <= Telecast.Whole)
                {
                    busyUntil = Math.Min(rec.Duration, Math.Max(impact, e.T) + (o.Impact && Telecast.Returns(s) ? 8f : 5f));
                    cuts.Add(new Cut { Start = Math.Max(Math.Max(0f, s.Launch - 3f), cuts.Count > 0 ? cuts[cuts.Count - 1].End : 0f), End = busyUntil, Camera = CameraKind.TV, Subject = s.Shooter, Shot = s });
                    continue;
                }
                // Without a ride along with the missile there is no hurry to leave whoever fired it.
                if (own && !rides && s.Shooter != null) { ride = Math.Max(ride, impact - (crew ? Math.Min(9f, (impact - s.Launch) * 0.6f) : taken ? 3f : 2.5f)); if (ride - open > 9f) open = ride; }
                if (open < ride && o.Launches)
                {
                    var from = Beside(o, s, fired); var made = o.Fitting(s.Shooter); if (made.Count > 0 && fired % 3 != 0) from = CameraKind.Mount;
                    cuts.Add(new Cut { Start = open, End = ride, Camera = from, Own = from == CameraKind.Mount ? made[fired % made.Count] : null, Subject = s.Shooter, Look = from == CameraKind.Wing && o.Aims && Fits(s.Shooter, e.Subject, open) && Fits(s.Shooter, e.Subject, ride) ? e.Subject : null });
                }
                // At the end of a ride the crew takes over every other time.
                float cutToVictim = !rides ? ride : Math.Max(ride, impact - early);
                // The missile's own shot always chases it: the other angles are made for aircraft.
                if (cutToVictim > ride && o.Missiles) cuts.Add(new Cut { Start = ride, End = cutToVictim, Camera = o.Ride, Subject = s.Weapon });
                float close = Math.Min(rec.Duration, Math.Max(impact, e.T) + (o.Impact ? 8f : o.Dynamic && e.Subject.IsFlyer ? Falls(e.Subject, e.T) : 4f));
                // A camera right behind a vehicle sees nothing but fire, so those are watched from the side of the road.
                var angle = taken ? CameraKind.TV : o.Impact ? CameraKind.Impact : e.Subject.IsFlyer ? o.Pick(CameraKind.Chase) : CameraKind.Flyby;
                if (o.Kills) cuts.Add(new Cut { Start = cutToVictim, End = close, Camera = angle, Subject = e.Subject, Shot = s });
                busyUntil = o.Kills ? close : cutToVictim;
            }
            // A hit filmed by the crew is only complete with the way back to the aircraft. What comes next can wait a moment, unless it would be missed.
            for (int i = 0; i < cuts.Count; i++)
            {
                var c = cuts[i]; if (c.Camera != CameraKind.TV || c.Shot?.Shooter == null || !c.Shot.Shooter.IsFlyer || !Telecast.Returns(c.Shot) || !(o.Star == null || Star(c.Shot.Shooter))) continue;
                float need = Math.Min(rec.Duration, Math.Min(c.Shot.End, c.Shot.Weapon.LastSample) + 7.4f); if (need <= c.End) continue;
                if (i + 1 < cuts.Count && cuts[i + 1].Start < need)
                {
                    var n = cuts[i + 1]; bool missile = n.Subject.Kind == UnitKind.Missile;
                    float late = missile ? n.End - 3f : n.Shot == null ? n.End - 3.5f : n.Camera == CameraKind.TV && n.Shot.Launch > n.Start ? n.Shot.Launch - 0.7f : Math.Min(n.Shot.End, n.Shot.Weapon.LastSample) - 1.5f;
                    need = Math.Min(need, Math.Max(n.Start, late)); n.Start = need; cuts[i + 1] = n;
                }
                c.End = need; cuts[i] = c;
            }
            // After a hit seen from close by: whoever fired leaves, with the smoke behind them.
            if (o.Angles.Contains(CameraKind.Movie))
                for (int i = 0; i < cuts.Count; i++)
                {
                    var c = cuts[i]; var by = c.Shot?.Shooter; if (c.Camera == CameraKind.TV || c.Camera == CameraKind.Movie || by == null || !by.IsFlyer || by == c.Subject || !(o.Star == null || Star(by))) continue;
                    float free = (i + 1 < cuts.Count ? cuts[i + 1].Start : rec.Duration) - c.End, long_ = free < 9f ? free : 5.5f; if (free < 3f || Moving(cuts) + long_ > rec.Duration * Share(o) * 0.6f || !by.AliveAt(c.End + long_) || by.At(c.End).Vel.Length < 40f) continue;
                    float d = Vec3.Distance(by.At(c.End + 1f).Pos, c.Shot.Weapon.At(c.Shot.End).Pos); if (d < 250f || d > 8000f) continue;
                    cuts.Insert(++i, new Cut { Start = c.End, End = c.End + long_, Camera = CameraKind.Movie, Subject = by, Shot = c.Shot, Framing = new Framing { Move = Move.Away } });
                }
            // After the last hit the crew turns back to the aircraft, if there is time for it.
            for (int i = 0; i < cuts.Count; i++)
            {
                var c = cuts[i]; if (c.Camera != CameraKind.TV || c.Shot?.Shooter == null || !c.Shot.Shooter.IsFlyer || !Telecast.Returns(c.Shot) || !(o.Star == null || Star(c.Shot.Shooter))) continue;
                float free = (i + 1 < cuts.Count ? cuts[i + 1].Start : rec.Duration) - c.End; if (free < 3f) continue;
                c.End += free < 8f ? free : 5.5f; cuts[i] = c;
            }
            Nuclear(rec, analysis, cuts, o, Star);
            if (!o.Flying && o.Star == null) return cuts;
            return FillGaps(rec, analysis, cuts, o, o.Star != null ? rec.Tracks.Where(k => Star(k) && k.Samples.Count > 0).OrderBy(k => k.Start).ToList() : null);
        }

        /// <summary>Nothing goes before a nuclear explosion. Whatever was planned for that time makes way.</summary>
        private static void Nuclear(Recording rec, Analysis analysis, List<Cut> cuts, DirectorOptions o, Func<Track, bool> star)
        {
            float free = 0f;
            foreach (var s in analysis.Shots.Where(s => s.Nuclear && s.Weapon.Samples.Count > 1).OrderBy(s => s.Burst))
            {
                if (s.Burst < free || !o.Kills) continue;   // a second one while the first is on screen is in the same picture, or close to it
                if (o.Star != null && !star(s.Shooter) && !rec.Tracks.Any(k => star(k) && k.ExistsAt(s.Burst) && Vec3.Distance(k.At(s.Burst).Pos, s.BurstAt) < 40000f)) continue;
                var view = Strike.Of(s, s.Yield); float end = Math.Min(rec.Duration, view.To), from = Math.Max(free, Math.Min(s.Burst, view.From - 1.5f)), ride = o.Missiles ? Math.Max(Math.Max(free, s.Clear), from - 6f) : from; if (from - ride < Analysis.ShortestRide) ride = from;
                Clear(cuts, ride, end); if (ride < from) cuts.Add(new Cut { Start = ride, End = from, Camera = o.Ride, Subject = s.Weapon });
                cuts.Add(new Cut { Start = from, End = end, Camera = CameraKind.Impact, Subject = s.Weapon, Shot = s }); free = end;
            }
            cuts.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        /// <summary>Makes room in a plan. What is left of a shot and too short to understand goes as well.</summary>
        private static void Clear(List<Cut> cuts, float from, float to)
        {
            for (int i = cuts.Count - 1; i >= 0; i--)
            {
                var c = cuts[i]; if (c.End <= from || c.Start >= to) continue; cuts.RemoveAt(i);
                var before = c; before.End = from; if (from - c.Start >= 2f) cuts.Add(before);
                var after = c; after.Start = to; if (c.End - to >= 2f && c.Camera != CameraKind.Impact) cuts.Add(after);
            }
        }

        /// <summary>How a shot is shown: by the crew on the ground, riding along with the missile, with the shooter and then the hit from close by, or not at all.</summary>
        private enum Told { Crew, Ride, Hit, Skip }

        private static float Chance(int n) { unchecked { n = (n << 13) ^ n; return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; } }

        /// <summary>From where to watch somebody fire: not always from behind.</summary>
        private static CameraKind Beside(DirectorOptions o, Shot s, int turn)
        {
            var ways = new[] { CameraKind.Wing, CameraKind.Chase, CameraKind.Front, CameraKind.Wing, CameraKind.Flyby }; int first = turn + (int)(s.Launch * 3f);
            if (s.Shooter.IsFlyer) for (int i = 0; i < ways.Length; i++) { var w = ways[(first + i) % ways.Length]; if (o.Angles.Contains(w)) return w; }
            return o.Pick(CameraKind.Chase);
        }

        /// <summary>How long to stay with an aircraft that was hit: until just after it comes down, if that is soon.</summary>
        private static float Falls(Track k, float hit)
        {
            for (float t = hit + 1f; t < hit + 9f; t += 0.25f) if (!k.ExistsAt(t) || t > k.LastSample || k.At(t).Vel.Length < 8f) return Math.Max(4f, t - hit + 2f);
            return 5f;
        }

        private static int Interest(ReplayEvent e) =>
            (e.Subject.IsFlyer ? 4 : 0) + (e.Other != null && e.Other.Player != "" ? 2 : 0) + (e.Subject.Player != "" ? 2 : 0);

        /// <summary>Whether both can be in one picture. A missile never counts: it cannot be seen until the moment it arrives.</summary>
        private static bool Fits(Track k, Track other, float t)
        {
            if (k == null || other == null || k == other || other.Kind == UnitKind.Missile || !k.ExistsAt(t) || !other.ExistsAt(t)) return false;
            float d = Vec3.Distance(k.At(t).Pos, other.At(t).Pos);
            return d > Near && d < Far(other);
        }

        /// <summary>What belongs in the picture with this unit: the aircraft it is after, then an enemy aircraft close by, then a target on the ground.</summary>
        private static Track Partner(Recording rec, Analysis analysis, Track k, float from, float to)
        {
            float mid = (from + to) / 2;
            var target = analysis.TargetOf(rec, k, mid);
            // One that is only selected for a moment would make the camera swing about.
            if (target != null && analysis.TargetOf(rec, k, from + 0.5f) == target && Fits(k, target, from + 0.5f) && Fits(k, target, mid) && Fits(k, target, to)) { if (target.IsFlyer || !k.IsFlyer) return target; } else target = null;
            if (!k.IsFlyer) return null;
            Track found = null; float best = 4000f;
            foreach (var e in rec.Tracks)
            {
                if (!e.IsFlyer || e.Side == k.Side || e.Side == "" || !e.AliveAt(mid) || !Fits(k, e, from) || !Fits(k, e, to)) continue;
                float d = Vec3.Distance(k.At(mid).Pos, e.At(mid).Pos); if (d < best) { best = d; found = e; }
            }
            return found ?? target;
        }

        /// <summary>How much happens around a unit in this stretch of time.</summary>
        private static float Action(Recording rec, Analysis analysis, Track k, float from, float to)
        {
            float mid = (from + to) / 2, sum = k.Player != "" ? 0.75f : 0f;
            if (k.IsFlyer) sum += 1f + Math.Min(1.5f, Math.Max(0f, Math.Abs(k.LoadFactor(mid)) - 1.5f) * 0.4f);
            foreach (var s in analysis.Shots)
            {
                if (s.Shooter == k && s.Launch > from && s.Launch < to) sum += 2.5f;
                if (s.Target == k && s.Launch < to && s.End > from) sum += s.End < to + 4f ? 3f : 1f;
            }
            // They are in order, and a long match has tens of thousands.
            int low = 0; for (int high = rec.Tracers.Count; low < high;) { int middle = (low + high) / 2; if (rec.Tracers[middle].Start > from) high = middle; else low = middle + 1; }
            for (; low < rec.Tracers.Count && rec.Tracers[low].Start <= to; low++) if (rec.Tracers[low].Shooter == k.Index) { sum += 2.5f; break; }
            if (!k.IsFlyer) return sum;
            float near = 8000f;
            foreach (var e in rec.Tracks) if (e.IsFlyer && e.Side != k.Side && e.AliveAt(mid)) near = Math.Min(near, Vec3.Distance(k.At(mid).Pos, e.At(mid).Pos));
            return sum + (1f - near / 8000f) * 2f;
        }

        // A chase shot is the plainest of all: straight behind, level, and only nearer or further away.
        private static readonly Framing[] views = { default, new Framing { Further = 0.3f }, new Framing { Further = -0.12f }, new Framing { Further = 0.55f } };

        private static List<Cut> FillGaps(Recording rec, Analysis analysis, List<Cut> planned, DirectorOptions o, List<Track> own)
        {
            var all = new List<Cut>();
            // Without a star everyone who can do something takes part. What only stands around is not worth a look.
            var cast = rec.Tracks.Where(k => own != null ? k.IsFlyer && k.Samples.Count > 1 : k.Samples.Count > 1 && (k.IsFlyer || k.Kind == UnitKind.Vehicle || k.Kind == UnitKind.Ship) && (!o.PlayersOnly || k.Player != "")).ToList();
            var seen = new Dictionary<Track, float>();
            bool Has(CameraKind k) => o.Angles.Contains(k) && (k != CameraKind.Mount || cast.Any(c => o.Fitting(c).Count > 0));
            var angles = new[] { CameraKind.Flyby, CameraKind.Chase, CameraKind.Wing, CameraKind.Front, CameraKind.TV, CameraKind.Canopy, CameraKind.Mount, CameraKind.Movie, CameraKind.Nose }.Where(Has).ToArray();
            if (angles.Length == 0) angles = new[] { o.Angles.Count == 0 || o.Angles.Contains(CameraKind.Chase) ? CameraKind.Chase : CameraKind.Front };
            // With nothing to look at, an aircraft going past shows more than a camera that hangs behind it.
            var quiet = o.Aims ? new[] { CameraKind.Wing, CameraKind.TV, CameraKind.Mount, CameraKind.Movie, CameraKind.Front, CameraKind.Flyby, CameraKind.Canopy, CameraKind.TV, CameraKind.Chase, CameraKind.Mount, CameraKind.Wing, CameraKind.Movie, CameraKind.Flyby, CameraKind.Nose }.Where(Has).ToArray() : angles;
            if (quiet.Length == 0) quiet = angles;
            float length = Math.Max(2f, o.ShotLength);
            int turn = 0, view = 0, calm = 0, mine = 0, moves = (int)(rec.Duration * 10f) % 7;   // not the same move first in every recording
            float at = 0, moving = Moving(planned), movedAt = -99f;

            Track Cast(float end)
            {
                float mid = (at + end) / 2; Track best = null; float most = float.MinValue;
                foreach (var k in cast)
                {
                    if (!k.AliveAt(Math.Min(at + 1f, mid)) || !k.AliveAt(mid)) continue;
                    if (k.IsFlyer && !(k.At(mid).Vel.Length > 15f) && cast.Any(x => x.IsFlyer && x.AliveAt(mid) && x.At(mid).Vel.Length > 15f)) continue;
                    // Whoever was just on screen can wait, unless nobody else does anything.
                    float score = Action(rec, analysis, k, at, end) - (seen.TryGetValue(k, out float last) ? 3.5f * (float)Math.Exp(-(at - last) / 40f) : 0f);
                    if (!k.IsFlyer && (score -= 1f) < 0.5f) continue;
                    if (score > most) { best = k; most = score; }
                }
                // Before anyone has taken off: whoever comes first.
                return best ?? cast.Where(k => k.IsFlyer).OrderBy(k => Math.Max(0f, k.Start - at)).ThenByDescending(k => k.Samples.Count).FirstOrDefault(k => !(k.LastSample < at));
            }

            void Fill(float until)
            {
                // A blink between two shots looks like a mistake, so the one before lasts a little longer.
                if (until - at < 1.5f && all.Count > 0) { var before = all[all.Count - 1]; before.End = Math.Max(before.End, until); all[all.Count - 1] = before; at = Math.Max(at, until); return; }
                while (until - at > 0.01f)
                {
                    float wish = length, end, mid; Track who = null;
                    // Never leave the star: before it is there show where it will be, after it is gone where it ended.
                    // Long after its wreck has come to rest there is nothing left to see, so then the others get a look.
                    Track Who()
                    {
                        if (own == null) return Cast(end);
                        var k = own.LastOrDefault(t => t.Start <= mid) ?? own[0];
                        if (at < k.Start && Lives.Now(own, at) is Track b && !Lives.Over(b, at)) k = b;
                        return !Lives.Over(k, at) && at > k.Start - 3f || !cast.Any(x => x.AliveAt(at + 1f) && x.AliveAt(mid) && x.At(mid).Vel.Length > 15f) ? k : Cast(end) ?? k;
                    }
                    if (o.Dynamic)
                    {
                        // Quick cuts in a fight, long looks at a quiet flight, and never twice exactly the same.
                        end = Math.Min(until, at + 6f); mid = (at + end) / 2; who = Who();
                        float busy = who != null ? Action(rec, analysis, who, at, end) : 0f;
                        wish = Math.Max(4.5f, Math.Min(14f, 15f - 1.7f * busy)) * (1f + 0.1f * (all.Count % 3 - 1));
                        // An aircraft that passes by is gone after a while.
                        if (quiet[calm % quiet.Length] == CameraKind.Flyby) wish = Math.Min(wish, 8f);
                        // The crew needs a moment to find somebody, and after that it is worth staying.
                        else if (quiet[calm % quiet.Length] == CameraKind.Movie) wish = Math.Max(5.5f, Math.Min(wish, 8.5f));
                        else if (quiet[calm % quiet.Length] == CameraKind.TV) wish = Math.Max(9f, Math.Min(19f, wish * 1.45f));
                    }
                    end = until - at < wish * 1.55f ? until : OnAction(who ?? (own != null ? own[0] : null), at + wish, until - 3f); mid = (at + end) / 2;
                    // The star gets into another aircraft: that is where the next shot begins.
                    if (own != null && Lives.Next(own, at + 1.5f) is float next && next < end - 1f) { end = next; mid = (at + end) / 2; }
                    who = Who();
                    if (who != null)
                    {
                        var cut = new Cut { Start = at, End = end, Subject = who }; turn++;
                        var with = o.Aims && end - at > 2f ? Partner(rec, analysis, who, at, end) : null;
                        if (with == null || !Together(ref cut, with, o, turn))
                        {
                            cut.Camera = quiet[calm++ % quiet.Length]; bool Suits(CameraKind k) => k != CameraKind.Mount || o.Fitting(who).Count > 0;
                            // Two in a row from the same kind of camera look like one that jumps.
                            for (int i = 0; i < quiet.Length && (!Suits(cut.Camera) || i < 3 && all.Count > 0 && all[all.Count - 1].Camera == cut.Camera); i++) cut.Camera = quiet[calm++ % quiet.Length];
                            if (!Suits(cut.Camera)) cut.Camera = quiet.Any(Suits) ? quiet.First(Suits) : CameraKind.Front;
                            // Nothing goes past while it stands on the ground.
                            if (cut.Camera == CameraKind.Flyby && who.IsFlyer && who.ExistsAt(mid) && who.At(mid).Vel.Length < 15f) { var stands = quiet.Where(k => k != CameraKind.Flyby && Suits(k)).ToList(); cut.Camera = stands.Count > 0 ? stands[calm % stands.Count] : CameraKind.Front; }
                        }
                        if (cut.Camera == CameraKind.Movie)
                        {
                            // Not too many of them, not one after the other, and not while something is about to hit.
                            bool fine = moving + end - at <= rec.Duration * Share(o) + 0.1f && at - movedAt > (Only(o) ? -1f : Share(o) > 0.2f ? 9f : 40f) && !analysis.Shots.Any(s => s.Target == who && s.End > at && s.End < end + 2f);
                            var move = fine ? Moved(who, at, end, ref moves) : Move.None; if (move != Move.None) { moving += end - at; movedAt = end; }
                            if (move == Move.None) { int tries = 0; do cut.Camera = quiet[calm++ % quiet.Length]; while ((cut.Camera == CameraKind.Movie || cut.Camera == CameraKind.Mount && o.Fitting(who).Count == 0) && tries++ < 40 && quiet.Any(k => k != CameraKind.Movie && k != CameraKind.Mount) || tries++ < 4 && all.Count > 0 && all[all.Count - 1].Camera == cut.Camera); if (cut.Camera == CameraKind.Movie) cut.Camera = CameraKind.Chase; } else cut.Framing = new Framing { Move = move };
                        }
                        if (cut.Camera == CameraKind.Mount) { var made = o.Fitting(who); if (made.Count > 0) cut.Own = made[mine++ % made.Count]; else cut.Camera = CameraKind.Front; }
                        if (cut.Camera == CameraKind.Chase) cut.Framing = o.Aims ? views[view++ % views.Length] : default;
                        all.Add(cut); seen[who] = end;
                    }
                    at = end;
                }
            }
            foreach (var c in planned) { Fill(c.Start); all.Add(c); seen[c.Subject] = c.End; if (c.Shot?.Shooter != null) seen[c.Shot.Shooter] = c.Start; at = c.End; }
            Fill(rec.Duration);
            return Together(rec, Moves(Level(Filmed(rec, analysis, all, o), o), o), o);
        }

        /// <summary>
        /// When film moves are the only angle that is allowed, everything that follows an aircraft in flight becomes one, in pieces as long as a move
        /// lasts. The plain camera behind it is left for what no move can show: standing on the ground, and the ride of a missile.
        /// </summary>
        private static List<Cut> Moves(List<Cut> all, DirectorOptions o)
        {
            if (!Only(o)) return all; var made = new List<Cut>(); int turn = 0;
            foreach (var c in all)
            {
                if (c.Camera != CameraKind.Chase && !(c.Camera == CameraKind.Movie && (c.Framing.Move == Move.None || c.End - c.Start > 11f)) || !c.Subject.IsFlyer) { made.Add(c); continue; }
                float stop = Math.Min(c.End, c.Subject.DestroyedAt), at = c.Start;
                int pieces = Math.Max(1, (int)Math.Round((stop - at) / 7f)); float each = (stop - at) / pieces;
                for (int i = 0; i < pieces && each >= 3.5f; i++)
                {
                    var part = c; part.Start = at; part.End = i == pieces - 1 ? stop : at + each; part.Look = null; part.Camera = CameraKind.Movie; part.Framing = new Framing { Move = Moved(c.Subject, part.Start, part.End - 0.05f, ref turn, true) };
                    if (part.Framing.Move == Move.None) { part.Camera = CameraKind.Chase; part.Framing = default; if (made.Count > 0 && made[made.Count - 1].Camera == CameraKind.Chase && made[made.Count - 1].Subject == c.Subject && i > 0) { var b = made[made.Count - 1]; b.End = part.End; made[made.Count - 1] = b; at = part.End; continue; } }
                    made.Add(part); at = part.End;
                }
                if (c.End - at > 0.01f) { var rest = c; rest.Start = at; rest.Camera = CameraKind.Chase; rest.Framing = default; made.Add(rest); }
            }
            return made;
        }

        /// <summary>
        /// Aircraft that fly together are shown together: the picture is made around all of them, and now and then a long lens looks past one at the other.
        /// </summary>
        private static List<Cut> Together(Recording rec, List<Cut> all, DirectorOptions o)
        {
            float paired = -99f;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i]; if (c.Camera != CameraKind.Chase && c.Camera != CameraKind.Flyby && c.Camera != CameraKind.Front && c.Camera != CameraKind.Movie && c.Camera != CameraKind.TV && c.Camera != CameraKind.Wing) continue;
                c.Group = Formation.Of(rec, c.Subject, c.Start, c.End); if (c.Group == null) continue;
                // Two aircraft some hundred metres apart are two dots in a picture that is wide enough for both. A long lens brings them together.
                if (o.Angles.Contains(CameraKind.Movie) && c.Camera != CameraKind.TV && c.Shot == null && c.End - c.Start >= 3.5f && c.Start - paired > (Only(o) ? 12f : 40f) && c.Subject.At(c.Start).Vel.Length > 40f && c.Subject.At(c.End).Vel.Length > 40f)
                {
                    // A long shot is divided, and goes on afterwards as it was planned.
                    if (c.End - c.Start > 12f) { var rest = c; rest.Start = c.Start + 8f; all.Insert(i + 1, rest); c.End = rest.Start; }
                    c.Camera = CameraKind.Movie; c.Look = null; c.Framing = new Framing { Move = Move.Pair }; paired = c.End;
                }
                // From the wing of one of them the others are right there to look at.
                if (c.Camera == CameraKind.Wing && c.Look == null) c.Look = c.Group.Second;
                all[i] = c;
            }
            return all;
        }

        /// <summary>
        /// A camera that is held from an aircraft tumbles along with its wreck, and ends up lying on its side next to it. From the moment it is
        /// destroyed it is shown by cameras that stand by themselves: the crew on the ground, and one that hangs level behind it.
        /// </summary>
        private static List<Cut> Level(List<Cut> all, DirectorOptions o)
        {
            var steady = new[] { CameraKind.TV, CameraKind.Chase }.Where(o.Angles.Contains).ToArray(); if (steady.Length == 0) return all; int n = 0;   // the others keep the horizon level by themselves
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i]; float dead = c.Subject.DestroyedAt; if (!c.Subject.IsFlyer || !(c.End > dead + 0.3f)) continue;
                if (c.Camera != CameraKind.Wing && c.Camera != CameraKind.Front && c.Camera != CameraKind.Nose && c.Camera != CameraKind.Canopy && c.Camera != CameraKind.Movie && c.Camera != CameraKind.Mount) continue;
                var after = c; after.Look = null; after.Framing = default; after.Start = Math.Max(c.Start, dead + 0.3f);
                if (after.Start - c.Start < 1.5f) { after.Start = c.Start; all.RemoveAt(i--); } else { c.End = after.Start; all[i] = c; }
                after.Camera = steady[n++ % steady.Length];
                if (i >= 0 && all[i].Camera == after.Camera && all[i].Subject == after.Subject) { if (steady.Length > 1) after.Camera = steady[n++ % steady.Length]; else { var b = all[i]; b.End = after.End; all[i] = b; continue; } }
                all.Insert(++i, after);
            }
            return all;
        }

        /// <summary>A cut is felt least, and shows most, just as something begins to happen: this finds the start of a turn close to a moment.</summary>
        private static float OnAction(Track k, float t, float until)
        {
            if (k == null || !k.IsFlyer) return t; float best = 0.7f, found = t;
            for (float s = t - 1.4f; s <= Math.Min(t + 1.4f, until); s += 0.2f)
            {
                if (!k.AliveAt(s) || !k.AliveAt(s + 0.8f)) continue;
                float more = Math.Abs(k.LoadFactor(s + 0.8f) - 1f) - Math.Abs(k.LoadFactor(s) - 1f) - 0.2f * Math.Abs(s - t); if (more > best) { best = more; found = s; }
            }
            return found;
        }

        /// <summary>The next camera move that suits this flight, or none.</summary>
        /// <param name="any">Also while it stands or hovers. Most moves need something that flies.</param>
        private static Move Moved(Track k, float from, float to, ref int turn, bool any = false)
        {
            if (!k.IsFlyer || !k.AliveAt(from + 0.1f) || !k.AliveAt(to) || to - from < 3.5f || to - from > 13f) return Move.None;
            Vec3 a = k.At(from).Pos, b = k.At(to).Pos; float off = 0f, slow = float.MaxValue;
            for (int i = 0; i <= 6; i++) { float t = from + (to - from) * i / 6f; slow = Math.Min(slow, k.At(t).Vel.Length); off = Math.Max(off, Vec3.Distance(k.At(t).Pos, a + (b - a) * (i / 6f))); }
            if (slow < 40f) { if (!any) return Move.None; var calm = new[] { Move.Reveal, Move.Vista, Move.Slip }; var m = calm[turn++ % 3]; return m == Move.Vista && (off > k.Size || Vec3.Distance(a, b) > k.Size * 2f) ? Move.Reveal : m; }   // from afar only what really stays there
            // A move is only as smooth as the flight that it is tied to, so it is for level or gentle flight: before, during and just after it.
            if (!any) for (float t = from - 0.6f; t <= to + 0.6f; t += 0.3f) if (Math.Abs(k.LoadFactor(t) - 1f) > 1.1f) return Move.None;
            if (!any && Vec3.Dot(k.At(from).Vel.Normalized, k.At(to).Vel.Normalized) < 0.72f) return Move.None;
            // From far away only a flight that goes more or less straight stays where the picture was made for it.
            var order = new[] { Move.Vista, Move.Reveal, Move.Slip };
            for (int i = 0; i < order.Length; i++) { var m = order[turn++ % order.Length]; if (m != Move.Vista || off < k.Size * 3f + 20f) return m; }
            return Move.Slip;
        }

        /// <summary>
        /// Lets the crew on the ground film what happens in front of it. When whoever it follows fires something, it goes along with that
        /// until it hits, instead of leaving it to the next camera. And it does not change its place for no reason.
        /// </summary>
        private static List<Cut> Filmed(Recording rec, Analysis analysis, List<Cut> all, DirectorOptions o)
        {
            if (!o.Kills) return all;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i]; if (c.Camera != CameraKind.TV) continue;
                if (c.Shot == null)
                {
                    var s = analysis.Shots.Where(x => x.Shooter == c.Subject && x.Launch > c.Start + 0.4f && x.Launch < c.End + 0.6f && x.Weapon.Samples.Count > 1).OrderBy(x => x.Launch).FirstOrDefault();
                    if (s != null)
                    {
                        c.Shot = s; float tail = Telecast.Returns(s) ? 8f : 5f;   // long enough to see the hit, and the crew turn back to whoever fired
                        float hit = Math.Min(s.End, s.Weapon.LastSample), until = Math.Min(rec.Duration, hit - s.Launch <= Telecast.Whole ? hit + tail : s.Launch + 9f);
                        // What the plan had for the same missile is not needed any more. Another event keeps its place.
                        while (i + 1 < all.Count && all[i + 1].Start < until)
                        {
                            var n = all[i + 1]; bool same = n.Subject == s.Weapon || n.Shot == s, filler = n.Shot == null && n.Subject.Kind != UnitKind.Missile;
                            if (same) { until = Math.Max(until, Math.Min(n.End, hit + tail)); if (n.End > until + 3f) { n.Start = until; if (n.Shot != s) { all[i + 1] = n; break; } } all.RemoveAt(i + 1); }
                            else if (filler) { if (n.End - until >= 3.5f) { n.Start = until; all[i + 1] = n; break; } until = Math.Max(until, n.End); all.RemoveAt(i + 1); }
                            else { until = n.Start; break; }
                        }
                        if (i + 1 < all.Count) until = all[i + 1].Start; else until = rec.Duration;
                        c.End = until; all[i] = c;
                    }
                }
                // The crew twice in a row, with the same aircraft: that is one scene.
                if (i == 0 || all[i - 1].Camera != CameraKind.TV) continue;
                var b = all[i - 1]; bool one = b.Subject == c.Subject || c.Shot != null && c.Shot.Shooter == b.Subject; if (!one || b.Shot != null || c.End - b.Start > 34f) continue;
                c.Start = b.Start; c.Subject = b.Subject; all[i] = c; all.RemoveAt(--i);
            }
            // What is left over between two events may be too short to understand. Then the shot before it stays on.
            for (int i = 1; i < all.Count; i++)
            {
                var c = all[i]; if (c.End - c.Start >= 2.5f || c.Shot != null || c.Subject.Kind == UnitKind.Missile) continue;
                var b = all[i - 1]; b.End = c.End; all[i - 1] = b; all.RemoveAt(i--);
            }
            return all;
        }

        /// <summary>Shows both along the wing of the subject, when the other one is ahead.</summary>
        private static bool Together(ref Cut cut, Track with, DirectorOptions o, int turn)
        {
            float mid = (cut.Start + cut.End) / 2; var me = cut.Subject.At(mid); var to = (with.At(mid).Pos - me.Pos).Normalized;
            bool ahead = Vec3.Dot(me.Rot.Rotate(new Vec3(0, 0, 1)), to) > 0.35f;
            if (ahead && cut.Subject.IsFlyer && turn % 3 != 0 && o.Angles.Contains(CameraKind.Wing)) cut.Camera = CameraKind.Wing;
            else return false;   // the chase camera looks straight ahead, so it cannot show another one
            cut.Look = with; return true;
        }
    }
}
