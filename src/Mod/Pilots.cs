using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>Pilots who left their aircraft: the seat and its rocket, the parachute, and what the pilot does meanwhile.</summary>
    internal sealed class Pilots
    {
        private sealed class One
        {
            public Track Track; public Descent Way; public GameObject Body, Chute; public Transform Straps, Canopy, Lines, Seat; public Animator Moves; public Material Cloth;
            public readonly List<Plume> Rocket = new List<Plume>(); public bool Tried, Runs; public int State = -1; public float Shown;
        }

        private const float Reach = 12000f;
        private static readonly int wrinkles = Shader.PropertyToID("_wrinkleDisplacement"), wrinkled = Shader.PropertyToID("_wrinkleStrength");
        private readonly List<One> all = new List<One>();
        private readonly HashSet<Track> ours = new HashSet<Track>();
        private readonly Transform world, shelf; private readonly GameObject model; private readonly Vector3 wind = GameBridge.Wind;
        // The shape of the parachute as it opens, from the game.
        private float radius, slack, rate; private AnimationCurve tall, wide, creases;
        private int errors;

        public Pilots(Recording rec, Puppets puppets)
        {
            shelf = puppets.Shelf; world = new GameObject("Debrief pilots").transform;
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Other || k.Samples.Count < 2 || !puppets.Models.TryGetValue(k.ModelKey, out var m) || !GameBridge.IsPilot(m)) continue;
                model = m; ours.Add(k); all.Add(new One { Track = k });
            }
            if (model == null) return;
            var chute = GameBridge.Find(model, "Parachute").FirstOrDefault(); if (chute == null) return;
            AnimationCurve Curve(string name) => GameBridge.Read(chute, name) is AnimationCurve c ? new AnimationCurve(c.keys) : AnimationCurve.Linear(0, 0, 1, 1);
            radius = GameBridge.Value(chute, "maxRadius"); slack = Mathf.Max(2f, GameBridge.Value(chute, "lineSlackLength")); rate = Mathf.Max(0.05f, GameBridge.Value(chute, "openRate"));
            tall = Curve("chuteScaleVertical"); wide = Curve("chuteScaleHorizontal"); creases = Curve("wrinkleStrength");
        }

        public bool Has(Track k) => ours.Contains(k);
        public int Count => all.Count;
        public void Destroy() { foreach (var p in all) { if (p.Cloth != null) Object.Destroy(p.Cloth); foreach (var r in p.Rocket) r.Destroy(); } if (world != null) Object.Destroy(world.gameObject); }

        public void Show(float t, Vector3 origin, Vector3 eye)
        {
            world.position = origin; int fresh = 0;
            foreach (var p in all)
            {
                var k = p.Track; bool on = k.ExistsAt(t) && (U.V(k.At(t).Pos) + origin - eye).sqrMagnitude * U.Closer * U.Closer < Reach * Reach;
                if (on && !p.Tried)
                {
                    if (fresh++ >= 1) continue;
                    p.Tried = true;
                    try { Build(p, origin); } catch (Exception e) { if (errors++ < 3) Plugin.Log.LogWarning("A pilot will not show: " + e); }
                }
                if (p.Body == null) continue;
                foreach (var r in p.Rocket) if (on) r.Show(t, origin); else r.Hide();
                if (p.Body.activeSelf != on) { p.Body.SetActive(on); p.State = -1; }
                bool open = on && p.Canopy != null && p.Way.Shows(t);
                if (p.Chute != null && p.Chute.activeSelf != open) p.Chute.SetActive(open);
                if (p.Lines != null && p.Lines.gameObject.activeSelf != open) p.Lines.gameObject.SetActive(open);
                if (!on) continue;
                var now = k.At(t); p.Body.transform.localPosition = U.V(now.Pos); p.Body.transform.localRotation = U.Q(now.Rot);
                if (p.Seat != null) { bool sits = t < p.Way.SeatGone; if (p.Seat.gameObject.activeSelf != sits) p.Seat.gameObject.SetActive(sits); }
                Act(p, t, now);
                if (open) Hang(p, t, now, origin);
            }
        }

        /// <summary>The game's own animations, moved on by hand because its clock stands still.</summary>
        private void Act(One p, float t, Core.Pose now)
        {
            if (p.Moves == null) return;
            var w = p.Way;
            // Thrown out, seat away, hanging, on the ground, dead: numbered as in the game.
            int state = t >= p.Track.DestroyedAt ? 5 : t >= w.Lands ? 4 : t >= w.Opens + 1f && t >= w.SeatGone ? 3 : t >= w.SeatGone ? 2 : 1;
            float step = t - p.Shown; p.Shown = t; float speed = now.Vel.Length;
            if (p.Runs) { p.Moves.SetLayerWeight(1, state == 4 ? Mathf.Clamp01(speed * 2f - 0.5f) : 0f); p.Moves.SetFloat("RunSpeed", speed * 0.25f); }
            if (state != p.State || step < 0f || step > 1f)
            {
                bool jumped = p.State < 0 || step < 0f || step > 1f; p.State = state;
                if (jumped) p.Moves.Rebind();
                p.Moves.SetInteger("PilotState", state);
                // After a jump there is nothing to blend from.
                if (jumped) for (int i = 0; i < 15; i++) p.Moves.Update(0.1f); else p.Moves.Update(Mathf.Max(0f, step));
            }
            else if (step > 0f) p.Moves.Update(step);
            // Its animation may not carry the pilot away from the recorded place.
            p.Body.transform.localPosition = U.V(now.Pos); p.Body.transform.localRotation = U.Q(now.Rot);
        }

        private void Hang(One p, float t, Core.Pose now, Vector3 origin)
        {
            var w = p.Way; float open = w.Open(t, rate), down = Mathf.Max(0f, t - w.Lands);
            // It trails behind through the air, a little late, which makes the pilot swing below it.
            Vector3 drag = Vector3.zero;
            for (int i = 0; i < 6; i++) { float at = Mathf.Clamp(t - i * 0.12f, p.Track.Start, w.Lands); drag -= (U.V(p.Track.At(at).Vel) - wind).normalized; }
            Vector3 way = drag.sqrMagnitude > 0.01f ? drag.normalized : Vector3.up;
            if (down > 0f) { var side = Vector3.ProjectOnPlane(wind, Vector3.up); side = side.sqrMagnitude > 0.1f ? side.normalized : Vector3.ProjectOnPlane(p.Body.transform.right, Vector3.up).normalized; way = Vector3.Slerp(Vector3.up, side + Vector3.up * 0.03f, Mathf.Clamp01(down / 3f)); }
            var straps = p.Straps.position; float length = slack * Mathf.Clamp01(0.25f + (t - w.Opens) * 1.5f);
            var top = straps + way.normalized * length; var front = p.Body.transform.forward;
            float across = Mathf.Max(0.05f, radius * wide.Evaluate(open)), high = Mathf.Max(0.05f, radius * tall.Evaluate(open));
            p.Canopy.position = top; p.Canopy.LookAt(straps, front); p.Canopy.localScale = new Vector3(across, across, high);
            if (p.Lines != null) { p.Lines.LookAt(top, front); p.Lines.localScale = new Vector3(across, across, length); }
            if (p.Cloth != null) { p.Cloth.SetFloat(wrinkles, (t - w.Opens) * 7f); p.Cloth.SetFloat(wrinkled, -creases.Evaluate(open) / 0.6f); }
        }

        private void Build(One p, Vector3 origin)
        {
            int ground = GameBridge.GroundLayers;
            p.Way = new Descent(p.Track, at => Physics.Raycast(U.V(at) + origin, Vector3.down, out var hit, 10000f, ground, QueryTriggerInteraction.Ignore) ? hit.distance : U.V(at).y + origin.y - GameBridge.Water(U.V(at) + origin));
            var body = Object.Instantiate(model, shelf);
            Renderer[] theirs = model.GetComponentsInChildren<Renderer>(true), mine = body.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < mine.Length && i < theirs.Length; i++) if (Stage.WasVisible(theirs[i])) mine[i].enabled = true;
            var chute = GameBridge.Find(body, "Parachute").FirstOrDefault(); var seat = GameBridge.Find(body, "EjectionSeat").FirstOrDefault(); var pilot = GameBridge.Find(body, "PilotDismounted").First();
            p.Moves = GameBridge.Read(pilot, "animator") as Animator; if (seat != null) p.Seat = seat.transform;
            Renderer cloth = null;
            if (chute != null) { p.Straps = chute.transform; p.Canopy = GameBridge.Place(chute, "canopy"); p.Lines = GameBridge.Place(chute, "lines"); cloth = GameBridge.Read(chute, "parachuteRenderer") as Renderer; }
            var rockets = seat != null ? GameBridge.List(seat, "ejectParticles").OfType<ParticleSystem>().ToList() : new List<ParticleSystem>(); float burns = seat != null ? GameBridge.Value(seat, "duration") : 0f;
            Shell.Strip(body, p.Moves); Shell.Quiet(body);
            body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;
            if (!p.Way.OnFoot)
                foreach (var r in rockets)
                {
                    float often = r.emission.rateOverTime.Evaluate(0, 0.5f), from = p.Track.Start; if (often < 0.5f) continue;
                    p.Rocket.Add(new Plume(r, r.transform, body.transform, world, p.Track.At, from, from + Mathf.Clamp(burns, 0.2f, 5f), p.Track.Index, often, r.main.simulationSpace == ParticleSystemSimulationSpace.Local, false, (t, chance) => Plume.Puff.Of(1f)));
                }
            body.transform.SetParent(world, false);
            if (p.Canopy != null)
            {
                // The game lets the canopy fly on its own too.
                p.Chute = new GameObject("Parachute"); p.Chute.transform.SetParent(world, false); p.Canopy.SetParent(p.Chute.transform, false); p.Canopy.gameObject.SetActive(true); p.Chute.SetActive(false);
                if (cloth != null) p.Cloth = cloth.material;
            }
            if (p.Lines != null) { p.Lines.localPosition = Vector3.zero; p.Lines.gameObject.SetActive(false); }
            if (p.Moves != null) { p.Moves.applyRootMotion = false; p.Moves.cullingMode = AnimatorCullingMode.AlwaysAnimate; p.Moves.fireEvents = false; p.Runs = p.Moves.runtimeAnimatorController != null && p.Moves.layerCount > 1; if (p.Moves.runtimeAnimatorController == null) p.Moves = null; }
            p.Body = body; body.name = "Replay " + p.Track.Label; body.SetActive(false);
        }
    }
}
