using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// What the warning systems of an aircraft had to say: radars that swept over it, and missiles on their way to it. A recording
    /// does not contain them, but it does contain everybody's place, and with the game's own rules the warnings follow from that.
    /// </summary>
    public sealed class Warnings
    {
        /// <summary>The radar of a type of unit. Nobody has one with a range of 0.</summary>
        public struct Radar { public float Range, Every, Cone, Least, Most; }
        public enum Tone { New, Weak, Seen, Aimed }
        public struct Ping { public float T; public Track From; public Tone Tone; }
        /// <summary>A missile that the aircraft knew about, from when to when, and what it steers by: ARH, SARH, ARAD, IR or Optical.</summary>
        public struct Threat { public float From, To; public Track Missile; public string Seeker; }

        public readonly List<Ping> Pings = new List<Ping>();
        public readonly List<Threat> Threats = new List<Threat>();

        /// <param name="radar">The radar of a unit.</param>
        /// <param name="seeker">What a missile steers by, or nothing when it does not steer at anybody.</param>
        /// <param name="echo">How well radars see this aircraft: the game's own number.</param>
        public Warnings(Recording rec, Track k, Func<Track, Radar> radar, Func<Track, string> seeker, float echo)
        {
            float end = Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt);
            foreach (var m in rec.Tracks)
            {
                if (m.Kind != UnitKind.Missile || m.Target != k.Index && !m.Locks.Exists(l => l.Value == k.Index) || m.Samples.Count < 2 || m.Side != "" && m.Side == k.Side) continue;
                string by = seeker(m); if (string.IsNullOrEmpty(by)) continue;
                float until = Math.Min(end, Math.Min(m.LastSample, float.IsNaN(m.DestroyedAt) ? m.LastSample : m.DestroyedAt)), from = float.NaN, lost = 0f;
                // One with a radar gives itself away as soon as that is on. The others have to be seen.
                float seen = by == "SARH" ? float.PositiveInfinity : by == "ARH" ? 12000f : 5000f;
                for (float t = m.Start; t <= until; t += 0.1f)
                {
                    bool after = Hunts(m, k, t); lost = after ? 0f : lost + 0.1f;
                    if (float.IsNaN(from)) { if (after && Vec3.Distance(m.At(t).Pos, k.At(t).Pos) < seen) from = t; continue; }
                    // It went past, a flare took it away, or it goes for somebody else now. It can come back only when the recording says so.
                    if (lost < (m.Locks.Count > 0 ? 0.05f : 0.55f)) continue;
                    if (t > from + 0.05f) Threats.Add(new Threat { From = from, To = t, Missile = m, Seeker = by }); from = float.NaN; if (m.Locks.Count == 0) { until = float.NaN; break; }
                }
                if (!float.IsNaN(from) && until > from + 0.05f) Threats.Add(new Threat { From = from, To = until, Missile = m, Seeker = by });
            }
            float strength = (float)Math.Pow(Math.Max(echo, 1e-4f), 0.25);
            foreach (var u in rec.Tracks)
            {
                if (u == k || u.Kind == UnitKind.Missile || u.Samples.Count == 0 || u.Side == "" || k.Side == "" || u.Side == k.Side) continue;
                var r = radar(u); if (r.Range <= 0f || Pings.Count > 60000) continue;
                float every = r.Every > 0.2f ? r.Every : 4f, stop = Math.Min(end, Math.Min(u.End, float.IsNaN(u.DestroyedAt) ? float.PositiveInfinity : u.DestroyedAt)); bool known = false;
                for (float t = Math.Max(u.Start, k.Start) + every * ((u.Index * 37 & 63) / 64f); t < stop; t += every)
                {
                    var own = u.At(t); var way = k.At(t).Pos - own.Pos; float far = way.Length; if (far > r.Range * 2f || far < 1f) continue;
                    if (r.Cone > 0f && r.Cone < 180f && Vec3.Dot(own.Rot.Rotate(new Vec3(0, 0, 1)), way) / far < Math.Cos(r.Cone * Math.PI / 180)) continue;
                    bool sees = Math.Min(r.Range / far * strength, r.Most > 0f ? r.Most : 4f) > r.Least;
                    bool aims = sees && !u.IsFlyer && Threats.Any(x => x.Missile.Owner == u.Index && t >= x.From && t <= x.To);
                    Pings.Add(new Ping { T = t, From = u, Tone = !known ? Tone.New : aims ? Tone.Aimed : sees ? Tone.Seen : Tone.Weak }); known = true;
                }
            }
            Pings.Sort((a, b) => a.T.CompareTo(b.T)); Threats.Sort((a, b) => a.From.CompareTo(b.From));
        }

        /// <summary>
        /// Whether a missile is really after somebody at this moment. Since 0.9.2 the recording says so. Before, it only named the last target, so then the
        /// way the missile flies has to tell: one that goes past, or away from them, is after nobody.
        /// </summary>
        public static bool Hunts(Track m, Track k, float t)
        {
            if (!m.AliveAt(t) || !k.ExistsAt(t)) return false; if (m.LockedOn(k.Index, t) is bool known) return known; if (m.Target != k.Index) return false;
            var a = m.At(t); var b = k.At(t); var way = b.Pos - a.Pos; float far = way.Length; if (far < 5f || t < m.Start + 1.2f) return true;
            return Vec3.Dot(a.Vel - b.Vel, way) > 0f && Vec3.Dot(a.Vel.Normalized, way * (1f / far)) > (far < 400f ? 0.1f : 0.35f);
        }

        /// <summary>The pings after one moment and up to another.</summary>
        public IEnumerable<Ping> Between(float from, float to)
        {
            int lo = 0, hi = Pings.Count; while (lo < hi) { int mid = (lo + hi) / 2; if (Pings[mid].T <= from) lo = mid + 1; else hi = mid; }
            for (; lo < Pings.Count && Pings[lo].T <= to; lo++) yield return Pings[lo];
        }

        public bool Incoming(float t) { foreach (var x in Threats) if (t >= x.From && t < x.To) return true; return false; }

        /// <summary>The warning light goes on and off about three times a second, as in the game.</summary>
        public static bool Lit(float t) => Math.Sin(t * 20.0) > 0;
    }
}
