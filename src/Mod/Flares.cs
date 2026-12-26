using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>The game's own flares, falling from where each was thrown out, with their glow, light and smoke.</summary>
    internal sealed class Flares
    {
        private const int Most = 48, Lit = 6;
        private const float Reach = 20000f;

        private sealed class One
        {
            public Core.Flare What; public GameObject Prefab, Shell; public readonly List<ParticleSystem> Glow = new List<ParticleSystem>(); public Plume Smoke; public Light Light;
            public bool Tried; public float Shown = -1f, Distance, Lasts = 30f, Bright;
        }

        private readonly List<One> all = new List<One>(), near = new List<One>();
        private readonly HashSet<One> shown = new HashSet<One>();
        private readonly Transform world, shelf; private readonly Vector3 wind = GameBridge.Wind;
        private int errors;

        public Flares(Recording rec, Puppets puppets, Transform world)
        {
            this.world = world; shelf = puppets.Shelf;
            if (rec.Flares.Count == 0) return;
            var kinds = new Dictionary<string, GameObject>(); GameObject any = null;
            foreach (var m in puppets.Models) { var g = GameBridge.FlareOf(m.Value); if (g != null) { kinds[m.Key] = g; any = any ?? g; } }
            foreach (var f in rec.Flares)
            {
                string key = f.Unit >= 0 && f.Unit < rec.Tracks.Count ? rec.Tracks[f.Unit].ModelKey : "";
                var g = kinds.TryGetValue(key, out var own) ? own : any;
                if (g != null) all.Add(new One { What = f, Prefab = g });
            }
        }

        public int Count => all.Count;
        public void Destroy() { foreach (var f in all) { if (f.Shell != null) Object.Destroy(f.Shell); f.Smoke?.Destroy(); } }

        public void Show(float t, Vector3 eye)
        {
            near.Clear();
            foreach (var f in all)
            {
                float age = t - f.What.T;
                if (age < 0f) break;
                if (age > f.Lasts) continue;
                f.Distance = (U.V(f.What.From) - eye).sqrMagnitude * U.Closer * U.Closer;
                if (f.Distance < Reach * Reach) near.Add(f);
            }
            near.Sort((a, b) => a.Distance.CompareTo(b.Distance)); if (near.Count > Most) near.RemoveRange(Most, near.Count - Most);
            foreach (var f in shown) if (!near.Contains(f)) Hide(f);
            shown.Clear(); int fresh = 0, lamps = 0;
            foreach (var f in near)
            {
                if (!f.Tried) { if (fresh++ >= 4) continue; f.Tried = true; try { Build(f); } catch (Exception e) { f.Lasts = 0f; if (errors++ < 3) Plugin.Log.LogWarning("A flare failed: " + e); } }
                if (f.Shell == null) continue;
                shown.Add(f); Draw(f, t, lamps);
                if (t < f.What.OutAt) lamps++;
            }
        }

        private static void Hide(One f) { if (f.Shell != null && f.Shell.activeSelf) f.Shell.SetActive(false); f.Smoke?.Hide(); f.Shown = -1f; }

        private void Draw(One f, float t, int lamps)
        {
            f.Smoke?.Show(t, world.position);
            float age = t - f.What.T; bool burns = t < f.What.OutAt + 1f;
            if (f.Shell.activeSelf != burns) { f.Shell.SetActive(burns); f.Shown = -1f; }
            if (!burns) return;
            var p = f.What.At(t); f.Shell.transform.localPosition = U.V(p.Pos);
            if (p.Vel.Length > 0.5f) f.Shell.transform.localRotation = Quaternion.LookRotation(U.V(p.Vel));
            float step = age - f.Shown; bool again = f.Shown < 0f || step < 0f || step > 1f;
            foreach (var g in f.Glow)
            {
                // Put out like the game does: no new sparks, and the last ones fade.
                if (t >= f.What.OutAt) { if (g.emission.enabled) { var e = g.emission; e.enabled = false; } } else if (!g.emission.enabled) { var e = g.emission; e.enabled = true; }
                if (again || step > 0f) g.Simulate(again ? Mathf.Min(age, 1.5f) : step, true, again, false);
            }
            f.Shown = age;
            if (f.Light == null) return;
            f.Light.enabled = t < f.What.OutAt && lamps < Lit; f.Light.intensity = f.Bright;
        }

        private void Build(One f)
        {
            var shell = Object.Instantiate(f.Prefab, shelf); var script = GameBridge.Find(shell, "IRFlare").First();
            var glow = GameBridge.Read(script, "flareParticles") as ParticleSystem; var smoke = GameBridge.Read(script, "smokeParticles") as ParticleSystem; f.Light = GameBridge.Read(script, "flareLight") as Light;
            float often = GameBridge.Value(script, "emitFrequency"), slow = Mathf.Max(1f, GameBridge.Value(script, "minSpeed")), burns = GameBridge.Value(script, "burnTime");
            var origin = world.position; int ground = GameBridge.GroundLayers;
            f.What.Fall(Mathf.Clamp(burns, 0.5f, 60f), GameBridge.Value(script, "drag"), U.V(wind),
                (a, b) => Physics.Linecast(U.V(a) + origin, U.V(b) + origin, out var hit, ground, QueryTriggerInteraction.Ignore) ? U.V(hit.point + hit.normal * 0.1f - origin) : (Vec3?)null, p => GameBridge.Water(U.V(p) + origin) - origin.y);
            if (f.Light != null) f.Bright = f.Light.intensity;
            Shell.Strip(shell);
            float hangs = 1f;
            if (smoke != null && often > 0f)
            {
                // The smoke is laid along the path puff by puff, so that it is the same when played backwards.
                float speed = smoke.main.startSpeed.constant * 0.01f; hangs = smoke.main.startLifetime.Evaluate(0, 1);
                f.Smoke = new Plume(smoke, smoke.transform, shell.transform, world, f.What.At, f.What.T, f.What.OutAt, (int)(f.What.T * 1000f), Mathf.Min(often, 60f), false, true, (t, chance) =>
                {
                    float fast = f.What.At(t).Vel.Length;
                    return new Plume.Puff { Alpha = chance > fast / slow ? 0f : 1f, Size = float.NaN, Life = float.NaN, Speed = speed * fast };
                });
            }
            foreach (var p in shell.GetComponentsInChildren<ParticleSystem>(true))
            {
                p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = p.main; main.playOnAwake = false; main.stopAction = ParticleSystemStopAction.None;
                if (main.simulationSpace != ParticleSystemSimulationSpace.Local) { main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = world; }
                if (glow != null && p != glow && !p.transform.IsChildOf(glow.transform)) continue;
                if (p.transform.parent == null || p.transform.parent.GetComponentInParent<ParticleSystem>(true) == null) f.Glow.Add(p);
            }
            f.Lasts = f.What.OutAt - f.What.T + Mathf.Clamp(hangs, 1f, 20f);
            shell.transform.SetParent(world, false); f.Shell = shell; shell.SetActive(false);
        }
    }
}
