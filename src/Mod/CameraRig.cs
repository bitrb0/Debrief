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
        private Vector3 bolt, arm; private bool bolted, filming;
        /// <summary>Where the camera is in the game's world, whose middle moves along with it.</summary>
        public Vector3 World(Vector3 origin) => bolted ? bolt + origin + arm : Position + origin;
        private void Bolt(Vector3 at, Vector3 from) { bolted = true; bolt = at; arm = from; Position = at + from; }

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
        private bool Moves => strike == null && (Kind == CameraKind.Chase || Kind == CameraKind.Wing || Kind == CameraKind.Front);
        public float Closest => Moves ? 0.04f : 0.1f;
        public float Widest => Moves ? 100f : 1.8f;
        /// <summary>1 is the normal view, less is closer.</summary>
        public float Zoom
        {
            get => Kind == CameraKind.Mount ? mountLens / 50f : Kind == CameraKind.Free ? freeLens / 50f : strike != null ? hitZoom : zoom;
            set { value = Mathf.Clamp(value, Closest, Widest); if (Kind == CameraKind.Mount) mountLens = value * 50f; else if (Kind == CameraKind.Free) Lens = freeLens = value * 50f; else if (strike != null) hitZoom = value; else zoom = value; }
        }

        public void StartFree()
        {
            Kind = CameraKind.Free;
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
        public void View(float turned, float raised, float close) { yaw = turned; pitch = raised; zoom = close; }
        /// <summary>The free camera exactly here, for a film that says so.</summary>
        public void Hold(Vector3 place, Quaternion turn, float lens) { Kind = CameraKind.Free; Position = place; Rotation = turn; Lens = freeLens = lens; }

        /// <summary>The free camera at one place, looking at another.</summary>
        public void Stand(Vector3 place, Vector3 look) { Position = place; Rotation = Quaternion.LookRotation(look - place); StartFree(); freeLens = 50f; }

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
                if (UnityEngine.Input.GetKey(KeyCode.LeftControl)) mountLens = Mathf.Clamp(mountLens * Mathf.Pow(0.9f, wheel), 5f, 100f); else mountPace = Mathf.Clamp(mountPace * Mathf.Pow(1.25f, wheel), 0.1f, 100f);
                var step = new Vector3(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.E, KeyCode.Q), Axis(KeyCode.W, KeyCode.S));
                mountAt = Vector3.ClampMagnitude(mountAt + mountTurn * step * mountPace * (UnityEngine.Input.GetKey(KeyCode.LeftShift) ? 4f : 1f) * dt, 600f); return;
            }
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

        /// <summary>Nuclear explosions, whose shock wave shakes any camera that it passes.</summary>
        public List<Strike> Quakes = new List<Strike>();

        public void Place(float t, Vector3 origin, bool film)
        {
            Arrange(t, origin, film); if (!film || strike != null || Kind == CameraKind.Canopy || Kind == CameraKind.Mount || Settings.Shake.Value <= 0.01f) return;
            foreach (var q in Quakes) if (t > q.Impact && t < q.Impact + 60f) { float blow = q.Blow(t, Vector3.Distance(Position, U.V(q.Middle(t)))); if (blow > 0.02f) Rotation *= Shiver(t, Settings.Shake.Value * 2.2f * blow * Lens / 50f); }
        }

        private void Arrange(float t, Vector3 origin, bool film)
        {
            bolted = filming = Televised = false;
            if (strike != null) { Witness(t, origin, film); return; }
            if (Kind == CameraKind.TV && Crew != null && Subject != null && Subject.Samples.Count > 0 && Broadcast(t, film)) { Televised = true; return; }
            bool follows = Kind != CameraKind.Free && Subject != null && Subject.Samples.Count > 0; Vector3 middle = follows ? U.V(Subject.At(t).Pos) + Vector3.up * Mathf.Clamp(Subject.Size * 0.1f, 0.5f, 3f) : Vector3.zero;
            inside = follows && Roofed(middle, origin);
            if (follows) Follow(Mathf.Clamp(t, Subject.Start, Mathf.Min(Subject.End, Mathf.Max(Subject.LastSample, Subject.Start))), origin);
            if (Subject != null && Subject.Samples.Count > 0) Reach = Vector3.Distance(Position, U.V(Subject.At(t).Pos));
            if (follows && Kind == CameraKind.Mount) return;
            if (follows && Kind == CameraKind.Canopy && Perch != null) return;   // rigid: it does not tremble, and nothing pushes it away
            if (follows && Seated(t)) { if (film && Settings.Shake.Value > 0.01f) Rotation *= Tremble(t); return; }
            if (follows && !inside && !filming && Obstacles != null && (Kind == CameraKind.Chase || Kind == CameraKind.Wing || Kind == CameraKind.Front || Kind == CameraKind.Cockpit || Kind == CameraKind.TV || Kind == CameraKind.Movie)) Dodge(t, middle, origin);
            if (filming) return;   // it has looked for a free way before it began, and runs on rails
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
            float real = Time.unscaledTime, passed = Mathf.Clamp(real - dodgeDrawnAt, 0f, 0.1f); Vector3 offset = Position - middle, lift = middle - U.V(Subject.At(t).Pos);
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
                    var at = U.V(p.Pos) + lift; var here = at + (Kind == CameraKind.Chase || Kind == CameraKind.Cockpit || Kind == CameraKind.TV || Kind == CameraKind.Movie ? arm : U.Q(p.Rot) * Quaternion.Inverse(rot) * arm);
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

        /// <summary>The impact camera. It draws back and opens its lens until the shot ends. Zooming only narrows that, so that it never ends up inside the fire. Dragging turns it around the target.</summary>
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
        private Telecast.Stand Crewed(float t) => float.IsNaN(ShotFrom) ? Crew.At(Subject, t, Settings.RideMissiles.Value) : Crew.At(Subject, t, ShotFrom, ShotTo, Shown, Group);

        /// <summary>Lets the crew look for its next place a little at a time.</summary>
        /// <param name="cut">What the director shows next, if it is in charge.</param>
        /// <returns>False when it needs more time.</returns>
        public bool Scout(float t, Cut? cut)
        {
            if (Crew == null) return true;
            if (cut is Cut c) { if (c.Camera == CameraKind.TV && c.Subject.Samples.Count > 0) { if (!Crew.Prepare(() => Crew.At(c.Subject, c.Start, c.Start, c.End, c.Shot, c.Group), 4)) return false; return Crew.Prepare(() => Crew.At(c.Subject, c.End - 0.1f, c.Start, c.End, c.Shot, c.Group), 4); } }
            else if (Kind == CameraKind.TV && Subject != null && Subject.Samples.Count > 0) for (float ahead = 0f; ahead <= 9f; ahead += 3f) if (!Crew.Prepare(() => Crew.At(Subject, t + ahead, Settings.RideMissiles.Value), 4)) return false;
            return true;
        }

        /// <summary>Whether the crew has a view of the hit that the director wants to show, or at least of this moment.</summary>
        public bool Televises(float t) { if (Crew == null || Subject == null || Subject.Samples.Count == 0) return false; var s = Crewed(t); return s.Works && (Shown == null || s.Hit || t < Shown.Launch + 4f); }

        /// <summary>The television crew. False when nobody can see the subject from the ground, for example in a hangar.</summary>
        private bool Broadcast(float t, bool film)
        {
            var stand = Crewed(t); if (!stand.Works || stand == blind && t >= blindFrom) return false;
            var v = Crew.Show(stand, t); Position = U.V(v.Place); Filmed = (U.V(v.At), v.Main.Size);
            // Whatever the plan says, nobody films from below the ground.
            float floor = Ground(Position + Vector3.up * 200f, GameBridge.Origin) + 0.3f; if (Position.y < floor) { if (undergroundTold++ < 5) Plugin.Log.LogWarning("The TV camera was " + (floor - Position.y).ToString("0") + " m below the ground at " + t.ToString("0") + " s and was lifted."); Position.y = floor; }
            Rotation = Quaternion.identity; Lens = Mathf.Clamp(v.Lens * zoom, 0.3f, 90f); Reach = v.Distance;
            Rotation = Quaternion.LookRotation(U.V(v.Way)) * Quaternion.Euler(pitch, yaw, 0f);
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
            Lens = Settings.Lens.Value; if (Kind == CameraKind.Chase || Kind == CameraKind.Flyby || Kind == CameraKind.Front || Kind == CameraKind.Movie || Kind == CameraKind.TV) at = Whole(t, at, ref size);
            float zoom = this.zoom * Settings.Distance.Value, high = Settings.Height.Value, side = Settings.Side.Value;
            var kind = Kind;
            // Whether there is anything to fly by. For a planned shot that is decided once, or the camera would change in the middle of a takeoff.
            float quick = float.IsNaN(ShotFrom) ? vel.magnitude : Subject.At(Mathf.Clamp(ShotFrom, Subject.Start, Subject.LastSample)).Vel.Length; bool passes = !inside && !(quick < 15f && Subject.IsFlyer);
            if (kind == CameraKind.Cockpit && !Seated(t) || kind == CameraKind.TV || kind == CameraKind.Canopy && Perch == null) kind = Spare;
            if (kind == CameraKind.Flyby && !passes) kind = Spare == CameraKind.Flyby ? CameraKind.Chase : Spare;
            if (kind == CameraKind.Movie) { if (Framing.Move == Move.None || float.IsNaN(ShotFrom)) kind = Spare; else if (!Clear(size, zoom, origin)) kind = passes ? CameraKind.Flyby : Spare; }
            float turned = Framing.Turn + (float.IsNaN(ShotFrom) ? 0f : Framing.Drift * (t - ShotFrom));
            switch (kind)
            {
                case CameraKind.Chase:
                {
                    // Swing behind slightly late, like a camera on a long arm.
                    Quaternion late = Facing(Mathf.Max(Subject.Start, t - Settings.Delay.Value));
                    bool looks = Look != null && Look != Subject && Look.ExistsAt(t);
                    // The director turns its own arm. An unlocked camera would keep looking wherever the shot happened to begin.
                    var style = float.IsNaN(ShotFrom) ? Settings.Chase.Value : ChaseStyle.Level;
                    if (style != ChaseStyle.Unlocked || looks) bearing = float.NaN;
                    Vector3 up = Vector3.up, ahead = late * Vector3.forward;
                    if (looks) { ahead = U.V(Look.At(t).Pos) - at; if (ahead.sqrMagnitude < 1f) ahead = late * Vector3.forward; }
                    else if (style == ChaseStyle.Unlocked) { if (float.IsNaN(bearing)) bearing = Quaternion.LookRotation(Level(t, late)).eulerAngles.y; ahead = Quaternion.Euler(0, bearing, 0) * Vector3.forward; }
                    // Missiles spin around their own axis, which says nothing about which way is up.
                    else if (style == ChaseStyle.Follow) up = Subject.IsFlyer ? late * Vector3.up : Vector3.up;
                    else if (Subject.IsFlyer) ahead = Level(t, late);
                    float d = Arm((size * 1.5f + 5f) * 1.12f * zoom * (1f + Framing.Further), size * 0.6f + 1f);
                    // The director's shot is level: a little above, and straight ahead instead of down at the subject.
                    bool level = !float.IsNaN(ShotFrom) && !looks; var back = new Vector3(0, ((level ? 0.15f : 0.24f) + high * 0.5f) * d, -d);
                    // First the picture as it is without a hand on the mouse: an arm behind the subject, and a view along it or at the target.
                    Quaternion arm = Quaternion.LookRotation(ahead, up), view = level ? Quaternion.identity : Quaternion.LookRotation(new Vector3(0, 0.06f * d, size * 0.8f) - back);
                    if (looks)
                    {
                        // Never let go of the subject, however the other one moves.
                        Vector3 own = (-back).normalized, there = (Quaternion.Inverse(arm) * (U.V(Look.At(t).Pos) - (at + arm * back))).normalized;
                        view = Quaternion.LookRotation(Vector3.RotateTowards(own, there, Mathf.Min(Lens, 90f) * 0.36f * Mathf.Deg2Rad, 0f));
                    }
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
                case CameraKind.Movie: filming = true; Film(t, at, size, zoom, filmSide, filmLift); break;
                case CameraKind.Flyby:
                {
                    // Stand beside the path a few seconds ahead and let it come past. The recording knows the future.
                    // A planned shot is one pass, or a few when it is so long that the aircraft would be a dot for most of it.
                    bool planned = !float.IsNaN(ShotFrom); float window = 7f, first = Subject.Start; int extra = 0;
                    if (planned) { float all = Mathf.Max(1f, ShotTo - ShotFrom); window = Subject.IsFlyer ? all / Mathf.Max(1f, Mathf.Round(all / 8f)) : all; first = ShotFrom; extra = Mathf.FloorToInt(ShotFrom); }
                    int n = Mathf.FloorToInt((t - first) / window); float size0 = Mathf.Clamp(Subject.Size, 3f, 300f);
                    float pass = Mathf.Clamp(first + (n + 0.55f) * window, Subject.Start, Subject.LastSample); n = Mathf.Abs(n + extra);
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
                    var seen = Look != null && Look != Subject && Look.ExistsAt(t) ? Look : null; float real = Time.unscaledTime;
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

        /// <summary>The middle and the size of what belongs in the picture: the subject, its whole formation, or the whole place of its crash.</summary>
        private Vector3 Whole(float t, Vector3 at, ref float size)
        {
            if (t > Subject.DestroyedAt - 4f || Downs != null && Downs.ContainsKey(Subject))
            {
                // A wreck that falls needs room as well: pieces and fire are all around it.
                if (Subject.IsFlyer && t > Subject.DestroyedAt) size *= 1f + 0.8f * Mathf.SmoothStep(0f, 1f, (t - Subject.DestroyedAt - 0.5f) / 3f);
                if (Downs != null && Downs.TryGetValue(Subject, out var end) && t > (float.IsNaN(end.Blow) ? end.T : end.Blow) - 1.2f) { size = Mathf.Max(size, end.Room(t) * 0.5f); return U.V(end.Aim(t)); }
                if (t > Subject.DestroyedAt) return at;
            }
            if (Group == null || Group.Lead != Subject || Look != null && Kind == CameraKind.Chase) return at;
            size = Mathf.Max(size, Group.Room(t, out var middle) * 0.62f + size * 0.25f); return U.V(middle);
        }

        private Steady calm; private Track calmOf;
        private Steady Calm { get { if (calmOf != Subject) { calmOf = Subject; calm = new Steady(Subject); } return calm; } }

        /// <summary>The way it flies, without the small movements of the stick and without its roll.</summary>
        private Quaternion Course(float t)
        {
            var way = Vector3.zero; float all = 0f; for (int i = -10; i <= 10; i++) { float w = Mathf.Exp(-i * i / 32f); all += w; way += U.V(Subject.At(Mathf.Clamp(t + i * 0.22f, Subject.Start, Subject.LastSample)).Vel) * w; }
            float fast = way.magnitude / all; if (fast > 25f) return Quaternion.LookRotation(way);
            // What rolls or hovers points somewhere, but hardly goes there.
            var points = Quaternion.LookRotation(Level(t, U.Q(Subject.At(t).Rot))); if (fast < 5f) return points;
            // On the deck of a ship it may point one way and be carried the other. Half way between those two there is no sensible picture, so then only real speed counts.
            float agree = Mathf.Clamp01(2f * Vector3.Dot(points * Vector3.forward, way.normalized)); return Quaternion.Slerp(points, Quaternion.LookRotation(way), Mathf.Clamp01((fast - 5f) / 8f) * Mathf.Lerp(agree, 1f, (fast - 13f) / 12f));
        }

        private (Track, float, float, Move, float, float) filmKey; private bool filmClear; private Move filmMove; private float filmSide = 1f, filmLift;
        /// <summary>
        /// Goes along the whole way of a move before it begins: on the usual side, or else on the other one, and higher from beginning to end
        /// where a hill would touch it. A camera that jumps over a hill half way looks worse than none. Where there is no room for a move, another
        /// one may still fit.
        /// </summary>
        private bool Clear(float size, float zoom, Vector3 origin)
        {
            var key = (Subject, ShotFrom, ShotTo, Framing.Move, zoom, Settings.Lens.Value); if (key.Equals(filmKey)) return filmClear;
            filmKey = key; filmClear = false; float usual = Mathf.FloorToInt(ShotFrom) % 2 == 0 ? 1f : -1f, end = Mathf.Min(ShotTo, Subject.LastSample);
            foreach (var move in new[] { Framing.Move, Move.Vista, Move.Reveal, Move.Slip })
            foreach (float side in new[] { usual, -usual })
            {
                if (filmClear || move == Move.Pair && Group == null) break; filmMove = move;
                float lift = 0f; bool free = true;
                for (int pass = 0; pass < 2 && free; pass++)
                    for (int i = 0; i <= 12 && free; i++)
                    {
                        float s = Mathf.Lerp(Mathf.Max(ShotFrom, Subject.Start), end, i / 12f); float big = Mathf.Clamp(Subject.Size, 3f, 300f); var at = Whole(s, U.V(Subject.At(s).Pos), ref big); Film(s, at, big, zoom, side, lift);
                        if (pass == 0) lift = Mathf.Max(lift, Ground(Position, origin) + 3f - Position.y);
                        else free = lift < size * 0.8f + 4f && (Obstacles == null || !Obstacles.Blocks(Position, at + Vector3.up, Subject, s, origin));
                    }
                if (free) { filmSide = side; filmLift = lift; filmClear = true; break; }
            }
            Lens = Settings.Lens.Value; return filmClear;
        }

        /// <summary>The moves of a film camera, which need a beginning and an end. Only the director knows those.</summary>
        private void Film(float t, Vector3 at, float size, float zoom, float side, float lift)
        {
            float whole = Mathf.Max(1f, ShotTo - ShotFrom), u = Mathf.Clamp01((t - ShotFrom) / whole), soft = u * u * u * (u * (u * 6f - 15f) + 10f); var course = Course(t); var high = Vector3.up * lift;
            switch (filmMove)
            {
                case Move.Slip:
                {
                    // In formation, a little slower than the aircraft: it comes from behind, goes past close by, and pulls away. The aircraft keeps its place in the picture.
                    var place = new Vector3(side * 1.15f, Mathf.Lerp(0.04f, 0.3f, soft), Mathf.Lerp(1.5f, -1.35f, soft)) * size * zoom; place.x += side * 3f;
                    Position = at + course * place + high; Rotation = Quaternion.LookRotation(at + course * new Vector3(0f, size * 0.04f, 0f) - Position, Vector3.up);
                    break;
                }
                case Move.Vista:
                {
                    // Far off to the side, moving along nearly as fast, so that the land slides past behind a small aircraft.
                    float middle = (ShotFrom + ShotTo) * 0.5f; Vector3 from = U.V(Subject.At(Mathf.Max(ShotFrom, Subject.Start)).Pos), to = U.V(Subject.At(Mathf.Min(ShotTo, Subject.LastSample)).Pos), centre = (from + to) * 0.5f, pace = (to - from) / whole;
                    var flat = Vector3.ProjectOnPlane(to - from, Vector3.up); var line = flat.sqrMagnitude > 1f ? Quaternion.LookRotation(flat) : course;
                    Position = centre + line * new Vector3(side * (size * 2.9f + 14f), size * 0.5f + 4f, size * 1.6f + 8f) * zoom + pace * ((t - middle) * 0.94f) + high;
                    Lens = Mathf.Clamp(Settings.Lens.Value * 0.85f, 8f, 80f);
                    // Not in the middle: there is more room ahead of it than behind it, and more land than sky.
                    Rotation = Quaternion.LookRotation(at - Position, Vector3.up) * Quaternion.Euler(Lens * 0.06f, -side * Lens * 0.14f, 0f);
                    break;
                }
                case Move.Reveal:
                {
                    // Close to the nose at first, and then out in front of it, until all of it and the land behind it are in the picture.
                    var place = Vector3.Lerp(new Vector3(side * 0.8f, 0.14f, 1.15f), new Vector3(side * 1.45f, 0.36f, 2.2f), soft) * size * zoom;
                    Position = at + course * place + high; Rotation = Quaternion.LookRotation(at + course * new Vector3(0f, size * 0.03f, size * 0.12f) - Position, Vector3.up);
                    break;
                }
                case Move.Pair:
                {
                    // On the far side of the one, so that the other stands right behind it, and with a long lens, which makes both large.
                    var one = U.V(Subject.At(t).Pos); var other = Group.Second; var two = U.V(other.At(Mathf.Clamp(t, other.Start, other.LastSample)).Pos); float own = Mathf.Clamp(Subject.Size, 3f, 300f), gap = Vector3.Distance(one, two);
                    var way = (one - two).normalized; way = Vector3.ProjectOnPlane(way, Vector3.up); way = way.sqrMagnitude > 0.02f ? way.normalized : course * Vector3.right; var across = Vector3.Cross(Vector3.up, way);
                    float back = Mathf.Clamp(gap * 0.4f, own * 2.4f, 130f) * zoom; Position = one + way * back + across * (side * own * Mathf.Lerp(0.85f, 1.25f, soft)) + Vector3.up * (own * 0.3f) + high;
                    Vector3 near = (one - Position).normalized, there = (two - Position).normalized; float apart = Vector3.Angle(near, there);
                    Lens = Mathf.Clamp(2f * Mathf.Atan(own * 0.72f / back) * Mathf.Rad2Deg + apart * 0.5f, 6f, 70f);
                    Rotation = Quaternion.LookRotation(Vector3.RotateTowards(near, there, Mathf.Min(apart * 0.5f, Lens * 0.35f) * Mathf.Deg2Rad, 0f), Vector3.up);
                    break;
                }
                default:
                {
                    // In front of it, looking back past it at the smoke, or at what is after it.
                    var other = Shown != null ? U.V(Shown.Weapon.At(Mathf.Clamp(t, Shown.Weapon.Start, Mathf.Min(Shown.End, Shown.Weapon.LastSample))).Pos) : at - course * Vector3.forward * 1000f;
                    var back = (at - other).normalized; float up = Mathf.Clamp(back.y, -0.35f, 0.55f); back = Vector3.ProjectOnPlane(back, Vector3.up); back = (back.sqrMagnitude > 0.01f ? back.normalized : course * Vector3.forward) * Mathf.Sqrt(1f - up * up) + Vector3.up * up;
                    var aside = Vector3.Cross(Vector3.up, back).normalized; float far = size * Mathf.Lerp(1.7f, 2.3f, soft) + 3f;
                    Position = at + (back * far + aside * (side * far * 0.38f) + Vector3.up * (far * 0.16f)) * zoom * 0.85f + high;
                    Vector3 near = (at - Position).normalized, there = (other - Position).normalized; float gap = Vector3.Angle(near, there);
                    // Both in the picture if they fit, and the aircraft in any case.
                    Rotation = Quaternion.LookRotation(Vector3.RotateTowards(near, there, Mathf.Min(gap * 0.5f, Lens * 0.27f) * Mathf.Deg2Rad, 0f), Vector3.up);
                    break;
                }
            }
            Rotation *= Quaternion.Euler(pitch, yaw, 0f);
        }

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
