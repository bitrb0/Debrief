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
        private readonly float room; private readonly bool nuclear; private readonly float power;
        /// <summary>How far away to stay from the blast, in metres.</summary>
        public float Room => room;

        /// <summary>A nuclear weapon needs a view of its own: from kilometres away, low above the ground, and long enough to see the cloud rise and the shock wave come.</summary>
        private Strike(Shot shot)
        {
            Shot = shot; nuclear = still = true; spot = shot.BurstAt; Impact = shot.Burst; From = Math.Max(shot.Clear, Impact - Lead); power = (float)Math.Pow(shot.Yield, 1.0 / 3.0);
            room = Math.Max(900f, Math.Min(4500f, power * 8.5f)); To = Impact + Math.Max(18f, Arrives(room) + 6f); Side = new Vec3(0, 0.08f, -0.997f);
        }

        /// <summary>When the shock wave gets this far, in seconds after the explosion.</summary>
        private float Arrives(float far) => Math.Max(0f, far - power * 0.5f) / 340f;
        /// <summary>How hard the picture is shaken, from 0 to 1. The flash comes at once, and the blow only when the shock wave arrives.</summary>
        public float Blow(float t, float far)
        {
            float since = t - Impact; if (since < 0f) return 0f; if (!nuclear) return (float)Math.Exp(-3f * since);
            float after = since - Arrives(far); return after < 0f ? 0f : (float)Math.Exp(-0.9f * after);
        }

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
            if (s.Nuclear) return new Strike(s);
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
            return room * (1f + (nuclear ? 0.12f : 1.5f) * Opened(t));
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
            var at = Middle(t);
            // The cloud climbs, and the picture climbs with it.
            if (nuclear) { at.Y += room * (0.06f + 0.16f * Opened(t)); if (t >= Impact) return at; }
            if (t >= Impact) return Field is Debris d ? d.Aim(t, at) : at;
            var off = Shot.Weapon.At(t).Pos - at; float most = room * 0.22f;
            return at + off * (most / (off.Length + 250f));
        }

        /// <summary>
        /// A camera that stands still while the target comes past, beside the point where it is hit. Seen from there it never flies straight at the
        /// camera, however it came.
        /// </summary>
        public Vec3 Beside(Vec3 side, float scale)
        {
            float far = room * scale * (still ? 1.7f : 1.15f); if (still) return spot + side * far;
            var v = Shot.Target.At(Impact - 0.3f).Vel; float fast = v.Length; if (fast < 15f) return Middle(Impact) + side * (far * 1.4f);
            var way = v * (1f / fast); side -= way * Vec3.Dot(side, way); if (side.Length < 0.3f) side = new Vec3(-way.Z, 0.25f, way.X); if (side.Length < 0.1f) side = new Vec3(1f, 0.2f, 0f);
            return Middle(Impact) + v * 0.2f + side.Normalized * far;
        }
        /// <summary>How many metres of what happens the picture shows.</summary>
        public float Across(float t) => Math.Max(room * (0.9f + 0.9f * Opened(t)), t >= Impact && Field is Debris d ? d.Across(t) : 0f);
        /// <summary>What is left of the target, when this is what broke it up.</summary>
        private Debris Field => still || Shot.Target.DestroyedAt < Impact - 1f || !(Shot.Target.DestroyedAt < Impact + 7f) ? null : Shot.Target.Debris;

        /// <summary>The place for a nuclear explosion: with the wind in the back or from the side, and nothing between the camera and the foot of the cloud.</summary>
        private void Overlook(Vec3 wind, Func<Vec3, Vec3, bool> free)
        {
            var comes = Shot.Weapon.At(Impact - 0.2f).Vel.Normalized; var drift = new Vec3(wind.X, 0, wind.Z).Normalized; float best = float.MinValue;
            foreach (float up in new[] { 5f, 9f, 15f, 24f })
                for (int i = 0; i < 24; i++)
                {
                    double a = i * Math.PI / 12, e = up * Math.PI / 180; var side = new Vec3((float)(Math.Sin(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(a) * Math.Cos(e)));
                    float score = -0.5f * Math.Abs(Vec3.Dot(side, comes)) - 0.4f * Vec3.Dot(side, drift) - (up - 5f) * 0.03f; if (score <= best) continue;
                    var at = spot; at.Y += 40f; if (free != null && !free(at, Place(Impact, side, 1f))) score -= 2.5f;
                    if (score > best) { best = score; Side = side; }
                }
        }

        /// <summary>Tries the places around the target and keeps the best: beside the weapon's path, a little ahead of the target, out of the smoke, with a free view.</summary>
        /// <param name="free">Whether nothing stands between two places. May be left out.</param>
        public void Choose(Vec3 wind, Func<Vec3, Vec3, bool> free)
        {
            if (nuclear) { Overlook(wind, free); return; }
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
