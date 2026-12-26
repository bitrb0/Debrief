using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// Something that hit the water. The game does not tell when it shows a splash, but its rule is simple: whatever is in the
    /// water and faster than 20 m/s makes one, at most every two seconds. So splashes are found in the recorded paths.
    /// </summary>
    public struct Splash
    {
        public const float Fast = 20f, Again = 2f;
        public float T;
        /// <summary>On the surface.</summary>
        public Vec3 Place;
        /// <summary>How fast it went across the water, which the spray leans towards.</summary>
        public Vec3 Drift;
        /// <summary>From a missile, which makes a thin one.</summary>
        public bool Small;

        /// <param name="top">No water is higher than this.</param>
        /// <param name="surface">The height of the water at a place. The sea is at 0.</param>
        public static List<Splash> Find(Recording rec, float top, Func<Vec3, float> surface)
        {
            var found = new List<Splash>();
            foreach (var k in rec.Tracks)
            {
                if (k.Kind == UnitKind.Building || k.Kind == UnitKind.Ship || k.Samples.Count < 2) continue;
                bool missile = k.Kind == UnitKind.Missile; float half = k.Size * 0.4f;
                // The parts of an aircraft that is still in one piece hit the water one after the other.
                var parts = k.IsFlyer ? new[] { new Vec3(0, 0, 0), new Vec3(0, 0, half), new Vec3(0, 0, -half), new Vec3(half, 0, 0), new Vec3(-half, 0, 0) } : new[] { new Vec3(0, 0, 0) };
                foreach (var part in parts)
                    // A warhead that goes off in the water has the game's own explosion, and needs no splash on top.
                    Along(found, k, part, missile ? 0f : k.Size * 0.04f, missile, missile && !float.IsNaN(k.DestroyedAt) && k.LastSample <= k.DestroyedAt + 0.3f ? k.DestroyedAt - 0.3f : float.PositiveInfinity, top, surface);
                foreach (var p in k.Pieces)
                    if (p.Path.Samples.Count > 1) Along(found, p.Path, new Vec3(0, 0, 0), 0.4f, false, float.PositiveInfinity, top, surface);
            }
            found.Sort((a, b) => a.T.CompareTo(b.T));
            return found;
        }

        private static void Along(List<Splash> found, Track path, Vec3 part, float thick, bool small, float until, float top, Func<Vec3, float> surface)
        {
            float ready = float.NegativeInfinity, reach = part.Length + thick, last = Math.Min(path.LastSample, until);
            for (float t = path.Start; t <= last; t += 0.05f)
            {
                if (t < ready) continue;
                var now = path.At(t);
                // Most of the time everything is far above the water. How long it takes to fall that far can be skipped.
                float above = now.Pos.Y - reach - top;
                if (above > 0f) { t += Math.Max(0f, Math.Min(0.5f, above / 1000f)); continue; }
                if (now.Vel.Length < Fast) continue;
                var at = now.Pos + now.Rot.Rotate(part); float water = surface(at);
                if (at.Y - thick > water) continue;
                found.Add(new Splash { T = t, Place = new Vec3(at.X, water, at.Z), Drift = new Vec3(now.Vel.X, 0, now.Vel.Z), Small = small });
                ready = t + (small ? 0.2f : Again);
            }
        }
    }
}
