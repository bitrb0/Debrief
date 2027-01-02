using System;
using System.Collections.Generic;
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

        /// <summary>
        /// For a camera that is bolted to an aircraft: where that is, and where the camera is from there. Far from the middle of the map a place is
        /// only known to within some millimetres. Added up first and rounded later, camera and aircraft tremble against each other.
        /// </summary>
        private Vector3 bolt, arm; private bool bolted;
        /// <summary>Where the camera is in the game's world, whose middle moves along with it.</summary>
        public Vector3 World(Vector3 origin) => bolted ? bolt + origin + arm : Position + origin;
        private void Bolt(Vector3 at, Vector3 from) { bolted = true; bolt = at; arm = from; Position = at + from; }

        /// <summary>
        /// Seconds between the clock and the moment that is being worked out. A video works out several moments in one frame, always in their order, and each
        /// time whatever swings or glides goes on by just the time since the one before.
        /// </summary>
        public float Off;
        private float Clock => Pulse.Now + Off;

        /// <summary>Everything that a moment decides about the picture of the camera.</summary>
        internal struct Stance
        {
            public Vector3 Position, Bolt, Arm; public Quaternion Rotation; public float Lens, Reach, Soft; public bool Bolted, Televised; public (Vector3 At, float Size) Filmed;

            /// <summary>Half way between two that follow right after each other.</summary>
            public static Stance Between(in Stance a, in Stance b)
            {
                var s = a; s.Position = Vector3.Lerp(a.Position, b.Position, 0.5f); s.Bolt = Vector3.Lerp(a.Bolt, b.Bolt, 0.5f); s.Arm = Vector3.Lerp(a.Arm, b.Arm, 0.5f); s.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, 0.5f);
                s.Lens = (a.Lens + b.Lens) * 0.5f; s.Reach = (a.Reach + b.Reach) * 0.5f; s.Soft = (a.Soft + b.Soft) * 0.5f; s.Filmed.At = Vector3.Lerp(a.Filmed.At, b.Filmed.At, 0.5f); return s;
            }
            /// <summary>Whether the camera went to another place, and did not just move on.</summary>
            public static bool Leaps(in Stance a, in Stance b, float seconds) => a.Bolted != b.Bolted || a.Televised != b.Televised || (b.Position - a.Position).magnitude > 1f + 4000f * seconds || Quaternion.Angle(a.Rotation, b.Rotation) > 3f || Mathf.Abs(b.Lens - a.Lens) > 0.1f * a.Lens;
        }
        /// <summary>How the camera stands now. Setting it changes nothing about how it goes on from its last moment.</summary>
        public Stance Seen
        {
            get => new Stance { Position = Position, Bolt = bolt, Arm = arm, Rotation = Rotation, Lens = Lens, Reach = Reach, Soft = Soft, Bolted = bolted, Televised = Televised, Filmed = Filmed };
            set { Position = value.Position; bolt = value.Bolt; arm = value.Arm; Rotation = value.Rotation; Lens = value.Lens; Reach = value.Reach; Soft = value.Soft; bolted = value.Bolted; Televised = value.Televised; Filmed = value.Filmed; }
        }

        /// <summary>What the chase camera keeps in sight behind the subject, or nothing.</summary>
        public Track Look;
        /// <summary>The composition the director asks for. The player's own settings come on top.</summary>
        public Framing Framing;
        /// <summary>From when to when the director shows this, so that a flyby passes once in the middle of it. NaN without a director.</summary>
        public float ShotFrom = float.NaN, ShotTo = float.NaN;
        /// <summary>For a camera in the hands of the player, and for shots recorded that way: where it stands, and for how long.</summary>
        public Core.Angle Angle;
        /// <summary>For a planned shot: about how long the camera stays at one place before the aircraft is only a dot.</summary>
        public float PassEvery = 8f;
        /// <summary>The hit that is being shown right now, if any. It takes the place of the chosen camera.</summary>
        public Strike Strike
        {
            get => strike;
            // Each of the two views starts with its own picture, not with how the other one was turned.
            set { if (strike == value) return; strike = value; yaw = pitch = 0; bearing = float.NaN; hitZoom = 1f; }
        }
        private Strike strike; private float hitZoom = 1f;
        /// <summary>What takes over when a camera has nothing to show: the crew sees nothing, nobody sits in it, or nothing goes past. Never one that the player has switched off for the director.</summary>
        public CameraKind Spare = CameraKind.Chase;
        /// <summary>What the crew on the ground films right now, and how large it is.</summary>
        public (Vector3 At, float Size) Filmed;
        /// <summary>Whether the picture is that of the crew, and not of what stands in for it.</summary>
        public bool Televised { get; private set; }
        private Telecast.Stand blind; private float blindFrom;
        /// <summary>From now on this crew sees nothing any more, until it has found another place.</summary>
        public void Blind(float t) { if (Crew != null && Subject != null) { blind = Crewed(t); blindFrom = t; } }
        /// <summary>Who fired the missile that is being followed, so that the camera can keep clear of them.</summary>
        public Track Launcher;
        // Going from one thing to look at to the next: where the camera arm and the picture were before, and since when.
        private Track lookedAt, lookedFrom; private float turnedAt = -99f, drawnAt = -99f; private Quaternion armWas, viewWas, armNow, viewNow;
        // The same for the wing camera, which also stays on the side where it began.
        private Track wingOf; private float wingDrawnAt = -99f, wingSide = 1f, wingShot = float.NaN, wingSlides, wingTurns; private Vector3 wingPlace, wingAim;
        /// <summary>What to keep out of. Nothing: there is only the ground.</summary>
        public Obstacles Obstacles;
        /// <summary>The television crew on the ground, and the shot that the director wants it to film.</summary>
        public Telecast Crew; public Shot Shown;
        /// <summary>Where the eyes of the pilot are in the aircraft that is followed.</summary>
        public Vector3? Eye;
        /// <summary>For the Canopy view: where the camera sits and where the pilot's eyes are, as the aircraft sees it.</summary>
        public (Vector3 At, Vector3 Eye)? Perch;
        /// <summary>The field of view of the game's own cockpit camera.</summary>
        public float EyeLens = 65f;
        /// <summary>Whether the view from the pilot's seat is possible: not in a missile, nor in a wreck.</summary>
        public bool Seated(float t) => Kind == CameraKind.Cockpit && Subject != null && Subject.IsFlyer && Subject.ExistsAt(t) && !(t >= Subject.DestroyedAt);
        // The way around something in the way: degrees around the subject and up, now and wished.
        private Vector2 dodge, dodgeTo; private float dodgeDrawnAt = -99f, freeSince = -99f, dodgeShot = float.NaN; private Track dodgeOf; private CameraKind dodgeKind;
        private (Track, int, float, float, float, bool) passKey; private Vector2 passSide;
        private float bearing = float.NaN;   // where the unlocked camera looks, in degrees

        public void ResetView(bool keepZoom = false) { yaw = pitch = 0; if (!keepZoom) zoom = 1f; bearing = float.NaN; }

        /// <summary>For a new shot: starts with its own picture at once, without swinging over from the one before.</summary>
        public void Snap() { turnedAt = drawnAt = wingDrawnAt = dodgeDrawnAt = -99f; }

        /// <summary>True for cameras that get closer when zooming. The others stay where they are and only narrow the view.</summary>
        private bool Moves => strike == null && (Kind == CameraKind.Chase || Kind == CameraKind.Wing || Kind == CameraKind.Front || Kind == CameraKind.Pair);
        /// <summary>A view of Tactical that looks at a whole situation. It is far more often zoomed out.</summary>
        public bool Overview;
        public void Set(Vector3 at, Quaternion turn, float lens) { Position = at; Rotation = turn; Lens = lens; }
        public float Closest => Moves ? 0.04f : 0.1f;
        public float Widest => Moves ? 100f : Overview ? 6f : 1.8f;
        /// <summary>1 is the normal view, less is closer.</summary>
        public float Zoom
        {
            get => Kind == CameraKind.Mount ? mountLens / 50f : Kind == CameraKind.Free ? freeLens / 50f : strike != null ? hitZoom : zoom;
            set { value = Mathf.Clamp(value, Closest, Widest); if (Kind == CameraKind.Mount) mountLens = value * 50f; else if (Kind == CameraKind.Free) Lens = freeLens = value * 50f; else if (strike != null) hitZoom = value; else zoom = value; }
        }

        private float freeRoll;
        /// <summary>How far the free camera leans to the side, in degrees.</summary>
        public float Lean { get => Kind == CameraKind.Free ? freeRoll : 0f; set { freeRoll = Mathf.DeltaAngle(0f, value); if (Kind == CameraKind.Free) Rotation = Quaternion.Euler(freePitch, freeYaw, freeRoll); } }
        public float Tipped => Mathf.DeltaAngle(0f, Kind == CameraKind.Mount ? mountTurn.eulerAngles.z : freeRoll);
        public void TipBy(float degrees) { if (Kind == CameraKind.Mount) mountTurn *= Quaternion.AngleAxis(degrees, Vector3.forward); else Lean = freeRoll + degrees; }
        public void Level() { if (Kind == CameraKind.Mount) LevelMount(); else Lean = 0f; }
        public void StartFree(bool leans = false)
        {
            Kind = CameraKind.Free; freeRoll = leans ? Mathf.DeltaAngle(0f, Rotation.eulerAngles.z) : 0f;
            var e = Rotation.eulerAngles;
            freeYaw = e.y; freePitch = e.x > 180 ? e.x - 360 : e.x; freeLens = Mathf.Clamp(Lens, 10f, 80f);
        }

        // A camera of the player's own, as the aircraft that it is fixed to sees it.
        private Vector3 mountAt; private Quaternion mountTurn = Quaternion.identity; private float mountLens = 65f, mountPace = 4f;
        public (Vector3 At, Quaternion Turn, float Lens) Fixed => (mountAt, mountTurn, mountLens);
        public void Fix(Vector3 at, Quaternion turn, float lens) { Kind = CameraKind.Mount; mountAt = at; mountTurn = turn; mountLens = Mathf.Clamp(lens, 5f, 100f); }
        /// <summary>Fixes the free camera, right where it is now, to something that moves.</summary>
        public void Attach(Core.Pose to) { var back = Quaternion.Inverse(U.Q(to.Rot)); Fix(back * (Position - U.V(to.Pos)), back * Rotation, Lens); }
        /// <summary>Straightens it, so that the wings of the aircraft and the picture are parallel.</summary>
        public void LevelMount() { var e = mountTurn.eulerAngles; mountTurn = Quaternion.Euler(e.x, e.y, 0f); }

        /// <summary>How the player has turned and zoomed a camera that follows.</summary>
        public (float Yaw, float Pitch, float Zoom) Viewed => (yaw, pitch, zoom);
        private Vector3 middleWas;
        public void View(float turned, float raised, float close) { yaw = turned; pitch = raised; zoom = close; }
        /// <summary>The free camera exactly here, for a film that says so.</summary>
        public void Hold(Vector3 place, Quaternion turn, float lens) { Kind = CameraKind.Free; Position = place; Rotation = turn; Lens = freeLens = lens; }

        /// <summary>The free camera at one place, looking at another.</summary>
        public void Stand(Vector3 place, Vector3 look) { Position = place; Rotation = Quaternion.LookRotation(look - place); StartFree(); freeLens = 50f; }

        /// <summary>The player flies the camera with the keys, so it has a speed.</summary>
        public bool Flown => strike == null && (Kind == CameraKind.Free || Kind == CameraKind.Mount && float.IsNaN(ShotFrom));
        /// <summary>Metres per second.</summary>
        public float Pace { get => Kind == CameraKind.Mount ? mountPace : speed; set { var (slow, fast) = PaceEnds; value = Mathf.Clamp(value, slow, fast); if (Kind == CameraKind.Mount) mountPace = value; else speed = value; PacedAt = Pulse.Now; } }
        public (float Slow, float Fast) PaceEnds => Kind == CameraKind.Mount ? (0.1f, 100f) : (2f, 5000f);
        /// <summary>When it was changed last.</summary>
        public float PacedAt { get; private set; } = -99f;

        /// <summary>Mouse and keys. Runs on real time, so it works while the replay is paused.</summary>
        public void Input(float dt, bool mouseFree, bool looking)
        {
            float wheel = mouseFree ? UnityEngine.Input.mouseScrollDelta.y : 0;
            float dx = 0, dy = 0;
            Vector3 mouse = UnityEngine.Input.mousePosition;
            if (looking && wasLooking) { dx = (mouse.x - lastMouse.x) * 0.12f; dy = (mouse.y - lastMouse.y) * 0.12f; }
            wasLooking = looking; lastMouse = mouse;
            if (Kind == CameraKind.Mount && !float.IsNaN(ShotFrom)) return;   // the director holds it
            if (Kind == CameraKind.Mount)
            {
                mountTurn = Quaternion.AngleAxis(dx, Vector3.up) * mountTurn * Quaternion.AngleAxis(-dy, Vector3.right); mountTurn.Normalize();
                if (wheel != 0f && !looking) mountLens = Mathf.Clamp(mountLens * Mathf.Pow(0.9f, wheel), 5f, 100f); else if (wheel != 0f) Pace *= Mathf.Pow(1.25f, wheel);
                float tip = Axis(KeyCode.LeftBracket, KeyCode.RightBracket); if (tip != 0f) mountTurn *= Quaternion.AngleAxis(tip * 45f * dt, Vector3.forward);
                var step = new Vector3(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.E, KeyCode.Q), Axis(KeyCode.W, KeyCode.S));
                mountAt = Vector3.ClampMagnitude(mountAt + mountTurn * step * mountPace * (UnityEngine.Input.GetKey(KeyCode.LeftShift) ? 4f : 1f) * dt, 600f); return;
            }
            if (Kind != CameraKind.Free)
            {
                yaw = Mathf.DeltaAngle(0f, yaw + dx); pitch = Mathf.Clamp(pitch - dy, -80f, 80f);
                if (wheel != 0f) Zoom *= Mathf.Pow(0.85f, wheel);
                // After a look around by hand, the camera turns back to what it should keep in sight.
                if (looking) letGo = Pulse.Now;
                else if (Look != null && Kind == CameraKind.Chase && Pulse.Now - letGo > 1.2f) { float ease = Mathf.Exp(-3.5f * dt); yaw *= ease; pitch *= ease; }
                return;
            }
            freeYaw += dx; freePitch = Mathf.Clamp(freePitch - dy, -89f, 89f);
            // The wheel zooms. With the right mouse button held, as when flying about, it sets the speed.
            if (wheel != 0f && !looking) freeLens = Mathf.Clamp(freeLens * Mathf.Pow(0.9f, wheel), 5f, 90f);
            else if (wheel != 0f) Pace *= Mathf.Pow(1.25f, wheel);
            var move = new Vector3(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.E, KeyCode.Q), Axis(KeyCode.W, KeyCode.S));
            float leaned = Axis(KeyCode.LeftBracket, KeyCode.RightBracket); if (leaned != 0f) freeRoll = Mathf.DeltaAngle(0f, freeRoll + leaned * 45f * dt);
            Rotation = Quaternion.Euler(freePitch, freeYaw, freeRoll);
            Position += Rotation * move * speed * (UnityEngine.Input.GetKey(KeyCode.LeftShift) ? 4f : 1f) * dt;
            Lens = freeLens;
        }

        private static float Axis(KeyCode plus, KeyCode minus) => (UnityEngine.Input.GetKey(plus) ? 1f : 0f) - (UnityEngine.Input.GetKey(minus) ? 1f : 0f);

        /// <summary>Distance to what the camera is following, for the background blur.</summary>
        public float Reach { get; private set; } = 100f;

        /// <summary>Nuclear explosions, whose shock wave shakes any camera that it passes.</summary>
        public List<Strike> Quakes = new List<Strike>();

        public void Place(float t, Vector3 origin, bool film)
        {
            Arrange(t, origin, film); if (!film || strike != null || Kind == CameraKind.Canopy || Kind == CameraKind.Mount || Settings.Shake.Value <= 0.01f) return;
            foreach (var q in Quakes) if (t > q.Impact && t < q.Impact + 60f) { float blow = q.Blow(t, Vector3.Distance(Position, U.V(q.Middle(t)))); if (blow > 0.02f) Rotation *= Shiver(t, Settings.Shake.Value * 2.2f * blow * Lens / 50f); }
        }

        private void Arrange(float t, Vector3 origin, bool film)
        {
            bolted = Televised = false; Soft = 0f;
            if (strike != null) { if (strike.Shot.Nuclear) Witness(t, origin, film); else if (Reported(strike) && Report(t, film)) Televised = true; else Passing(t, origin, film); return; }
            if (Kind == CameraKind.TV && Crew != null && Subject != null && Subject.Samples.Count > 0 && Broadcast(t, film)) { Televised = true; return; }
            bool follows = Kind != CameraKind.Free && Subject != null && Subject.Samples.Count > 0; Vector3 middle = follows ? U.V(Subject.At(t).Pos) + Vector3.up * Mathf.Clamp(Subject.Size * 0.1f, 0.5f, 3f) : Vector3.zero;
            inside = follows && Roofed(middle, origin);
            if (follows) Follow(Mathf.Clamp(t, Subject.Start, Mathf.Min(Subject.End, Mathf.Max(Subject.LastSample, Subject.Start))), origin);
            if (Subject != null && Subject.Samples.Count > 0) Reach = Vector3.Distance(Position, U.V(Subject.At(t).Pos));
            if (follows && Kind == CameraKind.Mount) return;
            if (follows && Kind == CameraKind.Canopy && Perch != null) return;   // rigid: it does not tremble, and nothing pushes it away
            if (follows && Seated(t)) { if (film && Settings.Shake.Value > 0.01f) Rotation *= Tremble(t); return; }
            if (follows && !inside && Obstacles != null && (Kind == CameraKind.Chase || Kind == CameraKind.Wing || Kind == CameraKind.Front || Kind == CameraKind.Cockpit || Kind == CameraKind.TV)) Dodge(t, middle, origin);
            Settle(follows, middle, origin);
            if (film && Kind != CameraKind.Free && Settings.Shake.Value > 0.01f && Subject != null) Rotation *= Tremble(t);
        }

        private Quaternion dodged = Quaternion.identity;
        private bool inside;   // the subject is in a tunnel, a hangar or under a bridge

        private static readonly Vector2[] ways = { new Vector2(0, 0), new Vector2(0, 18), new Vector2(28, 8), new Vector2(-28, 8), new Vector2(0, 38), new Vector2(60, 14), new Vector2(-60, 14), new Vector2(0, 62), new Vector2(110, 20), new Vector2(-110, 20), new Vector2(180, 25) };

        /// <summary>The camera arm turned around its subject: so far sideways, and so far up.</summary>
        private static Quaternion Around(Vector3 offset, Vector2 by)
        {
            if (by.x == 0f && by.y == 0f) return Quaternion.identity;
            float up = Mathf.Asin(Mathf.Clamp(offset.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, rise = Mathf.Clamp(up + by.y, -80f, 80f) - up;
            var across = Vector3.Cross(Vector3.up, offset); across = across.sqrMagnitude > 1e-4f ? across.normalized : Vector3.right;
            return Quaternion.AngleAxis(by.x, Vector3.up) * Quaternion.AngleAxis(-rise, across);
        }

        /// <summary>
        /// Looks a moment ahead, which a recording allows, and swings the camera around its subject before it would go through a hill,
        /// a building, a tree or another aircraft. A new shot starts on its free side at once.
        /// </summary>
        private void Dodge(float t, Vector3 middle, Vector3 origin)
        {
            float real = Clock, passed = Mathf.Clamp(real - dodgeDrawnAt, 0f, 0.1f); Vector3 offset = Position - middle, lift = middle - U.V(Subject.At(t).Pos);
            bool fresh = dodgeOf != Subject || dodgeKind != Kind || real - dodgeDrawnAt > 0.25f || !dodgeShot.Equals(ShotFrom);
            dodgeOf = Subject; dodgeKind = Kind; dodgeShot = ShotFrom; dodgeDrawnAt = real;
            float last = Mathf.Max(Subject.Start, Mathf.Min(Subject.LastSample, Subject.End)); var rot = U.Q(Subject.At(t).Rot);
            bool Free(Vector2 way)
            {
                var arm = Around(offset, way) * offset; var before = Vector3.zero;
                for (int i = 0; i < (fresh ? 5 : 3); i++)
                {
                    float s = Mathf.Min(last, t + i * (fresh ? 0.8f : 0.6f)); var p = Subject.At(s);
                    // A camera on the wing turns with the aircraft, one behind it mostly does not.
                    var at = U.V(p.Pos) + lift; var here = at + (Kind == CameraKind.Chase || Kind == CameraKind.Cockpit || Kind == CameraKind.TV ? arm : U.Q(p.Rot) * Quaternion.Inverse(rot) * arm);
                    if (Obstacles.Blocks(here, at, Subject, s, origin) || i > 0 && Obstacles.TreesAlong(before, here)) return false;
                    before = here;
                }
                return true;
            }
            if (!Free(dodgeTo) || fresh)
            {
                freeSince = real; var to = dodgeTo; bool found = false;
                foreach (var w in ways) if (Free(w)) { to = w; found = true; break; }
                dodgeTo = found ? to : new Vector2(0f, 45f);
            }
            // Back to the normal place, but not at the first gap between two trees.
            else if (dodgeTo.x != 0f || dodgeTo.y != 0f) { if (!Free(default)) freeSince = real; else if (real - freeSince > 1.5f) dodgeTo = default; }
            if (fresh) dodge = dodgeTo;
            else { var left = dodgeTo - dodge; float far = left.magnitude; if (far > 0.01f) dodge += left / far * Mathf.Min(far, Mathf.Clamp(far * 3f, 6f, 80f) * passed); }
            // Close to straight above the subject a small change of the arm can turn the picture a lot, so that has a limit of its own.
            var turn = Around(offset, dodge); if (!fresh) turn = Quaternion.RotateTowards(dodged, turn, 90f * passed); dodged = turn; Position = middle + turn * offset; Rotation = turn * Rotation;
        }

        /// <summary>Which side of its path to watch a pass from, and how high: the usual one if nothing is in the way there.</summary>
        private Vector2 PassSide(Vector3 place, Vector3 right, float off, float pass, int n, Vector3 origin)
        {
            float usual = n % 2 == 0 ? 1f : -1f, high = (n % 3 == 0 ? -0.35f : 0.3f) + Settings.Height.Value;
            if (Obstacles == null) return new Vector2(usual, high);
            var key = (Subject, n, pass, off, high, inside); if (key.Equals(passKey)) return passSide;
            passKey = key; passSide = new Vector2(usual, high);
            foreach (var c in new[] { new Vector2(usual, high), new Vector2(usual, 0.3f), new Vector2(-usual, 0.3f), new Vector2(usual, 0.8f), new Vector2(-usual, 0.8f), new Vector2(usual * 0.4f, 1.3f) })
            {
                var at = place + right * (c.x * off) + Vector3.up * (c.y * off); bool free = true;
                for (int i = -2; i <= 2 && free; i++) { float s = Mathf.Clamp(pass + i * 0.9f, Subject.Start, Subject.LastSample); free = !Obstacles.Blocks(at, U.V(Subject.At(s).Pos) + Vector3.up, Subject, s, origin); }
                if (free) { passSide = c; break; }
                passSide = c;
            }
            return passSide;
        }

        /// <summary>Whether there is ground or a roof above a place.</summary>
        private static bool Roofed(Vector3 at, Vector3 origin)
        {
            foreach (var hit in Physics.RaycastAll(at + origin + Vector3.up * 3000f, Vector3.down, 2997f, ~0, QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null) return true;
            return false;
        }

        /// <summary>Keeps the camera out of the ground, and in the same room as its subject when that is below the ground.</summary>
        private void Settle(bool follows, Vector3 middle, Vector3 origin)
        {
            bool under = Kind != CameraKind.Free && Roofed(Position, origin);
            if (!follows || !inside && !under) { if (Kind != CameraKind.Free || !Roofed(Position, origin)) Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 1.5f); return; }
            Vector3 way = Position - middle; float far = way.magnitude, wall = float.PositiveInfinity;
            if (far > 0.1f) foreach (var hit in Physics.RaycastAll(middle + origin, way / far, far + 0.6f, ~0, QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null) wall = Mathf.Min(wall, hit.distance);
            // A hill between the two, in the open: go over it, as always.
            if (wall < far && !inside) { Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 1.5f); return; }
            if (wall < far + 0.6f) Position = middle + way / far * Mathf.Max(0.3f, wall - 0.6f);
            foreach (var hit in Physics.RaycastAll(Position + origin + Vector3.up * 0.2f, Vector3.down, 1f, ~0, QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null) Position.y = Mathf.Max(Position.y, hit.point.y - origin.y + 0.8f);
        }

        // ---- a hit: from the ground, or from a place that it comes past ----

        private const float TooHigh = 5500f;
        private readonly Dictionary<Strike, bool> reports = new Dictionary<Strike, bool>();
        private Telecast.Stand At(Strike s, float t) => Crew.At(s.Shot.Target, t, s.From, s.To, s.Shot, null);

        /// <summary>Whether the crew on the ground films this hit. Decided once, so that the camera does not change in the middle of it.</summary>
        private bool Reported(Strike s)
        {
            if (reports.TryGetValue(s, out bool yes)) return yes; if (Crew == null) return false;
            var at = U.V(s.Middle(s.Impact)); if (at.y - Ground(at, GameBridge.Origin) > TooHigh) return reports[s] = false;
            bool Sees(float t) { var x = At(s, t); return x.Works && x.Hit; }
            return reports[s] = Sees(s.From + 0.05f) && Sees(s.Impact + 0.5f);
        }

        /// <summary>Lets the crew look for its place for a hit that is about to come, a little at a time. False when it needs more time.</summary>
        public bool Scout(Strike s)
        {
            if (Crew == null || s == null || s.Shot.Nuclear || reports.ContainsKey(s)) return true;
            var at = U.V(s.Middle(s.Impact)); if (at.y - Ground(at, GameBridge.Origin) > TooHigh) return true;
            return Crew.Prepare(() => At(s, s.From + 0.05f), 4) && Crew.Prepare(() => At(s, s.Impact + 0.5f), 4);
        }

        private bool Report(float t, bool film) { float was = zoom; zoom = hitZoom; try { return Broadcast(At(strike, Mathf.Clamp(t, strike.From + 0.01f, strike.To - 0.01f)), t, film); } finally { zoom = was; } }

        /// <summary>Stands still beside the place where it happens, turns with the target and closes its lens while that is far away. Dragging turns it around the target.</summary>
        private void Passing(float t, Vector3 origin, bool film)
        {
            var side = Quaternion.Euler(Mathf.Clamp(pitch, -60f, 60f) * 0.5f, yaw, 0f) * U.V(strike.Side); Position = U.V(strike.Beside(U.V(side), Mathf.Clamp(Settings.Distance.Value, 0.7f, 3f))); Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 4f);
            var at = U.V(strike.Aim(t)); Reach = Mathf.Max(1f, Vector3.Distance(Position, at)); Rotation = Quaternion.LookRotation(at - Position);
            Lens = Mathf.Clamp(2f * Mathf.Atan(strike.Across(t) * 0.5f / Reach) * Mathf.Rad2Deg, 5f, 70f) * hitZoom; Lens = Mathf.Clamp(Lens, 1f, 100f);
            if (film && Settings.Shake.Value > 0.01f) Rotation *= Shiver(t, Settings.Shake.Value * (0.1f + 2.2f * strike.Blow(t, Vector3.Distance(Position, U.V(strike.Middle(strike.Impact))))) * Lens / 50f);
        }

        /// <summary>The camera for a nuclear explosion. It draws back and opens its lens until the shot ends. Zooming only narrows that, so that it never ends up inside the fire. Dragging turns it around the target.</summary>
        private void Witness(float t, Vector3 origin, bool film)
        {
            Vector3 middle = U.V(strike.Middle(t)), side = Quaternion.Euler(0, yaw, 0) * U.V(strike.Side), across = Vector3.Cross(Vector3.up, side).normalized;
            if (pitch != 0f) { float up = Mathf.Asin(Mathf.Clamp(side.y, -1f, 1f)) * Mathf.Rad2Deg; side = Quaternion.AngleAxis(-(Mathf.Clamp(up + pitch, -30f, 85f) - up), across) * side; }
            Position = U.V(strike.Place(t, U.V(side), Mathf.Clamp(Settings.Distance.Value, 0.7f, 3f)));
            Position.y = Mathf.Max(Position.y, Ground(Position, origin) + 4f);
            Rotation = Quaternion.LookRotation(U.V(strike.Aim(t)) - Position);
            Lens = Mathf.Clamp(Mathf.Lerp(Settings.Lens.Value, Mathf.Max(Settings.Lens.Value, Mathf.Min(80f, Settings.Lens.Value * (strike.Shot.Nuclear ? 1.12f : 1.55f))), strike.Opened(t)) * hitZoom, 4f, 100f);
            Reach = Vector3.Distance(Position, middle);
            if (!film || Settings.Shake.Value <= 0.01f) return;
            // Still until the blast arrives.
            float amount = Settings.Shake.Value * (0.1f + 2.2f * strike.Blow(t, Reach)) * Lens / 50f;
            Rotation *= Shiver(t, amount);
        }

        private int undergroundTold;
        private Telecast.Stand Crewed(float t) => float.IsNaN(ShotFrom) ? Crew.At(Subject, t, Angle) : Crew.At(Subject, t, ShotFrom, ShotTo, Shown, Group);

        /// <summary>Lets the crew look for its next place a little at a time.</summary>
        /// <param name="cut">What the director shows next, if it is in charge.</param>
        /// <returns>False when it needs more time.</returns>
        public bool Scout(float t, Cut? cut)
        {
            if (Crew == null) return true;
            if (cut is Cut c) { if (c.Camera == CameraKind.TV && c.Subject.Samples.Count > 0) { if (!Crew.Prepare(() => Crew.At(c.Subject, c.Start, c.Start, c.End, c.Shot, c.Group), 4)) return false; return Crew.Prepare(() => Crew.At(c.Subject, c.End - 0.1f, c.Start, c.End, c.Shot, c.Group), 4); } }
            else if (Kind == CameraKind.TV && Subject != null && Subject.Samples.Count > 0) for (float ahead = 0f; ahead <= 9f; ahead += 3f) if (!Crew.Prepare(() => Crew.At(Subject, t + ahead, Angle), 4)) return false;
            return true;
        }
        /// <summary>The same for a shot that was recorded by hand, all of it at once.</summary>
        public bool Scout(Track k, float from, float to, Core.Angle angle)
        {
            if (Crew == null || k == null || k.Samples.Count == 0) return true;
            for (float t = from; t < to + 3f; t += 3f) { float at = Mathf.Min(t, to); if (!Crew.Prepare(() => Crew.At(k, at, angle), 4)) return false; } return true;
        }

        /// <summary>Whether the crew has a view of the hit that the director wants to show, or at least of this moment.</summary>
        public bool Televises(float t) { if (Crew == null || Subject == null || Subject.Samples.Count == 0) return false; var s = Crewed(t); return s.Works && (Shown == null || s.Hit || t < Shown.Launch + 4f); }

        /// <summary>The television crew. False when nobody can see the subject from the ground, for example in a hangar.</summary>
        private bool Broadcast(float t, bool film)
        {
            var stand = Crewed(t); return stand.Works && !(stand == blind && t >= blindFrom) && Broadcast(stand, t, film);
        }

        private bool Broadcast(Telecast.Stand stand, float t, bool film)
        {
            if (!stand.Works) return false;
            var v = Crew.Show(stand, t); Position = U.V(v.Place); Filmed = (U.V(v.At), v.Main.Size);
            // Whatever the plan says, nobody films from below the ground.
            float floor = Ground(Position + Vector3.up * 200f, GameBridge.Origin) + 0.3f; if (Position.y < floor) { if (undergroundTold++ < 5) Plugin.Log.LogWarning("The TV camera was " + (floor - Position.y).ToString("0") + " m below the ground at " + t.ToString("0") + " s and was lifted."); Position.y = floor; }
            Rotation = Quaternion.identity; Lens = Mathf.Clamp(v.Lens * zoom, 0.3f, 90f); Reach = v.Distance;
            Rotation = Quaternion.LookRotation(U.V(v.Way)) * Quaternion.Euler(pitch, yaw, 0f);
            // Only an operator who has just taken the camera has to find the focus, not one who goes on filming from the same place.
            if (film && Settings.FocusPull.Value && Reach > 60f && !stand.Hit) { float begins = float.IsNaN(ShotFrom) ? stand.From : Mathf.Max(ShotFrom, stand.From); if (begins == ShotFrom || stand.Same == null) Soft = FocusPull.At(t - begins, begins, v.Main != null ? v.Main.Index : 0); }
            Grip(U.V(v.At));
            float hands = Settings.Shake.Value * 4f; if (hands < 0.05f) return true;
            // Hands: a slow drift, small corrections, a tremble. All of it in parts of the picture, because a long lens shows more of it.
            float Wave(float pace, float row) => Mathf.PerlinNoise(t * pace, row) - 0.5f;
            float Drift(float row) => (Wave(0.55f, row) * 0.10f + Wave(1.7f, row + 3f) * 0.045f + Wave(6.5f, row + 7f) * 0.012f) * Lens * Mathf.Min(hands, 2.5f) * (film ? 1f : 0.5f);
            float jolt = 0f;
            // The blast wave takes its time to arrive.
            if (stand.Hit && stand.Shot != null) { float felt = t - Mathf.Min(stand.Shot.End, stand.Shot.Weapon.LastSample) - v.Distance / 340f; if (felt > 0f && v.Distance < 3000f) jolt = Mathf.Exp(-3.5f * felt) * 0.9f; }
            Rotation *= Quaternion.Euler(Drift(2.1f), Drift(31.4f), Wave(0.4f, 17.3f) * 3.5f * Mathf.Min(hands, 2f)) * Shiver(t, jolt * Lens / 12f * Mathf.Min(hands, 2f));
            return true;
        }

        /// <summary>How far out of focus the picture is, 0 to 1, while the operator of the TV camera turns the focus ring.</summary>
        public float Soft { get; private set; }
        /// <summary>Which picture of a video is exposed right now, or -1.</summary>
        public static long Exposing = -1; private long gripped = -1; private Vector3 grip;
        /// <summary>
        /// The operator is always a little behind or ahead. Within the time that one picture of a video is exposed, a long lens turns that into a smear over
        /// half the subject, where a real one would have kept the subject and blurred the land behind it. So for that moment the camera holds on to it.
        /// </summary>
        private void Grip(Vector3 at)
        {
            if (Exposing < 0 || (at - Position).sqrMagnitude < 1f) { gripped = -1; return; } var now = Quaternion.Inverse(Rotation) * (at - Position).normalized;
            if (gripped != Exposing) { gripped = Exposing; grip = now; return; } if (Vector3.Angle(grip, now) > Lens || now.z < 0.1f) return;
            Rotation *= Quaternion.FromToRotation(Vector3.Slerp(grip, now, 0.1f), now);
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

        private void Follow(float t, Vector3 origin)
        {
            var now = Subject.At(t);
            Vector3 at = U.V(now.Pos), vel = U.V(now.Vel); Quaternion rot = U.Q(now.Rot);
            float size = Mathf.Clamp(Subject.Size, 3f, 300f);
            Lens = Settings.Lens.Value; if (Kind == CameraKind.Chase || Kind == CameraKind.Flyby || Kind == CameraKind.Front || Kind == CameraKind.TV) at = Whole(t, at, ref size);
            float zoom = this.zoom * Settings.Distance.Value, high = Settings.Height.Value, side = Settings.Side.Value;
            var kind = Kind;
            // Whether there is anything to fly by. For a planned shot that is decided once, or the camera would change in the middle of a takeoff.
            float quick = float.IsNaN(ShotFrom) ? vel.magnitude : Subject.At(Mathf.Clamp(ShotFrom, Subject.Start, Subject.LastSample)).Vel.Length; bool passes = !inside && !(quick < 15f && Subject.IsFlyer);
            if (kind == CameraKind.Cockpit && !Seated(t) || kind == CameraKind.TV || kind == CameraKind.Canopy && Perch == null) kind = Spare;
            if (kind == CameraKind.Flyby && !passes) kind = Spare == CameraKind.Flyby ? CameraKind.Chase : Spare;
            float turned = Framing.Turn + (float.IsNaN(ShotFrom) ? 0f : Framing.Drift * (t - ShotFrom));
            switch (kind)
            {
                case CameraKind.Chase:
                {
                    // Swing behind slightly late, like a camera on a long arm.
                    Quaternion late = Facing(Mathf.Max(Subject.Start, t - Settings.Delay.Value));
                    bool looks = Look != null && Look != Subject && Look.ExistsAt(t);
                    // The director turns its own arm. An unlocked camera would keep looking wherever the shot happened to begin.
                    var style = float.IsNaN(ShotFrom) ? (ChaseStyle)Angle.Chase : ChaseStyle.Level;
                    if (style != ChaseStyle.Unlocked || looks) bearing = float.NaN;
                    Vector3 up = Vector3.up, ahead = late * Vector3.forward;
                    if (looks) { ahead = U.V(Look.At(t).Pos) - at; if (ahead.sqrMagnitude < 1f) ahead = late * Vector3.forward; }
                    else if (style == ChaseStyle.Unlocked) { if (float.IsNaN(bearing)) bearing = Quaternion.LookRotation(Level(t, late)).eulerAngles.y; ahead = Quaternion.Euler(0, bearing, 0) * Vector3.forward; }
                    // Missiles spin around their own axis, which says nothing about which way is up.
                    else if (style == ChaseStyle.Follow) up = Subject.IsFlyer ? late * Vector3.up : Vector3.up;
                    else if (Subject.IsFlyer) ahead = Level(t, late);
                    // From the side, clear of the parachutes that stream out behind.
                    float hangs = looks ? 0f : Hangs(t); if (hangs > 0f) { ahead = Quaternion.AngleAxis(105f * hangs, Vector3.up) * Level(t, late); size = Mathf.Lerp(size, Mathf.Max(size, 18f), hangs); at += Vector3.up * (4f * hangs); }
                    float d = Arm((size * 1.5f + 5f) * 1.12f * zoom * (1f + Framing.Further), size * 0.6f + 1f);
                    // The director's shot stands a little lower. Both look at the subject, so that it is in the middle, also between cinema bars.
                    bool level = !float.IsNaN(ShotFrom) && !looks; var back = new Vector3(0, ((level ? 0.15f : 0.24f) + high * 0.5f) * d, -d);
                    // First the picture as it is without a hand on the mouse: an arm behind the subject, and a view along it or at the target.
                    Quaternion arm = Quaternion.LookRotation(ahead, up), view = Quaternion.LookRotation((level ? Vector3.zero : new Vector3(0, 0.03f * d, size * 0.35f)) - back);
                    if (looks)
                    {
                        // Never let go of the subject, however the other one moves.
                        Vector3 own = (-back).normalized, there = (Quaternion.Inverse(arm) * (U.V(Look.At(t).Pos) - (at + arm * back))).normalized;
                        view = Quaternion.LookRotation(Vector3.RotateTowards(own, there, Mathf.Min(Lens, 90f) * 0.36f * Mathf.Deg2Rad, 0f));
                    }
                    // Something new to look at: swing over to it, do not jump.
                    float real = Clock; var seen = looks ? Look : null;
                    if (lookedFrom != Subject || real - drawnAt > 0.25f) turnedAt = -99f;
                    else if (seen != lookedAt) { armWas = armNow; viewWas = viewNow; turnedAt = real; }
                    lookedAt = seen; lookedFrom = Subject; drawnAt = real;
                    float swing = Mathf.SmoothStep(0f, 1f, (real - turnedAt) / 0.9f);
                    if (swing < 1f) { arm = Quaternion.Slerp(armWas, arm, swing); view = Quaternion.Slerp(viewWas, view, swing); }
                    armNow = arm; viewNow = view;
                    // Then turn all of it around the subject, which so keeps its place in the picture.
                    arm *= Quaternion.Euler(pitch + Framing.Rise, yaw + side + turned, 0);
                    Position = at + arm * back; Rotation = arm * view; middleWas = at;
                    if (Launcher != null && Launcher.IsFlyer && Launcher.ExistsAt(t)) KeepClear(U.V(Launcher.At(t).Pos), arm * Vector3.forward, up, Vector3.Distance(Position, at));
                    break;
                }
                case CameraKind.Nose:
                    if (!Subject.IsFlyer)
                    {
                        // A missile rolls as it likes. Its camera keeps the horizon level, or nobody could tell where it is going.
                        Calm.At(t, out var into, out var top, out _); var way = Quaternion.LookRotation(U.V(into), U.V(top));
                        Bolt(at, way * new Vector3(0, size * 0.06f, size * 0.55f)); Rotation = way * Quaternion.Euler(pitch, yaw, 0);
                    }
                    else { Bolt(at, rot * new Vector3(0, size * 0.06f, size * 0.55f)); Rotation = rot * Quaternion.Euler(pitch, yaw, 0); }
                    Lens = Mathf.Clamp(Settings.Lens.Value * 1.3f * this.zoom, 10f, 95f);
                    break;
                case CameraKind.Cockpit:
                {
                    // Pressed into the seat a little when it pulls, like the game's own cockpit camera.
                    float pull = Subject.IsFlyer ? Mathf.Clamp((Subject.LoadFactor(t) - 1f) * 0.008f, -0.05f, 0.07f) : 0f, lean = Mathf.Lerp(0f, 0.2f, Mathf.Abs(yaw) * 0.015f - 0.5f) * Mathf.Sign(yaw);
                    Bolt(at, rot * ((Eye ?? new Vector3(0f, size * 0.09f, size * 0.2f)) + new Vector3(lean, -pull, 0f)));
                    Rotation = rot * Quaternion.Euler(pitch, yaw, 0f);
                    Lens = Mathf.Clamp(EyeLens * this.zoom, 10f, 100f);
                    break;
                }
                case CameraKind.Mount: Bolt(at, rot * mountAt); Rotation = rot * mountTurn; Lens = mountLens; break;
                case CameraKind.Canopy:
                {
                    // Bolted to the aircraft: behind the shoulder of the pilot, just outside the glass. In a closed cabin it is between the seats.
                    var (spot, eyes) = Perch.Value; Bolt(at, rot * spot); Rotation = rot * Ahead(spot, eyes, pitch, yaw);
                    Lens = Mathf.Clamp(Settings.Lens.Value * 1.65f * this.zoom, 10f, 100f);
                    break;
                }
                case CameraKind.Flyby:
                {
                    // Stand beside the path a few seconds ahead and let it come past. The recording knows the future.
                    // A planned shot is one pass, or a few when it is so long that the aircraft would be a dot for most of it.
                    bool planned = !float.IsNaN(ShotFrom); float window = Angle.Stays ? 7f : Mathf.Min(Angle.Every, 14f), first = 0f; int extra = 0;
                    if (planned) { float all = Mathf.Max(1f, ShotTo - ShotFrom); window = Subject.IsFlyer ? all / Mathf.Max(1f, Mathf.Round(all / Mathf.Max(8f, PassEvery))) : all; first = ShotFrom; extra = Mathf.FloorToInt(ShotFrom); }
                    int n; float size0 = Mathf.Clamp(Subject.Size, 3f, 300f), pass;
                    if (planned) { n = Mathf.FloorToInt((t - first) / window); pass = first + (n + 0.55f) * window; n = Mathf.Abs(n + extra); } else (n, pass) = Angle.At(t);
                    pass = Mathf.Clamp(pass, Subject.Start, Subject.LastSample);
                    var p = Subject.At(pass);
                    var stands = Whole(pass, U.V(p.Pos), ref size0); Vector3 along = U.V(p.Vel); along = along.sqrMagnitude > 1 ? along.normalized : U.Q(p.Rot) * Vector3.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, along); right = right.sqrMagnitude > 0.01f ? right.normalized : Vector3.right;
                    if (!Subject.IsFlyer && Subject.Kind != UnitKind.Missile)
                    {
                        // Beside the road, far enough away to see a hit and everything it throws up.
                        float away = (size * 3f + 35f) * Mathf.Max(0.5f, Settings.Distance.Value);
                        Position = U.V(p.Pos) + Quaternion.Euler(0, n % 2 == 0 ? 60f : -60f, 0) * Vector3.ProjectOnPlane(along, Vector3.up).normalized * away + Vector3.up * (0.22f + high * 0.5f) * away;
                        Rotation = Quaternion.LookRotation(at + Vector3.up * size * 0.3f - Position); Lens = Mathf.Clamp(Settings.Lens.Value * this.zoom, 4f, 90f);
                        break;
                    }
                    float off = (size0 * 1.6f + 10f) * Settings.Distance.Value;
                    var from = PassSide(stands, right, off, pass, n, origin);
                    // A missile is so small and so fast that it would be a dot for most of the time. For that one the camera goes along
                    // some of the way, so that it never is more than a few hundred metres off.
                    if (Subject.Kind == UnitKind.Missile) stands += (at - stands) * Mathf.Clamp01(1f - 170f / Mathf.Max(1f, p.Vel.Length * window * 0.55f));
                    Position = stands + right * (from.x * off) + Vector3.up * (from.y * off);
                    Rotation = Quaternion.LookRotation(at - Position + Vector3.up * 0.01f);
                    float dist = Vector3.Distance(at, Position);
                    Lens = Mathf.Clamp(2f * Mathf.Atan(size * 2.2f / Mathf.Max(dist, 1f)) * Mathf.Rad2Deg * this.zoom * Settings.Lens.Value / 45f, Subject.Kind == UnitKind.Missile ? 1.5f : 4f, 90f);
                    break;
                }
                case CameraKind.Wing:
                {
                    zoom = Arm(zoom, 0.45f);
                    var seen = Look != null && Look != Subject && Look.ExistsAt(t) ? Look : null; float real = Clock;
                    // It keeps to one wing: a new shot or another aircraft may start on the other one, nothing else.
                    bool fresh = wingOf != Subject || real - wingDrawnAt > 0.25f || !wingShot.Equals(ShotFrom); float passed = Mathf.Clamp(real - wingDrawnAt, 0f, 0.1f);
                    if (fresh) wingSide = seen != null && Beside(seen, t) > 0f ? -1f : 1f;
                    wingOf = Subject; wingDrawnAt = real; wingShot = ShotFrom;
                    // Behind and beside the wing tip, looking along the body, with the whole aircraft in about a third of the picture.
                    var place = new Vector3(size * 0.95f * zoom * wingSide, size * (0.34f * zoom + high * 0.4f), -size * 1.15f * zoom);
                    Vector3 body = new Vector3(0, size * 0.02f, size * 0.35f), aim;
                    if (seen == null) aim = (body - place).normalized;
                    else
                    {
                        // The way to the other one as the aircraft sees it, without the jitter of every small move of the stick.
                        Vector3 to = Vector3.zero;
                        for (int i = 0; i < 6; i++) { float s = Mathf.Max(Subject.Start, t - i * 0.15f); var own = Subject.At(s); to += Quaternion.Inverse(U.Q(own.Rot)) * (U.V(seen.At(s).Pos) - U.V(own.Pos)).normalized; }
                        to = to.sqrMagnitude > 0.01f ? to.normalized : Vector3.forward;
                        // Slide around the aircraft, always at the same distance, towards the place from where both are in one line of sight.
                        Vector3 best = (-to + Vector3.up * 0.35f).normalized, home = place.normalized; float reach = Mathf.Max(place.magnitude, size * 0.6f);
                        float free = 110f * Mathf.SmoothStep(0f, 1f, (1f + Vector3.Dot(home, best)) / 0.15f);
                        place = Vector3.RotateTowards(home, best, free * Mathf.Deg2Rad, 0f);
                        // But always from beside it. Right behind it this would be the chase camera, which may not be wanted.
                        float aside = Mathf.Max(0.52f, place.x * wingSide), rise = Mathf.Clamp(place.y, -0.4f, 0.4f); place = new Vector3(aside * wingSide, rise, Mathf.Sign(place.z) * Mathf.Sqrt(Mathf.Max(0.02f, 1f - aside * aside - rise * rise))) * reach;
                        aim = (body - place).normalized;
                        // Look between the two. What is behind the camera is let go of little by little, because the aircraft has to stay in view.
                        Vector3 there = (Quaternion.Inverse(rot) * (U.V(seen.At(t).Pos) - at) - place).normalized;
                        aim = Vector3.Slerp(aim, there, 0.5f * Mathf.SmoothStep(0f, 1f, (130f - Vector3.Angle(aim, there)) / 70f));
                    }
                    // However fast the other one crosses, or when it changes to another one: the camera glides there, it never jumps.
                    if (fresh) { wingPlace = place; wingAim = aim; wingSlides = wingTurns = 0f; }
                    else { wingPlace = Glide(wingPlace, place, ref wingSlides, 75f, passed).normalized * place.magnitude; wingAim = Glide(wingAim, aim, ref wingTurns, 110f, passed); }
                    place = wingPlace; aim = Vector3.RotateTowards((body - place).normalized, wingAim, Mathf.Min(Lens, 90f) * 0.4f * Mathf.Deg2Rad, 0f);   // never let go of the aircraft
                    // Held by an operator and not bolted to the wing: it rolls along late, and sinks a little when the aircraft pulls up.
                    var held = Loose(t, rot); Position = at + held * place - held * Vector3.up * (size * Heave(t) * Mathf.Min(1f, zoom)); Rotation = Quaternion.LookRotation(held * aim, held * Vector3.up) * Quaternion.Euler(pitch, yaw, 0);
                    break;
                }
                case CameraKind.Pair:
                {
                    // Over the shoulder of one aircraft at the other one. By the time of the recording alone, so that it is the same whenever it is played.
                    Vec3 From(Track k, float s) => k.At(Mathf.Clamp(s, k.Start, Mathf.Min(k.End, Mathf.Max(k.LastSample, k.Start)))).Pos;
                    if (Look == null || Look == Subject || Look.Samples.Count == 0) goto case CameraKind.Chase;
                    var view = Duo.At(Subject.At(t).Pos, From(Look, t), s => From(Look, s) - From(Subject, s), t, size, Mathf.Clamp(Look.Size, 3f, 60f), zoom, yaw, pitch, Settings.Lens.Value, (float)Screen.width / Screen.height);
                    Position = U.V(view.At); Rotation = U.Q(view.Turn); Lens = view.Lens; break;
                }
                case CameraKind.Front:
                {
                    // Flying ahead of the aircraft and looking back at it. The camera ship does not roll with it: it leans a little to the same side,
                    // and stays with the horizon through a barrel roll or a loop.
                    Calm.At(Mathf.Max(Subject.Start, t - Settings.Delay.Value * 0.5f), out var ahead, out var top, out float lean);
                    Vector3 up = U.V(Steady.Spun(top, ahead, 20f * lean));
                    Quaternion arm = Quaternion.LookRotation(U.V(ahead), up) * Quaternion.Euler(pitch, yaw, 0);
                    float d = Arm((size * 1.4f + 4f) * zoom, size * 0.6f + 1f);
                    Position = at + arm * new Vector3(0.45f * d, (0.12f + high * 0.5f) * d, d);
                    Rotation = Quaternion.LookRotation(at - Position, up);
                    if (Subject.IsFlyer)
                    {
                        float loose = Mathf.Min(1f, zoom) * (0.4f + 0.6f * Mathf.Clamp01(vel.magnitude / 100f)); Position -= up * (size * Heave(t) * loose);
                        Rotation *= Quaternion.Euler((Mathf.PerlinNoise(t * 0.55f, 1.7f) - 0.5f) * 2.2f * loose, (Mathf.PerlinNoise(t * 0.45f, 6.3f) - 0.5f) * 2.6f * loose, (Mathf.PerlinNoise(t * 0.35f, 9.9f) - 0.5f) * 1.6f * loose);
                    }
                    break;
                }
            }
        }

        /// <summary>Which way the Canopy camera looks: ahead, turned so far towards the pilot that both are in the picture.</summary>
        internal static Quaternion Ahead(Vector3 spot, Vector3 eyes, float pitch = 0f, float yaw = 0f)
        {
            var to = eyes - spot; bool cabin = spot.x == 0f; float left = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, down = Mathf.Atan2(-to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            return Quaternion.Euler((cabin ? 5f : Mathf.Clamp(down * 0.5f, 0f, 12f)) + pitch, (cabin ? 0f : Mathf.Clamp(left * 0.2f, -10f, 10f)) + yaw, 0f);
        }
        internal static float CanopyLens => Mathf.Clamp(Settings.Lens.Value * 1.65f, 10f, 100f);

        /// <summary>Who flies together with the subject in the shot of the director. Nothing: only the subject counts.</summary>
        public Formation Group;
        /// <summary>Where and when aircraft came down.</summary>
        public Dictionary<Track, Downfall> Downs;
        /// <summary>What was dropped from transport aircraft. While it hangs from its parachutes, their lines fill the air behind and above it.</summary>
        public Dictionary<Track, Cargo> Drops;
        private float Hangs(float t) => Drops != null && Drops.TryGetValue(Subject, out var c) && c.Airborne ? 1f - Mathf.SmoothStep(0f, 1f, (t - c.Lands - 3f) / 4f) : 0f;

        /// <summary>The middle and the size of what belongs in the picture: the subject, its whole formation, or the whole place of its crash.</summary>
        private Vector3 Whole(float t, Vector3 at, ref float size)
        {
            if (t > Subject.DestroyedAt - 4f || Downs != null && Downs.ContainsKey(Subject))
            {
                // A wreck that falls needs room as well: pieces and fire are all around it.
                if (Subject.IsFlyer && t > Subject.DestroyedAt) size *= 1f + 0.8f * Mathf.SmoothStep(0f, 1f, (t - Subject.DestroyedAt - 0.5f) / 3f);
                if (Downs != null && Downs.TryGetValue(Subject, out var end) && t > (float.IsNaN(end.Blow) ? end.T : end.Blow) - 1.2f) { size = Mathf.Max(size, end.Room(t) * 0.5f); return U.V(end.Aim(t)); }
                if (Subject.Debris is Debris field && t > field.From) { size = Mathf.Max(size, field.Across(t) * 0.5f); return U.V(field.Aim(t, U.V(at))); }
                if (t > Subject.DestroyedAt) return at;
            }
            if (Group == null || Group.Lead != Subject || Look != null && Kind == CameraKind.Chase) return at;
            size = Mathf.Max(size, Group.Room(t, out var middle) * 0.62f + size * 0.25f); return U.V(middle);
        }

        private Steady calm; private Track calmOf;
        private Steady Calm { get { if (calmOf != Subject) { calmOf = Subject; calm = new Steady(Subject); } return calm; } }

        /// <summary>How the wing camera is turned: as the aircraft was a moment ago, and for its roll a longer moment.</summary>
        private Quaternion Loose(float t, Quaternion rot)
        {
            // Nobody can hold on to a wreck that tumbles. The operator lets go and flies on beside it, with the horizon level.
            float gone = t - Subject.DestroyedAt; if (gone > 0f) { rot = U.Q(Subject.At(Subject.DestroyedAt).Rot); return Quaternion.Slerp(rot, Beyond(t), Mathf.SmoothStep(0f, 1f, gone / 1.2f)); }
            Vector3 nose = Vector3.zero, top = Vector3.zero;
            for (int i = 0; i < 9; i++) { var q = U.Q(Subject.At(Mathf.Max(Subject.Start, t - i * 0.09f)).Rot); if (i < 4) nose += q * Vector3.forward; top += q * Vector3.up * (9 - i); }
            if (nose.sqrMagnitude < 0.01f || top.sqrMagnitude < 0.5f || Vector3.Cross(nose, top).sqrMagnitude < 0.01f) return rot;
            // However fast it rolls, the wing stays in the picture.
            float sure = Mathf.Clamp01((Mathf.Min(top.magnitude / 45f, nose.magnitude / 4f) - 0.6f) / 0.3f);
            var late = Quaternion.LookRotation(nose, top); float gap = Quaternion.Angle(rot, late);
            // Half a turn behind is as much ahead as behind. Letting go before that keeps the camera from swapping sides.
            float most = 14f * (1f - Mathf.Exp(-gap / 14f)) * Mathf.Clamp01((165f - gap) / 125f);
            return Quaternion.RotateTowards(rot, late, most * sure);
        }

        /// <summary>The direction over the ground in which a wreck goes, or went before it came to rest.</summary>
        private Quaternion Beyond(float t)
        {
            var way = Vector3.zero;
            for (float s = Mathf.Min(t, Subject.LastSample); s > Subject.DestroyedAt - 2f && way.sqrMagnitude < 64f; s -= 0.5f)
            {
                way = Vector3.zero; for (int i = -5; i <= 5; i++) way += U.V(Subject.At(Mathf.Clamp(s + i * 0.2f, Subject.Start, Subject.LastSample)).Vel) / 11f; way.y = 0f;
            }
            return Quaternion.LookRotation(way.sqrMagnitude > 1f ? way : Level(Subject.DestroyedAt, U.Q(Subject.At(Subject.DestroyedAt).Rot)));
        }

        /// <summary>How far the wing camera is left behind by the pull of the aircraft, in lengths of it. It follows late, passes its goal once and comes to rest.</summary>
        private float Heave(float t)
        {
            if (t > Subject.DestroyedAt) return 0f;
            float sum = 0f, all = 0f;
            for (int i = 0; i < 12; i++) { float ago = i * 0.1f, much = Mathf.Exp(-ago * 2.6f) * Mathf.Sin(ago * 3.4f + 0.25f); sum += much * Mathf.Clamp(Subject.LoadFactor(Mathf.Max(Subject.Start + 0.1f, t - ago)) - 1f, -3f, 8f); all += much; }
            return Mathf.Clamp(sum / all * 0.026f, -0.08f, 0.17f);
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

        /// <summary>Turns one direction towards another: starts softly, no faster than so many degrees a second, and slows down before it arrives.</summary>
        private static Vector3 Glide(Vector3 from, Vector3 to, ref float speed, float most, float seconds)
        {
            speed = Mathf.MoveTowards(speed, Mathf.Min(most, Vector3.Angle(from, to) * 5f), most * 3f * seconds);
            return Vector3.RotateTowards(from.normalized, to.normalized, speed * seconds * Mathf.Deg2Rad, 0f);
        }

        /// <summary>On which side of the subject the other one mostly is during this shot: more than 0 is right.</summary>
        private float Beside(Track other, float t)
        {
            float from = float.IsNaN(ShotFrom) ? t : ShotFrom, to = float.IsNaN(ShotTo) ? t + 4f : ShotTo, sum = 0f;
            for (int i = 0; i < 5; i++) { float s = Mathf.Lerp(from, to, i / 4f); var own = Subject.At(s); sum += (Quaternion.Inverse(U.Q(own.Rot)) * (U.V(other.At(s).Pos) - U.V(own.Pos)).normalized).x; }
            return sum;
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

        internal static float Ground(Vector3 at, Vector3 origin)
        {
            // Height 0 is the sea in map coordinates.
            Vector3 from = at + origin; from.y += 3000f;
            float best = 0f;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, 8000f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null) best = Mathf.Max(best, hit.point.y - origin.y);
            return best > at.y + 1500f ? 0f : best;
        }

        /// <summary>Whether land or a building is in the way. Ships are not: they have a solid deck for wheels to stand on, and nothing else asks for it.</summary>
        internal static bool Solid(Vector3 from, Vector3 way, float far)
        {
            for (int i = 0; i < 12 && far > 0f; i++)
            {
                if (!Physics.Raycast(from, way, out var hit, far, ~0, QueryTriggerInteraction.Ignore)) return false;
                if (hit.rigidbody == null) return true;
                float on = hit.distance + 0.5f; from += way * on; far -= on;
            }
            return false;
        }

        /// <summary>The height of the ground, or of the building on it, at a place on the map. Unlike Ground it does not need to know about how high that is, so it also works on a high plain.</summary>
        internal static float Top(float x, float z, Vector3 origin)
        {
            float best = 0f; int ground = GameBridge.GroundLayers;
            foreach (var hit in Physics.RaycastAll(new Vector3(x + origin.x, 9000f + origin.y, z + origin.z), Vector3.down, 9500f, ~0, QueryTriggerInteraction.Ignore))
            {
                float high = hit.point.y - origin.y;
                // That high up only the land itself counts.
                if (hit.rigidbody == null && high > best && (high < 1000f || (ground & 1 << hit.collider.gameObject.layer) != 0)) best = high;
            }
            return best;
        }
    }
}
