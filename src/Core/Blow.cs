using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// The moment in which something is struck. That is not when it is lost: an aircraft that a missile has torn open still flies for two to four
    /// seconds before the game counts it as destroyed, and by then the explosion is over.
    /// </summary>
    public sealed class Blow
    {
        public float T; public Track Of; public Shot Shot;

        public static List<Blow> All(Analysis a)
        {
            var all = new List<Blow>(); var by = new HashSet<Shot>();
            void Add(float t, Track of, Shot shot) { if (float.IsNaN(t) || of == null) return; foreach (var h in all) if (h.Of == of && Math.Abs(h.T - t) < 0.4f) return; all.Add(new Blow { T = t, Of = of, Shot = shot }); }
            foreach (var e in a.Events) if (e.Kind == EventKind.Kill && e.Shot != null && by.Add(e.Shot)) Add(Math.Min(e.T, Moment(e.Shot)), e.Subject, e.Shot);
            // Those that struck without destroying, and what guns and the ground do.
            foreach (var s in a.Shots) if (s.Target != null && !by.Contains(s) && s.Result == ShotResult.NearMiss && s.Target.Kind != UnitKind.Missile && s.ClosestApproach < 10f + s.Target.Size * 0.5f && Math.Abs(s.End - s.ClosestAt) < 0.5f && s.Target.AliveAt(s.ClosestAt)) Add(Moment(s), s.Target, s);
            foreach (var e in a.Events) if (e.Kind == EventKind.Loss && e.Subject != null) Add(e.T, e.Subject, null);
            all.Sort((x, y) => x.T.CompareTo(y.T)); return all;
        }
        private static float Moment(Shot s) => float.IsNaN(s.Burst) ? s.End : s.Burst;
    }
}
