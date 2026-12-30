using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// Puts a first film together: the best moments in order of time, each seen by another camera than the one before, with calm shots of the director
    /// at the beginning, at the end, and where much time passes between two moments.
    /// </summary>
    public static class Draft
    {
        public const int Most = 6;
        /// <returns>The shots, and for hits the moment around which it should be slow.</returns>
        public static List<(Cut Cut, float Slow)> Of(List<BigEvent> events, List<Cut> plan, float ends, Func<Track, float, bool> lives)
        {
            int Weight(BigEvent e) => e.Kind == Moment.Blast ? 6 : e.Kind == Moment.Hit ? e.Subject != null && e.Subject.IsFlyer ? 5 : 2 : e.Kind == Moment.Crash ? 4 : 3;
            var best = new List<BigEvent>(); foreach (var e in events.OrderByDescending(Weight).ThenBy(e => e.T)) { if (best.Count >= Most) break; if (best.Any(o => Math.Abs(o.T - e.T) < 5f)) continue; best.Add(e); }
            best.Sort((a, b) => a.T.CompareTo(b.T)); var film = new List<(Cut Cut, float Slow)>();
            // A piece of a shot that the director has planned anyway, between two times.
            bool Calm(float from, float to, float most, bool late)
            {
                Cut? got = null; float worth = 0f; foreach (var c in plan) { if (c.Subject == null || !c.Subject.IsFlyer || c.Shot != null || c.Camera == CameraKind.Impact || c.Camera == CameraKind.Free) continue; float a = Math.Max(from, c.Start), b = Math.Min(to, c.End); if (b - a < 2.5f || !lives(c.Subject, b)) continue; float v = Math.Min(most, b - a) + (c.Camera == CameraKind.Flyby || c.Camera == CameraKind.TV ? 1.5f : 0f) - (film.Count > 0 && film[film.Count - 1].Cut.Camera == c.Camera ? 3f : 0f) + (late ? c.Start : -c.Start) * 0.01f; if (got == null || v > worth) { got = c; worth = v; } }
                if (!(got is Cut g)) return false; float begin = Math.Max(from, g.Start), end = Math.Min(to, g.End); if (late) begin = Math.Max(begin, end - most); else end = Math.Min(end, begin + most); g.Start = begin; g.End = end; film.Add((g, float.NaN)); return true;
            }
            float at = 0f; Calm(0f, best.Count > 0 ? best[0].From : ends, 5f, false); if (film.Count > 0) at = film[0].Cut.End; int breaths = 0;
            foreach (var e in best)
            {
                if (film.Count > 1 && e.From - at > 25f && breaths < 2 && Calm(at + 2f, e.From - 1f, 3.5f, true)) breaths++;
                var angles = Encore.Angles(e, film.Count > 0 ? film[film.Count - 1].Cut.Camera : CameraKind.Movie, lives); if (angles.Count == 0) continue; var before = film.Count > 0 ? film[film.Count - 1].Cut.Camera : CameraKind.Movie; int i = angles.FindIndex(a => a.Camera != before); var c = angles[Math.Max(0, i)];
                c.Start = Math.Max(Math.Max(0f, e.From), at < e.T - 1f ? at : 0f); c.End = Math.Min(ends, e.To); if (c.End - c.Start < 1.5f) continue; film.Add((c, e.Kind == Moment.Hit && e.Subject != null && e.Subject.IsFlyer ? e.T : float.NaN)); at = c.End;
            }
            Calm(at + 1f, ends, 5f, true); if (film.Count > 1 || best.Count > 0) return film;
            // Nothing happens at all: then a few calm shots.
            film.Clear(); for (float t = 0f; film.Count < 5 && t < ends; t += Math.Max(8f, ends / 5f)) Calm(t, Math.Min(ends, t + Math.Max(8f, ends / 5f)), 5f, false); return film;
        }
    }
}
