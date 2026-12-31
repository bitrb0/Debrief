using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>What transport aircraft carry: in the hold until it rolls out, and then under its parachutes until it stands on the ground.</summary>
    internal sealed class Freight
    {
        private sealed class Load
        {
            public Cargo Cargo; public GameObject Aboard, System, Sky; public bool Tried; public float[] Lengths; public Vec3 Floor; public float Lift, Delay, Hold, Wide; public Quaternion Turn = Quaternion.identity;
            public readonly List<Chute> Chutes = new List<Chute>();
        }
        private sealed class Chute { public Transform Straps, Canopy, Lines; public Material Cloth; public float Radius, Slack, Rate; public AnimationCurve Tall, Wide, Creases; }

        private const float Reach = 9000f;
        private static readonly int wrinkles = Shader.PropertyToID("_wrinkleDisplacement"), wrinkled = Shader.PropertyToID("_wrinkleStrength");
        private readonly List<Load> all = new List<Load>(); private readonly Puppets puppets; private readonly Transform world; private readonly Vector3 wind = GameBridge.Wind; private int errors;
        public int Count => all.Count; public int Airborne => all.Count(l => l.Cargo.Airborne);
        /// <summary>What is shown right now, for the self-test: how much in holds, and how many parachutes.</summary>
        public (int Aboard, int Chutes) Shown { get; private set; }

        public Freight(Recording rec, Puppets puppets)
        {
            this.puppets = puppets; world = new GameObject("Debrief parachutes").transform;
            foreach (var g in Cargo.All(rec).GroupBy(c => c.Carrier))
            {
                var row = g.OrderBy(c => c.Number).ToList(); if (!puppets.Models.TryGetValue(g.Key.ModelKey, out var plane) || plane == null) continue;
                var lengths = row.Select(c => GameBridge.MeasuresOf(ModelOf(c.Unit)) is Vector3 m && m.z > 0.5f ? m.z : Mathf.Max(2f, c.Unit.Size)).ToArray(); Vector3? floor = GameBridge.HoldOf(plane, out var room); float most = lengths.Max(), hold = room.z > most ? room.z : most * 1.2f + 2f;
                foreach (var c in row) all.Add(new Load { Cargo = c, Lengths = lengths, Hold = hold, Wide = room.x > 1f ? room.x : 3f, Floor = floor is Vector3 f ? U.V(f) : new Vec3(0f, c.Left.Y - GameBridge.LiftOf(ModelOf(c.Unit)), 0f), Lift = GameBridge.LiftOf(ModelOf(c.Unit)) });
                foreach (var l in all) if (l.Cargo.Carrier == g.Key) l.Cargo.Attach(l.Floor, l.Hold);
            }
        }
        private GameObject ModelOf(Track k) => puppets.Models.TryGetValue(k.ModelKey, out var m) ? m : null;

        public void Destroy() { foreach (var l in all) foreach (var c in l.Chutes) if (c.Cloth != null) Object.Destroy(c.Cloth); if (world != null) Object.Destroy(world.gameObject); }

        public void Show(float t, Vector3 origin, Vector3 eye)
        {
            world.position = origin; int fresh = 0, aboard = 0, open = 0;
            foreach (var l in all)
            {
                var c = l.Cargo; bool near = U.Looks(U.V((t < c.T ? c.Carrier : c.Unit).At(t).Pos) + origin - eye) < Reach * Reach;
                bool inside = t < c.T && near && c.Carrier.ExistsAt(t) && !(t >= c.Carrier.DestroyedAt); Vec3 at = default; inside = inside && c.Aboard(t, l.Lengths, l.Floor, l.Hold, l.Wide, out at);
                var plane = inside ? puppets.BodyOf(c.Carrier) : null; if (plane == null) inside = false;
                if (inside && l.Aboard == null && fresh == 0) { fresh++; l.Aboard = puppets.Double(c.Unit, plane.transform); }
                if (l.Aboard != null)
                {
                    if (l.Aboard.activeSelf != inside) l.Aboard.SetActive(inside);
                    if (inside) { at.Y = Mathf.Lerp(l.Floor.Y + l.Lift, c.Left.Y, Mathf.Clamp01(1f - (at.Z - c.Left.Z) / 6f)); l.Aboard.transform.localPosition = U.V(at); l.Aboard.transform.localRotation = Quaternion.identity; aboard++; }
                }
                bool hangs = c.Airborne && near && t >= c.T && t < c.Lands + 5f && t < c.Unit.End && !(t >= c.Unit.DestroyedAt);
                if (hangs && !l.Tried && fresh == 0) { fresh++; l.Tried = true; try { Build(l); } catch (Exception e) { if (errors++ < 3) Plugin.Log.LogWarning("No parachute for " + c.Unit.Label + ": " + e); } }
                if (l.System == null) continue; bool wide = hangs && t > c.T + l.Delay;
                if (l.System.activeSelf != hangs) l.System.SetActive(hangs); if (l.Sky.activeSelf != wide) l.Sky.SetActive(wide);
                if (!hangs) continue; var p = c.Unit.At(t); var turn = U.Q(p.Rot); l.System.transform.localRotation = turn; l.System.transform.localPosition = U.V(p.Pos) - turn * (Vector3.up * l.Lift);
                for (int i = 0; i < l.Chutes.Count; i++) { if (l.Chutes[i].Lines != null && l.Chutes[i].Lines.gameObject.activeSelf != wide) l.Chutes[i].Lines.gameObject.SetActive(wide); if (wide) { Hang(l, i, t, turn); open++; } }
            }
            Shown = (aboard, open);
        }

        /// <summary>The canopies trail behind what they hold, a little late, and push each other to the side.</summary>
        private void Hang(Load l, int number, float t, Quaternion turn)
        {
            var c = l.Chutes[number]; var k = l.Cargo.Unit; float from = l.Cargo.T + l.Delay, lands = l.Cargo.Lands, down = Mathf.Max(0f, t - lands), open = 0f; const float Step = 0.05f;
            for (float s = from; s < Mathf.Min(t, lands) && open < 1f; s += Step) open += Mathf.Min(k.At(s).Vel.Length * 0.03f, c.Rate) * Step; open = Mathf.Clamp01(open) * (down > 0f ? Mathf.Exp(-0.5f * down) : 1f);
            var drag = Vector3.zero; for (int i = 0; i < 6; i++) drag -= (U.V(k.At(Mathf.Clamp(t - i * 0.12f, k.Start, Mathf.Min(lands, k.LastSample))).Vel) - wind).normalized; var way = drag.sqrMagnitude > 0.01f ? drag.normalized : Vector3.up;
            var flat = Vector3.ProjectOnPlane(wind, Vector3.up); var side = flat.sqrMagnitude > 0.1f ? flat.normalized : turn * Vector3.right; if (down > 0f) way = Vector3.Slerp(Vector3.up, side + Vector3.up * 0.03f, Mathf.Clamp01(down / 3f));
            float across = Mathf.Max(0.05f, c.Radius * c.Wide.Evaluate(open)), high = Mathf.Max(0.05f, c.Radius * c.Tall.Evaluate(open)), length = c.Slack * Mathf.Clamp01(0.25f + (t - from) * 1.2f);
            if (l.Chutes.Count > 1)
            {
                // Side by side with a little room between them, breathing slowly.
                var right = Vector3.Cross(way, turn * Vector3.forward); right = right.sqrMagnitude > 0.01f ? right.normalized : Vector3.right; float round = 360f / l.Chutes.Count * number + Mathf.Sin(t * 0.5f + number) * 6f;
                float apart = across * 1.08f / Mathf.Sin(Mathf.PI / l.Chutes.Count), lean = Mathf.Min(42f, Mathf.Asin(Mathf.Clamp01(apart / Mathf.Max(1f, length))) * Mathf.Rad2Deg) + Mathf.Sin(t * 0.8f + number * 2f) * 1.5f; way = Quaternion.AngleAxis(round, way) * Quaternion.AngleAxis(lean, right) * way;
            }
            var straps = c.Straps.position; var top = straps + way.normalized * length; var front = turn * Vector3.forward;
            c.Canopy.position = top; c.Canopy.LookAt(straps, front); c.Canopy.localScale = new Vector3(across, across, high);
            if (c.Lines != null) { c.Lines.LookAt(top, front); c.Lines.localScale = new Vector3(across, across, length); }
            if (c.Cloth != null) { c.Cloth.SetFloat(wrinkles, (t - from) * 7f + number * 3f); c.Cloth.SetFloat(wrinkled, -c.Creases.Evaluate(open) / 0.6f); }
        }

        private void Build(Load l)
        {
            var model = ModelOf(l.Cargo.Unit); if (model == null) return; var system = GameBridge.AirdropOf(model); if (system == null) return;
            var body = Object.Instantiate(system, puppets.Shelf); var drop = GameBridge.Find(body, "CargoDeploymentSystem").First(); l.Delay = Mathf.Clamp(GameBridge.Value(drop, "chuteDelay"), 0f, 5f);
            // The frame around it is as large as what it carries, as in the game. The parachutes on it are not stretched with it.
            Vector3 size = GameBridge.MeasuresOf(model) ?? Vector3.one * 4f, basis = GameBridge.Vector(drop, "baseFrameDimensions"); var frame = GameBridge.Place(drop, "liftingFrame");
            if (frame != null && basis.x > 0.01f && basis.y > 0.01f && basis.z > 0.01f) frame.localScale = new Vector3(size.x * 1.1f / basis.x, size.y * 1.1f / basis.y, size.z * 1.1f / basis.z);
            var chutes = GameBridge.List(drop, "listParachutes").OfType<Component>().ToList(); var cloths = new List<Renderer>();
            foreach (var p in chutes)
            {
                AnimationCurve Curve(string name) => GameBridge.Curve(p, name) ?? AnimationCurve.Linear(0, 0, 1, 1); var s = frame != null ? frame.localScale : Vector3.one; p.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z); p.gameObject.SetActive(true);
                l.Chutes.Add(new Chute { Straps = p.transform, Canopy = GameBridge.Place(p, "canopy"), Lines = GameBridge.Place(p, "lines"), Radius = GameBridge.Value(p, "maxRadius"), Slack = Mathf.Max(2f, GameBridge.Value(p, "lineSlackLength")), Rate = Mathf.Max(0.05f, GameBridge.Value(p, "openRate")), Tall = Curve("chuteScaleVertical"), Wide = Curve("chuteScaleHorizontal"), Creases = Curve("wrinkleStrength") });
                cloths.Add(GameBridge.Read(p, "parachuteRenderer") as Renderer);
            }
            Shell.Strip(body); Shell.Quiet(body); l.System = body; body.transform.SetParent(world, false); body.name = "Parachutes of " + l.Cargo.Unit.Label; l.Sky = new GameObject("Canopies"); l.Sky.transform.SetParent(world, false); l.Sky.SetActive(false);
            for (int i = 0; i < l.Chutes.Count; i++)
            {
                var c = l.Chutes[i]; if (c.Canopy == null) { l.Chutes.RemoveAt(i); cloths.RemoveAt(i--); continue; } c.Canopy.SetParent(l.Sky.transform, false); c.Canopy.gameObject.SetActive(true); if (cloths[i] != null) c.Cloth = cloths[i].material;
                if (c.Lines != null) { c.Lines.localPosition = Vector3.zero; c.Lines.gameObject.SetActive(false); }
            }
            body.SetActive(false);
        }
    }
}
