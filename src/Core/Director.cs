using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    public sealed class DirectorOptions
    {
        public readonly HashSet<CameraKind> Angles = new HashSet<CameraKind> { CameraKind.Flyby, CameraKind.Chase, CameraKind.Wing, CameraKind.Front, CameraKind.TV };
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
            return wish;
        }
    }

    /// <summary>Plans the automatic "Ace Combat" edit: who to watch, when, from where, and what else belongs in the picture.</summary>
    public static class Director
    {
        // Something to look at that is nearer is in the way of the camera.
        private const float Near = 120f;
        /// <summary>Further away than this it is only a dot, and the picture would be of empty sky.</summary>
        private static float Far(Track k) => Math.Max(2500f, Math.Min(12000f, k.Size * 250f));

        public static List<Cut> Plan(Recording rec, Analysis analysis, DirectorOptions options = null)
        {
            var o = options ?? new DirectorOptions();
            // A player who was shot down comes back as a new unit, and that is still them.
            bool Star(Track k) => k != null && (k == o.Star || o.Star.Player != "" && k.Player == o.Star.Player);
            var cuts = new List<Cut>();
            float busyUntil = 0; int fired = 0;
            // The crew on the ground shows a hit best, so most of them are theirs. Now and then another angle keeps it fresh.
            bool Crew() => o.Angles.Contains(CameraKind.TV) && fired++ % 4 != 3;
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
                    cuts.Add(new Cut { Start = before, End = busyUntil, Camera = Crew() ? CameraKind.TV : o.Pick(CameraKind.Chase), Subject = e.Subject });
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
                // From the launch to the hit when the flight is short, and otherwise from shortly before the hit.
                bool crew = o.Kills && Crew();
                if (crew && own && s.Shooter != null && o.Launches && s.Launch - 1f >= busyUntil && impact - s.Launch <= 14f)
                {
                    busyUntil = Math.Min(rec.Duration, Math.Max(impact, e.T) + (o.Impact ? 8f : 5f));
                    cuts.Add(new Cut { Start = Math.Max(Math.Max(0f, s.Launch - 3f), cuts.Count > 0 ? cuts[cuts.Count - 1].End : 0f), End = busyUntil, Camera = CameraKind.TV, Subject = s.Shooter, Shot = s });
                    continue;
                }
                if (open < ride && o.Launches) cuts.Add(new Cut { Start = open, End = ride, Camera = o.Pick(CameraKind.Chase), Subject = s.Shooter, Look = o.Aims && Fits(s.Shooter, e.Subject, open) && Fits(s.Shooter, e.Subject, ride) ? e.Subject : null });
                float cutToVictim = Math.Max(ride, impact - (crew ? 5f : o.Impact ? Strike.Lead : 1.5f));
                // The missile's own shot always chases it: the other angles are made for aircraft.
                if (cutToVictim > ride && o.Missiles) cuts.Add(new Cut { Start = ride, End = cutToVictim, Camera = CameraKind.Chase, Subject = s.Weapon, Look = o.Aims && e.Subject.Kind != UnitKind.Missile ? e.Subject : null });
                float close = Math.Min(rec.Duration, Math.Max(impact, e.T) + (o.Impact ? 8f : o.Dynamic && e.Subject.IsFlyer ? Falls(e.Subject, e.T) : 4f));
                // A camera right behind a vehicle sees nothing but fire, so those are watched from the side of the road.
                var angle = crew ? CameraKind.TV : o.Impact ? CameraKind.Impact : e.Subject.IsFlyer ? o.Pick(CameraKind.Chase) : CameraKind.Flyby;
                if (o.Kills) cuts.Add(new Cut { Start = cutToVictim, End = close, Camera = angle, Subject = e.Subject, Shot = s });
                busyUntil = o.Kills ? close : cutToVictim;
            }
            if (!o.Flying && o.Star == null) return cuts;
            return FillGaps(rec, analysis, cuts, o, o.Star != null ? rec.Tracks.Where(k => Star(k) && k.Samples.Count > 0).OrderBy(k => k.Start).ToList() : null);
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
            foreach (var g in rec.Tracers) { if (g.Start > to) break; if (g.Shooter == k.Index && g.Start > from) { sum += 2.5f; break; } }
            if (!k.IsFlyer) return sum;
            float near = 8000f;
            foreach (var e in rec.Tracks) if (e.IsFlyer && e.Side != k.Side && e.AliveAt(mid)) near = Math.Min(near, Vec3.Distance(k.At(mid).Pos, e.At(mid).Pos));
            return sum + (1f - near / 8000f) * 2f;
        }

        // A chase shot is the plainest of all, so these stay close to straight behind: a little to one side, a little higher.
        private static readonly Framing[] views =
        {
            new Framing { Turn = 22, Rise = 1, Drift = -1f }, new Framing { Turn = -28, Rise = 5, Further = 0.15f, Drift = 1f }, new Framing { Turn = 8, Rise = 9, Further = 0.3f }, new Framing { Turn = -14, Rise = 2, Drift = -0.8f }
        };

        // With something else in the picture there is less room to move.
        private static readonly Framing[] pairs =
        {
            new Framing { Turn = -8, Rise = 2 }, new Framing { Turn = 10, Rise = -3, Further = -0.15f }, new Framing { Turn = -4, Rise = 9, Further = 0.45f }, new Framing { Turn = 14, Rise = 3, Further = 0.15f }
        };

        private static List<Cut> FillGaps(Recording rec, Analysis analysis, List<Cut> planned, DirectorOptions o, List<Track> own)
        {
            var all = new List<Cut>();
            // Without a star everyone who can do something takes part. What only stands around is not worth a look.
            var cast = own != null ? null : rec.Tracks.Where(k => k.Samples.Count > 1 && (k.IsFlyer || k.Kind == UnitKind.Vehicle || k.Kind == UnitKind.Ship) && (!o.PlayersOnly || k.Player != "")).ToList();
            var seen = new Dictionary<Track, float>();
            var angles = new[] { CameraKind.Flyby, CameraKind.Chase, CameraKind.Wing, CameraKind.Front, CameraKind.TV, CameraKind.Nose }.Where(o.Angles.Contains).ToArray();
            if (angles.Length == 0) angles = new[] { CameraKind.Chase };
            // With nothing to look at, an aircraft going past shows more than a camera that hangs behind it.
            var quiet = o.Aims ? new[] { CameraKind.Flyby, CameraKind.Wing, CameraKind.TV, CameraKind.Front, CameraKind.Flyby, CameraKind.Chase, CameraKind.Nose }.Where(o.Angles.Contains).ToArray() : angles;
            if (quiet.Length == 0) quiet = angles;
            float length = Math.Max(2f, o.ShotLength);
            int turn = 0, view = 0, pair = 0, calm = 0;
            float at = 0;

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
                    float wish = length, end, mid; Track who;
                    // Never leave the star: before it is there show where it will be, after it is gone where it ended.
                    Track Who() => own != null ? own.LastOrDefault(t => t.Start <= mid) ?? own[0] : Cast(end);
                    if (o.Dynamic)
                    {
                        // Quick cuts in a fight, long looks at a quiet flight, and never twice exactly the same.
                        end = Math.Min(until, at + 6f); mid = (at + end) / 2; who = Who();
                        float busy = who != null ? Action(rec, analysis, who, at, end) : 0f;
                        wish = Math.Max(4.5f, Math.Min(14f, 15f - 1.7f * busy)) * (1f + 0.1f * (all.Count % 3 - 1));
                        // An aircraft that passes by is gone after a while.
                        if (quiet[calm % quiet.Length] == CameraKind.Flyby) wish = Math.Min(wish, 8f);
                    }
                    end = until - at < wish * 1.55f ? until : at + wish; mid = (at + end) / 2; who = Who();
                    if (who != null)
                    {
                        var cut = new Cut { Start = at, End = end, Subject = who }; turn++;
                        var with = o.Aims && end - at > 2f ? Partner(rec, analysis, who, at, end) : null;
                        if (with == null || !Together(ref cut, with, o, turn))
                        {
                            cut.Camera = quiet[calm++ % quiet.Length];
                            // Nothing goes past while it stands on the ground.
                            if (cut.Camera == CameraKind.Flyby && who.IsFlyer && who.ExistsAt(mid) && who.At(mid).Vel.Length < 15f) cut.Camera = quiet.FirstOrDefault(k => k != CameraKind.Flyby);
                        }
                        if (cut.Camera == CameraKind.Chase) { cut.Framing = cut.Look != null ? pairs[pair++ % pairs.Length] : o.Aims ? views[view++ % views.Length] : default; }
                        all.Add(cut); seen[who] = end;
                    }
                    at = end;
                }
            }
            foreach (var c in planned) { Fill(c.Start); all.Add(c); seen[c.Subject] = c.End; if (c.Shot?.Shooter != null) seen[c.Shot.Shooter] = c.Start; at = c.End; }
            Fill(rec.Duration);
            return all;
        }

        /// <summary>Picks an angle that has both in it: over the shoulder of the subject, or along its wing when the other one is ahead.</summary>
        private static bool Together(ref Cut cut, Track with, DirectorOptions o, int turn)
        {
            float mid = (cut.Start + cut.End) / 2; var me = cut.Subject.At(mid); var to = (with.At(mid).Pos - me.Pos).Normalized;
            bool ahead = Vec3.Dot(me.Rot.Rotate(new Vec3(0, 0, 1)), to) > 0.35f;
            if (ahead && cut.Subject.IsFlyer && turn % 3 != 0 && o.Angles.Contains(CameraKind.Wing)) cut.Camera = CameraKind.Wing;
            else if (o.Angles.Count == 0 || o.Angles.Contains(CameraKind.Chase)) cut.Camera = CameraKind.Chase;
            else return false;
            cut.Look = with; return true;
        }
    }
}
