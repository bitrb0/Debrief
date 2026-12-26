using System;

namespace Debrief.Core
{
    /// <summary>
    /// A camera for the moment a weapon arrives: it stands beside its target, well clear of the blast, sees the weapon come in
    /// from the side, and stays with what is left. Worked out from the recording alone, so it is the same however it is played.
    /// </summary>
    public sealed class Strike
    {
        /// <summary>How long before the hit the picture changes over.</summary>
        public const float Lead = 2.2f;
        public readonly Shot Shot;
        public readonly float Impact, From, To;
        /// <summary>From the target to the camera, one long.</summary>
        public Vec3 Side = new Vec3(0, 0.4f, -0.92f);
        private readonly Vec3 spot; private readonly bool still;
        private readonly float room;
        /// <summary>How far away to stay from the blast, in metres.</summary>
        public float Room => room;

        private Strike(Shot shot, float yield)
        {
            Shot = shot; var k = shot.Target;
            Impact = Math.Min(shot.End, shot.Weapon.LastSample); From = Math.Max(shot.Clear, Impact - Lead);
            // A shot that landed near something on the ground is about the place where it landed.
            still = shot.Result == ShotResult.Miss; spot = shot.Weapon.At(Impact).Pos;
            bool down = k.DestroyedAt < Impact + 7f;
            To = Impact + (still || !down ? 4f : k.IsFlyer ? 8f : 7.5f);
            // Vehicles are small, and what is thrown up around them is not.
            bool ground = !k.IsFlyer && k.Kind != UnitKind.Missile;
            room = (ground ? 48f : 26f) + Math.Min(k.Size, 120f) * 2f + (float)Math.Pow(Math.Max(0f, float.IsNaN(yield) ? 0f : yield), 1.0 / 3.0) * (ground ? 8f : 6f);
        }

        /// <summary>Nothing for shots that did not arrive anywhere.</summary>
        public static Strike Of(Shot s, float yield)
        {
            if (s.Target == null || s.Result == ShotResult.InFlight || s.Weapon.Samples.Count < 2 || s.Weapon.LastSample - s.Weapon.Start < 0.5f) return null;
            if (s.Result == ShotResult.Miss && (s.Target.IsFlyer || s.Target.Kind == UnitKind.Missile || !(s.ClosestApproach < 200f) || float.IsNaN(s.Weapon.DestroyedAt))) return null;
            return new Strike(s, yield);
        }

        /// <summary>The target, and later its wreck.</summary>
        public Vec3 Middle(float t)
        {
            return still ? spot : Shot.Target.At(t).Pos;
        }

        /// <summary>Where the camera hangs from. Averaged over a moment before and after, so a sudden stop of the target does not jolt it.</summary>
        private Vec3 Anchor(float t)
        {
            var sum = new Vec3(0, 0, 0); const int n = 6;
            for (int i = -n; i <= n; i++) sum += Middle(t + i * 0.1f);
            return sum * (1f / (2 * n + 1));
        }

        public float Distance(float t)
        {
            return room * (1f + 1.5f * Opened(t));
        }

        /// <summary>
        /// From 0 at the hit to 1 at the end of the shot. The camera draws back and its lens opens all that time, so that the
        /// biggest explosions fit and the surroundings come into view.
        /// </summary>
        public float Opened(float t)
        {
            float u = Math.Max(0f, Math.Min(1f, (t - Impact) / Math.Max(1f, To - 0.3f - Impact)));
            return u * u * (3f - 2f * u) * 0.4f + u * 0.6f;
        }

        public Vec3 Place(float t, Vec3 side, float scale) => Anchor(t) + side * (Distance(t) * scale);

        /// <summary>What to point at: the target, leaning a little towards the weapon while that comes in.</summary>
        public Vec3 Aim(float t)
        {
            var at = Middle(t); if (t >= Impact) return at;
            var off = Shot.Weapon.At(t).Pos - at; float most = room * 0.22f;
            return at + off * (most / (off.Length + 250f));
        }

        /// <summary>Tries the places around the target and keeps the best: beside the weapon's path, a little ahead of the target, out of the smoke, with a free view.</summary>
        /// <param name="free">Whether nothing stands between two places. May be left out.</param>
        public void Choose(Vec3 wind, Func<Vec3, Vec3, bool> free)
        {
            var target = Shot.Target.At(Impact - 0.1f).Vel; bool air = Shot.Target.IsFlyer || Shot.Target.Kind == UnitKind.Missile;
            var comes = (Shot.Weapon.At(Impact - 0.2f).Vel - target).Normalized; var goes = target.Length > 3f ? target.Normalized : new Vec3(0, 0, 0);
            var drift = new Vec3(wind.X, 0, wind.Z); float blows = Math.Min(1f, drift.Length / 4f); drift = drift.Normalized;
            float best = float.MinValue;
            foreach (float up in air ? new[] { 14f, 28f, -8f } : new[] { 24f, 38f, 55f })
                for (int i = 0; i < 24; i++)
                {
                    double a = i * Math.PI / 12, e = up * Math.PI / 180;
                    var side = new Vec3((float)(Math.Sin(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(a) * Math.Cos(e)));
                    float along = Vec3.Dot(side, goes);
                    float score = -Math.Abs(Vec3.Dot(side, comes)) - 0.7f * Math.Abs(along - 0.25f) - (air ? 0.15f : 0.7f) * blows * Vec3.Dot(side, drift) - Math.Abs(up - (air ? 14f : 24f)) * 0.012f;
                    if (score <= best) continue;
                    if (free != null)
                        foreach (float t in new[] { -1f, 0f, 1.5f, 4f, 7f })
                        {
                            var at = Middle(Impact + t); at.Y += 2f;
                            if (!free(at, Place(Impact + t, side, 1f))) score -= 2.5f;
                            if (score <= best) break;
                        }
                    if (score > best) { best = score; Side = side; }
                }
        }
    }
}
