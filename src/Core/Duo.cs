using System;

namespace Debrief.Core
{
    /// <summary>
    /// A camera that keeps two aircraft in the picture: from behind the first one, which is large on one side, at the second one on the other side. The
    /// further they are apart, the further back it stands and the longer its lens is, so that the second one does not shrink to a dot.
    /// </summary>
    public static class Duo
    {
        private const float Reach = 1.4f;
        /// <param name="gap">The way from the first to the second one at any time.</param>
        /// <param name="yaw">How the player has turned it, around the middle between the two.</param>
        public static View At(Vec3 a, Vec3 b, Func<float, Vec3> gap, float t, float sizeA, float sizeB, float zoom, float yaw, float pitch, float lens, float aspect)
        {
            // The line between them, calmed. When they pass each other closely it turns over in an instant, and nobody could follow that.
            var line = new Vec3(0, 0, 0); for (int i = -4; i <= 4; i++) { var g = gap(t + i * Reach / 4f); float far = g.Length; if (far > 0.1f) line += g * ((1f - Math.Abs(i) / 5f) / (far + 60f)); }
            var flat = new Vec3(line.X, 0, line.Z); if (flat.Length < 0.02f) flat = new Vec3(0, 0, 1) * 0.02f + flat; float rise = Math.Max(-0.8f, Math.Min(0.8f, line.Y / Math.Max(0.05f, flat.Length))); var ahead = (flat.Normalized + new Vec3(0, rise, 0)).Normalized; var side = Cross(new Vec3(0, 1, 0), ahead).Normalized; var up = Cross(ahead, side);
            float apart = Vec3.Distance(a, b), near = sizeA * 1.5f + 6f, back = Math.Max(near, Math.Min(near * 14f, near * 0.55f + apart * 0.3f)) * Math.Max(0.15f, zoom);
            // So that the first one is about a third as wide as the picture.
            float half = Math.Max(0.02f, Math.Min((float)Math.Tan(lens * Math.PI / 360.0) * 1.15f, sizeA * 1.5f / back / aspect * Math.Max(0.3f, zoom))); var eye = a - ahead * back + side * (back * half * aspect * 0.55f) + up * (back * half * 0.5f);
            if (yaw != 0f || pitch != 0f) { var middle = a + (b - a) * 0.5f; var way = Around(eye - middle, new Vec3(0, 1, 0), yaw); var beside = Cross(new Vec3(0, 1, 0), way); if (beside.Length > 0.01f) way = Around(way, beside.Normalized, -pitch * 0.9f); eye = middle + way; }
            Vec3 toA = (a - eye).Normalized, toB = (b - eye).Normalized; var look = Look((toA + toB).Length > 0.05f ? toA + toB : toA); float ra = sizeA * 0.62f / Math.Max(1f, Vec3.Distance(a, eye)), rb = sizeB * 0.62f / Math.Max(1f, Vec3.Distance(b, eye)); float need = half;
            var undo = new Quat(-look.X, -look.Y, -look.Z, look.W); foreach (var (to, r) in new[] { (toA, ra), (toB, rb) }) { var v = undo.Rotate(to); float z = Math.Max(0.15f, v.Z); need = Math.Max(need, Math.Max((Math.Abs(v.X) / z + r) / aspect, Math.Abs(v.Y) / z + r) / 0.9f); }
            return new View { At = eye, Turn = look, Lens = Math.Max(1.5f, Math.Min(95f, (float)(2.0 * Math.Atan(need) * 180.0 / Math.PI))) };
        }
        private static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        private static Vec3 Around(Vec3 v, Vec3 k, float degrees) { double r = degrees * Math.PI / 180.0; float c = (float)Math.Cos(r), s = (float)Math.Sin(r); return v * c + Cross(k, v) * s + k * (Vec3.Dot(k, v) * (1f - c)); }
        private static Quat Look(Vec3 way)
        {
            way = way.Normalized; double yaw = Math.Atan2(way.X, way.Z), pitch = -Math.Asin(Math.Max(-1f, Math.Min(1f, way.Y))); float sy = (float)Math.Sin(yaw / 2), cy = (float)Math.Cos(yaw / 2), sp = (float)Math.Sin(pitch / 2), cp = (float)Math.Cos(pitch / 2);
            return new Quat(cy * sp, sy * cp, -sy * sp, cy * cp);
        }
    }
}
