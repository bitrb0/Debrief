using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    public enum Moment { Hit, Crash, Ejection, Blast }

    /// <summary>Something that is worth to be seen more than once, and how it can be filmed.</summary>
    public sealed class BigEvent
    {
        public Moment Kind; public float T, From, To; public Track Subject; public Shot Shot;
        /// <summary>Everybody who has a part in it. When the director shows one of them at that time, it shows this.</summary>
        public readonly HashSet<Track> Cast = new HashSet<Track>();
        public bool Shows(Track subject, Track look, Shot shot) => subject != null && Cast.Contains(subject) || look != null && Cast.Contains(look) || shot != null && shot == Shot;
    }

    /// <summary>Finds the big moments of a recording and chooses other cameras for each time they are shown again.</summary>
    public static class Encore
    {
        /// <param name="pilot">Whether a track is somebody who got out of an aircraft.</param>
        public static List<BigEvent> Events(Recording rec, Analysis analysis, IEnumerable<Crash> crashes, Func<Track, bool> pilot)
        {
            var all = new List<BigEvent>();
            BigEvent Add(Moment kind, float t, float before, float after, Track subject, Shot shot)
            {
                var e = new BigEvent { Kind = kind, T = t, From = Math.Max(0f, t - before), To = Math.Min(rec.Duration, t + after), Subject = subject, Shot = shot }; if (subject != null) e.Cast.Add(subject);
                if (shot != null) { e.Cast.Add(shot.Weapon); if (shot.Shooter != null) e.Cast.Add(shot.Shooter); if (shot.Target != null) e.Cast.Add(shot.Target); } if (e.To - e.From > 2f) all.Add(e); return e;
            }
            foreach (var s in analysis.Shots.Where(s => s.Nuclear)) Add(Moment.Blast, s.Burst, 2.5f, 14f, s.Weapon, s);
            foreach (var e in analysis.Events) if (e.Kind == EventKind.Kill && e.Subject != null && (e.Shot != null || e.Subject.IsFlyer) && e.Subject.Kind != UnitKind.Missile && (e.Shot == null || !e.Shot.Nuclear)) Add(Moment.Hit, e.T, 3f, e.Subject.IsFlyer ? 4.5f : 4f, e.Subject, e.Shot);
            foreach (var c in crashes.Where(c => c.First)) Add(Moment.Crash, c.T, 3.5f, 4f, c.Track, null);
            foreach (var p in rec.Tracks) if (p.Samples.Count > 1 && pilot(p))
            {
                Track from = null; float best = 60f; foreach (var k in rec.Tracks) if (k.IsFlyer && k.ExistsAt(p.Start)) { float d = Vec3.Distance(k.At(p.Start).Pos, p.At(p.Start).Pos); if (d < best) { best = d; from = k; } }
                // Somebody who climbs out on the ground is no event.
                if (from != null && from.At(p.Start).Vel.Length > 25f) { var e = Add(Moment.Ejection, p.Start, 2f, 5f, p, null); e.Cast.Add(from); }
            }
            // Of several that happen at the same time and place only the biggest counts, or the picture would jump back again and again.
            int Weight(BigEvent e) => e.Kind == Moment.Blast ? 5 : e.Kind == Moment.Hit ? e.Subject.IsFlyer ? 4 : e.Subject.Kind == UnitKind.Ship ? 3 : 1 : e.Kind == Moment.Crash ? 3 : 2;
            var kept = new List<BigEvent>(); foreach (var e in all.OrderByDescending(Weight).ThenBy(e => e.T)) { var near = kept.FirstOrDefault(o => o.From < e.To && e.From < o.To && (o.Cast.Overlaps(e.Cast) || Close(o, e))); if (near == null) kept.Add(e); else near.Cast.UnionWith(e.Cast); }
            return kept.OrderBy(e => e.To).ToList();
        }
        private static bool Close(BigEvent a, BigEvent b) { float t = (a.T + b.T) / 2f; Vec3 At(Track k) => k.At(Math.Max(k.Start, Math.Min(k.End, t))).Pos; return a.Subject == null || b.Subject == null || Vec3.Distance(At(a.Subject), At(b.Subject)) < 3000f; }

        /// <summary>The cameras for one event, the best first. The one that has shown it already comes last.</summary>
        public static List<Cut> Angles(BigEvent e, CameraKind shown, Func<Track, float, bool> lives)
        {
            var all = new List<Cut>(); var who = e.Subject; void Add(CameraKind c, Track k, Shot s = null, Track look = null, Framing f = default) { if (k != null && lives(k, e.From) || k != null && c != CameraKind.Nose && k.Start <= e.T && k.End > e.T) all.Add(new Cut { Start = e.From, End = e.To, Camera = c, Subject = k, Shot = s, Look = look, Framing = f }); }
            switch (e.Kind)
            {
                case Moment.Blast: Add(CameraKind.Impact, e.Shot.Weapon, e.Shot); Add(CameraKind.Chase, e.Shot.Shooter, null, null, new Framing { Turn = 160f, Rise = 8f, Further = 0.4f }); break;
                case Moment.Hit:
                    if (e.Shot != null) Add(CameraKind.Impact, e.Shot.Weapon, e.Shot);
                    Add(CameraKind.TV, who); if (e.Shot != null) Add(CameraKind.Chase, e.Shot.Weapon, null, null, new Framing { Turn = 12f, Rise = 4f });
                    if (who.IsFlyer) { Add(CameraKind.Flyby, who); Add(CameraKind.Chase, who, null, null, new Framing { Turn = 140f, Rise = 6f, Further = 0.8f }); Add(CameraKind.Chase, who, null, null, new Framing { Turn = -60f, Rise = 14f, Further = 1.2f }); }
                    else { Add(CameraKind.Chase, who, null, null, new Framing { Turn = 130f, Rise = 10f, Further = 1.4f }); Add(CameraKind.Chase, who, null, null, new Framing { Turn = -50f, Rise = 28f, Further = 2f }); }
                    break;
                case Moment.Crash: Add(CameraKind.TV, who); Add(CameraKind.Chase, who, null, null, new Framing { Turn = 100f, Rise = 8f, Further = 0.8f }); Add(CameraKind.Flyby, who); Add(CameraKind.Chase, who, null, null, new Framing { Turn = -25f, Rise = 22f, Further = 1.4f }); break;
                case Moment.Ejection: var from = e.Cast.FirstOrDefault(k => k.IsFlyer); Add(CameraKind.Chase, from, null, null, new Framing { Turn = 75f, Rise = 6f, Further = 0.3f }); Add(CameraKind.TV, from); Add(CameraKind.Chase, from, null, null, new Framing { Turn = -150f, Rise = 12f, Further = 0.6f }); Add(CameraKind.Flyby, from); break;
            }
            // The same camera again only when nothing else is left.
            return all.OrderBy(c => c.Camera == shown && c.Framing.Turn == 0f ? 1 : 0).ToList();
        }
    }
}
