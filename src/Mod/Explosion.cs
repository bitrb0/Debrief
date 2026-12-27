using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>One of the game's own explosions, run to an exact moment instead of being set off.</summary>
    internal sealed class Explosion
    {
        private readonly GameObject shell;
        private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        private readonly List<KeyValuePair<Light, float>> lights = new List<KeyValuePair<Light, float>>();
        private float shown = -1f;

        /// <param name="world">An object at the map's zero point, so that the smoke moves along when the game re-centres its world.</param>
        public Explosion(GameObject effect, Transform off, Transform world, Vector3 at, Quaternion facing, uint seed)
        {
            shell = Object.Instantiate(effect, off);
            foreach (var l in shell.GetComponentsInChildren<Light>(true)) lights.Add(new KeyValuePair<Light, float>(l, l.intensity));
            Shell.Strip(shell);
            // Shapes that the game's scripts would grow and fade (shock waves) would stand still here.
            foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) r.enabled = false;
            foreach (var p in shell.GetComponentsInChildren<ParticleSystem>(true))
            {
                p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = p.main;
                main.playOnAwake = false; main.stopAction = ParticleSystemStopAction.None;
                if (main.simulationSpace != ParticleSystemSimulationSpace.Local) { main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = world; }
                p.useAutoRandomSeed = false; p.randomSeed = seed++ | 1u;
                if (p.transform.parent == null || p.transform.parent.GetComponentInParent<ParticleSystem>(true) == null) systems.Add(p);
            }
            shell.transform.SetParent(world, false);
            shell.transform.localPosition = at; shell.transform.localRotation = facing;
            shell.SetActive(true);
        }

        /// <summary>Whether this moment comes right after the one on screen, which takes next to no time to show.</summary>
        public bool Follows(float age) => age >= 0f && shown >= 0f && age >= shown && age - shown <= 1f;

        public void Show(float age)
        {
            bool on = age >= 0;
            if (shell.activeSelf != on) { shell.SetActive(on); if (!on) shown = -1f; }
            if (!on) return;
            float step = age - shown;
            bool again = shown < 0 || step < 0 || step > 1f;
            if (again || step > 0)
                foreach (var p in systems) p.Simulate(again ? age : step, true, again, again && age > 0.05f && age < 3f);
            shown = age;
            foreach (var l in lights)
            {
                if (l.Key == null) continue;
                float bright = Mathf.Clamp01(1f - age / 0.5f);
                l.Key.enabled = bright > 0; l.Key.intensity = l.Value * bright * bright;
            }
        }

        public void Destroy() { if (shell != null) Object.Destroy(shell); }
    }
}
