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
        /// <summary>For a nuclear weapon that went off: when, where, and how strong in kilograms of TNT. NaN for everything else.</summary>
        public float Burst = float.NaN, Yield = float.NaN; public Vec3 BurstAt; public bool Nuclear => !float.IsNaN(Burst);
        /// <summary>From here on there is room for a camera behind the weapon that does not touch the shooter.</summary>
        public float Clear;
        /// <summary>When its motor stops, as far as the recorded speeds tell. After that it has no smoke and is only a dot in the sky.
        /// What pushes it on later, if anything does, leaves no smoke.</summary>
        public float Burnt;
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
            s.Burnt = s.Launch;
            for (float t = m.Start; t <= m.LastSample; t += 0.25f)
            {
                var v = m.At(t).Vel; s.TopSpeed = Math.Max(s.TopSpeed, v.Length);
                // Whatever still gets faster by more than gravity gives it has a motor that burns.
                if (t + 0.5f <= m.LastSample && v.Length > 1f && (m.At(t + 0.5f).Vel.Length - v.Length) * 2f + 9.81f * v.Y / v.Length > 4f && t < Math.Max(s.Burnt + 1f, s.Launch + 2f)) s.Burnt = t + 0.5f;
            }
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

        /// <summary>
        /// Everybody a pilot is after at a moment, the one above first. Older recordings only know that first one, but whoever is chased by a
        /// missile of theirs right now was one as well.
        /// </summary>
        public List<Track> TargetsOf(Recording rec, Track k, float t)
        {
            var all = new List<Track>(); void Add(Track x) { if (x != null && x != k && x.ExistsAt(t) && !all.Contains(x)) all.Add(x); }
            Add(TargetOf(rec, k, t)); if (k == null || k.Kind == UnitKind.Missile) return all;
            if (k.Picks.Count > 0) { foreach (int i in k.PicksAt(t)) Add(Find(rec, i)); return all; }
            foreach (var s in Shots) if (s.Shooter == k && s.Target != null && t >= s.Launch && t < Math.Min(s.End, s.Weapon.LastSample) && s.Weapon.LockedOn(s.Target.Index, t) == true) Add(s.Target);
            return all;
        }

        /// <summary>For riding along with everything one unit fires: which weapon to watch when. Of several at once, the first counts.</summary>
        /// <summary>A ride shorter than this is over before one knows what it is. Then the picture waits for the hit.</summary>
        public const float ShortestRide = 4f;

        public List<Cut> RidesOf(Track shooter, Func<Shot, Strike> strikes = null)
        {
            var rides = new List<Cut>(); float free = 0;
            foreach (var s in Shots.Where(s => s.Shooter == shooter).OrderBy(s => s.Launch))
            {
                float hit = Math.Min(s.End, s.Weapon.LastSample);
                var strike = strikes?.Invoke(s); float from = s.Clear;
                if (strike != null && strike.From - from < ShortestRide) from = strike.From;
                if (from < free || hit - from < 0.7f) continue;
                // The next weapon does not have to wait until the wreck of the last one has settled.
                if (rides.Count > 0 && rides[rides.Count - 1].End > from) { var last = rides[rides.Count - 1]; last.End = from; rides[rides.Count - 1] = last; }
                rides.Add(new Cut { Start = from, End = Math.Max(hit + 2f, strike?.To ?? 0f), Subject = s.Weapon }); free = hit + 2f;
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

    public enum CameraKind { Chase, Nose, Flyby, Free, Wing, Front, Impact, Cockpit, TV, Canopy, Movie, Mount }

    /// <summary>
    /// What a camera that only the director uses does during its shot. Slip: flies ahead and lets the aircraft pass close by. Vista: far away, a
    /// small aircraft in a wide land. Rise: comes up from below the tail and shows what is ahead. Away: in front of the aircraft, looking back
    /// past it at what it hit or at what is after it. Reveal: begins close to the nose and backs off in front of it. Top: from right above, with the
    /// land rushing past underneath, down to its side. Under: ahead and below, until it passes over the camera. Pair: with a long lens past one
    /// aircraft at the one that flies beside it.
    /// </summary>
    public enum Move { None, Slip, Vista, Rise, Away, Reveal, Top, Under, Pair }

    /// <summary>A place for the camera around its subject. All zero is the normal place.</summary>
    public struct Framing
    {
        /// <summary>Degrees around the subject, and up (below zero is down).</summary>
        public float Turn, Rise;
        /// <summary>0.2 is a fifth further away than normal, -0.2 a fifth closer.</summary>
        public float Further;
        /// <summary>Degrees around the subject for every second. Slow, like a camera on rails.</summary>
        public float Drift;
        public Move Move;
    }

    public struct Cut
    {
        public float Start, End;
        public CameraKind Camera;
        public Track Subject;
        /// <summary>For the impact camera: the weapon that arrives.</summary>
        public Shot Shot;
        /// <summary>What to keep in the picture together with the subject, if anything.</summary>
        public Track Look;
        /// <summary>How the picture is composed, so that not every shot is the same view from straight behind.</summary>
        public Framing Framing;
        /// <summary>Who flies together with the subject, when the picture should show all of them.</summary>
        public Formation Group;
    }
}
