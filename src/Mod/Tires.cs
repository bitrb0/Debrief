using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The smoke of the tires at touchdown. A wheel stands still in the air and has to be brought to a hundred metres a second within a second, and until
    /// then it slides. The puffs are the game's own; when and where they come follows from the path of the aircraft, so it works in old recordings and backwards.
    /// </summary>
    internal sealed class Tires
    {
        private const float Reach = 5000f, Hangs = 10f, Spin = 100f;
        private sealed class Landing { public Track Of; public float T; public bool Tried; public readonly List<Plume> Smoke = new List<Plume>(); }
        private readonly List<Landing> all = new List<Landing>(); private readonly Puppets puppets; private readonly Transform world; private readonly ParticleSystem pattern; private int errors;
        private readonly Dictionary<string, List<(Vector3 At, float Radius)>> wheels = new Dictionary<string, List<(Vector3, float)>>();
        private readonly Dictionary<(Track, int), float> done = new Dictionary<(Track, int), float>(); public int Count => all.Count; public int Smoked { get; private set; }

        /// <param name="ready">When each aircraft touched down, found while the recording was read, or null.</param>
        public Tires(Recording rec, Puppets puppets, Transform world, Dictionary<Track, List<float>> ready)
        {
            this.puppets = puppets; this.world = world; pattern = Resources.FindObjectsOfTypeAll<ParticleSystem>().FirstOrDefault(p => string.Equals(p.name, "tireSmoke", StringComparison.OrdinalIgnoreCase));
            if (pattern == null) { Plugin.Log.LogWarning("The game's tire smoke was not found."); return; }
            foreach (var k in rec.Tracks) if (k.IsFlyer) foreach (float t in ready != null && ready.TryGetValue(k, out var found) ? found : Touchdowns.Of(k)) all.Add(new Landing { Of = k, T = t });
        }

        /// <summary>The name of these effects. Our smoke in videos leaves them to themselves: the wake of a landing aircraft would blow them up into domes.</summary>
        public const string Trail = "Debrief tire smoke";
        /// <summary>How wide a puff is in the end, in metres. It starts at about a sixth of that.</summary>
        public static float Width(float radius, float slip) => 1f + radius * 9f + Mathf.Clamp(slip, 0f, 90f) * 0.015f;

        public void Destroy() { foreach (var l in all) foreach (var s in l.Smoke) s.Destroy(); }

        public void Show(float t, Vector3 eye)
        {
            foreach (var l in all)
            {
                bool near = t > l.T - 3f && t < l.T + 8f + Hangs && U.Looks(U.V(l.Of.At(l.T).Pos) - eye) < Reach * Reach;
                if (!near) { foreach (var s in l.Smoke) s.Hide(); continue; }
                if (!l.Tried) { l.Tried = true; try { Build(l); } catch (Exception e) { if (errors++ < 3) Plugin.Log.LogWarning("No tire smoke for " + l.Of.Label + ": " + e); } }
                foreach (var s in l.Smoke) s.Show(t, world.position);
            }
        }

        private List<(Vector3 At, float Radius)> WheelsOf(Track k)
        {
            if (wheels.TryGetValue(k.ModelKey, out var list)) return list; list = wheels[k.ModelKey] = new List<(Vector3, float)>(); if (!puppets.Models.TryGetValue(k.ModelKey, out var model) || model == null) return list;
            foreach (var g in GameBridge.Find(model, "LandingGear"))
            {
                var stop = GameBridge.Place(g, "castPoint") ?? GameBridge.Place(g, "bumpStop"); if (stop == null) continue; float radius = Mathf.Clamp(GameBridge.Value(g, "wheelRadius"), 0.1f, 1.5f);
                list.Add((model.transform.InverseTransformPoint(stop.position) - Vector3.up * GameBridge.Value(g, "suspensionTravel"), radius));
            }
            return list;
        }

        /// <summary>From when on each wheel touches the ground, and for how long it slides.</summary>
        private void Build(Landing l)
        {
            var k = l.Of; var origin = world.position; float end = Mathf.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? k.LastSample : k.DestroyedAt);
            bool Over(float t, Vector3 wheel, out RaycastHit hit) { var p = k.At(t); return Physics.Raycast(U.V(p.Pos) + U.Q(p.Rot) * wheel + origin + Vector3.up * 2f, Vector3.down, out hit, 60f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore); }
            int number = 0; foreach (var (at, radius) in WheelsOf(k))
            {
                number++; float touches = float.NaN; for (float t = l.T - 1f; t < Mathf.Min(end, l.T + 7f); t += 0.025f)
                {
                    if (!Over(t, at, out var hit) || hit.distance > 2f + radius * 0.35f) continue; if (hit.collider is TerrainCollider) break; touches = t; break;   // grass does not make a tire smoke
                }
                if (float.IsNaN(touches)) continue;
                // A wheel that was on the ground a moment ago already turns: that is a take-off over a bump, or the same landing once more.
                if (touches - 1.6f < k.Start || Over(touches - 1.5f, at, out var earlier) && earlier.distance < 2.5f + radius || done.TryGetValue((k, number), out float before) && Mathf.Abs(touches - before) < 6f) continue; done[(k, number)] = touches; float pace = k.At(touches).Vel.Length; if (pace < 24f) continue; float from = touches, slides = Mathf.Max(0.12f, (pace - 20f) / Spin), until = from + slides; int salt = (int)(from * 1000f) + k.Index * 77 + l.Smoke.Count * 7919;
                var body = new GameObject("Tire smoke of " + k.Label); body.transform.SetParent(puppets.Shelf, false); body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); var own = Object.Instantiate(pattern.gameObject, body.transform); Shell.Strip(own);
                for (int i = own.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(own.transform.GetChild(i).gameObject); own.transform.localPosition = at + Vector3.up * radius; own.transform.localRotation = Quaternion.identity; own.transform.localScale = Vector3.one;
                // Sliding, the wheel lays a short thick streak. It leaves the tire no wider than two of them, is dragged along a little, and then stays over the runway,
                // where it slowly swells and thins out.
                var smoke = own.GetComponent<ParticleSystem>(); smoke.name = Trail; var grows = smoke.sizeOverLifetime; grows.enabled = true; grows.separateAxes = false; grows.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.17f, 0f, 2.6f), new Keyframe(0.12f, 0.40f, 1.3f, 1.3f), new Keyframe(0.45f, 0.72f, 0.7f, 0.7f), new Keyframe(1f, 1f, 0.35f, 0f)));
                var fades = smoke.colorOverLifetime; fades.enabled = true; var clear = new Gradient(); clear.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.35f, 0f), new GradientAlphaKey(1f, 0.02f), new GradientAlphaKey(0.62f, 0.25f), new GradientAlphaKey(0.26f, 0.6f), new GradientAlphaKey(0f, 1f) }); fades.color = new ParticleSystem.MinMaxGradient(clear);
                Core.Pose Dragged(float t) { var p = k.At(t); p.Vel = p.Vel * 0.3f; return p; }
                l.Smoke.Add(new Plume(smoke, own.transform, body.transform, world, Dragged, from, until, salt, 170f, false, true, (t, chance) =>
                {
                    float slip = Mathf.Max(0f, pace - (t - from) * Spin); return new Plume.Puff { Alpha = Mathf.Clamp(slip * 0.011f, 0.25f, 0.85f) * (0.75f + 0.4f * chance), Size = Width(radius, slip) * (0.75f + 0.5f * chance), Speed = 1.5f + pace * 0.02f, Life = 5f + 4f * chance };
                }, Hangs)); Object.Destroy(body); Smoked++;
            }
        }
    }
}
