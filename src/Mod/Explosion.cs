using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>One of the game's own explosions, run to an exact moment instead of being set off.</summary>
    internal sealed class Explosion
    {
        private sealed class Lamp { public Light Light; public float Strength, Offset; public AnimationCurve Over; public Gradient Shade; public Transform On; }

        private readonly GameObject shell; private readonly Transform world;
        private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        private readonly List<Lamp> lights = new List<Lamp>();
        private readonly Mushroom cloud; private readonly Kitchen kitchen; private readonly Shock shock;
        private float shown = -1f;

        /// <summary>How long there is anything to see, in seconds.</summary>
        public float Lasts { get; } = 40f;
        /// <summary>A mushroom cloud, which takes minutes to go away.</summary>
        public bool Towers => cloud != null;

        /// <summary>How long an effect of the game stands before it is taken away, as far as it is one that Debrief has to follow for longer than an ordinary explosion.</summary>
        public static float LastsOf(GameObject effect) => GameBridge.Find(effect, "MushroomCloud").Any() ? Mathf.Clamp(GameBridge.Deletion(effect), 40f, 400f) : 40f;

        /// <param name="world">An object at the map's zero point, so that the smoke moves along when the game re-centres its world.</param>
        /// <param name="kilotons">What the weapon says about itself, for a big one.</param>
        /// <param name="wind">The wind on the map at a time after the explosion.</param>
        public Explosion(GameObject effect, Transform off, Transform world, Vector3 at, Quaternion facing, uint seed, float kilotons = 0f, Func<float, Vector3> wind = null)
        {
            this.world = world; shell = Object.Instantiate(effect, off); wind = wind ?? (_ => GameBridge.Wind);
            try
            {
                var script = GameBridge.Find(shell, "MushroomCloud").FirstOrDefault(); var wave = GameBridge.Find(shell, "Shockwave").FirstOrDefault();
                shell.transform.SetPositionAndRotation(at + world.position, script != null ? Quaternion.identity : facing);
                if (script != null) { Lasts = LastsOf(effect); cloud = new Mushroom(script, world, at, wind, (int)seed, Lasts); }
                if (wave != null) shock = new Shock(wave, world, at, kilotons);
                foreach (var a in GameBridge.Find(shell, "LightAnimation"))
                    if (GameBridge.Read(a, "animatedLight") is Light l && l != null) lights.Add(new Lamp { Light = l, Strength = GameBridge.Value(a, "lightIntensity"), Offset = GameBridge.Value(a, "verticalOffset"), Over = GameBridge.Curve(a, "intensityCurve"), Shade = GameBridge.Shades(a, "colorAnimation"), On = GameBridge.Read(a, "lightAnchor") as Transform is Transform o && o != null ? o : null });
                foreach (var l in shell.GetComponentsInChildren<Light>(true)) if (!lights.Exists(x => x.Light == l)) lights.Add(new Lamp { Light = l, Strength = l.intensity });
                var flare = cloud?.Flare; var glows = shock?.CloudLight; Shell.Strip(shell, null, c => c == flare || c == glows);
                // Shapes that the game's scripts would grow and fade would stand still here, unless something looks after them.
                foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer) && !(cloud != null && cloud.Shapes.Contains(r)) && r != shock?.Skin) r.enabled = false;
                foreach (var p in shell.GetComponentsInChildren<ParticleSystem>(true))
                {
                    Prepare(p, world, ref seed); if (cloud != null && cloud.Systems.Contains(p)) continue;
                    if (p.transform.parent == null || p.transform.parent.GetComponentInParent<ParticleSystem>(true) == null) systems.Add(p);
                }
                shell.transform.SetParent(world, true); shell.SetActive(true);
                systems.RemoveAll(p => !p.gameObject.activeInHierarchy);
                foreach (var l in lights) if (l.Strength > 10000f) { l.Light.intensity = 0f; GameBridge.Blinds(l.Light); }
                if (cloud != null) kitchen = Cook(effect, off, at, (int)seed, wind);
            }
            catch { Destroy(); throw; }
        }

        private static void Prepare(ParticleSystem p, Transform world, ref uint seed)
        {
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main; main.playOnAwake = false; main.stopAction = ParticleSystemStopAction.None;
            if (main.simulationSpace == ParticleSystemSimulationSpace.World) { main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = world; }
            p.useAutoRandomSeed = false; p.randomSeed = seed++ | 1u;
        }

        /// <summary>A second copy that nobody sees, in which the smoke of the cloud is worked out ahead of time.</summary>
        private Kitchen Cook(GameObject effect, Transform off, Vector3 at, int seed, Func<float, Vector3> wind)
        {
            var copy = Object.Instantiate(effect, off);
            try
            {
                copy.transform.SetPositionAndRotation(at + world.position, Quaternion.identity); var script = GameBridge.Find(copy, "MushroomCloud").First(); var twin = new Mushroom(script, world, at, wind, seed, Lasts);
                Shell.Strip(copy, null, c => c is ParticleSystemForceField); uint grain = (uint)seed;
                List<ParticleSystem> Of(GameObject from, Mushroom m) => from.GetComponentsInChildren<ParticleSystem>(true).Where(m.Systems.Contains).ToList(); var raw = Of(copy, twin);
                foreach (var p in raw) Prepare(p, world, ref grain);
                copy.transform.SetParent(world, true); copy.SetActive(true); return new Kitchen(copy, twin, raw, Of(shell, cloud), seed, Lasts);
            }
            catch { Object.Destroy(copy); throw; }
        }

        /// <summary>Whether this moment comes right after the one on screen, which takes next to no time to show.</summary>
        public bool Follows(float age) => age >= 0f && shown >= 0f && age >= shown && age - shown <= 1f;

        /// <summary>Works out more of the cloud before it is needed. False when there is nothing left to do.</summary>
        public bool Ahead(double milliseconds) { if (kitchen == null || kitchen.Done) return false; kitchen.Work(float.MaxValue, milliseconds); return true; }

        public void Show(float age, Vector3 eye = default)
        {
            bool on = age >= 0;
            if (shell.activeSelf != on) { shell.SetActive(on); if (!on) { shown = -1f; shock?.Show(-1f, eye); } }
            if (!on) return;
            float step = age - shown;
            bool again = shown < 0 || step < 0 || step > 1f;
            // Also when nothing moves: the game may have moved its whole world since, and the smoke has to be told.
            foreach (var p in systems) p.Simulate(again ? age : step, true, again, again && age > 0.05f && age < 3f);
            if (!again && Filming.Stirs != null) Filming.Stirred(systems, step);
            shown = age;
            if (cloud != null)
            {
                cloud.Pose(age); if (!kitchen.Done) Cooking(age); kitchen.Show(age);
            }
            foreach (var l in lights)
            {
                if (l.Light == null) continue;
                float bright = l.Over != null ? l.Over.Evaluate(age) : Mathf.Pow(Mathf.Clamp01(1f - age / 0.5f), 2f);
                l.Light.intensity = l.Strength * Mathf.Max(0f, bright); l.Light.enabled = bright > 0f; if (l.Shade != null) l.Light.color = l.Shade.Evaluate(age); if (l.On != null) l.Light.transform.position = l.On.position + Vector3.up * l.Offset;
            }
            shock?.Show(age, eye);
        }

        // All clouds in the picture share this much time in one frame. Each on its own took it before, and after a jump to a moment with seven of them a frame lasted six times as long as it should.
        private const double Shared = 9; private static int cooked = -1; private static double used;
        private void Cooking(float age)
        {
            if (cooked != Time.frameCount) { cooked = Time.frameCount; used = 0; }
            // One that is almost up to date goes on in any case, because that takes next to nothing and it would stop moving otherwise.
            double may = Pulse.Rendering ? 1e6 : Shared - used; if (may < 0.5) { if (age - kitchen.Ready > 1f || kitchen.Ready > age + 0.3f) return; may = 0.5; }
            var watch = System.Diagnostics.Stopwatch.StartNew(); kitchen.Work(age + 2f, may); used += watch.Elapsed.TotalMilliseconds;
        }

        public string Smoke() => cloud == null ? "" : Mushroom.Smoke(cloud.Systems, cloud.GroundZero + world.position);
        public object Hole(float age) => shock?.Hole(age);

        public void Destroy() { kitchen?.Destroy(); cloud?.Destroy(); shock?.Destroy(); if (shell != null) Object.Destroy(shell); }
    }
}
