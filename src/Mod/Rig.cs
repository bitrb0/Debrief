using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The moving parts of a look-alike aircraft: landing gear, rotors and propellers. Posed from the replay time alone.</summary>
    internal sealed class Rig
    {
        private struct Door { public Transform T; public Vector3 Closed, Open; }
        private struct Link { public Transform T, Target; public Vector3 Fold; }
        private struct Spin { public Transform T; public Vector3 Axis; public Quaternion Rest; public float Speed; }
        private sealed class Gear
        {
            public Transform Hinge, Strut; public Vector3 Angles, Pos, Motion; public float Degrees, Seconds, Turn;
            public Door[] Doors; public Link[] Links; public float ShownFold = -1, ShownDoor = -1;
        }

        private readonly List<Gear> gears = new List<Gear>();
        private readonly List<Spin> spins = new List<Spin>();

        /// <summary>Reads the parts from the game's model and finds them again in our copy of it.</summary>
        public static Rig Of(GameObject model, Dictionary<Transform, Transform> map, Dictionary<Renderer, Renderer> renderers)
        {
            var rig = new Rig();
            Transform Mine(Transform t) => t != null && map.TryGetValue(t, out var m) ? m : null;
            Renderer Look(object r) => r is Renderer x && renderers.TryGetValue(x, out var m) ? m : null;
            void Swap(object filter, object mesh) { if (filter is MeshFilter f && f != null && mesh is Mesh n && n != null && Mine(f.transform) is Transform t && t.GetComponent<MeshFilter>() is MeshFilter own && own != null) own.sharedMesh = n; }

            foreach (var g in GameBridge.Gears(model))
            {
                var hinge = Mine(GameBridge.Place(g, "gearHinge"));
                float degrees = GameBridge.Value(g, "foldDegrees"), speed = GameBridge.Value(g, "foldSpeed");
                if (hinge == null) continue;
                var angles = GameBridge.Vector(g, "hingeBaseAngles");
                var gear = new Gear
                {
                    Hinge = hinge, Pos = hinge.localPosition, Angles = angles == Vector3.zero ? hinge.localEulerAngles : angles, Motion = GameBridge.Vector(g, "hingeFoldMotion"),
                    Degrees = degrees, Seconds = speed > 0 ? Mathf.Abs(degrees) / speed : 1f, Turn = GameBridge.Value(g, "strutRotation"),
                    Strut = Mine(GameBridge.Place(g, "strutRotationTransform") ?? GameBridge.Place(g, "unsprung"))
                };
                var doors = new List<Door>(); var links = new List<Link>();
                foreach (var d in GameBridge.List(g, "gearDoors"))
                    if (Mine(GameBridge.Place(d, "transform")) is Transform t) doors.Add(new Door { T = t, Closed = GameBridge.Vector(d, "closedAngle"), Open = GameBridge.Vector(d, "openAngle") });
                foreach (var l in GameBridge.List(g, "movingParts"))
                    if (Mine(GameBridge.Place(l, "transform")) is Transform t) links.Add(new Link { T = t, Target = Mine(GameBridge.Place(l, "target")), Fold = GameBridge.Vector(l, "foldAngles") });
                gear.Doors = doors.ToArray(); gear.Links = links.ToArray();
                rig.gears.Add(gear);
            }
            foreach (var r in GameBridge.Rotors(model))
            {
                rig.AddSpin(Mine(GameBridge.Place(r, "hubRotator")), Vector3.up, 1700f);
                foreach (var h in GameBridge.List(r, "rotorHinges")) if (Mine(GameBridge.Place(h, "hinge")) is Transform t) t.localEulerAngles = Vector3.zero;   // unfolded
            }
            // Turning blades are drawn as a blur, which the game does by swapping meshes.
            foreach (var r in GameBridge.RotorDiscs(model))
                foreach (var s in GameBridge.List(r, "segments"))
                {
                    Swap(GameBridge.Read(s, "meshFilter"), GameBridge.Read(s, "fastMesh"));
                    if (Look(GameBridge.Read(s, "meshRenderer")) is Renderer own && GameBridge.Read(s, "fastMaterial") is Material m && m != null) own.sharedMaterial = m;
                }
            foreach (var f in GameBridge.PropFans(model))
                foreach (var p in GameBridge.List(f, "props"))
                {
                    rig.AddSpin(Mine(GameBridge.Place(p, "transform")), Vector3.forward, 1700f);
                    var blades = Look(GameBridge.Read(p, "propRenderer")); var disc = Look(GameBridge.Read(p, "diskRenderer"));
                    if (blades == null || disc == null) continue;
                    blades.enabled = false; disc.enabled = true;
                    if (GameBridge.Read(p, "diskMeshes") is Mesh[] m && m.Length > 0) Swap(GameBridge.Read(p, "diskMeshFilter"), m[m.Length - 1]);
                }
            foreach (var p in GameBridge.Propellers(model))
            {
                rig.AddSpin(Mine(GameBridge.Place(p, "hubVisible")), Vector3.forward, 1700f);
                if (!(GameBridge.Read(p, "propDiscMeshes") is List<Mesh> m) || m.Count < 2) continue;
                Swap(GameBridge.Read(p, "propDisc"), m[m.Count - 1]);
                foreach (var b in GameBridge.List(p, "blades")) if (Look(GameBridge.Read(b, "renderer")) is Renderer own) own.enabled = false;
            }
            return rig.gears.Count + rig.spins.Count > 0 ? rig : null;
        }

        private void AddSpin(Transform t, Vector3 axis, float speed) { if (t != null) spins.Add(new Spin { T = t, Axis = axis, Rest = t.localRotation, Speed = speed }); }

        /// <summary>The same parts on a fresh copy of the template.</summary>
        public Rig For(Transform template, Transform copy)
        {
            var from = template.GetComponentsInChildren<Transform>(true); var to = copy.GetComponentsInChildren<Transform>(true);
            var map = new Dictionary<Transform, Transform>();
            for (int i = 0; i < from.Length && i < to.Length; i++) map[from[i]] = to[i];
            Transform M(Transform t) => t != null && map.TryGetValue(t, out var m) ? m : null;
            var rig = new Rig();
            foreach (var g in gears)
                rig.gears.Add(new Gear { Hinge = M(g.Hinge), Strut = M(g.Strut), Angles = g.Angles, Pos = g.Pos, Motion = g.Motion, Degrees = g.Degrees, Seconds = g.Seconds, Turn = g.Turn,
                    Doors = System.Array.ConvertAll(g.Doors, d => { d.T = M(d.T); return d; }), Links = System.Array.ConvertAll(g.Links, l => { l.T = M(l.T); l.Target = M(l.Target); return l; }) });
            foreach (var s in spins) { var c = s; c.T = M(s.T); rig.spins.Add(c); }
            return rig;
        }

        public void Pose(Track track, float t)
        {
            foreach (var s in spins) s.T.localRotation = s.Rest * Quaternion.AngleAxis(Mathf.Repeat(t * s.Speed, 360f), s.Axis);
            if (gears.Count == 0) return;
            bool down = track.GearDown(t, out float since);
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
    }
}
