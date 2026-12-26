using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    public enum ShotResult { InFlight, Miss, NearMiss, Kill }

    /// <summary>Everything worth knowing about one missile or bomb.</summary>
    public sealed class Shot
    {
        public Track Weapon, Shooter, Target;
        public float Launch, End;
        /// <summary>At launch. NaN when unknown.</summary>
        public float RangeAtLaunch = float.NaN, ShooterSpeed = float.NaN, ShooterAltitude = float.NaN;
        public float ClosestApproach = float.NaN, ClosestAt = float.NaN, TopSpeed;
        public ShotResult Result;
        /// <summary>From here on there is room for a camera behind the weapon that does not touch the shooter.</summary>
        public float Clear;
    }

    public enum EventKind { Launch, Kill, Loss }

    public sealed class ReplayEvent
    {
        public float T;
        public EventKind Kind;
        public Track Subject, Other;
        public Shot Shot;
        public string Text = "";
    }

    public sealed class Analysis
    {
        public readonly List<Shot> Shots = new List<Shot>();
        public readonly List<ReplayEvent> Events = new List<ReplayEvent>();

        public static Analysis Of(Recording rec)
        {
            var a = new Analysis();
            foreach (var m in rec.Tracks)
                if (m.Kind == UnitKind.Missile && m.Samples.Count > 0) a.Shots.Add(Examine(rec, m));
            a.CreditKills(rec);
            a.Events.Sort((x, y) => x.T.CompareTo(y.T));
            return a;
        }

        private static Track Find(Recording rec, int i) => i >= 0 && i < rec.Tracks.Count && rec.Tracks[i].Samples.Count > 0 ? rec.Tracks[i] : null;

        private static Shot Examine(Recording rec, Track m)
        {
            var s = new Shot { Weapon = m, Shooter = Find(rec, m.Owner), Target = Find(rec, m.Target), Launch = m.Start };
            bool ended = !float.IsNaN(m.DestroyedAt) || !float.IsNaN(m.RemovedAt);
            s.End = !float.IsNaN(m.DestroyedAt) ? m.DestroyedAt : !float.IsNaN(m.RemovedAt) ? m.RemovedAt : rec.Duration;
            s.Result = ended ? ShotResult.Miss : ShotResult.InFlight;
            if (s.Shooter != null && s.Shooter.ExistsAt(s.Launch))
            {
                var p = s.Shooter.At(s.Launch);
                s.ShooterSpeed = p.Vel.Length; s.ShooterAltitude = p.Pos.Y;
            }
            s.Clear = s.Launch;
            if (s.Shooter != null && s.Shooter.IsFlyer)
                while (s.Clear < Math.Min(s.Launch + 6f, m.LastSample) && s.Shooter.ExistsAt(s.Clear) && Vec3.Distance(m.At(s.Clear).Pos, s.Shooter.At(s.Clear).Pos) < s.Shooter.Size * 0.75f + 20f) s.Clear += 0.05f;
            for (float t = m.Start; t <= m.LastSample; t += 0.25f) s.TopSpeed = Math.Max(s.TopSpeed, m.At(t).Vel.Length);
            if (s.Target == null) return s;
            if (s.Target.ExistsAt(s.Launch)) s.RangeAtLaunch = Vec3.Distance(m.At(s.Launch).Pos, s.Target.At(s.Launch).Pos);
            float until = Math.Min(Math.Max(m.LastSample, m.Start), s.End);
            Closest(m, s.Target, m.Start, until, 0.25f, s);
            if (!float.IsNaN(s.ClosestAt)) Closest(m, s.Target, Math.Max(m.Start, s.ClosestAt - 0.3f), Math.Min(until, s.ClosestAt + 0.3f), 0.01f, s);
            if (ended && s.ClosestApproach < 30f + s.Target.Size) s.Result = ShotResult.NearMiss;
            return s;
        }

        /// <summary>
        /// Whom a unit is after at a moment, or nobody. A missile has its own target. A pilot has the one they selected, and it stays
        /// for a moment after they let go of it or destroyed it. Only where a recording says nothing about selected targets do the
        /// shots count. It never guesses: a camera that jumps to someone who was not a target is worse than one that looks ahead.
        /// </summary>
        public Track TargetOf(Recording rec, Track k, float t)
        {
            if (k == null || k.Samples.Count == 0) return null;
            if (k.Kind == UnitKind.Missile) { var own = Find(rec, k.Target); return own != null && own.ExistsAt(t) ? own : null; }
            Track best = null;
            if (k.Aims.Count > 0)
            {
                foreach (var a in k.Aims)
                {
                    if (a.Key > t) break;
                    if (a.Value >= 0) best = Find(rec, a.Value); else if (t > a.Key + Linger) best = null;
                }
                return best != null && best.ExistsAt(t) ? best : null;
            }
            float when = float.MaxValue;
            foreach (var s in Shots)
                if (s.Shooter == k && s.Target != null && s.Target.ExistsAt(t) && t > s.Launch - 2f && t < s.End + Linger && Math.Abs(t - s.Launch) < when) { when = Math.Abs(t - s.Launch); best = s.Target; }
            return best;
        }
        private const float Linger = 4f;

        /// <summary>For riding along with everything one unit fires: which weapon to watch when. Of several at once, the first counts.</summary>
        public List<Cut> RidesOf(Track shooter, Func<Shot, Strike> strikes = null)
        {
            var rides = new List<Cut>(); float free = 0;
            foreach (var s in Shots.Where(s => s.Shooter == shooter).OrderBy(s => s.Launch))
            {
                float hit = Math.Min(s.End, s.Weapon.LastSample);
                if (s.Clear < free || hit - s.Clear < 0.7f) continue;
                // The next weapon does not have to wait until the wreck of the last one has settled.
                if (rides.Count > 0 && rides[rides.Count - 1].End > s.Clear) { var last = rides[rides.Count - 1]; last.End = s.Clear; rides[rides.Count - 1] = last; }
                rides.Add(new Cut { Start = s.Clear, End = Math.Max(hit + 2f, strikes?.Invoke(s)?.To ?? 0f), Subject = s.Weapon }); free = hit + 2f;
            }
            return rides;
        }

        private static void Closest(Track m, Track target, float from, float to, float step, Shot s)
        {
            int n = (int)Math.Ceiling((to - from) / step);
            for (int i = 0; i <= n; i++)
            {
                float t = Math.Min(to, from + i * step);
                if (!target.ExistsAt(t)) continue;
                float d = Vec3.Distance(m.At(t).Pos, target.At(t).Pos);
                if (float.IsNaN(s.ClosestApproach) || d < s.ClosestApproach) { s.ClosestApproach = d; s.ClosestAt = t; }
            }
        }

        private void CreditKills(Recording rec)
        {
            foreach (var s in Shots)
                Events.Add(new ReplayEvent { T = s.Launch, Kind = EventKind.Launch, Subject = s.Shooter ?? s.Weapon, Other = s.Target, Shot = s,
                    Text = (s.Shooter != null ? s.Shooter.Label + " fired " : "Launch: ") + s.Weapon.TypeLabel + (s.Target != null ? " at " + s.Target.Label : "") });
            foreach (var v in rec.Tracks)
            {
                if (float.IsNaN(v.DestroyedAt) || v.Kind == UnitKind.Missile || v.Samples.Count == 0) continue;
                // The credited weapon is the one that ended closest to the victim, shortly before it died. A guess from
                // the recorded paths: guns, fires and crashes stay uncredited.
                Shot best = null; float bestScore = float.MaxValue;
                foreach (var s in Shots)
                {
                    float gap = v.DestroyedAt - s.End;
                    if (gap < -1f || gap > 4f || !v.ExistsAt(Math.Min(s.End, v.DestroyedAt))) continue;
                    float at = Math.Min(s.End, s.Weapon.LastSample);
                    float d = s.Target == v && !float.IsNaN(s.ClosestApproach) ? s.ClosestApproach : Vec3.Distance(s.Weapon.At(at).Pos, v.At(at).Pos);
                    if (d > 60f + v.Size) continue;
                    float score = d + Math.Abs(gap) * 10f - (s.Target == v ? 100f : 0f);
                    if (score < bestScore) { bestScore = score; best = s; }
                }
                if (best != null)
                {
                    if (best.Target == null || best.Target == v) { best.Target = v; best.Result = ShotResult.Kill; }
                    Events.Add(new ReplayEvent { T = v.DestroyedAt, Kind = EventKind.Kill, Subject = v, Other = best.Shooter, Shot = best,
                        Text = v.Label + " destroyed by " + (best.Shooter != null ? best.Shooter.Label + " with " : "") + best.Weapon.TypeLabel });
                }
                else Events.Add(new ReplayEvent { T = v.DestroyedAt, Kind = EventKind.Loss, Subject = v, Text = v.Label + " destroyed" });
            }
        }
    }

    public enum CameraKind { Chase, Nose, Flyby, Free, Wing, Front, Impact }

    public struct Cut
    {
        public float Start, End;
        public CameraKind Camera;
        public Track Subject;
        /// <summary>For the impact camera: the weapon that arrives.</summary>
        public Shot Shot;
    }

    /// <summary>What the director may show. Everything is on by default except the nose camera.</summary>
    public sealed class DirectorOptions
    {
        public readonly HashSet<CameraKind> Angles = new HashSet<CameraKind> { CameraKind.Flyby, CameraKind.Chase, CameraKind.Wing, CameraKind.Front };
        public bool Launches = true, Missiles = true, Kills = true, Flying = true, PlayersOnly = false, Impact = false;
        public float ShotLength = 9f;
        /// <summary>Stay with this unit and what it fires. Nothing: the whole battle.</summary>
        public Track Star;
        /// <summary>The wished angle if it is allowed, otherwise any allowed one.</summary>
        internal CameraKind Pick(CameraKind wish)
        {
            if (Angles.Count == 0 || Angles.Contains(wish)) return wish;
            foreach (var k in new[] { CameraKind.Chase, CameraKind.Flyby, CameraKind.Front, CameraKind.Wing, CameraKind.Nose }) if (Angles.Contains(k)) return k;
            return wish;
        }
    }

    /// <summary>Plans the automatic "Ace Combat" edit: who to watch, when, and from where.</summary>
    public static class Director
    {
        public static List<Cut> Plan(Recording rec, Analysis analysis, DirectorOptions options = null)
        {
            var o = options ?? new DirectorOptions();
            // A player who was shot down comes back as a new unit, and that is still them.
            bool Star(Track k) => k != null && (k == o.Star || o.Star.Player != "" && k.Player == o.Star.Player);
            var cuts = new List<Cut>();
            float busyUntil = 0;
            // Without missile and kill shots there is nothing to plan around, so the gaps fill everything.
            foreach (var e in analysis.Events.Where(e => e.Kind == EventKind.Kill && e.Shot != null && (o.Launches || o.Missiles || o.Kills))
                         .OrderBy(e => e.T).ThenByDescending(e => Interest(e)))
            {
                var s = e.Shot; bool own = o.Star == null || Star(s.Shooter);
                if (!own && !Star(e.Subject)) continue;
                float impact = Math.Min(s.End, e.T);
                float ride = Math.Max(s.Launch, impact - 7f);
                float open = s.Launch < ride - 0.5f || s.Shooter == null ? ride : Math.Max(0, s.Launch - 3f);
                // The camera behind the missile would fly through whoever fired it, so stay with them until there is room.
                bool roomy = Math.Max(ride, s.Clear) < impact - 2f;
                ride = Math.Max(ride, roomy ? s.Clear : impact - 1.5f);
                // When the star is the one that is hit, there is no need to visit whoever fired.
                if (!own) open = ride = Math.Max(ride, impact - (o.Impact ? Strike.Lead : 1.5f));
                if (open < busyUntil || e.Subject.Kind == UnitKind.Building) continue;
                if (o.PlayersOnly && o.Star == null && e.Subject.Player == "" && (s.Shooter == null || s.Shooter.Player == "")) continue;
                if (open < ride && o.Launches) cuts.Add(new Cut { Start = open, End = ride, Camera = o.Pick(CameraKind.Chase), Subject = s.Shooter });
                float cutToVictim = Math.Max(ride, impact - (o.Impact ? Strike.Lead : 1.5f));
                // The missile's own shot always chases it: the other angles are made for aircraft.
                if (cutToVictim > ride && o.Missiles) cuts.Add(new Cut { Start = ride, End = cutToVictim, Camera = CameraKind.Chase, Subject = s.Weapon });
                float close = Math.Min(rec.Duration, Math.Max(impact, e.T) + (o.Impact ? 6f : 4f));
                if (o.Kills) cuts.Add(new Cut { Start = cutToVictim, End = close, Camera = o.Impact ? CameraKind.Impact : o.Pick(CameraKind.Chase), Subject = e.Subject, Shot = s });
                busyUntil = o.Kills ? close : cutToVictim;
            }
            return o.Flying || o.Star != null ? FillGaps(rec, cuts, o, o.Star != null ? rec.Tracks.Where(k => Star(k) && k.Samples.Count > 0).OrderBy(k => k.Start).ToList() : null) : cuts;
        }

        private static int Interest(ReplayEvent e) =>
            (e.Subject.IsFlyer ? 4 : 0) + (e.Other != null && e.Other.Player != "" ? 2 : 0) + (e.Subject.Player != "" ? 2 : 0);

        private static List<Cut> FillGaps(Recording rec, List<Cut> planned, DirectorOptions o, List<Track> own)
        {
            var all = new List<Cut>();
            var stars = rec.Tracks.Where(t => t.IsFlyer && t.Samples.Count > 1)
                .OrderByDescending(t => t.Player != "" && t.Player == rec.LocalPlayer).ThenByDescending(t => t.Player != "").ThenBy(t => t.Index).ToList();
            var angles = new[] { CameraKind.Flyby, CameraKind.Chase, CameraKind.Wing, CameraKind.Front, CameraKind.Nose }.Where(o.Angles.Contains).ToArray();
            if (angles.Length == 0) angles = new[] { CameraKind.Chase };
            float length = Math.Max(2f, o.ShotLength);
            int turn = 0;
            float at = 0;
            void Fill(float until)
            {
                while (until - at > 0.01f)
                {
                    float end = until - at < length * 1.55f ? until : at + length;
                    float mid = (at + end) / 2;
                    if (own != null)
                    {
                        // Never leave the star: before it is there show where it will be, after it is gone where it ended.
                        var star = own.LastOrDefault(t => t.Start <= mid) ?? own[0];
                        all.Add(new Cut { Start = at, End = end, Camera = angles[turn++ % angles.Length], Subject = star });
                        at = end; continue;
                    }
                    // Players take turns first; without any, whoever is flying.
                    var here = stars.Where(t => t.AliveAt(at) && t.AliveAt(mid) && t.At(mid).Vel.Length > 15f).ToList();
                    if (here.Count == 0) here = stars.Where(t => t.AliveAt(at)).ToList();
                    if (here.Any(t => t.Player != "")) here = here.Where(t => t.Player != "").ToList();
                    if (here.Count > 0) all.Add(new Cut { Start = at, End = end, Camera = angles[turn % angles.Length], Subject = here[turn / 2 % here.Count] });
                    turn++;
                    at = end;
                }
            }
            foreach (var c in planned) { Fill(c.Start); all.Add(c); at = c.End; }
            Fill(rec.Duration);
            return all;
        }
    }
}
