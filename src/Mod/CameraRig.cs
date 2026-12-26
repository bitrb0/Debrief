using System;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>What the chase camera turns with: the aircraft, only its heading, or nothing.</summary>
    internal enum ChaseStyle { Follow, Level, Unlocked }

    /// <summary>
    /// The replay cameras. Except for the free camera, every view is worked out from the replay time alone, so
    /// pausing, slow motion, jumping and playing backwards all show the same picture for the same moment.
    /// </summary>
    internal sealed class CameraRig
    {
        public CameraKind Kind = CameraKind.Chase;
        public Track Subject;
        public Vector3 Position; public Quaternion Rotation = Quaternion.identity; public float Lens = 50f;   // map coordinates
        private float yaw, pitch, zoom = 1f, letGo = -99f, speed = 150f, freeYaw, freePitch, freeLens = 50f;
        private Vector3 lastMouse; private bool wasLooking;

        /// <summary>What the chase camera keeps in sight behind the subject, or nothing.</summary>
        public Track Look;
        /// <summary>The composition the director asks for. The player's own settings come on top.</summary>
        public Framing Framing;
        /// <summary>From when to when the director shows this, so that a flyby passes once in the middle of it. NaN without a director.</summary>
        public float ShotFrom = float.NaN, ShotTo = float.NaN;
        /// <summary>The hit that is being shown right now, if any. It takes the place of the chosen camera.</summary>
        public Strike Strike
        {
            get => strike;
            // Each of the two views starts with its own picture, not with how the other one was turned.
            set { if (strike == value) return; strike = value; yaw = pitch = 0; bearing = float.NaN; hitZoom = 1f; }
        }
        private Strike strike; private float hitZoom = 1f;
        /// <summary>Who fired the missile that is being followed, so that the camera can keep clear of them.</summary>
        public Track Launcher;
        // Going from one thing to look at to the next: where the camera arm and the picture were before, and since when.
        private Track lookedAt, lookedFrom; private float turnedAt = -99f, drawnAt = -99f; private Quaternion armWas, viewWas, armNow, viewNow;
        private float bearing = float.NaN;   // where the unlocked camera looks, in degrees

        public void ResetView(bool keepZoom = false) { yaw = pitch = 0; if (!keepZoom) zoom = 1f; bearing = float.NaN; }

        /// <summary>For a new shot: starts with its own picture at once, without swinging over from the one before.</summary>
        public void Snap() { turnedAt = drawnAt = -99f; }

        /// <summary>True for cameras that get closer when zooming. The others stay where they are and only narrow the view.</summary>
        private bool Moves => strike == null && (Kind == CameraKind.Chase || Kind == CameraKind.Wing || Kind == CameraKind.Front);
        public float Closest => Moves ? 0.04f : 0.1f;
        public float Widest => Moves ? 100f : 1.8f;
        /// <summary>1 is the normal view, less is closer.</summary>
        public float Zoom
        {
            get => Kind == CameraKind.Free ? freeLens / 50f : strike != null ? hitZoom : zoom;
            set { value = Mathf.Clamp(value, Closest, Widest); if (Kind == CameraKind.Free) Lens = freeLens = value * 50f; else if (strike != null) hitZoom = value; else zoom = value; }
        }

        public void StartFree()
        {
            Kind = CameraKind.Free;
            var e = Rotation.eulerAngles;
            freeYaw = e.y; freePitch = e.x > 180 ? e.x - 360 : e.x; freeLens = Mathf.Clamp(Lens, 10f, 80f);
        }

        /// <summary>Mouse and keys. Runs on real time, so it works while the replay is paused.</summary>
        public void Input(float dt, bool mouseFree, bool looking)
        {
            float wheel = mouseFree ? UnityEngine.Input.mouseScrollDelta.y : 0;
            float dx = 0, dy = 0;
            Vector3 mouse = UnityEngine.Input.mousePosition;
            if (looking && wasLooking) { dx = (mouse.x - lastMouse.x) * 0.12f; dy = (mouse.y - lastMouse.y) * 0.12f; }
            wasLooking = looking; lastMouse = mouse;
            if (Kind != CameraKind.Free)
            {
                yaw = Mathf.DeltaAngle(0f, yaw + dx); pitch = Mathf.Clamp(pitch - dy, -80f, 80f);
                if (wheel != 0f) Zoom *= Mathf.Pow(0.85f, wheel);
                // After a look around by hand, the camera turns back to what it should keep in sight.
                if (looking) letGo = Time.unscaledTime;
                else if (Look != null && Kind == CameraKind.Chase && Time.unscaledTime - letGo > 1.2f) { float ease = Mathf.Exp(-3.5f * dt); yaw *= ease; pitch *= ease; }
                return;
            }
            freeYaw += dx; freePitch = Mathf.Clamp(freePitch - dy, -89f, 89f);
            if (UnityEngine.Input.GetKey(KeyCode.LeftControl)) freeLens = Mathf.Clamp(freeLens * Mathf.Pow(0.9f, wheel), 5f, 90f);
            else speed = Mathf.Clamp(speed * Mathf.Pow(1.25f, wheel), 2f, 5000f);
            var move = new Vector3(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.E, KeyCode.Q), Axis(KeyCode.W, KeyCode.S));
            Rotation = Quaternion.Euler(freePitch, freeYaw, 0);
            Position += Rotation * move * speed * (UnityEngine.Input.GetKey(KeyCode.LeftShift) ? 4f : 1f) * dt;
            Lens = freeLens;
        }

        private static float Axis(KeyCode plus, KeyCode minus) => (UnityEngine.Input.GetKey(plus) ? 1f : 0f) - (UnityEngine.Input.GetKey(minus) ? 1f : 0f);

        /// <summary>Distance to what the camera is following, for the background blur.</summary>
        public float Reach { get; private set; } = 100f;

        public void Place(float t, Vector3 origin, bool film)
        {
            if (strike != null) { Witness(t, origin, film); return; }
            if (Kind != CameraKind.Free && Subject != null && Subject.Samples.Count > 0) Follow(Mathf.Clamp(t, Subject.Start, Mathf.Min(Subject.End, Mathf.Max(Subject.LastSample, Subject.Start))));
            if (Subject != null && Subject.Samples.Count > 0) Reach = Vector3.Distance(Position, U.V(Subject.At(t).Pos));
            Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 1.5f);
            if (film && Kind != CameraKind.Free && Settings.Shake.Value > 0.01f && Subject != null) Rotation *= Tremble(t);
        }

        /// <summary>The impact camera. Zooming only narrows its lens, so that it never ends up inside the fire. Dragging turns it around the target.</summary>
        private void Witness(float t, Vector3 origin, bool film)
        {
            Vector3 middle = U.V(strike.Middle(t)), side = Quaternion.Euler(0, yaw, 0) * U.V(strike.Side), across = Vector3.Cross(Vector3.up, side).normalized;
            if (pitch != 0f) { float up = Mathf.Asin(Mathf.Clamp(side.y, -1f, 1f)) * Mathf.Rad2Deg; side = Quaternion.AngleAxis(-(Mathf.Clamp(up + pitch, -30f, 85f) - up), across) * side; }
            Position = U.V(strike.Place(t, U.V(side), Mathf.Clamp(Settings.Distance.Value, 0.7f, 3f)));
            Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 4f);
            Rotation = Quaternion.LookRotation(U.V(strike.Aim(t)) - Position);
            Lens = Mathf.Clamp(Settings.Lens.Value * hitZoom, 4f, 100f);
            Reach = Vector3.Distance(Position, middle);
            if (!film || Settings.Shake.Value <= 0.01f) return;
            // Still until the blast arrives.
            float since = t - strike.Impact, amount = Settings.Shake.Value * (0.1f + (since > 0f ? 2.2f * Mathf.Exp(-3f * since) : 0f)) * Lens / 50f;
            Rotation *= Shiver(t, amount);
        }

        private static Quaternion Shiver(float t, float amount)
        {
            float Wave(float row) => (Mathf.PerlinNoise(t * 9f, row) + 0.5f * Mathf.PerlinNoise(t * 23f, row + 5f) - 0.75f) * amount;
            return Quaternion.Euler(Wave(1.3f), Wave(11.7f), Wave(23.1f) * 1.5f);
        }

        private Quaternion Tremble(float t)
        {
            float amount = Settings.Shake.Value * (0.12f + Mathf.Clamp01(Subject.At(t).Vel.Length / 400f) * 0.5f + Mathf.Clamp01((Mathf.Abs(Subject.LoadFactor(t)) - 2f) / 7f)) * Lens / 50f;
            return Shiver(t, amount);
        }

        /// <summary>Close to the subject the camera stops before it is inside, and zooms in with its lens from there.</summary>
        private float Arm(float wanted, float least)
        {
            if (wanted >= least) return wanted;
            Lens = Mathf.Max(2f, 2f * Mathf.Atan(Mathf.Tan(Lens * 0.5f * Mathf.Deg2Rad) * wanted / least) * Mathf.Rad2Deg);
            return least;
        }

        private void Follow(float t)
        {
            var now = Subject.At(t);
            Vector3 at = U.V(now.Pos), vel = U.V(now.Vel); Quaternion rot = U.Q(now.Rot);
            float size = Mathf.Clamp(Subject.Size, 3f, 300f);
            Lens = Settings.Lens.Value;
            float zoom = this.zoom * Settings.Distance.Value, high = Settings.Height.Value, side = Settings.Side.Value;
            var kind = Kind;
            if (kind == CameraKind.Flyby && vel.magnitude < 15f && Subject.IsFlyer) kind = CameraKind.Chase;   // nothing to fly by
            float turned = Framing.Turn + (float.IsNaN(ShotFrom) ? 0f : Framing.Drift * (t - ShotFrom));
            switch (kind)
            {
                case CameraKind.Chase:
                {
                    // Swing behind slightly late, like a camera on a long arm.
                    Quaternion late = Facing(Mathf.Max(Subject.Start, t - Settings.Delay.Value));
                    bool looks = Look != null && Look != Subject && Look.ExistsAt(t);
                    var style = Settings.Chase.Value;
                    if (style != ChaseStyle.Unlocked || looks) bearing = float.NaN;
                    Vector3 up = Vector3.up, ahead = late * Vector3.forward;
                    if (looks) { ahead = U.V(Look.At(t).Pos) - at; if (ahead.sqrMagnitude < 1f) ahead = late * Vector3.forward; }
                    else if (style == ChaseStyle.Unlocked) { if (float.IsNaN(bearing)) bearing = Quaternion.LookRotation(Level(t, late)).eulerAngles.y; ahead = Quaternion.Euler(0, bearing, 0) * Vector3.forward; }
                    // Missiles spin around their own axis, which says nothing about which way is up.
                    else if (style == ChaseStyle.Follow) up = Subject.IsFlyer ? late * Vector3.up : Vector3.up;
                    else if (Subject.IsFlyer) ahead = Level(t, late);
                    float d = Arm((size * 1.5f + 5f) * zoom * (1f + Framing.Further), size * 0.6f + 1f);
                    var back = new Vector3(0, (0.24f + high * 0.5f) * d, -d);
                    // First the picture as it is without a hand on the mouse: an arm behind the subject, and a view along it or at the target.
                    Quaternion arm = Quaternion.LookRotation(ahead, up), view = Quaternion.LookRotation(new Vector3(0, 0.06f * d, size * 0.8f) - back);
                    if (looks) view = Quaternion.Inverse(arm) * Quaternion.LookRotation(U.V(Look.At(t).Pos) - (at + arm * back), up);
                    // Something new to look at: swing over to it, do not jump.
                    float real = Time.unscaledTime; var seen = looks ? Look : null;
                    if (lookedFrom != Subject || real - drawnAt > 0.25f) turnedAt = -99f;
                    else if (seen != lookedAt) { armWas = armNow; viewWas = viewNow; turnedAt = real; }
                    lookedAt = seen; lookedFrom = Subject; drawnAt = real;
                    float swing = Mathf.SmoothStep(0f, 1f, (real - turnedAt) / 0.9f);
                    if (swing < 1f) { arm = Quaternion.Slerp(armWas, arm, swing); view = Quaternion.Slerp(viewWas, view, swing); }
                    armNow = arm; viewNow = view;
                    // Then turn all of it around the subject, which so keeps its place in the picture.
                    arm *= Quaternion.Euler(pitch + Framing.Rise, yaw + side + turned, 0);
                    Position = at + arm * back; Rotation = arm * view;
                    if (Launcher != null && Launcher.IsFlyer && Launcher.ExistsAt(t)) KeepClear(U.V(Launcher.At(t).Pos), arm * Vector3.forward, up, Vector3.Distance(Position, at));
                    break;
                }
                case CameraKind.Nose:
                    Position = at + rot * new Vector3(0, size * 0.06f, size * 0.55f);
                    Rotation = rot * Quaternion.Euler(pitch, yaw, 0);
                    Lens = Mathf.Clamp(Settings.Lens.Value * 1.3f * this.zoom, 10f, 95f);
                    break;
                case CameraKind.Flyby:
                {
                    // Stand beside the path a few seconds ahead and let it come past. The recording knows the future.
                    // A planned shot is one pass, or a few when it is so long that the aircraft would be a dot for most of it.
                    bool planned = !float.IsNaN(ShotFrom); float window = 7f, first = Subject.Start; int extra = 0;
                    if (planned) { float all = Mathf.Max(1f, ShotTo - ShotFrom); window = Subject.IsFlyer ? all / Mathf.Max(1f, Mathf.Round(all / 8f)) : all; first = ShotFrom; extra = Mathf.FloorToInt(ShotFrom); }
                    int n = Mathf.FloorToInt((t - first) / window);
                    float pass = Mathf.Clamp(first + (n + 0.55f) * window, Subject.Start, Subject.LastSample); n = Mathf.Abs(n + extra);
                    var p = Subject.At(pass);
                    Vector3 along = U.V(p.Vel); along = along.sqrMagnitude > 1 ? along.normalized : U.Q(p.Rot) * Vector3.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, along); right = right.sqrMagnitude > 0.01f ? right.normalized : Vector3.right;
                    if (!Subject.IsFlyer && Subject.Kind != UnitKind.Missile)
                    {
                        // Beside the road, far enough away to see a hit and everything it throws up.
                        float away = (size * 3f + 35f) * Mathf.Max(0.5f, Settings.Distance.Value);
                        Position = U.V(p.Pos) + Quaternion.Euler(0, n % 2 == 0 ? 60f : -60f, 0) * Vector3.ProjectOnPlane(along, Vector3.up).normalized * away + Vector3.up * (0.22f + high * 0.5f) * away;
                        Rotation = Quaternion.LookRotation(at + Vector3.up * size * 0.3f - Position); Lens = Mathf.Clamp(Settings.Lens.Value * this.zoom, 4f, 90f);
                        break;
                    }
                    float off = (size * 1.6f + 10f) * Settings.Distance.Value;
                    Position = U.V(p.Pos) + right * (n % 2 == 0 ? off : -off) + Vector3.up * ((n % 3 == 0 ? -0.35f : 0.3f) + high) * off;
                    Rotation = Quaternion.LookRotation(at - Position + Vector3.up * 0.01f);
                    float dist = Vector3.Distance(at, Position);
                    Lens = Mathf.Clamp(2f * Mathf.Atan(size * 2.2f / Mathf.Max(dist, 1f)) * Mathf.Rad2Deg * this.zoom * Settings.Lens.Value / 45f, 4f, 90f);
                    break;
                }
                case CameraKind.Wing:
                    zoom = Arm(zoom, 0.5f);
                    // Bolted to the wing tip, looking along the body.
                    Vector3 toOther = Look != null && Look != Subject && Look.ExistsAt(t) ? Quaternion.Inverse(rot) * (U.V(Look.At(t).Pos) - at).normalized : Vector3.zero;
                    // On the wing that is away from what it looks at, so that the aircraft itself is in front of it.
                    float wing = toOther.x > 0f ? -1f : 1f;
                    var place = new Vector3(size * 0.62f * zoom * wing, size * (0.16f + high * 0.4f), -size * 0.55f * zoom);
                    var aim = (new Vector3(0, size * 0.02f, size * 0.35f) - place).normalized;
                    // Halfway between the two, and less the further it is off to the side, because the aircraft has to stay in view.
                    aim = Vector3.Slerp(aim, toOther, 0.5f * Mathf.Clamp01(toOther.z * 2f));
                    Position = at + rot * place; Rotation = Quaternion.LookRotation(rot * aim, rot * Vector3.up) * Quaternion.Euler(pitch, yaw, 0);
                    break;
                case CameraKind.Front:
                {
                    // Flying ahead of the aircraft and looking back at it.
                    Quaternion late = Facing(Mathf.Max(Subject.Start, t - Settings.Delay.Value * 0.5f));
                    Vector3 up = Subject.IsFlyer ? Vector3.Slerp(Vector3.up, late * Vector3.up, 0.6f) : Vector3.up;
                    Quaternion arm = Quaternion.LookRotation(late * Vector3.forward, up) * Quaternion.Euler(pitch, yaw, 0);
                    float d = Arm((size * 1.4f + 4f) * zoom, size * 0.6f + 1f);
                    Position = at + arm * new Vector3(0.45f * d, (0.12f + high * 0.5f) * d, d);
                    Rotation = Quaternion.LookRotation(at - Position, up);
                    break;
                }
            }
        }

        /// <summary>Just after a launch the way of the camera leads through the aircraft that fired. This bends it around the outside.</summary>
        private void KeepClear(Vector3 middle, Vector3 way, Vector3 up, float ahead)
        {
            Vector3 off = Position - middle; float along = Vector3.Dot(off, way), reach = Launcher.Size * 1.2f + 8f;
            if (Mathf.Abs(along) >= reach) return;
            Vector3 beside = off - way * along; float near = 1f - along * along / (reach * reach), need = (Launcher.Size * 0.5f + 3f) * near * near;
            float gap = need - beside.magnitude; if (gap <= 0f) return;
            Vector3 aim = Position + Rotation * Vector3.forward * ahead, to = beside + Vector3.ProjectOnPlane(up, way).normalized * gap;
            if (to.sqrMagnitude < 0.01f) to = Vector3.ProjectOnPlane(up, way);
            Position += to.normalized * need - beside;
            Rotation = Quaternion.LookRotation(aim - Position, up);
        }

        /// <summary>The compass direction the subject flies in. Straight up or down has none, so then the last one counts.</summary>
        private Vector3 Level(float t, Quaternion late)
        {
            var flat = late * Vector3.forward; flat.y = 0;
            for (float s = t; flat.sqrMagnitude < 0.03f && s > Subject.Start && s > t - 20f; s -= 0.25f) { flat = U.Q(Subject.At(s).Rot) * Vector3.forward; flat.y = 0; }
            return flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
        }

        /// <summary>Which way the subject is going. A wreck tumbles, so there the path counts and not the nose.</summary>
        private Quaternion Facing(float t)
        {
            if (!(t >= Subject.DestroyedAt)) return U.Q(Subject.At(t).Rot);
            for (float s = t; s > Subject.DestroyedAt; s -= 0.5f)
            {
                var v = U.V(Subject.At(s).Vel);
                if (v.sqrMagnitude > 100f) return Quaternion.LookRotation(v);
            }
            return U.Q(Subject.At(Subject.DestroyedAt).Rot);
        }

        private static float Ground(Vector3 at, Vector3 origin)
        {
            // Height 0 is the sea in map coordinates.
            Vector3 from = at + origin; from.y += 3000f;
            float best = 0f;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, 8000f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null) best = Mathf.Max(best, hit.point.y - origin.y);
            return best > at.y + 1500f ? 0f : best;
        }
    }
}
