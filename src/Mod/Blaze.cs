using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// One of the game's fires, run by Unity itself on the replay's clock. The game's script for it is gone from the copy, so the
    /// little that script does (more or thinner smoke with speed, fading out, a flickering light) is done here in the same way.
    /// </summary>
    internal sealed class Blaze
    {
        private const float Memory = 25f;   // how far back smoke that is still in the air can have started

        private sealed class Part
        {
            public ParticleSystem System; public float Fade, MoreRate, LessOpacity, LessLife, Duration, Rate, LifeLow, LifeHigh; public Color Low, High;
            public bool Changes => Fade > 0 || MoreRate > 0 || LessOpacity > 0 || LessLife > 0;
        }

        private readonly GameObject shell;
        private readonly List<Part> parts = new List<Part>();
        private readonly List<ParticleSystem> tops = new List<ParticleSystem>(), emitters = new List<ParticleSystem>();
        private readonly Func<float, Core.Pose> path;
        private readonly Vector3 wind; private readonly Light light; private readonly float bright, lightFor, from, until;
        private float shown = float.NaN; private bool stopped;

        /// <summary>Seconds after its start when there is nothing left to see.</summary>
        public float Lasts { get; }

        /// <param name="world">An object at the map's zero point, so that the smoke moves along when the game re-centres its world.</param>
        /// <param name="gone">When the thing it burns on is taken away.</param>
        public Blaze(GameObject effect, Transform off, Transform world, Func<float, Core.Pose> path, float from, float gone, Vector3 wind)
        {
            this.path = path; this.from = from; this.wind = wind;
            shell = Object.Instantiate(effect, off);
            var script = GameBridge.Find(shell, "DamageParticles").First();
            until = GameBridge.Read(script, "stopWhenParentCulled") is bool s && s ? gone : float.PositiveInfinity;
            var onMap = new HashSet<ParticleSystem>();
            foreach (var o in GameBridge.List(script, "systemBehaviours"))
            {
                if (!(GameBridge.Read(o, "system") is ParticleSystem p) || p == null) continue;
                var main = p.main; var color = main.startColor; var life = main.startLifetime; float fade = GameBridge.Value(o, "fadeDuration");
                bool two = color.mode == ParticleSystemGradientMode.TwoColors;
                parts.Add(new Part
                {
                    System = p, Fade = fade, MoreRate = GameBridge.Value(o, "increaseRateWithSpeed"), LessOpacity = GameBridge.Value(o, "reduceOpacityWithSpeed"), LessLife = GameBridge.Value(o, "reduceLifeWithSpeed"),
                    Duration = main.duration - fade, Rate = p.emission.rateOverTime.constant, LifeLow = life.constantMin, LifeHigh = life.constantMax, High = two ? color.colorMax : color.color, Low = two ? color.colorMin : color.color
                });
                if (!(GameBridge.Read(o, "globalSim") is bool g) || g) onMap.Add(p);
            }
            light = GameBridge.Read(script, "fireLight") as Light; lightFor = GameBridge.Value(script, "fireLifetime");
            if (light != null) { bright = light.intensity; if (lightFor <= 0) lightFor = float.PositiveInfinity; }
            Shell.Strip(shell);
            uint seed = (uint)(from * 1000f); float longest = 0f;
            foreach (var p in shell.GetComponentsInChildren<ParticleSystem>(true))
            {
                p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = p.main; main.playOnAwake = false; main.stopAction = ParticleSystemStopAction.None;
                if (onMap.Contains(p) || main.simulationSpace == ParticleSystemSimulationSpace.World) { main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = world; }
                p.useAutoRandomSeed = false; p.randomSeed = seed++ | 1u;
                if (p.emission.enabled) emitters.Add(p);
                if (p.transform.parent == null || p.transform.parent.GetComponentInParent<ParticleSystem>(true) == null) tops.Add(p);
                longest = Mathf.Max(longest, (main.loop ? 900f : main.duration + main.startDelay.Evaluate(0, 1)) + main.startLifetime.Evaluate(0, 1));
            }
            Lasts = Mathf.Min(longest, until - from + 40f);
            shell.transform.SetParent(world, false);
            shell.SetActive(false);
        }

        /// <summary>Whether this moment comes right after the one on screen. Anything else has to be worked out from the start.</summary>
        public bool Follows(float t) => t >= shown && t - shown < 1f;

        public void Hide() { if (shell != null && shell.activeSelf) shell.SetActive(false); shown = float.NaN; }
        public void Destroy() { if (shell != null) Object.Destroy(shell); }

        public void Show(float t)
        {
            if (!shell.activeSelf) shell.SetActive(true);
            if (!Follows(t))
            {
                stopped = false;
                foreach (var p in emitters) { var e = p.emission; e.enabled = true; }
                // One big step up to where the oldest smoke still in sight began, then small ones.
                shown = Mathf.Max(from, t - Memory);
                Step(shown, shown - from, true);
                float speed = path(t).Vel.Length, step = speed > 15f ? 0.1f : 0.5f;
                while (t - shown > step) Step(shown + step, step, false);
            }
            if (t > shown) Step(t, t - shown, false);
            if (light == null) return;
            light.enabled = t - from < lightFor;
            light.intensity = bright * Mathf.PerlinNoise(from + t * 3f, 0.5f);
        }

        private void Step(float to, float seconds, bool again)
        {
            var at = path(to); shell.transform.localPosition = U.V(at.Pos); shell.transform.localRotation = U.Q(at.Rot);
            if (!stopped && to > until) { stopped = true; foreach (var p in emitters) { var e = p.emission; e.enabled = false; } }
            float speed = (U.V(at.Vel) - wind).magnitude;
            foreach (var p in parts) if (p.Changes) Adjust(p, to - from, speed);
            foreach (var p in tops) p.Simulate(seconds, true, again, false);
            shown = to;
        }

        private static void Adjust(Part p, float age, float speed)
        {
            var main = p.System.main; var emission = p.System.emission;
            float left = p.Fade > 0 ? Mathf.Clamp01(1f - (age - p.Duration) / Mathf.Max(p.Fade, 0.5f)) : 1f;
            emission.rateOverTime = p.Rate + speed * p.MoreRate;
            float life = 1f / Mathf.Max(speed * p.LessLife, 1f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(p.LifeLow * life, p.LifeHigh * life);
            var thin = new Color(1f, 1f, 1f, left / (1f + p.LessOpacity * speed * 0.01f));
            main.startColor = new ParticleSystem.MinMaxGradient(p.Low * thin, p.High * thin);
        }
    }
}
