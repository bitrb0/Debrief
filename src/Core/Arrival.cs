using System;

namespace Debrief.Core
{
    /// <summary>
    /// Lets every missile arrive where it went off. The game reports an explosion with its exact place, but the missile itself can be somewhat
    /// behind at that moment: a snapshot is up to a twentieth of a second old, and in a multiplayer match a friend's missile is shown late, by
    /// as much as a hundred metres. So its last seconds are moved bit by bit until the end fits. This happens after a file is read, and the file
    /// itself stays as it was recorded.
    /// </summary>
    public static class Arrival
    {
        /// <summary>Further off than this is no delay, but something that we don't understand. Then nothing is moved.</summary>
        public const float Most = 600f;

        /// <returns>How many missiles were moved by more than ten metres.</returns>
        public static int Fit(Recording rec)
        {
            int moved = 0; var done = new bool[rec.Tracks.Count];
            foreach (var d in rec.Detonations)
            {
                if (d.Missile < 0 || d.Missile >= rec.Tracks.Count || done[d.Missile]) continue; var k = rec.Tracks[d.Missile];
                if (k.Kind != UnitKind.Missile || k.Samples.Count < 2 || !d.Place.IsFinite) continue; done[d.Missile] = true;
                if (Fit(k, d) > 10f) moved++;
            }
            return moved;
        }

        /// <returns>How far the end was moved.</returns>
        private static float Fit(Track k, Detonation d)
        {
            var all = k.Samples; if (d.T <= all[0].T + 0.02f || k.LastSample > d.T + 0.3f || d.T > k.LastSample + 0.5f) return 0f;
            int n = all.Count; while (n > 1 && all[n - 1].T >= d.T - 0.001f) n--;
            var last = all[n - 1]; Vec3 going = default; if (n > 1 && last.T - all[n - 2].T > 1e-4f) going = (last.Pos - all[n - 2].Pos) * (1f / (last.T - all[n - 2].T));
            Vec3 off = d.Place - (last.Pos + going * (d.T - last.T)); float far = off.Length, speed = going.Length; if (far > Most) return 0f;
            // Slowly enough that nobody sees it slide: a twelfth of its own speed at most.
            float over = Math.Max(0.5f, Math.Min(8f, far / Math.Max(1f, 0.08f * speed))); over = Math.Min(over, d.T - all[0].T);
            all.RemoveRange(n, all.Count - n);
            for (int i = n - 1; i >= 0 && all[i].T > d.T - over; i--)
            {
                float u = (all[i].T - (d.T - over)) / over; var s = all[i]; s.Pos += off * (u * u * (3f - 2f * u)); all[i] = s;
            }
            last.T = d.T; last.Pos = d.Place; all.Add(last); k.DestroyedAt = d.T; if (k.RemovedAt < d.T) k.RemovedAt = d.T;
            return far;
        }
    }
}
