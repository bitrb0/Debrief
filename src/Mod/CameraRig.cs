using System;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The replay cameras. Except for the free camera, every view is worked out from the replay time alone, so
    /// pausing, slow motion, jumping and playing backwards all show the same picture for the same moment.
    /// </summary>
    internal sealed class CameraRig
    {
        public CameraKind Kind = CameraKind.Chase;
        public Track Subject;
        public Vector3 Position; public Quaternion Rotation = Quaternion.identity; public float Lens = 50f;   // map coordinates
        private float yaw, pitch, zoom = 1f, speed = 150f, freeYaw, freePitch, freeLens = 50f;
        private Vector3 lastMouse; private bool wasLooking;

        public void ResetView() { yaw = pitch = 0; zoom = 1f; }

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
                yaw += dx; pitch = Mathf.Clamp(pitch - dy, -80f, 80f);
                zoom = Mathf.Clamp(zoom * Mathf.Pow(0.88f, wheel), 0.25f, 12f);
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

        public void Place(float t, Vector3 origin)
        {
            if (Kind != CameraKind.Free && Subject != null && Subject.Samples.Count > 0) Follow(Mathf.Clamp(t, Subject.Start, Mathf.Min(Subject.End, Mathf.Max(Subject.LastSample, Subject.Start))));
            Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 1.5f);
        }

        private void Follow(float t)
        {
            var now = Subject.At(t);
            Vector3 at = U.V(now.Pos), vel = U.V(now.Vel); Quaternion rot = U.Q(now.Rot);
            float size = Mathf.Clamp(Subject.Size, 3f, 300f);
            Lens = 50f;
            var kind = Kind;
            if (kind == CameraKind.Flyby && vel.magnitude < 15f) kind = CameraKind.Orbit;   // nothing to fly by
            switch (kind)
            {
                case CameraKind.Chase:
                {
                    // Swing behind slightly late, like a camera on a long arm.
                    Quaternion late = U.Q(Subject.At(Mathf.Max(Subject.Start, t - 0.3f)).Rot);
                    Vector3 up = Vector3.Slerp(Vector3.up, late * Vector3.up, 0.45f);
                    Quaternion arm = Quaternion.LookRotation(late * Vector3.forward, up) * Quaternion.Euler(pitch, yaw, 0);
                    float d = (size * 1.5f + 5f) * zoom;
                    Position = at + arm * new Vector3(0, 0.24f * d, -d);
                    Rotation = Quaternion.LookRotation(at + arm * new Vector3(0, 0.06f * d, size * 0.8f) - Position, up);
                    break;
                }
                case CameraKind.Nose:
                    Position = at + rot * new Vector3(0, size * 0.06f, size * 0.55f);
                    Rotation = rot * Quaternion.Euler(pitch, yaw, 0);
                    Lens = Mathf.Clamp(65f * zoom, 10f, 95f);
                    break;
                case CameraKind.Flyby:
                {
                    // Stand beside the path a few seconds ahead and let it come past. The recording knows the future.
                    const float window = 7f;
                    int n = Mathf.FloorToInt((t - Subject.Start) / window);
                    float pass = Mathf.Min(Subject.Start + (n + 0.55f) * window, Subject.LastSample);
                    var p = Subject.At(pass);
                    Vector3 along = U.V(p.Vel); along = along.sqrMagnitude > 1 ? along.normalized : Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, along); side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
                    float off = size * 1.6f + 10f;
                    Position = U.V(p.Pos) + side * (n % 2 == 0 ? off : -off) + Vector3.up * (n % 3 == 0 ? -0.35f : 0.3f) * off;
                    Rotation = Quaternion.LookRotation(at - Position + Vector3.up * 0.01f);
                    float dist = Vector3.Distance(at, Position);
                    Lens = Mathf.Clamp(2f * Mathf.Atan(size * 2.2f / Mathf.Max(dist, 1f)) * Mathf.Rad2Deg * zoom, 4f, 70f);
                    break;
                }
                default:
                {
                    float d = (size * 1.8f + 8f) * zoom;
                    var arm = Quaternion.Euler(Mathf.Clamp(14f + pitch, -85f, 85f), yaw + 40f + t * 6f, 0);
                    Position = at - arm * Vector3.forward * d;
                    Rotation = arm;
                    break;
                }
            }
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
