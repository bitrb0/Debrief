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
            for (float t = m.Start; t <= m.LastSample; t += 0.25f) s.TopSpeed = Math.Max(s.TopSpeed, m.At(t).Vel.Length);
            if (s.Target == null) return s;
            if (s.Target.ExistsAt(s.Launch)) s.RangeAtLaunch = Vec3.Distance(m.At(s.Launch).Pos, s.Target.At(s.Launch).Pos);
            float until = Math.Min(Math.Max(m.LastSample, m.Start), s.End);
            Closest(m, s.Target, m.Start, until, 0.25f, s);
            if (!float.IsNaN(s.ClosestAt)) Closest(m, s.Target, Math.Max(m.Start, s.ClosestAt - 0.3f), Math.Min(until, s.ClosestAt + 0.3f), 0.01f, s);
            if (ended && s.ClosestApproach < 30f + s.Target.Size) s.Result = ShotResult.NearMiss;
            return s;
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

    public enum CameraKind { Chase, Orbit, Nose, Flyby, Free }

    public struct Cut
    {
        public float Start, End;
        public CameraKind Camera;
        public Track Subject;
    }

    /// <summary>Plans the automatic "Ace Combat" edit: who to watch, when, and from where.</summary>
    public static class Director
    {
        public static List<Cut> Plan(Recording rec, Analysis analysis)
        {
            var cuts = new List<Cut>();
            float busyUntil = 0;
            foreach (var e in analysis.Events.Where(e => e.Kind == EventKind.Kill && e.Shot != null)
                         .OrderBy(e => e.T).ThenByDescending(e => Interest(e)))
            {
                var s = e.Shot;
                float impact = Math.Min(s.End, e.T);
                float ride = Math.Max(s.Launch, impact - 7f);
                float open = s.Launch < ride - 0.5f || s.Shooter == null ? ride : Math.Max(0, s.Launch - 3f);
                if (open < busyUntil || e.Subject.Kind == UnitKind.Building) continue;
                if (open < ride) cuts.Add(new Cut { Start = open, End = ride, Camera = CameraKind.Chase, Subject = s.Shooter });
                float cutToVictim = Math.Max(ride, impact - 1.5f);
                if (cutToVictim > ride) cuts.Add(new Cut { Start = ride, End = cutToVictim, Camera = CameraKind.Chase, Subject = s.Weapon });
                busyUntil = Math.Min(rec.Duration, Math.Max(impact, e.T) + 4f);
                cuts.Add(new Cut { Start = cutToVictim, End = busyUntil, Camera = CameraKind.Orbit, Subject = e.Subject });
            }
            return FillGaps(rec, cuts);
        }

        private static int Interest(ReplayEvent e) =>
            (e.Subject.IsFlyer ? 4 : 0) + (e.Other != null && e.Other.Player != "" ? 2 : 0) + (e.Subject.Player != "" ? 2 : 0);

        private static List<Cut> FillGaps(Recording rec, List<Cut> planned)
        {
            var all = new List<Cut>();
            var stars = rec.Tracks.Where(t => t.IsFlyer && t.Samples.Count > 1)
                .OrderByDescending(t => t.Player != "" && t.Player == rec.LocalPlayer).ThenByDescending(t => t.Player != "").ThenBy(t => t.Index).ToList();
            var angles = new[] { CameraKind.Flyby, CameraKind.Chase, CameraKind.Orbit };
            int turn = 0;
            float at = 0;
            void Fill(float until)
            {
                while (until - at > 0.01f)
                {
                    float end = until - at < 14f ? until : at + 9f;
                    float mid = (at + end) / 2;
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
