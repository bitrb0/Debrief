using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>Where a weapon hangs on an aircraft, and how it leaves: along which way, how far, and how quickly.</summary>
    public struct Slot
    {
        /// <summary>As the aircraft sees it.</summary>
        public Vec3 At, Way; public float Length, Speed, Delay;
        /// <summary>What appears when it is gone. Empty when nobody knows.</summary>
        public string Shot;
        public float Takes => Speed > 0.01f ? Math.Min(5f, Length / Speed) : 0f;
        public Vec3 End => At + Way * Length;
    }

    /// <summary>
    /// Brings together the weapon that vanishes from an aircraft and the missile that appears. A recording writes both down a moment apart, and over the network
    /// also some metres apart, so a rocket was gone from its pod before it was seen in front of it. Now one ends where and when the other begins.
    /// </summary>
    public static class Salvo
    {
        private const float Apart = 0.8f, Parts = 0.6f;

        /// <returns>How many weapons were found again.</returns>
        public static int Match(Recording rec, Func<Track, List<Slot>> slots)
        {
            int found = 0;
            foreach (var g in rec.Tracks.Where(m => m.Kind == UnitKind.Missile && m.Samples.Count > 0 && m.Owner >= 0 && m.Owner < rec.Tracks.Count).GroupBy(m => m.Owner))
            {
                var k = rec.Tracks[g.Key]; if (!k.IsFlyer || k.Spent.Count == 0) continue; var hung = slots(k); if (hung == null || hung.Count == 0) continue;
                var gone = new List<(int Weapon, float T)>(); for (int i = 0; i < hung.Count; i++) if (hung[i].Shot != null) foreach (float t in Gone(k, i)) gone.Add((i, t));
                var used = new bool[gone.Count]; var known = new HashSet<string>(hung.Where(s => !string.IsNullOrEmpty(s.Shot)).Select(s => s.Shot));
                foreach (var m in g.OrderBy(m => m.Start))
                {
                    float t = m.Samples[0].T; if (!k.ExistsAt(t)) continue; var p = k.At(t); var back = new Quat(-p.Rot.X, -p.Rot.Y, -p.Rot.Z, p.Rot.W); var seen = back.Rotate(m.Samples[0].Pos - p.Pos); if (seen.Length > 45f) continue;
                    int best = -1; float least = 12f; bool named = known.Contains(m.ModelKey);
                    for (int i = 0; i < gone.Count; i++)
                    {
                        if (used[i] || Math.Abs(gone[i].T - t) > Apart) continue; var s = hung[gone[i].Weapon]; if (named && s.Shot != m.ModelKey) continue; var off = seen - s.End;
                        // To the side it is right. Ahead and behind, the network is wrong by metres.
                        float cost = Math.Abs(gone[i].T - 0.05f - t) * 5f + (float)Math.Sqrt(off.X * off.X + off.Y * off.Y) + Math.Abs(off.Z) * 0.1f; if (cost < least) { least = cost; best = i; }
                    }
                    if (best < 0) continue; used[best] = true; found++; int weapon = gone[best].Weapon; k.Left.Add((weapon, gone[best].T, t));
                    var shift = p.Rot.Rotate(hung[weapon].End - seen); float far = shift.Length; if (far < 0.02f) continue; float parts = Math.Min(1.4f, Parts + far * 0.08f);
                    for (int i = 0; i < m.Samples.Count; i++) { var s = m.Samples[i]; float u = (s.T - t) / parts; if (u >= 1f) break; s.Pos += shift * (1f - u * u * (3f - 2f * u)); m.Samples[i] = s; }
                }
            }
            return found;
        }

        /// <summary>The moments at which a weapon was written down as gone. What was missing from the start does not count.</summary>
        public static List<float> Gone(Track k, int weapon) { var all = new List<float>(); bool was = true; foreach (var s in k.Spent) { bool gone = Track.Has(s.Value, weapon); if (gone && !was) all.Add(s.Key); was = gone; } return all; }

        /// <summary>How far a weapon has slid along its rail, in metres. It starts so early that it is at the end of the rail when it leaves.</summary>
        /// <param name="gone">When it left, each time.</param>
        public static float Slid(List<float> gone, Slot s, float t) { float takes = s.Takes; if (takes <= 0f) return 0f; foreach (float g in gone) if (t < g && t > g - takes) return s.Length - (g - t) * s.Speed; return 0f; }

        /// <summary>How many degrees a drum of weapons has turned: a step after each one that was fired.</summary>
        public static float Turned(List<float> gone, float step, float speed, float wait, float t) { float all = 0f; foreach (float g in gone) if (t > g + wait) all += Math.Min(Math.Abs(step), Math.Max(1f, speed) * (t - g - wait)); return step < 0f ? -all : all; }
    }
}
