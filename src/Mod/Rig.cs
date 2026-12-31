using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The moving parts of a look-alike: landing gear, propellers, control surfaces, engine glow, smoke and vapor. Posed from the replay time alone.</summary>
    internal sealed class Rig
    {
        private struct Door { public Transform T; public Vector3 Closed, Open; }
        private struct Link { public Transform T, Target; public Vector3 Fold; }
        /// <summary>Two rods with a joint between them, which follow the wheel up and down.</summary>
        private struct Knee { public Transform Top, Bottom, Elbow; public float Upper, Lower; }
        private struct Spin { public Transform T; public Vector3 Axis; public Quaternion Rest; public float Speed; }
        private struct Surface { public Transform T, Upper, Lower; public Quaternion Rest, SplitRest; public float Pitch, Roll, Yaw, Servo, MaxSplit, YawSplit; public bool Flap, Locks; }
        private struct Burner { public Renderer Flame, Glow; public Material Metal; public float From, To, FlameBright, GlowBright, Heat; }
        private struct Smoke { public ParticleSystem System; public Transform Nozzle; public Func<Track, SmokePlan> Plan; }
        private struct SmokePlan { public float Rate, Gap; public bool Attached, Carried, Swept, Shimmers, Hollow; public Filming.Veil Veil; public Func<float, float, Plume.Puff> Emit; }
        private struct Limb { public string Name; public bool Main; public Transform T; public Vector3 Pos; public Quaternion Rest; public Renderer[] Skin, Lost; public bool[] LostOn; public Piece Story; }
        /// <summary>Lit from one second to another, counted from the start of the unit or, for a rocket that stays on an aircraft, from when it was fired.</summary>
        private struct Glow { public Light Light; public float From, To; public bool Rocket; public int Weapon; public List<float> Fired; }
        private struct Wheel { public Transform T; public Quaternion Rest; public float Radius; }
        private struct Steering { public Transform T; public float Lock, Speed, Folds; public bool Shared; }
        private struct Tower { public Transform T, Barrel; public Aiming.Mount Mount; }
        private struct Nozzle { public Transform T; public Vector3 Angle, Gain; public float TopSpeed; }
        /// <summary>Something that turns or slides with one number: an engine duct that swivels, its doors and panels.</summary>
        /// <summary>A weapon that slides out of its tube or along its rail, and the drum that turns after it.</summary>
        private sealed class Slide { public int Weapon; public Transform T, Drum; public Vector3 Rest, Way; public Slot Slot; public List<float> Gone; public float Shown; }
        private sealed class Drum { public Transform T; public Quaternion Rest; public float Step, Speed, Wait, Shown; public List<int> Weapons = new List<int>(); public List<float> Gone = new List<float>(); }
        private readonly List<Slide> slides = new List<Slide>(); private readonly List<Drum> drums = new List<Drum>();
        private void ReadSlides()
        {
            for (int i = 0; i < weapons.Count; i++)
            {
                var m = GameBridge.MissileOn(weapons[i]); if (m == null) continue; var t = weapons[i].transform; var slot = new Slot { Length = GameBridge.Value(m, "railLength"), Speed = GameBridge.Value(m, "railSpeed"), Delay = GameBridge.Value(m, "railDelay") };
                if (slot.Length > 0.01f && slot.Speed > 0.01f) slides.Add(new Slide { Weapon = i, T = t, Rest = t.localPosition, Way = t.localRotation * GameBridge.Rail(m), Slot = slot });
                float step = GameBridge.Value(m, "rotaryDegrees"); if (!(GameBridge.Place(m, "rotaryTransform") is Transform drum) || step == 0f) continue; var d = drums.Find(x => x.T == drum); if (d == null) drums.Add(d = new Drum { T = drum, Rest = drum.localRotation, Step = step, Speed = GameBridge.Value(m, "rotarySpeed"), Wait = GameBridge.Value(m, "rotaryDelay") - slot.Takes - slot.Delay }); d.Weapons.Add(i);
            }
        }
        /// <summary>When a weapon left, each time. Known better when its missile was found.</summary>
        private static List<float> Times(Track k, int weapon) => Salvo.Gone(k, weapon).ConvertAll(t => { foreach (var l in k.Left) if (l.Weapon == weapon && l.Said == t) return l.Real; return t; });
        private void Slip(float t)
        {
            foreach (var s in slides) { float way = Salvo.Slid(s.Gone, s.Slot, t); if (way == s.Shown) continue; s.Shown = way; s.T.localPosition = s.Rest + s.T.parent.InverseTransformVector(s.T.parent.TransformDirection(s.Way)) * way; }
            foreach (var d in drums) { float turn = Salvo.Turned(d.Gone, d.Step, d.Speed, d.Wait, t); if (turn == d.Shown) continue; d.Shown = turn; d.T.localRotation = d.Rest * Quaternion.Euler(0f, 0f, turn); }
        }
        /// <summary>Where each part of the model is found that a recording may speak of.</summary>
        public Dictionary<string, Transform> Names;
        private sealed class Seen { public Transform T; public PartTrack Of; public PartPose Built; public bool Was; public Renderer Look; }
        private readonly List<Seen> parts = new List<Seen>();
        /// <summary>For the self-test: how many parts of mods this one moves as they were recorded.</summary>
        public int FromMods => parts.Count;
        private void Move(float t)
        {
            foreach (var s in parts)
            {
                if (s.T == null) continue; var p = s.Of.At(t, s.Built); s.T.localPosition = U.V(p.Pos); s.T.localRotation = U.Q(p.Rot);
                if (p.Shown == s.Was) continue; s.Was = p.Shown; if (s.Look != null) s.Look.enabled = p.Shown; if (p.Shown != s.T.gameObject.activeSelf && (s.Look == null || p.Shown)) s.T.gameObject.SetActive(p.Shown);
            }
        }
        private struct Mover { public Transform T; public Func<Track, float, (Vector3? Turn, Vector3? Place)> At; }
        /// <summary>A wing that swings, or a fin that folds, around an anchor in the hull. Its place is known from there.</summary>
        private struct Swing { public Transform T, Anchor; public Vector3 Pos; public Quaternion Rest; public float Least, Most, Speed, Lower, Upper; public bool Folds; public (Transform T, Quaternion Still)[] Against; }
        /// <summary>The strut of an air brake: it keeps pointing at the place where it is fixed to the flap.</summary>
        private struct Rod { public Transform T, To; public Quaternion Rest; public Vector3 Way; }
        /// <summary>A door of a weapon bay, or a cargo ramp, which hangs from an anchor in the hull like a wing that swings.</summary>
        private struct Bay { public Transform T, Anchor; public Vector3 Base, Pos; public Quaternion Rest; public float Angle, Up, Down, Stays; public int Number; public List<(int Weapon, float Lead)> Uses; public (Transform T, Transform To)[] Struts; public Renderer[] Lamps; public List<(float From, float To)> Open; public Servo Slow; }
        private readonly List<Bay> bays = new List<Bay>();
        /// <summary>When cargo left an aircraft of an older recording. Null when the recording itself says when each door was open.</summary>
        public static Func<Track, List<float>> Drops, Left;
        /// <summary>For the self-test: how far the widest door is open, from 0 to 1.</summary>
        internal float BayNow;

        private struct Lid { public Transform T; public float Angle, Speed; }
        private struct Grip { public Transform T; public float Range; public bool Stick, Slides; }
        private sealed class Gear
        {
            public Transform Hinge, Strut; public Vector3 Angles, Pos, Motion; public float Degrees, Seconds, Turn;
            public Door[] Doors; public Link[] Links; public float ShownFold = -1, ShownDoor = -1;
            // The wheel hangs from Stop on a leg that gives way by up to Travel metres. Foot is where it looks for the ground.
            public Transform Wheel, Stop, Foot; public float Travel, Radius, Pressed = -1f; public Knee[] Knees;
        }

        /// <summary>The shimmer of hot air: a touch more of it than in the game, because a replay is looked at from closer by.</summary>
        private const float More = 1.3f;

        private readonly List<Gear> gears = new List<Gear>();
        private readonly List<Spin> spins = new List<Spin>();
        private readonly List<Surface> surfaces = new List<Surface>();
        private readonly List<Burner> burners = new List<Burner>();
        private readonly List<Smoke> smokes = new List<Smoke>();
        private readonly List<Glow> glows = new List<Glow>();
        private readonly List<Limb> limbs = new List<Limb>();
        private readonly List<Plume> plumes = new List<Plume>();
        private readonly List<GameObject> weapons = new List<GameObject>();
        private readonly List<Wheel> wheels = new List<Wheel>(); private readonly List<Steering> steerings = new List<Steering>(); private readonly List<Nozzle> nozzles = new List<Nozzle>();
        private readonly List<Lid> lids = new List<Lid>(); private float lidShown = 0f, leaves = float.NaN;
        private readonly List<Mover> movers = new List<Mover>(); private readonly List<Swing> swings = new List<Swing>(); private readonly List<Tower> towers = new List<Tower>(); private Aiming aiming; private Renderer belt; private Material links; private Vector2 beltRest; private readonly List<Grip> grips = new List<Grip>();
        private readonly List<Renderer> inside = new List<Renderer>(), outside = new List<Renderer>(); private Transform eye; private Rolling rolling; private bool seated; private bool[] before; private readonly List<Renderer> alarmed = new List<Renderer>(), low = new List<Renderer>();
        private List<Laser> lasers = new List<Laser>();
        /// <summary>The hangars in it, if it is a building or a carrier.</summary>
        public List<Gates.Hatch> Hatches = new List<Gates.Hatch>();
        private static MaterialPropertyBlock paint;
        public bool HasSmoke => plumes.Count > 0;
        public bool HasWheels => wheels.Count > 0 || belt != null;
        public bool HasTurrets => towers.Count > 0;
        /// <summary>Which way the barrel of its first turret points now.</summary>
        public Vector3? Points { get { foreach (var w in towers) { var b = w.Barrel != null ? w.Barrel : w.T; if (b != null) return b.forward; } return null; } }
        /// <summary>Where the pilot's eyes are, seen from the middle of the aircraft. Nothing for things without a cockpit.</summary>
        public Vector3? Eye { get; private set; }

        /// <summary>A place for a camera beside the canopy, outside of everything, in the same way.</summary>
        public Vector3? Perch { get; private set; }
        /// <summary>Where the pilot's eyes are in the model this was read from.</summary>
        public Vector3? Seat { get; private set; }

        /// <summary>Knows when the pilot of an aircraft climbs out on the ground, or NaN.</summary>
        public static Func<Track, float> Leaves;

        /// <summary>Reads the moving parts of a fresh copy of the game's model, before its scripts are taken out.</summary>
        public static Rig Of(GameObject model, List<GameObject> weapons, bool moves, bool drives)
        {
            var rig = new Rig();
            Try(rig.ReadLimbs, model);
            if (drives) Try(rig.ReadWheels, model);
            Try(rig.ReadTurrets, model); Try(m => rig.lasers = Laser.In(m), model); if (!moves) Try(m => rig.Hatches = Gates.In(m), model);
            if (!moves) return rig;
            rig.weapons.AddRange(weapons);
            // Each group on its own: a mod aircraft built in an unusual way may lose one of them, not all.
            Try(rig.ReadGears, model); Try(rig.ReadBlades, model); Try(rig.ReadSurfaces, model); Try(rig.ReadSwings, model); Try(rig.ReadBrakes, model); Try(rig.ReadEngines, model); Try(rig.ReadVapor, model); Try(rig.ReadMotors, model); Try(_ => rig.ReadRockets(), model); Try(_ => rig.ReadSlides(), model); Try(rig.ReadVectoring, model); Try(rig.ReadCabin, model); Try(rig.ReadCanopy, model); Try(rig.ReadBays, model);
            return rig;
        }

        private static void Try(Action<GameObject> read, GameObject model)
        { try { read(model); } catch (Exception e) { Plugin.Log.LogWarning(read.Method.Name + " failed for " + model.name + ": " + e.Message); } }

        private void ReadLimbs(GameObject model)
        {
            foreach (var (p, name) in GameBridge.PartsIn(model))
            {
                var lost = GameBridge.LostWith(p).ToArray();
                limbs.Add(new Limb { Name = name, Main = p.transform == model.transform, T = p.transform, Pos = p.transform.localPosition, Rest = p.transform.localRotation, Skin = GameBridge.DamageShownBy(p).ToArray(), Lost = lost, LostOn = Array.ConvertAll(lost, r => r.enabled) });
            }
        }

        private void ReadGears(GameObject model)
        {
            foreach (var g in GameBridge.Find(model, "LandingGear"))
            {
                var hinge = GameBridge.Place(g, "gearHinge");
                float degrees = GameBridge.Value(g, "foldDegrees"), speed = GameBridge.Value(g, "foldSpeed"), radius = GameBridge.Value(g, "wheelRadius");
                foreach (var w in GameBridge.List(g, "wheels")) AddWheel(w, radius);
                if (GameBridge.Read(g, "steering") is bool steers && steers && GameBridge.Place(g, "unsprung") is Transform fork)
                    steerings.Add(new Steering { T = fork, Lock = GameBridge.Value(g, "steeringLock"), Speed = GameBridge.Value(g, "steeringSpeed"), Folds = speed > 0 && hinge != null ? Mathf.Abs(degrees) / speed : 0f, Shared = GameBridge.Place(g, "strutRotationTransform") == null });
                if (hinge == null) continue;
                var angles = GameBridge.Vector(g, "hingeBaseAngles");
                var gear = new Gear
                {
                    Hinge = hinge, Pos = hinge.localPosition, Angles = angles == Vector3.zero ? hinge.localEulerAngles : angles, Motion = GameBridge.Vector(g, "hingeFoldMotion"),
                    Degrees = degrees, Seconds = speed > 0 ? Mathf.Abs(degrees) / speed : 1f, Turn = GameBridge.Value(g, "strutRotation"),
                    Strut = GameBridge.Place(g, "strutRotationTransform") ?? GameBridge.Place(g, "unsprung")
                };
                var doors = new List<Door>(); var links = new List<Link>();
                foreach (var d in GameBridge.List(g, "gearDoors"))
                    if (GameBridge.Place(d, "transform") is Transform t) doors.Add(new Door { T = t, Closed = GameBridge.Vector(d, "closedAngle"), Open = GameBridge.Vector(d, "openAngle") });
                foreach (var l in GameBridge.List(g, "movingParts"))
                    if (GameBridge.Place(l, "transform") is Transform t) links.Add(new Link { T = t, Target = GameBridge.Place(l, "target"), Fold = GameBridge.Vector(l, "foldAngles") });
                gear.Travel = GameBridge.Value(g, "suspensionTravel"); gear.Radius = radius; gear.Wheel = GameBridge.Place(g, "unsprung"); gear.Stop = GameBridge.Place(g, "bumpStop"); gear.Foot = GameBridge.Place(g, "castPoint") ?? gear.Stop;
                var knees = new List<Knee>();
                foreach (var j in GameBridge.List(g, "joints"))
                    if (GameBridge.Place(j, "hinge1") is Transform top && GameBridge.Place(j, "hinge2") is Transform bottom && GameBridge.Place(j, "elbow") is Transform elbow)
                        knees.Add(new Knee { Top = top, Bottom = bottom, Elbow = elbow, Upper = Vector3.Distance(top.position, elbow.position), Lower = Vector3.Distance(bottom.position, elbow.position) });
                gear.Knees = knees.ToArray();
                gear.Doors = doors.ToArray(); gear.Links = links.ToArray();
                gears.Add(gear);
            }
        }

        private void AddWheel(object wheel, float radius)
        {
            var t = wheel is Transform own ? own : wheel is GameObject o && o != null ? o.transform : null;
            if (t != null) wheels.Add(new Wheel { T = t, Rest = t.localRotation, Radius = radius > 0.02f ? radius : 0.3f });
        }

        private void ReadWheels(GameObject model)
        {
            foreach (var v in GameBridge.Find(model, "GroundVehicle")) { float radius = GameBridge.Value(v, "wheelRadius"); foreach (var w in GameBridge.List(v, "wheels")) AddWheel(w, radius); if (GameBridge.Read(v, "tracks") is Renderer r && r != null) belt = r; }
        }

        private void ReadTurrets(GameObject model)
        {
            int n = 0;
            foreach (var g in GameBridge.TurretsOf(model))
            {
                int number = n++; var barrel = GameBridge.Place(g, "elevationTransform"); if (barrel == g.transform) barrel = null;
                float V(string name) => GameBridge.Value(g, name);
                var rest = Quaternion.Inverse(model.transform.rotation) * (g.transform.parent != null ? g.transform.parent.rotation : Quaternion.identity);
                towers.Add(new Tower { T = g.transform, Barrel = barrel, Mount = new Aiming.Mount { Number = number, Rest = new Quat(rest.x, rest.y, rest.z, rest.w), Rolls = Convert.ToString(GameBridge.Read(g, "alignmentType")) == "forward",
                    Turn = V("traverseRate"), Range = V("traverseRange"), Lift = V("elevationRate"), Lowest = V("minElevation"), Highest = V("maxElevation") } });
            }
        }

        private static float Swept(Track k, float t)
        {
            if (k.ControlsAt(t, out var c)) return c.Axis;
            // Old recordings do not say it. Left alone, the game does it by speed.
            var p = k.At(t); return Mathf.InverseLerp(0.5f, 0.9f, p.Vel.Length / Mathf.Max(290f, 340f - p.Pos.Y * 0.004f));
        }

        /// <summary>Wings that swing back at high speed.</summary>
        private void ReadSwings(GameObject model)
        {
            var locked = new HashSet<Transform>();
            foreach (var c in GameBridge.Find(model, "SwingWingController"))
            {
                float lower = GameBridge.Value(c, "axisRemapLower"), upper = GameBridge.Value(c, "axisRemapUpper"); if (upper <= lower) upper = lower + 1f;
                foreach (var o in GameBridge.List(c, "lockingControlSurfaces")) if (GameBridge.Place(o, "visibleMesh") is Transform mesh) locked.Add(mesh);
                foreach (var r in GameBridge.List(c, "rotators"))
                {
                    if (!(GameBridge.Place(r, "part") is Transform t) || !(GameBridge.Place(r, "anchor") is Transform anchor) || anchor.IsChildOf(t)) continue;
                    var against = new List<(Transform, Quaternion)>(); foreach (var o in GameBridge.List(r, "counterRotators")) if (o is Transform p) against.Add((p, p.localRotation));
                    swings.Add(new Swing { T = t, Anchor = anchor, Pos = anchor.InverseTransformPoint(t.position), Rest = Quaternion.Inverse(anchor.rotation) * t.rotation, Least = GameBridge.Value(r, "minAngle"), Most = GameBridge.Value(r, "maxAngle"),
                        Speed = GameBridge.Value(r, "rotationSpeed"), Lower = lower, Upper = upper, Against = against.ToArray() });
                }
            }
            // The Q-4D is built with its wings folded up, and opens them when it appears.
            foreach (var f in GameBridge.Find(model, "FoldingWing"))
            {
                if (!(GameBridge.Place(f, "part") is Transform t) || !(GameBridge.Place(f, "anchor") is Transform anchor) || anchor.IsChildOf(t)) continue;
                swings.Add(new Swing { T = t, Anchor = anchor, Pos = anchor.InverseTransformPoint(t.position), Rest = Quaternion.Inverse(anchor.rotation) * t.rotation, Least = GameBridge.Value(f, "minAngle"), Most = GameBridge.Value(f, "maxAngle"),
                    Speed = GameBridge.Value(f, "rotationSpeed"), Upper = 1f, Folds = true, Against = new (Transform, Quaternion)[0] });
            }
            for (int i = 0; i < surfaces.Count; i++) if (locked.Contains(surfaces[i].T)) { var s = surfaces[i]; s.Locks = true; surfaces[i] = s; }
            if (swings.Count > 0) Plugin.Log.LogInfo(model.name + " has " + swings.Count + " parts that swing or fold.");
        }

        /// <summary>The doors of weapon bays, and cargo ramps. In the same order as the recorder counts them.</summary>
        private void ReadBays(GameObject model)
        {
            foreach (var (door, stays, under) in GameBridge.DoorsOf(GameBridge.UnitOf(model), weapons))
            {
                var t = door.transform; int at = bays.FindIndex(b => b.T == t || b.Anchor != null && b.Anchor.parent != null && door.GetType().Name == "CargoRamp" && GameBridge.Place(door, "hingeAnchor") == b.Anchor);
                if (at < 0)
                {
                    float angle = GameBridge.Value(door, "hingeAngle"), up = GameBridge.Value(door, "openSpeed"), down = GameBridge.Value(door, "closeSpeed"); var bay = new Bay { T = t, Base = t.localEulerAngles, Angle = angle, Up = up, Down = down, Number = bays.Count, Uses = new List<(int, float)>(), Struts = new (Transform, Transform)[0], Lamps = new Renderer[0] };
                    if (GameBridge.Place(door, "hingeAnchor") is Transform anchor)
                    {
                        // The game counts a ramp in degrees a second and a door in parts of its whole way.
                        if (GameBridge.Place(door, "rampPart") is Transform part) bay.T = part;
                        bay.Anchor = anchor; bay.Pos = anchor.InverseTransformPoint(bay.T.position); bay.Rest = Quaternion.Inverse(anchor.rotation) * bay.T.rotation; float whole = Mathf.Max(1f, Mathf.Abs(angle)); bay.Up /= whole; bay.Down /= whole;
                        var struts = new List<(Transform, Transform)>(); foreach (var s in GameBridge.List(door, "struts")) if (GameBridge.Place(s, "transform") is Transform rod && GameBridge.Place(s, "target") is Transform to) struts.Add((rod, to));
                        var lamps = new List<Renderer>(); foreach (var o in GameBridge.List(door, "rampLightingRenderers")) if (o is Renderer r && r != null) { r.enabled = false; lamps.Add(r); }
                        bay.Struts = struts.ToArray(); bay.Lamps = lamps.ToArray();
                    }
                    at = bays.Count; bays.Add(bay);
                }
                var one = bays[at]; one.Stays = Mathf.Max(one.Stays, stays); bays[at] = one;
                for (int i = 0; under != null && i < weapons.Count; i++) if (weapons[i] != null && weapons[i].transform.IsChildOf(under) && !one.Uses.Exists(x => x.Weapon == i)) one.Uses.Add((i, GameBridge.LeadOf(weapons[i])));
            }
            if (bays.Count > 0) Plugin.Log.LogInfo(model.name + " has " + bays.Count + " bay doors and ramps.");
        }

        private void OpenBays(float t)
        {
            BayNow = 0f;
            foreach (var b in bays)
            {
                if (limbs.Exists(l => l.T == b.T && l.Story.FliesAt(t))) continue;
                float open = b.Slow.At(t, b.Up, 1f, s => Bays.Within(b.Open, s) ? 1f : 0f, b.Down); BayNow = Mathf.Max(BayNow, open);
                if (b.Anchor == null) { b.T.localEulerAngles = new Vector3(b.Base.x, b.Base.y, open * b.Angle); continue; }
                b.Anchor.localEulerAngles = new Vector3(0f, 0f, open * b.Angle); b.T.SetPositionAndRotation(b.Anchor.TransformPoint(b.Pos), b.Anchor.rotation * b.Rest);
                foreach (var (rod, to) in b.Struts) if (rod != null && to != null) { rod.LookAt(to); rod.localScale = new Vector3(1f, 1f, Vector3.Distance(to.position, rod.position)); }
                foreach (var r in b.Lamps) if (r != null && r.enabled != open > 0.02f) r.enabled = open > 0.02f;
            }
        }

        /// <summary>Air brakes that are flaps of their own. The others are control surfaces that split.</summary>
        private void ReadBrakes(GameObject model)
        {
            foreach (var b in GameBridge.Find(model, "Airbrake"))
            {
                float most = GameBridge.Value(b, "maxAngle"), speed = GameBridge.Value(b, "openSpeed"); bool reverse = GameBridge.Read(b, "deployWithReverseThrust") is bool r && r;
                var slow = new Servos(); float Out(Track k, float t) => slow[k].At(t, speed, 1f, s => { var c = Stick(k, s); return c.Throttle <= 0.005f || reverse && c.Axis < 0.5f ? 1f : 0f; });
                foreach (var o in GameBridge.List(b, "transforms"))
                    if (o is Transform t) { var rest = t.localRotation; movers.Add(new Mover { T = t, At = (k, s) => ((rest * Quaternion.Euler(Out(k, s) * most, 0f, 0f)).eulerAngles, null) }); }
                foreach (var o in GameBridge.List(b, "constraints")) if (o is UnityEngine.Animations.AimConstraint c && c != null && c.sourceCount > 0 && c.GetSource(0).sourceTransform is Transform to && to != null) rods.Add(new Rod { T = c.transform, To = to, Rest = c.transform.localRotation, Way = Way(c.transform, to) });
            }
        }

        private readonly List<Rod> rods = new List<Rod>();
        /// <summary>The direction from one part to another, as what it is fixed to sees it.</summary>
        private static Vector3 Way(Transform t, Transform to) { var way = to.position - t.position; return t.parent != null ? t.parent.InverseTransformDirection(way) : way; }

        /// <summary>For the self-test: how far the wings are back and the brakes are open, in degrees.</summary>
        internal float WingNow, BrakeNow; private Servo[] sweeps, splits;

        /// <summary>Puts the wings where they were. Whatever came off flies on its own.</summary>
        private void Sweep(Track track, float t)
        {
            WingNow = 0f;
            if (sweeps == null) { sweeps = new Servo[swings.Count]; for (int i = 0; i < sweeps.Length; i++) sweeps[i] = new Servo(); }
            for (int i = 0; i < swings.Count; i++)
            {
                var w = swings[i]; if (limbs.Exists(l => l.T == w.T && l.Story.FliesAt(t))) continue;
                float angle = AngleOf(w, sweeps[i], track, t);
                WingNow = Mathf.Max(WingNow, Mathf.Abs(angle - w.Least)); w.Anchor.localEulerAngles = new Vector3(0f, 0f, angle); w.T.SetPositionAndRotation(w.Anchor.TransformPoint(w.Pos), w.Anchor.rotation * w.Rest);
                foreach (var (p, rest) in w.Against) if (p != null && !limbs.Exists(l => l.T == p && l.Story.FliesAt(t))) p.localRotation = rest * Quaternion.Euler(0f, 0f, -angle);
            }
        }

        private static float AngleOf(Swing w, Servo slow, Track track, float t) => w.Folds ? Mathf.Lerp(w.Least, w.Most, Unfolding.At(track, t, w.Speed)) : slow.At(t, w.Speed, Mathf.Abs(w.Most - w.Least), s => Mathf.Lerp(w.Least, w.Most, Mathf.InverseLerp(w.Lower, w.Upper, Swept(track, s))));

        /// <summary>Where a place on a wing that swings is at any moment, seen from the middle of the aircraft. Null for a place that stays where it was built.</summary>
        private Func<float, Vector3> ReachOf(Transform place, Transform body, Track track)
        {
            foreach (var w in swings)
            {
                if (!place.IsChildOf(w.T)) continue;
                var on = Quaternion.Inverse(w.T.rotation) * (place.position - w.T.position); Vector3 pivot = body.InverseTransformPoint(w.Anchor.position), arm = Vector3.Scale(w.Pos, w.Anchor.lossyScale) + w.Rest * on;
                var fixedTo = Quaternion.Inverse(body.rotation) * (w.Anchor.parent != null ? w.Anchor.parent.rotation : Quaternion.identity); var slow = new Servo(); var wing = w;
                return t => pivot + fixedTo * Quaternion.Euler(0f, 0f, AngleOf(wing, slow, track, t)) * arm;
            }
            return null;
        }

        private static Controls Stick(Track k, float t) => k.ControlsAt(t, out var c) ? c : new Controls { Axis = 1f, Throttle = 0.75f };

        /// <summary>Exhausts that move with the stick, and engines that swivel for a short take-off or a hover. The numbers and formulas are the game's.</summary>
        private void ReadVectoring(GameObject model)
        {
            foreach (var kind in new[] { "Turbojet", "Turbofan" })
                foreach (var e in GameBridge.Find(model, kind))
                    foreach (var o in GameBridge.List(e, "vectoringTransforms"))
                        if (o is Transform t) nozzles.Add(new Nozzle { T = t, Angle = GameBridge.Vector(e, "thrustVectoring"), Gain = GameBridge.Vector(e, "thrustVectoringGain"), TopSpeed = GameBridge.Value(e, "thrustVectoringMaxAirspeed") });
            foreach (var d in GameBridge.Find(model, "SwivelDuctSystem"))
            {
                float rate = GameBridge.Value(d, "swivelSpeed"), doorRate = GameBridge.Value(d, "thrustDoorSpeed");
                var swivels = new Servos(); var opens = new Servos(); float Swivel(Track k, float t) => swivels[k].At(t, rate, 1f, s => 1f - Stick(k, s).Axis);
                float Doors(Track k, float t) => opens[k].At(t, doorRate, 1f, s => Stick(k, s).Axis < 0.995f ? 1f : 0f);
                foreach (var b in GameBridge.List(d, "bearings"))
                {
                    if (!(GameBridge.Place(b, "transform") is Transform t)) continue;
                    Vector3 low = GameBridge.Vector(b, "minAngles"), high = GameBridge.Vector(b, "maxAngles"), yaw = GameBridge.Vector(b, "yawFactor");
                    var bend = GameBridge.Read(b, "useCurve") is bool u && u && GameBridge.Read(b, "adjustmentCurve") is AnimationCurve a ? new AnimationCurve(a.keys) : null;
                    movers.Add(new Mover { T = t, At = (k, s) => { float x = Swivel(k, s); return (Vector3.Lerp(low, high, bend != null ? bend.Evaluate(x) : x) + yaw * Stick(k, s).Yaw, null); } });
                }
                foreach (var p in GameBridge.List(d, "movingPanels"))
                {
                    if (!(GameBridge.Place(p, "transform") is Transform t)) continue;
                    Vector3 turn0 = GameBridge.Vector(p, "minRotation"), turn1 = GameBridge.Vector(p, "maxRotation"), at0 = GameBridge.Vector(p, "minPosition"), at1 = GameBridge.Vector(p, "maxPosition");
                    movers.Add(new Mover { T = t, At = (k, s) => { float x = Swivel(k, s); return (Vector3.Lerp(turn0, turn1, x), Vector3.Lerp(at0, at1, x)); } });
                }
                foreach (var p in GameBridge.List(d, "thrustDoors"))
                {
                    if (!(GameBridge.Place(p, "transform") is Transform t)) continue;
                    Vector3 shut = GameBridge.Vector(p, "minAngle"), open = GameBridge.Vector(p, "maxAngle");
                    movers.Add(new Mover { T = t, At = (k, s) => (Vector3.Lerp(shut, open, Doors(k, s)), null) });
                }
            }
            foreach (var d in GameBridge.Find(model, "DuctedThrustSystem"))
            {
                float most = GameBridge.Value(d, "swivelLimit"), slow = GameBridge.Value(d, "minSpeedForForward"), intake = GameBridge.Value(d, "intakeDoorSpeedThreshold");
                var downs = new Servos(); float Down(Track k, float t) => downs[k].At(t, 40f, most, s =>
                {
                    float wish = (1f - Stick(k, s).Axis) * most; var p = k.At(s);
                    // Slow and in the air, it never points the thrust straight back.
                    bool flies = (p.Flags & SampleFlags.GearDown) == 0 || Mathf.Abs(p.Vel.Y) > 1.2f;
                    return Mathf.Clamp(flies && p.Vel.Length < slow ? Mathf.Max(wish, 45f) : wish, 0f, most);
                });
                foreach (var o in GameBridge.List(d, "swivelTransforms"))
                {
                    if (!(GameBridge.Place(o, "transform") is Transform t)) continue;
                    float degrees = GameBridge.Value(o, "swivelDegrees"), gain = GameBridge.Value(o, "swivelGain"), yaw = GameBridge.Value(o, "yawSwivel");
                    if (Mathf.Abs(degrees) < 0.01f) continue;
                    movers.Add(new Mover { T = t, At = (k, s) =>
                    {
                        float a = Down(k, s) * Mathf.Deg2Rad, angle = Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a) + yaw * Stick(k, s).Yaw) * Mathf.Rad2Deg;
                        return (new Vector3(degrees * Mathf.Clamp01(angle / degrees) * gain, 0f, 0f), null);
                    } });
                }
                foreach (var o in GameBridge.List(d, "intakeDoors"))
                    if (GameBridge.Place(o, "hinge") is Transform t) { var open = GameBridge.Vector(o, "openAngle"); var lets = new Servos(); movers.Add(new Mover { T = t, At = (k, s) => (open * lets[k].At(s, 1f, 1f, x => k.At(x).Vel.Length < intake ? 1f : 0f), null) }); }
            }
        }

        private readonly List<Renderer> screens = new List<Renderer>();
        private static bool IsScreen(Renderer r) => r != null && Array.Exists(r.sharedMaterials, m => m != null && m.name.StartsWith("tacScreen"));

        /// <summary>What the pilot sees and holds.</summary>
        private void ReadCabin(GameObject model)
        {
            var craft = GameBridge.Find(model, "Aircraft"); foreach (var a in craft) eye = GameBridge.Place(a, "cockpitViewPoint");
            inside.AddRange(GameBridge.RenderersNamed(model, "cockpitRenderers")); outside.AddRange(GameBridge.RenderersNamed(model, "exteriorRenderers"));
            // The warning lights are parts of the cockpit that are only drawn while they are lit.
            foreach (var w in GameBridge.Find(model, "CockpitWarningLights"))
            {
                foreach (var o in GameBridge.List(w, "lightRenderers")) if (o is Renderer lamp && lamp != null) { lamp.enabled = false; inside.Remove(lamp); outside.Remove(lamp); alarmed.Add(lamp); }
                if (GameBridge.Read(w, "terrainWarningRenderer") is Renderer ground && ground != null) { ground.enabled = false; inside.Remove(ground); outside.Remove(ground); low.Add(ground); }
            }
            // On some aircraft the game's list leaves out the screen. Without it there is a hole in the panel through which the inside of the hull is seen.
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) if (IsScreen(r) && !inside.Contains(r) && !outside.Contains(r)) screens.Add(r);
            try { if (Rear.Fit(model, eye, screens.Count > 0 ? screens[0] : inside.Find(IsScreen)) is Renderer rear && rear != null) screens.Add(rear); }
            catch (Exception e) { Plugin.Log.LogWarning("No screen for the back seat of " + model.name + ": " + e.Message); }
            // The pilot's own head would be in the way.
            foreach (var p in GameBridge.Find(model, "Pilot")) if (GameBridge.Read(p, "skinnedMeshRenderer") is Renderer r && r != null && r.enabled && !outside.Contains(r)) outside.Add(r);
            foreach (var c in GameBridge.Find(model, "Cockpit"))
            {
                foreach (var j in GameBridge.List(c, "joysticks")) if (GameBridge.Place(j, "transform") is Transform t) grips.Add(new Grip { T = t, Range = GameBridge.Value(j, "range"), Stick = true });
                foreach (var j in GameBridge.List(c, "throttles")) if (GameBridge.Place(j, "transform") is Transform t) grips.Add(new Grip { T = t, Range = GameBridge.Value(j, "range"), Slides = GameBridge.Read(j, "motion") is bool m && m });
            }
        }

        /// <summary>The canopy, and the doors of aircraft that have those instead.</summary>
        private void ReadCanopy(GameObject model)
        {
            foreach (var c in GameBridge.Find(model, "Canopy"))
                foreach (var h in GameBridge.List(c, "canopyHinges"))
                    if (GameBridge.Place(h, "transform") is Transform t && Mathf.Abs(GameBridge.Value(h, "hingeAngle")) > 0.5f) lids.Add(new Lid { T = t, Angle = GameBridge.Value(h, "hingeAngle"), Speed = Mathf.Max(0.1f, GameBridge.Value(c, "openSpeed")) });
            if (eye != null) { Seat = model.transform.InverseTransformPoint(eye.position); Perch = Beside(model.transform, Seat.Value); }
        }

        /// <summary>Finds a place behind and to the right of the pilot, close to the glass and outside of the hull. It goes by the boxes around all parts, so it works for every aircraft.</summary>
        private static Vector3 Beside(Transform root, Vector3 eye)
        {
            var hull = new List<Bounds>(); float wide = 0.5f, top = 0.25f; var back = root.worldToLocalMatrix; Bounds? room = null;
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || !(f.GetComponent<Renderer>() is Renderer)) continue;
                var own = f.sharedMesh.bounds; var turn = back * f.transform.localToWorldMatrix; var b = new Bounds(turn.MultiplyPoint3x4(own.center), Vector3.zero);
                for (int i = 0; i < 8; i++) b.Encapsulate(turn.MultiplyPoint3x4(own.center + Vector3.Scale(own.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                string n = f.name.ToLowerInvariant(); if (room == null && n.StartsWith("cockpit_") && !n.StartsWith("cockpit_r") && n.Contains("int") && n.Contains("simple")) room = b;
                if (b.size.x > 14f || b.size.y > 8f || b.min.z > eye.z + 4f || b.max.z < eye.z - 5f) continue;
                if (n.Contains("canopy") || n.Contains("glass"))
                {
                    if (n.Contains("lod") || b.min.z > eye.z + 0.3f || b.max.z < eye.z - 0.3f || b.min.y > eye.y || b.max.y < eye.y) continue;
                    wide = Mathf.Max(wide, Mathf.Max(b.max.x, -b.min.x)); top = Mathf.Max(top, b.max.y - eye.y); continue;
                }
                if (!n.Contains("blade") && !n.Contains("segment") && !n.Contains("gear") && !n.Contains("rotor") && !n.Contains("lod")) hull.Add(b);
            }
            // Looked at in the game. A metre back stands between the screens of the two rear seats, which filled both sides of the picture. Here all of those are behind it,
            // and it keeps clear of the roof and of both helmets.
            if (root.name.StartsWith("EW1")) return new Vector3(0f, eye.y + 0.16f, eye.z - 0.55f);
            // From outside, a cabin with a roof only shows its roof.
            if (room is Bounds r && Array.Exists(cabins, c => root.name.StartsWith(c))) return new Vector3(0f, Mathf.Min(r.max.y - 0.15f, eye.y + 0.22f), Mathf.Max(r.min.z + 0.12f, eye.z - 1.15f));
            Vector3 best = default; int least = int.MaxValue;
            // A little further forward each time, until nothing is between the camera and the pilot.
            for (int step = 0; step < 6 && least > 0; step++)
            {
                var at = Outside(hull, new Vector3(wide + 0.5f, eye.y + Mathf.Clamp(top - 0.08f, 0.2f, 0.6f), eye.z - 1.9f - wide * 0.3f + step * 0.25f)); int between = 0;
                foreach (var b in hull)
                {
                    var around = b; around.Expand(0.7f); if (around.Contains(eye)) continue;   // the cockpit itself
                    for (int i = 0; i <= 45; i++) if (b.Contains(Vector3.Lerp(at, eye, i / 50f))) { between++; break; }
                }
                if (between < least) { least = between; best = at; }
            }
            return best;
        }

        private static readonly string[] cabins = { "UtilityHelo1", "QuadVTOL1", "CargoJet1", "FastBomber1", "EW1", "Darkreach" };

        private static Vector3 Outside(List<Bounds> hull, Vector3 at)
        {
            const float Clear = 0.12f;
            for (int i = 0; i < 12; i++)
            {
                float up = 0f, aside = 0f; bool hit = false;
                foreach (var b in hull) if (at.x < b.max.x + Clear && at.x > b.min.x && at.y < b.max.y + Clear && at.y > b.min.y && at.z < b.max.z + Clear && at.z > b.min.z) { hit = true; up = Mathf.Max(up, b.max.y + Clear + 0.01f - at.y); aside = Mathf.Max(aside, b.max.x + Clear + 0.01f - at.x); }
                if (!hit) break;
                if (up < aside) at.y += up; else at.x += aside;
            }
            return at;
        }

        /// <summary>How far the canopy is open: 1 for an aircraft that stands ready, until the pilot closes it, and again when they climb out.</summary>
        private float Opened(Track k, float t, float speed)
        {
            float open = 0f; var p = k.At(k.Start + 0.05f);
            if (k.Samples.Count > 0 && p.Vel.Length < 2.5f) open = 1f - Mathf.Clamp01((t - k.Start - 1.5f) * speed / 3f);
            if (t > leaves) open = Mathf.Max(open, Mathf.Clamp01((t - leaves) * speed));
            return open;
        }

        /// <summary>The warning lights in front of the pilot.</summary>
        public void Light(bool missile, bool ground)
        {
            foreach (var r in alarmed) if (r != null && r.enabled != missile) r.enabled = missile;
            foreach (var r in low) if (r != null && r.enabled != ground) r.enabled = ground;
        }

        /// <summary>Swaps the outside of the cockpit for its inside, as the game does for whoever sits in it.</summary>
        public void Sit(bool on)
        {
            if (seated == on) return;
            seated = on; if (!on) Light(false, false);
            // Afterwards everything is as it was, so that a pilot who has ejected does not come back.
            if (on) before = Array.ConvertAll(outside.ToArray(), r => r != null && r.enabled);
            foreach (var r in inside) if (r != null) r.enabled = on;
            for (int i = 0; i < outside.Count; i++) if (outside[i] != null) outside[i].enabled = !on && before[i];
        }

        private bool visited; private List<(Renderer R, bool On, int Layer)> swapped;
        /// <summary>
        /// For a camera inside a cabin. From outside the game draws only a black shell in the shape of the cabin. Here each part of that shell is swapped
        /// for the real one, and the screens are added. The pilots and everything else stay as they are.
        /// </summary>
        public void Visit(bool on)
        {
            if (visited == on || on && seated) return; visited = on;
            if (!on) { if (swapped != null) foreach (var s in swapped) if (s.R != null) { s.R.enabled = s.On; s.R.gameObject.layer = s.Layer; } swapped = null; return; }
            swapped = new List<(Renderer, bool, int)>(); void Put(Renderer r, bool shown, int layer) { swapped.Add((r, r.enabled, r.gameObject.layer)); r.enabled = shown; r.gameObject.layer = layer; }
            foreach (var real in inside)
            {
                if (real == null) continue; bool screen = IsScreen(real); Renderer shell = null;
                foreach (var o in outside) if (o != null && o.name == real.name + "_simple" && o.transform.parent == real.transform.parent) { shell = o; break; }
                if (shell == null) foreach (var o in outside) if (o != null && o != real && o.name.EndsWith("_simple") && (o.localBounds.center - real.localBounds.center).sqrMagnitude < 0.01f && (o.localBounds.size - real.localBounds.size).sqrMagnitude < 0.04f) { shell = o; break; }
                if (shell == null && !screen) continue;
                // On the layer of the shell, because the one of the real cabin is only drawn for whoever sits in the seat.
                int layer = shell != null ? shell.gameObject.layer : 0; Put(real, true, layer); if (shell != null && shell.enabled) Put(shell, false, layer);
            }
            foreach (var s in screens) if (s != null) Put(s, true, 0);
        }

        private void ReadBlades(GameObject model)
        {
            void Swap(object filter, object mesh) { if (filter is MeshFilter f && f != null && mesh is Mesh n && n != null) f.sharedMesh = n; }
            foreach (var r in GameBridge.Find(model, "RotorShaft"))
            {
                AddSpin(GameBridge.Place(r, "hubRotator"), Vector3.up);
                foreach (var h in GameBridge.List(r, "rotorHinges")) if (GameBridge.Place(h, "hinge") is Transform t) t.localEulerAngles = Vector3.zero;   // unfolded
            }
            // Turning blades are drawn as a blur, which the game does by swapping meshes.
            foreach (var r in GameBridge.Find(model, "SwashRotor"))
                foreach (var s in GameBridge.List(r, "segments"))
                {
                    Swap(GameBridge.Read(s, "meshFilter"), GameBridge.Read(s, "fastMesh"));
                    if (GameBridge.Read(s, "meshRenderer") is Renderer own && own != null && GameBridge.Read(s, "fastMaterial") is Material m && m != null) own.sharedMaterial = m;
                }
            foreach (var f in GameBridge.Find(model, "PropFan"))
                foreach (var p in GameBridge.List(f, "props"))
                {
                    AddSpin(GameBridge.Place(p, "transform"), Vector3.forward);
                    if (!(GameBridge.Read(p, "propRenderer") is Renderer blades) || blades == null || !(GameBridge.Read(p, "diskRenderer") is Renderer disc) || disc == null) continue;
                    blades.enabled = false; disc.enabled = true;
                    if (GameBridge.Read(p, "diskMeshes") is Mesh[] m && m.Length > 0) Swap(GameBridge.Read(p, "diskMeshFilter"), m[m.Length - 1]);
                }
            foreach (var p in GameBridge.Find(model, "ConstantSpeedProp"))
            {
                AddSpin(GameBridge.Place(p, "hubVisible"), Vector3.forward);
                if (!(GameBridge.Read(p, "propDiscMeshes") is List<Mesh> m) || m.Count < 2) continue;
                Swap(GameBridge.Read(p, "propDisc"), m[m.Count - 1]);
                foreach (var b in GameBridge.List(p, "blades")) if (GameBridge.Read(b, "renderer") is Renderer own && own != null) own.enabled = false;
            }
        }

        private void AddSpin(Transform t, Vector3 axis) { if (t != null) spins.Add(new Spin { T = t, Axis = axis, Rest = t.localRotation, Speed = 1700f }); }

        private void ReadSurfaces(GameObject model)
        {
            foreach (var c in GameBridge.Find(model, "ControlSurface"))
            {
                var t = GameBridge.Place(c, "visibleMesh");
                if (t == null) continue;
                var s = new Surface
                {
                    T = t, Rest = t.localRotation, Pitch = GameBridge.Value(c, "pitchRange"), Roll = GameBridge.Value(c, "rollRange"), Yaw = GameBridge.Value(c, "yawRange"),
                    Servo = Mathf.Max(1f, GameBridge.Value(c, "servoSpeed")), Flap = GameBridge.Read(c, "flap") is bool b && b, YawSplit = GameBridge.Value(c, "yawSplitFactor")
                };
                Transform up = GameBridge.Place(c, "splitUpper"), low = GameBridge.Place(c, "splitLower");
                if (up != null && low != null) { s.Upper = up; s.Lower = low; s.SplitRest = up.localRotation; s.MaxSplit = GameBridge.Value(c, "maxSplit"); }
                surfaces.Add(s);
            }
        }

        private static float Throttle(Track k, float t) => k.ControlsAt(t, out var c) ? c.Throttle : 0.75f;

        private void ReadEngines(GameObject model)
        {
            foreach (var n in GameBridge.Find(model, "JetNozzle"))
            {
                foreach (var a in GameBridge.List(n, "afterburners"))
                    burners.Add(new Burner
                    {
                        Flame = GameBridge.Read(a, "flameRenderer") as Renderer, Glow = GameBridge.Read(a, "nozzleGlowRenderer") as Renderer, From = GameBridge.Value(a, "throttleStart"), To = GameBridge.Value(a, "throttleEnd"),
                        FlameBright = GameBridge.Value(a, "flameBrightness"), GlowBright = GameBridge.Value(a, "nozzleGlowBrightness"), Heat = GameBridge.Value(a, "temperature")
                    });
                var h = GameBridge.Read(n, "heatHaze");
                if (h == null || !(GameBridge.Read(h, "system") is ParticleSystem haze) || haze == null) continue;
                float V(string name) => GameBridge.Value(h, name);
                float size0 = V("sizeMin"), size1 = V("sizeMax"), speed0 = V("speedMin"), speed1 = V("speedMax"), alpha0 = V("opacityMin"), alpha1 = V("opacityMax"),
                    life0 = V("lifeMin"), life1 = V("lifeMax"), drag = V("airspeedLifeFactor"), rate0 = V("rateMin"), rate1 = V("rateMax");
                bool local = haze.main.simulationSpace == ParticleSystemSimulationSpace.Local;
                // The effect's own numbers are overwritten by the game while it runs; its longest life sets how far back to look.
                var main = haze.main; main.startLifetime = Mathf.Max(life0, life1, 0.05f);
                rate0 *= More; rate1 *= More; float most = Mathf.Max(rate0, rate1, 1f);
                smokes.Add(new Smoke { System = haze, Nozzle = haze.transform, Plan = k => new SmokePlan { Rate = most, Attached = local, Shimmers = true, Emit = (t, chance) =>
                {
                    float power = Throttle(k, t);
                    if (t >= k.DestroyedAt || chance * most > Mathf.Lerp(rate0, rate1, power)) return default;
                    return new Plume.Puff { Alpha = Mathf.Clamp01(Mathf.Lerp(alpha0, alpha1, power) * More), Size = Mathf.Lerp(size0, size1, power) * 1.08f, Speed = Mathf.Lerp(speed0, speed1, power),
                        Life = Mathf.Lerp(life0, life1, power) / (1f + k.At(t).Vel.Length * drag) };
                } } });
            }
            foreach (var e in GameBridge.Find(model, "TurbineEngine"))
                foreach (var o in GameBridge.List(e, "heatHazeParticles"))
                    if (o is ParticleSystem p) AddSteady(p, k => (k.Start, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt), More, true);
        }

        /// <summary>An effect that simply runs from one moment to another.</summary>
        private void AddSteady(ParticleSystem p, Func<Track, (float From, float To)> when, float more = 1f, bool shimmers = false)
        {
            bool local = p.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var emission = p.emission; float rate = emission.rateOverTime.Evaluate(0, 0.5f), perMetre = emission.rateOverDistance.Evaluate(0, 0.5f);
            smokes.Add(new Smoke { System = p, Nozzle = p.transform, Plan = k =>
            {
                var (from, to) = when(k);
                return new SmokePlan { Rate = (rate + perMetre * CruiseSpeed(k)) * more, Attached = local, Shimmers = shimmers, Emit = (t, chance) => Plume.Puff.Of(t >= from && t <= to ? 1f : 0f) };
            } });
        }

        private static float CruiseSpeed(Track k) => k.At(Mathf.Lerp(k.Start, k.LastSample, 0.5f)).Vel.Length;

        private void ReadVapor(GameObject model)
        {
            foreach (var v in GameBridge.Find(model, "VaporEffect"))
                foreach (var e in GameBridge.List(v, "emitters"))
                {
                    if (!(GameBridge.Read(e, "particles") is ParticleSystem source) || source == null) continue;
                    var curve = GameBridge.Read(e, "alphaThresholdVelocity") as AnimationCurve;
                    bool local = GameBridge.Read(e, "localSpace") is bool b && b, transonic = GameBridge.Read(e, "transonic") is bool c && c, contrail = GameBridge.Read(e, "contrail") is bool d && d;
                    float solid = Mathf.Clamp01(GameBridge.Value(e, "opacity")), big = source.main.startSize.Evaluate(0, 0.5f); if (!local || solid <= 0f) solid = 1f;
                    float often = GameBridge.Value(e, "emitFrequency"), rate = local ? source.emission.rateOverTime.Evaluate(0, 0.5f) : Mathf.Min(50f, often);
                    var keys = curve != null ? curve.keys : new Keyframe[0];
                    curve = new AnimationCurve(keys);   // our own copy, which stays valid whatever happens to the original
                    float Wet(Track k, float t)
                    {
                        if (t < k.Start || t >= k.DestroyedAt) return 0f;
                        var p = k.At(t);
                        if (contrail) return p.Pos.Y > 7500f && p.Pos.Y < 12500f ? 1f : 0f;
                        float v0 = p.Vel.Length;
                        if (keys.Length == 0 || v0 < 20f) return 0f;
                        float limit;
                        if (transonic && keys.Length > 4)
                        {
                            // The game moves this peak to the speed of sound at the current height.
                            float sound = Mathf.Max(290f, 340f - p.Pos.Y * 0.004f);
                            var moved = (Keyframe[])keys.Clone(); moved[2].time = sound - 40f; moved[3].time = sound; moved[4].time = sound + 40f;
                            limit = new AnimationCurve(moved).Evaluate(v0);
                        }
                        else limit = curve.Evaluate(v0);
                        var into = Quaternion.Inverse(U.Q(p.Rot)) * U.V(p.Vel);
                        return Mathf.Abs(Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg) > limit ? 1f : 0f;
                    }
                    int copies = 0;
                    foreach (var o in GameBridge.List(e, "emitTransforms"))
                    {
                        if (!(o is Transform at)) continue;
                        // One effect feeds several places on the aircraft; each gets its own copy.
                        var own = copies++ == 0 ? source : UnityEngine.Object.Instantiate(source, source.transform.parent);
                        smokes.Add(new Smoke { System = own, Nozzle = at, Plan = k => new SmokePlan { Rate = transonic ? rate * 2f : rate, Attached = local, Carried = !local, Swept = local, Hollow = transonic, Veil = contrail ? Filming.Veil.None : transonic ? Filming.Veil.Cone : Filming.Veil.Wing,
                            // The cone is a thin skin of small puffs. With the large ones it was a ball around the whole aircraft.
                            Emit = (t, chance) => { var puff = Plume.Puff.Of((Wet(k, t) + Wet(k, t - 0.2f) + Wet(k, t - 0.4f)) / 3f * (transonic ? solid * 1.5f : solid)); if (transonic) puff.Size = big * (0.4f + 0.12f * chance); return puff; } } });
                    }
                }
        }

        /// <summary>For a track the moments at which each of its take-off rockets was fired.</summary>
        public static Func<Track, IReadOnlyList<int>, Dictionary<int, List<float>>> Boosted;
        private readonly List<int> rockets = new List<int>();
        private List<float> FiredBy(Track k, int weapon) => Boosted != null && Boosted(k, rockets).TryGetValue(weapon, out var times) ? times : new List<float>();

        /// <summary>Rockets that help a transport off the ground or bring it to a stop. They push where they hang, with flames, a light and a wall of smoke.</summary>
        private void ReadRockets()
        {
            for (int i = 0; i < weapons.Count; i++) if (weapons[i] != null && GameBridge.Find(weapons[i], "MountedJATO").Any()) rockets.Add(i);
            foreach (int i in rockets)
            {
                var m = GameBridge.Find(weapons[i], "MountedJATO").First(); int weapon = i; float wait = Mathf.Max(0f, GameBridge.Value(m, "ignitionDelay")), burns = Mathf.Max(0.5f, GameBridge.Value(m, "burnTime")); var seen = new HashSet<ParticleSystem>();
                foreach (var o in GameBridge.List(m, "particleSystems"))
                    if (o is ParticleSystem top && top != null) foreach (var p in top.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        if (!seen.Add(p)) continue; bool local = p.main.simulationSpace == ParticleSystemSimulationSpace.Local, ribbon = p.trails.enabled; float rate = ribbon ? 6f : p.emission.rateOverTime.Evaluate(0, 0.5f);
                        smokes.Add(new Smoke { System = p, Nozzle = p.transform, Plan = k => { var fired = FiredBy(k, weapon); return new SmokePlan { Rate = fired.Count == 0 ? 0f : rate, Attached = local, Carried = ribbon, Emit = (t, chance) => { foreach (float s in fired) if (t >= s + wait && t <= s + wait + burns && t < k.DestroyedAt) return Plume.Puff.Of(1f); return default; } }; } });
                    }
                foreach (var l in weapons[i].GetComponentsInChildren<Light>(true)) glows.Add(new Glow { Light = l, From = wait, To = wait + burns, Rocket = true, Weapon = weapon });
            }
        }

        private void ReadMotors(GameObject model)
        {
            foreach (var m in GameBridge.Find(model, "Missile"))
            {
                foreach (var f in GameBridge.List(m, "foldingFins")) if (GameBridge.Place(f, "fin") is Transform fin) fin.localEulerAngles = GameBridge.Vector(f, "deployAngle");
                float at = 0;
                foreach (var motor in GameBridge.List(m, "motors"))
                {
                    float from = at + Mathf.Max(0, GameBridge.Value(motor, "delayTimer")), to = from + GameBridge.Value(motor, "burnTime");
                    at = to;
                    foreach (var o in GameBridge.List(motor, "particleSystems")) if (o is ParticleSystem p) AddSteady(p, k => (k.Start + from, Mathf.Min(k.DestroyedAt, k.Start + to)));
                    foreach (var o in GameBridge.List(motor, "lights")) if (o is Light l) glows.Add(new Glow { Light = l, From = from, To = to });
                    foreach (var o in GameBridge.List(motor, "trailEmitters"))
                    {
                        if (!(GameBridge.Read(o, "trailSystem") is ParticleSystem trail) || trail == null) continue;
                        float wait = from + Mathf.Max(0, GameBridge.Value(o, "emitDelay")), until = wait + GameBridge.Value(o, "emitLifetime"), gap = Mathf.Max(1f, GameBridge.Value(o, "segmentLength")),
                            solid = GameBridge.Value(o, "opacity"), solidVary = GameBridge.Value(o, "opacityVariation"), sizeVary = GameBridge.Value(o, "scaleVariation"), big = trail.main.startSizeMultiplier;
                        smokes.Add(new Smoke { System = trail, Nozzle = GameBridge.Place(o, "emitTransform") ?? trail.transform, Plan = k => new SmokePlan
                        {
                            Rate = Mathf.Clamp(CruiseSpeed(k) / gap, 4f, 60f), Gap = gap, Carried = true,
                            Emit = (t, chance) => t < k.Start + wait || t > k.Start + until || t > k.DestroyedAt ? default : new Plume.Puff { Alpha = solid * (1f - solidVary * chance), Size = big * (1f - sizeVary * (chance * 7f % 1f)), Speed = float.NaN, Life = float.NaN }
                        } });
                    }
                }
            }
        }

        /// <summary>Knows where the turrets of a unit point, in the replay that is open.</summary>
        public static Func<Track, Aiming> Aims;

        /// <summary>The same parts on a fresh copy of the template, ready to show one recorded unit.</summary>
        /// <summary>The hangars of this model, found again in a copy of it.</summary>
        public List<Gates.Hatch> HatchesIn(Transform template, Transform copy)
        {
            var from = template.GetComponentsInChildren<Transform>(true); var to = copy.GetComponentsInChildren<Transform>(true); var map = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length && i < to.Length; i++) map[from[i]] = to[i];
            Transform M(Transform t) => t != null && map.TryGetValue(t, out var m) ? m : null;
            return Hatches.ConvertAll(h => h.For(M));
        }

        public Rig For(Transform template, Transform copy, Transform air, Track track)
        {
            var from = template.GetComponentsInChildren<Transform>(true); var to = copy.GetComponentsInChildren<Transform>(true);
            var map = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length && i < to.Length; i++) map[from[i]] = to[i];
            Transform M(Transform t) => t != null && map.TryGetValue(t, out var m) ? m : null;
            T C<T>(T c) where T : Component { var m = c != null ? M(c.transform) : null; return m != null ? m.GetComponent<T>() : null; }
            var rig = new Rig();
            foreach (var g in gears)
                rig.gears.Add(new Gear { Hinge = M(g.Hinge), Strut = M(g.Strut), Angles = g.Angles, Pos = g.Pos, Motion = g.Motion, Degrees = g.Degrees, Seconds = g.Seconds, Turn = g.Turn, Wheel = M(g.Wheel), Stop = M(g.Stop), Foot = M(g.Foot), Travel = g.Travel, Radius = g.Radius, Knees = Array.ConvertAll(g.Knees, n => { n.Top = M(n.Top); n.Bottom = M(n.Bottom); n.Elbow = M(n.Elbow); return n; }),
                    Doors = Array.ConvertAll(g.Doors, d => { d.T = M(d.T); return d; }), Links = Array.ConvertAll(g.Links, l => { l.T = M(l.T); l.Target = M(l.Target); return l; }) });
            foreach (var s in spins) { var c = s; c.T = M(s.T); if (c.T != null) rig.spins.Add(c); }
            foreach (var s in surfaces) { var c = s; c.T = M(s.T); c.Upper = M(s.Upper); c.Lower = M(s.Lower); if (c.T != null) rig.surfaces.Add(c); }
            foreach (var b in burners) { var c = b; c.Flame = C(b.Flame); c.Glow = C(b.Glow); if (c.Glow != null) c.Metal = c.Glow.material; rig.burners.Add(c); }
            foreach (var g in glows) { var c = g; c.Light = C(g.Light); if (g.Rocket) c.Fired = FiredBy(track, g.Weapon); if (c.Light != null) rig.glows.Add(c); }
            foreach (var w in wheels) { var c = w; c.T = M(w.T); if (c.T != null) rig.wheels.Add(c); }
            foreach (var s in steerings) { var c = s; c.T = M(s.T); if (c.T != null) rig.steerings.Add(c); }
            foreach (var n in nozzles) { var c = n; c.T = M(n.T); if (c.T != null) rig.nozzles.Add(c); }
            foreach (var w in swings) { var c = w; c.T = M(w.T); c.Anchor = M(w.Anchor); c.Against = Array.ConvertAll(w.Against, a => (M(a.T), a.Still)); if (c.T != null && c.Anchor != null) rig.swings.Add(c); }
            foreach (var m in movers) { var c = m; c.T = M(m.T); if (c.T != null) rig.movers.Add(c); }
            foreach (var s in slides) { var gone = Times(track, s.Weapon); if (gone.Count > 0 && M(s.T) is Transform t && t != null && t.parent != null) rig.slides.Add(new Slide { Weapon = s.Weapon, T = t, Rest = s.Rest, Way = s.Way, Slot = s.Slot, Gone = gone }); }
            if (Names != null) foreach (var p in track.Parts) if (p.Poses.Count > 0 && Names.TryGetValue(p.Name, out var own) && M(own) is Transform t && t != null) rig.parts.Add(new Seen { T = t, Of = p, Built = new PartPose { Pos = U.V(t.localPosition), Rot = new Quat(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w), Shown = Watcher.Shown(t) }, Was = Watcher.Shown(t), Look = t.GetComponent<Renderer>() });
            foreach (var d in drums) { var gone = d.Weapons.SelectMany(w => Times(track, w)).OrderBy(x => x).ToList(); if (gone.Count > 0 && M(d.T) is Transform t && t != null) rig.drums.Add(new Drum { T = t, Rest = d.Rest, Step = d.Step, Speed = d.Speed, Wait = d.Wait, Gone = gone }); }
            var drops = bays.Count > 0 && Drops != null ? Drops(track) : null;
            foreach (var b in bays)
            {
                var c = b; c.T = M(b.T); c.Anchor = M(b.Anchor); c.Struts = Array.ConvertAll(b.Struts, s => (M(s.T), M(s.To))); c.Lamps = Array.ConvertAll(b.Lamps, C); c.Slow = new Servo();
                c.Open = drops == null && b.Anchor != null ? Bays.Sure(Bays.Said(track, b.Number), Left != null ? Bays.Ramp(track, Left(track), 1f / Mathf.Max(0.05f, b.Up), b.Stays, 3.2f) : new List<(float, float)>()) : drops == null ? Bays.Said(track, b.Number) : b.Anchor != null ? Bays.Ramp(track, drops, 1f / Mathf.Max(0.05f, b.Up), b.Stays) : Bays.Fired(track, b.Uses, b.Stays);
                // One that never opened stays as it was built.
                if (c.T != null && c.Open.Count > 0 && (b.Anchor == null || c.Anchor != null)) rig.bays.Add(c);
            }
            foreach (var r in rods) { var c = r; c.T = M(r.T); c.To = M(r.To); if (c.T != null && c.To != null) rig.rods.Add(c); }
            foreach (var g in grips) { var c = g; c.T = M(g.T); if (c.T != null) rig.grips.Add(c); }
            foreach (var r in inside) if (C(r) is Renderer own && own != null) rig.inside.Add(own);
            foreach (var r in outside) if (C(r) is Renderer own && own != null) rig.outside.Add(own);
            foreach (var r in screens) if (C(r) is Renderer own && own != null) rig.screens.Add(own);
            foreach (var r in alarmed) if (C(r) is Renderer own && own != null) rig.alarmed.Add(own);
            foreach (var r in low) if (C(r) is Renderer own && own != null) rig.low.Add(own);
            foreach (var l in lids) { var c = l; c.T = M(l.T); if (c.T != null) rig.lids.Add(c); }
            foreach (var l in lasers) if (l.For(M) is Laser own) rig.lasers.Add(own);
            rig.Perch = Perch; if (rig.lids.Count > 0 && Leaves != null) rig.leaves = Leaves(track);
            if (M(eye) is Transform seat) { rig.eye = seat; rig.Eye = copy.InverseTransformPoint(seat.position); }
            if (C(belt) is Renderer band && band != null) { rig.belt = band; rig.links = band.material; rig.beltRest = rig.links.mainTextureOffset; }
            foreach (var w in towers) { var c = w; c.T = M(w.T); c.Barrel = M(w.Barrel); var m = w.Mount; c.Mount = new Aiming.Mount { Number = m.Number, Rest = m.Rest, Rolls = m.Rolls, Turn = m.Turn, Range = m.Range, Lift = m.Lift, Lowest = m.Lowest, Highest = m.Highest }; if (c.T != null) rig.towers.Add(c); }
            if (rig.towers.Count > 0 && Aims != null) rig.aiming = Aims(track);
            if (rig.wheels.Count > 0 || rig.belt != null) rig.rolling = new Rolling(track);
            foreach (var w in weapons) rig.weapons.Add(w != null && M(w.transform) is Transform t ? t.gameObject : null);
            // Only the parts that something happened to.
            foreach (var l in limbs)
                if (track.Pieces.Find(p => p.Name == l.Name) is Piece story && M(l.T) is Transform own)
                {
                    var c = l; c.T = own; c.Story = story; c.Skin = Array.ConvertAll(l.Skin, C); c.Lost = Array.ConvertAll(l.Lost, C);
                    rig.limbs.Add(c);
                }
            // Find everything first: making a plume moves its effect out of the copy.
            var ready = new List<(ParticleSystem, Transform, SmokePlan)>();
            foreach (var s in smokes) { var p = C(s.System); var n = M(s.Nozzle); if (p != null && n != null) ready.Add((p, n, s.Plan(track))); }
            foreach (var (p, n, plan) in ready)
            {
                if (plan.Rate <= 0.01f) continue;
                if (plan.Shimmers) Shimmer = p;   // the one of a real copy, because the pattern itself goes away again
                var reach = plan.Attached || plan.Carried ? rig.ReachOf(n, copy, track) : null;   // before the plume moves anything
                rig.plumes.Add(new Plume(p, n, copy, air, track, plan.Rate, plan.Attached, plan.Carried, plan.Emit, plan.Swept, plan.Gap) { Shimmers = plan.Shimmers, Hollow = plan.Hollow, Reach = reach, Veil = plan.Veil }); rig.HasVapor |= plan.Veil != Filming.Veil.None;
            }
            return rig;
        }

        /// <summary>Smoke and vapor. Called also after the unit itself is gone, because smoke hangs in the air.</summary>
        public void Drift(float t, Vector3 origin, bool on) { foreach (var p in plumes) if (on && !Filming.Hides(p.Veil)) p.Show(t, origin); else p.Hide(); }
        /// <summary>Whether the game itself draws vapor on it. Then a video may show better vapor.</summary>
        public bool HasVapor { get; private set; }
        /// <summary>How far its wings are swept back, 0 to 1. Always 0 when they cannot.</summary>
        public float SweepAt { get; private set; }
        /// <summary>Whether this is part of something that hangs on it.</summary>
        /// <summary>The flame and the glow of an afterburner are not part of the shape of an aircraft.</summary>
        public bool IsFlame(Renderer r) { foreach (var b in burners) if (r == b.Flame || r == b.Glow) return true; return false; }
        public bool IsStore(Renderer r) { foreach (var w in weapons) if (w != null && r.transform.IsChildOf(w.transform)) return true; return false; }
        /// <summary>One of the game's effects of shimmering air, to make others from.</summary>
        public static ParticleSystem Shimmer;

        public void Pose(Track track, float t, Vector3 origin)
        {
            Break(t, origin); if (swings.Count > 0) { Sweep(track, t); SweepAt = swings[0].Folds ? 1f - Unfolding.At(track, t, swings[0].Speed) : Swept(track, t); } if (bays.Count > 0) OpenBays(t); foreach (var l in lasers) l.Show(track, t, origin);
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i] != null) { bool there = !track.IsSpent(i, t); if (weapons[i].activeSelf != there) weapons[i].SetActive(there); }
            Slip(t); Move(t);
            foreach (var s in spins) s.T.localRotation = s.Rest * Quaternion.AngleAxis(Mathf.Repeat(t * s.Speed, 360f), s.Axis);
            foreach (var g in glows) { float age = t - track.Start; if (g.Rocket) { age = -1f; foreach (float s in g.Fired) if (t >= s) age = t - s; } g.Light.enabled = age >= g.From && age <= g.To; }
            foreach (var l in lids)
            {
                float open = Opened(track, t, l.Speed); if (open <= 0f && lidShown <= 0f) continue;   // as it was built
                l.T.localEulerAngles = new Vector3(l.Angle * open, 0f, 0f);
            }
            if (lids.Count > 0) lidShown = Opened(track, t, lids[0].Speed);
            Burn(track, t);
            bool down = track.GearDown(t, out float since);
            if (surfaces.Count > 0 && track.ControlsAt(t - 0.05f, out var c)) Steer(track, t, c, down, since);
            Roll(track, t, down, since); Vector(track, t, down);
            foreach (var g in gears)
            {
                // Down: doors open for a second, then the leg swings out. Up: the leg first, then the doors.
                float fold = down ? 1f - Mathf.Clamp01((since - 1f) / g.Seconds) : Mathf.Clamp01(since / g.Seconds);
                float door = down ? Mathf.Clamp01(since) : 1f - Mathf.Clamp01(since - g.Seconds);
                bool moved = Spring(g, track, t, fold);
                if (Mathf.Approximately(fold, g.ShownFold) && Mathf.Approximately(door, g.ShownDoor))
                {
                    // Only the rods that point at the wheel follow it. The leg itself stays, with the way it is steered.
                    if (moved) foreach (var l in g.Links) if (l.Target != null && l.Fold == Vector3.zero) l.T.LookAt(l.Target);
                    continue;
                }
                g.ShownFold = fold; g.ShownDoor = door;
                g.Hinge.localEulerAngles = g.Angles + new Vector3(g.Degrees * fold, 0, 0);
                g.Hinge.localPosition = g.Pos + g.Motion * fold;
                if (g.Strut != null) g.Strut.localEulerAngles = new Vector3(0, g.Turn * fold, 0);
                foreach (var d in g.Doors) d.T.localEulerAngles = Vector3.Lerp(d.Closed, d.Open, door);
                foreach (var l in g.Links)
                {
                    if (l.Target != null) l.T.LookAt(l.Target);
                    if (l.Fold != Vector3.zero) l.T.localEulerAngles = Vector3.Lerp(Vector3.zero, l.Fold, fold);
                }
            }
        }

        /// <summary>
        /// Presses the wheel up as far as the ground below it wants, as the game's suspension does. That follows from where the
        /// recorded aircraft is, so a nose that dips on its brakes sinks into its front leg and not into the runway.
        /// </summary>
        /// <returns>Whether the leg has moved, so that what is attached to it has to follow.</returns>
        private static bool Spring(Gear g, Track track, float t, float fold)
        {
            if (g.Wheel == null || g.Stop == null || g.Foot == null || g.Travel < 0.01f || fold > 0.2f) return false;
            Vector3 down = -g.Foot.up, from = g.Foot.position; float pressed = float.NaN;
            // The game measures from the foot. Starting a little higher finds the ground also when a wheel would be below it.
            float lift = Mathf.Min(0.5f, g.Travel), best = float.PositiveInfinity;
            if (down.y < -0.5f)
                foreach (var hit in Physics.RaycastAll(from - down * lift, down, lift + g.Travel, ~0, QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null || hit.rigidbody.isKinematic && hit.rigidbody.name.StartsWith("Replay ")) best = Mathf.Min(best, hit.distance - lift);
            if (!float.IsPositiveInfinity(best)) pressed = Mathf.Clamp(g.Travel - best, 0f, g.Travel);
            // On a deck that has nothing solid, standing still says enough: half way down, as a loaded leg is.
            else { var v = track.At(t).Vel; pressed = v.Length < 40f && Mathf.Abs(v.Y) < 0.4f && track.At(t - 0.7f).Vel.Length < 45f && Mathf.Abs(track.At(t - 0.7f).Vel.Y) < 0.4f ? g.Travel * 0.5f : 0f; }
            // Without ground below it the leg is not pushed in at once, and neither does it drop at once.
            bool first = g.Pressed < 0f; float was = g.Pressed; g.Pressed = first ? pressed : Mathf.Lerp(was, pressed, float.IsPositiveInfinity(best) ? 0.15f : 0.6f);
            g.Wheel.position = g.Stop.position - g.Stop.up * (g.Travel - g.Pressed - g.Radius);
            if (!first && Mathf.Abs(was - g.Pressed) < 0.0005f) return false;
            foreach (var n in g.Knees) Bend(n);
            return true;
        }

        /// <summary>Points both rods at the place where they meet: a triangle of which all three sides are known.</summary>
        private static void Bend(Knee n)
        {
            if (n.Top == null || n.Bottom == null || n.Elbow == null) return;
            Vector3 a = n.Top.position, b = n.Bottom.position, way = b - a; float apart = way.magnitude; if (apart < 0.001f) return;
            float along = Mathf.Clamp((n.Upper * n.Upper - n.Lower * n.Lower + apart * apart) / (2f * apart), -n.Upper, n.Upper), off = Mathf.Sqrt(Mathf.Max(0f, n.Upper * n.Upper - along * along));
            Vector3 up = -way / apart, side = Vector3.Cross(up, -n.Elbow.right), meet = a - up * along + side.normalized * off;
            n.Top.LookAt(meet, up); n.Bottom.LookAt(meet, up);
        }

        private void Roll(Track track, float t, bool down, float since)
        {
            if (rolling != null)
            {
                float metres = rolling.MetresAt(t);
                foreach (var w in wheels) w.T.localRotation = w.Rest * Quaternion.AngleAxis(Mathf.Repeat(metres / w.Radius * Mathf.Rad2Deg, 360f), Vector3.right);
            }
            // A track is a picture that slides around the wheels.
            if (links != null && rolling != null) links.mainTextureOffset = beltRest + new Vector2(0f, Mathf.Repeat(rolling.MetresAt(t) * -0.2f, 1f));
            if (aiming != null)
                foreach (var w in towers)
                {
                    // One that was blown off flies on its own.
                    if (limbs.Exists(l => l.T == w.T && l.Story.FliesAt(t))) continue;
                    var (side, up) = aiming.At(w.Mount, t); w.T.localEulerAngles = w.Mount.Rolls ? new Vector3(0f, 0f, side) : new Vector3(0f, side, 0f);
                    if (w.Barrel != null) w.Barrel.localEulerAngles = new Vector3(up, 0f, 0f);
                }
            foreach (var s in steerings)
            {
                // While the leg folds, the same part may be turned by that.
                bool ready = down && (since == float.PositiveInfinity || since > s.Folds + 1f);
                if (!ready && s.Shared) continue;
                float angle = 0f; for (int i = 0; ready && i < 4; i++) angle += Stick(track, t - i * 0.08f).Yaw * 0.25f;
                s.T.localEulerAngles = new Vector3(0f, Mathf.Clamp(angle * s.Lock, -Mathf.Abs(s.Lock), Mathf.Abs(s.Lock)), 0f);
            }
        }

        private void Vector(Track track, float t, bool gearDown)
        {
            if (nozzles.Count > 0)
            {
                float speed = track.At(t).Vel.Length; Controls c = Stick(track, t), before = Stick(track, t - 0.12f); bool dead = t >= track.DestroyedAt;
                foreach (var n in nozzles)
                {
                    float Turned(Controls s) => -Mathf.Clamp(s.Pitch * n.Gain.x, -1f, 1f) * n.Angle.x - Mathf.Clamp(s.Roll * n.Gain.z, -1f, 1f) * n.Angle.z;
                    float x = (Turned(c) + Turned(before)) * 0.5f, y = gearDown ? 0f : -Mathf.Clamp((c.Yaw + before.Yaw) * 0.5f, -1f, 1f) * n.Angle.y;
                    n.T.localEulerAngles = dead || n.TopSpeed > 0f && speed > n.TopSpeed ? Vector3.zero : new Vector3(Mathf.Clamp(x, -20f, 20f), y, 0f);
                }
            }
            foreach (var m in movers) { var (turn, place) = m.At(track, t); if (turn is Vector3 a) m.T.localEulerAngles = a; if (place is Vector3 p) m.T.localPosition = p; }
            foreach (var r in rods) { var way = Way(r.T, r.To); if (way.sqrMagnitude > 1e-6f && r.Way.sqrMagnitude > 1e-6f) r.T.localRotation = Quaternion.FromToRotation(r.Way, way) * r.Rest; }
            if (!seated || grips.Count == 0) return;
            var hands = Stick(track, t);
            foreach (var g in grips)
                if (g.Stick) g.T.localEulerAngles = new Vector3(hands.Pitch * g.Range, 0f, -hands.Roll * g.Range);
                else if (g.Slides) g.T.localPosition = new Vector3(0f, 0f, hands.Throttle * g.Range); else g.T.localEulerAngles = new Vector3(hands.Throttle * g.Range, 0f, 0f);
        }

        /// <summary>Damage marks, and parts that have come off. A part's own parent is always handled before it.</summary>
        private void Break(float t, Vector3 origin)
        {
            if (limbs.Count == 0) return;
            if (paint == null) paint = new MaterialPropertyBlock();
            foreach (var l in limbs)
            {
                var s = l.Story.StateAt(t);
                // The main body is put in its place by the unit's own path.
                if (!l.Main && l.T.gameObject.activeSelf == s.Gone) l.T.gameObject.SetActive(!s.Gone);
                if (s.Gone && !l.Main) continue;
                if (l.Main) { }
                else if (l.Story.FliesAt(t)) { var p = l.Story.Path.At(t); l.T.SetPositionAndRotation(U.V(p.Pos) + origin, U.Q(p.Rot)); }
                else { l.T.localPosition = l.Pos; l.T.localRotation = l.Rest; }
                foreach (var r in l.Skin) if (r != null) { r.GetPropertyBlock(paint); paint.SetFloat("_HitPoints", s.Health); r.SetPropertyBlock(paint); }
                for (int i = 0; i < l.Lost.Length; i++) if (l.Lost[i] != null) l.Lost[i].enabled = l.LostOn[i] && !s.Burst;
            }
        }

        private void Steer(Track track, float t, Controls c, bool gearDown, float since)
        {
            BrakeNow = 0f;
            if (splits == null) { splits = new Servo[surfaces.Count]; for (int i = 0; i < splits.Length; i++) splits[i] = new Servo(); }
            for (int i = 0; i < surfaces.Count; i++)
            {
                var s = surfaces[i]; float angle;
                if (s.Flap) { float way = s.Pitch > 0 ? Mathf.Clamp01(since * s.Servo / s.Pitch) : 1f; angle = -s.Pitch * (gearDown ? way : 1f - way); }
                else angle = c.Pitch * s.Pitch + c.Roll * s.Roll + c.Yaw * s.Yaw;
                if (s.Locks && swings.Count > 0 && Mathf.InverseLerp(swings[0].Lower, swings[0].Upper, Swept(track, t)) > 0f) angle = 0f;   // locked while the wings are back
                s.T.localRotation = s.Rest * Quaternion.AngleAxis(angle, Vector3.right);
                if (s.MaxSplit <= 0) continue;
                float split = splits[i].At(t, s.Servo, s.MaxSplit, x => { var h = Stick(track, x); return Mathf.Clamp((h.Throttle <= 0.005f ? s.MaxSplit : 0f) + s.YawSplit * h.Yaw * s.MaxSplit, 0f, s.MaxSplit); });
                BrakeNow = Mathf.Max(BrakeNow, split); s.Upper.localRotation = s.SplitRest * Quaternion.AngleAxis(split, Vector3.right); s.Lower.localRotation = s.SplitRest * Quaternion.AngleAxis(-split, Vector3.right);
            }
        }

        private void Burn(Track track, float t)
        {
            if (burners.Count == 0) return;
            if (paint == null) paint = new MaterialPropertyBlock();
            // The flame follows the throttle a little late, as in the game.
            float power = t >= track.DestroyedAt ? 0f : (Throttle(track, t) + Throttle(track, t - 0.15f) + Throttle(track, t - 0.3f)) / 3f;
            foreach (var b in burners)
            {
                float amount = Mathf.Clamp01((power - b.From) / Mathf.Max(1e-4f, b.To - b.From));
                // On the material itself, as the game does. A property block treats the color as an ordinary one and makes bright values far brighter.
                if (b.Metal != null) b.Metal.SetColor("_EmissionColor", Color.white * (amount * b.GlowBright));
                if (b.Flame == null) continue;
                b.Flame.enabled = amount > 0.01f;
                if (amount <= 0.01f) continue;
                b.Flame.GetPropertyBlock(paint);
                paint.SetFloat("_Brightness", b.FlameBright * amount); paint.SetFloat("_Temperature", b.Heat * amount);
                b.Flame.SetPropertyBlock(paint);
                b.Flame.transform.localScale = new Vector3(1f, 1f, 1f + Mathf.PerlinNoise(t * 15f, 0.5f) * 0.05f);
            }
        }
    }
}
