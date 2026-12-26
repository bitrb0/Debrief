using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The moving parts of a look-alike: landing gear, propellers, control surfaces, engine glow, smoke and vapor. Posed from the replay time alone.</summary>
    internal sealed class Rig
    {
        private struct Door { public Transform T; public Vector3 Closed, Open; }
        private struct Link { public Transform T, Target; public Vector3 Fold; }
        private struct Spin { public Transform T; public Vector3 Axis; public Quaternion Rest; public float Speed; }
        private struct Surface { public Transform T, Upper, Lower; public Quaternion Rest, SplitRest; public float Pitch, Roll, Yaw, Servo, MaxSplit, YawSplit; public bool Flap; }
        private struct Burner { public Renderer Flame, Glow; public Material Metal; public float From, To, FlameBright, GlowBright, Heat; }
        private struct Smoke { public ParticleSystem System; public Transform Nozzle; public Func<Track, SmokePlan> Plan; }
        private struct SmokePlan { public float Rate; public bool Attached, Carried; public Func<float, float, Plume.Puff> Emit; }
        private struct Limb { public string Name; public bool Main; public Transform T; public Vector3 Pos; public Quaternion Rest; public Renderer[] Skin, Lost; public bool[] LostOn; public Piece Story; }
        private struct Glow { public Light Light; public float From, To; }
        private sealed class Gear
        {
            public Transform Hinge, Strut; public Vector3 Angles, Pos, Motion; public float Degrees, Seconds, Turn;
            public Door[] Doors; public Link[] Links; public float ShownFold = -1, ShownDoor = -1;
        }

        private readonly List<Gear> gears = new List<Gear>();
        private readonly List<Spin> spins = new List<Spin>();
        private readonly List<Surface> surfaces = new List<Surface>();
        private readonly List<Burner> burners = new List<Burner>();
        private readonly List<Smoke> smokes = new List<Smoke>();
        private readonly List<Glow> glows = new List<Glow>();
        private readonly List<Limb> limbs = new List<Limb>();
        private readonly List<Plume> plumes = new List<Plume>();
        private readonly List<GameObject> weapons = new List<GameObject>();
        private static MaterialPropertyBlock paint;
        public bool HasSmoke => plumes.Count > 0;

        /// <summary>Reads the moving parts of a fresh copy of the game's model, before its scripts are taken out.</summary>
        public static Rig Of(GameObject model, List<GameObject> weapons, bool moves)
        {
            var rig = new Rig();
            Try(rig.ReadLimbs, model);
            if (!moves) return rig;
            rig.weapons.AddRange(weapons);
            // Each group on its own: a mod aircraft built in an unusual way may lose one of them, not all.
            Try(rig.ReadGears, model); Try(rig.ReadBlades, model); Try(rig.ReadSurfaces, model); Try(rig.ReadEngines, model); Try(rig.ReadVapor, model); Try(rig.ReadMotors, model);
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
                float degrees = GameBridge.Value(g, "foldDegrees"), speed = GameBridge.Value(g, "foldSpeed");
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
                gear.Doors = doors.ToArray(); gear.Links = links.ToArray();
                gears.Add(gear);
            }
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
                float most = Mathf.Max(rate0, rate1, 1f);
                smokes.Add(new Smoke { System = haze, Nozzle = haze.transform, Plan = k => new SmokePlan { Rate = most, Attached = local, Emit = (t, chance) =>
                {
                    float power = Throttle(k, t);
                    if (t >= k.DestroyedAt || chance * most > Mathf.Lerp(rate0, rate1, power)) return default;
                    return new Plume.Puff { Alpha = Mathf.Lerp(alpha0, alpha1, power), Size = Mathf.Lerp(size0, size1, power), Speed = Mathf.Lerp(speed0, speed1, power),
                        Life = Mathf.Lerp(life0, life1, power) / (1f + k.At(t).Vel.Length * drag) };
                } } });
            }
            foreach (var e in GameBridge.Find(model, "TurbineEngine"))
                foreach (var o in GameBridge.List(e, "heatHazeParticles"))
                    if (o is ParticleSystem p) AddSteady(p, k => (k.Start, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt));
        }

        /// <summary>An effect that simply runs from one moment to another.</summary>
        private void AddSteady(ParticleSystem p, Func<Track, (float From, float To)> when)
        {
            bool local = p.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var emission = p.emission; float rate = emission.rateOverTime.Evaluate(0, 0.5f), perMetre = emission.rateOverDistance.Evaluate(0, 0.5f);
            smokes.Add(new Smoke { System = p, Nozzle = p.transform, Plan = k =>
            {
                var (from, to) = when(k);
                return new SmokePlan { Rate = rate + perMetre * CruiseSpeed(k), Attached = local, Emit = (t, chance) => Plume.Puff.Of(t >= from && t <= to ? 1f : 0f) };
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
                        smokes.Add(new Smoke { System = own, Nozzle = at, Plan = k => new SmokePlan { Rate = rate, Attached = local, Carried = !local,
                            Emit = (t, chance) => Plume.Puff.Of((Wet(k, t) + Wet(k, t - 0.2f) + Wet(k, t - 0.4f)) / 3f) } });
                    }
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
                            Rate = Mathf.Clamp(CruiseSpeed(k) / gap, 4f, 60f), Carried = true,
                            Emit = (t, chance) => t < k.Start + wait || t > k.Start + until || t > k.DestroyedAt ? default : new Plume.Puff { Alpha = solid * (1f - solidVary * chance), Size = big * (1f - sizeVary * (chance * 7f % 1f)), Speed = float.NaN, Life = float.NaN }
                        } });
                    }
                }
            }
        }

        /// <summary>The same parts on a fresh copy of the template, ready to show one recorded unit.</summary>
        public Rig For(Transform template, Transform copy, Transform air, Track track)
        {
            var from = template.GetComponentsInChildren<Transform>(true); var to = copy.GetComponentsInChildren<Transform>(true);
            var map = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length && i < to.Length; i++) map[from[i]] = to[i];
            Transform M(Transform t) => t != null && map.TryGetValue(t, out var m) ? m : null;
            T C<T>(T c) where T : Component { var m = c != null ? M(c.transform) : null; return m != null ? m.GetComponent<T>() : null; }
            var rig = new Rig();
            foreach (var g in gears)
                rig.gears.Add(new Gear { Hinge = M(g.Hinge), Strut = M(g.Strut), Angles = g.Angles, Pos = g.Pos, Motion = g.Motion, Degrees = g.Degrees, Seconds = g.Seconds, Turn = g.Turn,
                    Doors = Array.ConvertAll(g.Doors, d => { d.T = M(d.T); return d; }), Links = Array.ConvertAll(g.Links, l => { l.T = M(l.T); l.Target = M(l.Target); return l; }) });
            foreach (var s in spins) { var c = s; c.T = M(s.T); if (c.T != null) rig.spins.Add(c); }
            foreach (var s in surfaces) { var c = s; c.T = M(s.T); c.Upper = M(s.Upper); c.Lower = M(s.Lower); if (c.T != null) rig.surfaces.Add(c); }
            foreach (var b in burners) { var c = b; c.Flame = C(b.Flame); c.Glow = C(b.Glow); if (c.Glow != null) c.Metal = c.Glow.material; rig.burners.Add(c); }
            foreach (var g in glows) { var c = g; c.Light = C(g.Light); if (c.Light != null) rig.glows.Add(c); }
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
                if (plan.Rate > 0.01f) rig.plumes.Add(new Plume(p, n, copy, air, track, plan.Rate, plan.Attached, plan.Carried, plan.Emit));
            return rig;
        }

        /// <summary>Smoke and vapor. Called also after the unit itself is gone, because smoke hangs in the air.</summary>
        public void Drift(float t, Vector3 origin, bool on) { foreach (var p in plumes) if (on) p.Show(t, origin); else p.Hide(); }

        public void Pose(Track track, float t, Vector3 origin)
        {
            Break(t, origin);
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i] != null) { bool there = !track.IsSpent(i, t); if (weapons[i].activeSelf != there) weapons[i].SetActive(there); }
            foreach (var s in spins) s.T.localRotation = s.Rest * Quaternion.AngleAxis(Mathf.Repeat(t * s.Speed, 360f), s.Axis);
            foreach (var g in glows) { float age = t - track.Start; g.Light.enabled = age >= g.From && age <= g.To; }
            Burn(track, t);
            bool down = track.GearDown(t, out float since);
            if (surfaces.Count > 0 && track.ControlsAt(t - 0.05f, out var c)) Steer(c, down, since);
            foreach (var g in gears)
            {
                // Down: doors open for a second, then the leg swings out. Up: the leg first, then the doors.
                float fold = down ? 1f - Mathf.Clamp01((since - 1f) / g.Seconds) : Mathf.Clamp01(since / g.Seconds);
                float door = down ? Mathf.Clamp01(since) : 1f - Mathf.Clamp01(since - g.Seconds);
                if (Mathf.Approximately(fold, g.ShownFold) && Mathf.Approximately(door, g.ShownDoor)) continue;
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

        private void Steer(Controls c, bool gearDown, float since)
        {
            foreach (var s in surfaces)
            {
                float angle;
                if (s.Flap) { float way = s.Pitch > 0 ? Mathf.Clamp01(since * s.Servo / s.Pitch) : 1f; angle = -s.Pitch * (gearDown ? way : 1f - way); }
                else angle = c.Pitch * s.Pitch + c.Roll * s.Roll + c.Yaw * s.Yaw;
                s.T.localRotation = s.Rest * Quaternion.AngleAxis(angle, Vector3.right);
                if (s.MaxSplit <= 0) continue;
                float split = Mathf.Clamp((c.Throttle <= 0.005f ? s.MaxSplit : 0f) + s.YawSplit * c.Yaw * s.MaxSplit, 0f, s.MaxSplit);
                s.Upper.localRotation = s.SplitRest * Quaternion.AngleAxis(split, Vector3.right); s.Lower.localRotation = s.SplitRest * Quaternion.AngleAxis(-split, Vector3.right);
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
