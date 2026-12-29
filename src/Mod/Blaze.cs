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
        private const float Settle = 4f;
        private const float Memory = 25f;   // how far back smoke that is still in the air can have started, at most

        private sealed class Part
        {
            public ParticleSystem System; public float Fade, MoreRate, LessOpacity, LessLife, Duration, Rate, LifeLow, LifeHigh; public Color Low, High;
            public bool Changes => Fade > 0 || MoreRate > 0 || LessOpacity > 0 || LessLife > 0;
        }

        private readonly GameObject shell;
        private readonly List<Part> parts = new List<Part>();
        private readonly List<ParticleSystem> every = new List<ParticleSystem>(), tops = new List<ParticleSystem>(), emitters = new List<ParticleSystem>();
        private readonly Func<float, Core.Pose> path;
        private readonly Vector3 wind; private readonly Light light; private readonly float bright, lightFor, from, until, hangs;
        private readonly Renderer[] pictures; private readonly bool chunks;
        private float shown = float.NaN; private bool stopped, seen = true;

        /// <summary>Seconds after its start when there is nothing left to see.</summary>
        public float Lasts { get; }

        /// <param name="world">An object at the map's zero point, so that the smoke moves along when the game re-centres its world.</param>
        /// <param name="gone">When the thing it burns on is taken away.</param>
        public Blaze(GameObject effect, Transform off, Transform world, Func<float, Core.Pose> path, float from, float gone, Vector3 wind)
        {
            this.path = path; this.from = from; this.wind = wind; twin = () => new Blaze(effect, off, world, path, from, gone, wind);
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
                // The debris that lies around afterwards belongs to the ground. Left as part of the wreck, the whole pile would go wherever that
                // goes, stiff as a board. The same goes for anything else that falls or stays for long.
                bool chunk = p.GetComponent<ParticleSystemRenderer>() is ParticleSystemRenderer look && look != null && look.renderMode == ParticleSystemRenderMode.Mesh;
                float lives = main.startLifetime.Evaluate(0, 1); hangs = Mathf.Max(hangs, lives); chunks |= chunk;
                if (chunk || lives > 2.5f || main.gravityModifier.Evaluate(0, 1) > 0.01f || onMap.Contains(p) || main.simulationSpace == ParticleSystemSimulationSpace.World) { main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = world; }
                every.Add(p); p.useAutoRandomSeed = false; p.randomSeed = seed++ | 1u;
                if (p.emission.enabled) emitters.Add(p);
                if (p.transform.parent == null || p.transform.parent.GetComponentInParent<ParticleSystem>(true) == null) tops.Add(p);
                longest = Mathf.Max(longest, (main.loop ? 900f : main.duration + main.startDelay.Evaluate(0, 1)) + main.startLifetime.Evaluate(0, 1));
            }
            Lasts = Mathf.Min(longest, until - from + 40f);
            hangs = Mathf.Clamp(hangs + 1f, 3f, Memory); pictures = shell.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            shell.transform.SetParent(world, false);
            shell.SetActive(false);
        }

        /// <summary>Whether this moment comes right after the one on screen. Anything else has to be worked out from the start.</summary>
        public bool Follows(float t) => t >= shown && t - shown < 1f;

        // Unity can only play smoke forwards. For playing backwards, a second copy that nobody sees runs through the seconds before this moment, and
        // what every puff did is written down. The pieces overlap by a second, in which one passes over into the next.
        private const float Piece = 6f, Overlap = 1f;
        private sealed class Stretch { public float From, To, At; public bool Begun, Done; public Bake[] Of; }
        private readonly Func<Blaze> twin; private Blaze cook; private Stretch now, earlier; private float last = float.NaN; private List<int> most;

        /// <summary>Whether the replay runs backwards here, or stands still after it did.</summary>
        public bool Backwards(float t) => now != null ? t <= last && last - t < 1f : !working && shown - t is float s && s > 0f && s < 4f;

        /// <summary>Shows the fire at a moment just before the one on screen.</summary>
        /// <param name="late">Whether the time for this frame is used up.</param>
        public void Rewind(float t, Func<bool> late)
        {
            if (now == null)
            {
                now = Before(t);
                // While one piece passes over into the next there are twice as many puffs.
                most = every.ConvertAll(p => p.main.maxParticles); foreach (var p in every) { var m = p.main; m.maxParticles *= 2; }
            }
            last = t;
            if (now.Done && t < now.From && earlier != null && earlier.Done) { now = earlier; earlier = null; }
            if (now.Done && earlier == null && now.From > from) earlier = Before(now.From + Overlap);
            var next = !now.Done ? now : earlier; if (next != null && !next.Done && (!late() || (Time.frameCount + every.Count + (int)(from * 10f)) % 6 == 0)) Work(next, late);   // with many fires each still gets its turn
            // Until the first piece is ready, the picture waits.
            if (!now.Done || t < now.From - 0.25f) { Refresh(); return; }
            float share = earlier != null && earlier.Done ? Mathf.Clamp01((now.From + Overlap - t) / Overlap) : 0f;
            var at = path(t); shell.transform.localPosition = U.V(at.Pos); shell.transform.localRotation = U.Q(at.Rot);
            for (int i = 0; i < every.Count; i++) now.Of[i].Show(t, every[i], share > 0f ? earlier.Of[i] : null, share);
            shown = t; Lamp(t);
        }

        private Stretch Before(float t) => new Stretch { To = t, From = Mathf.Max(from, t - Piece) };

        private void Work(Stretch s, Func<bool> late)
        {
            if (cook == null) { cook = twin(); foreach (var r in cook.pictures) if (r != null) r.enabled = false; if (cook.light != null) cook.light.enabled = false; }
            if (!cook.shell.activeSelf) cook.shell.SetActive(true);
            if (!s.Begun) { s.Begun = true; s.Of = new Bake[every.Count]; for (int i = 0; i < s.Of.Length; i++) s.Of[i] = new Bake(); cook.Begin(s.To, s.From); }
            do
            {
                if (cook.shown >= s.From - 1e-3f) for (int i = 0; i < s.Of.Length; i++) s.Of[i].Note(cook.shown, cook.every[i]);
                if (cook.shown >= s.To - 1e-3f) { s.Done = true; cook.shell.SetActive(false); return; }
                float step = Mathf.Min(cook.Pace(cook.shown, s.To), cook.shown < s.From - 1e-3f ? s.From - cook.shown : 0.2f); step = Mathf.Min(step, s.To - cook.shown);
                cook.Step(cook.shown + step, step, false);
            } while (!late());
        }

        /// <summary>The game moves its whole world now and then to stay near the camera. Smoke that is not played on has to be told, or it hangs where it was on the screen.</summary>
        public void Refresh() { foreach (var p in tops) p.Simulate(0f, true, false, false); }

        /// <summary>Played forwards again: the smoke in the air goes on from where it is.</summary>
        private void Turn()
        {
            if (now == null) return;
            if (now.Done && last == shown) foreach (var p in every) { var m = p.main; float age = Mathf.Max(0f, shown - from); p.time = m.loop ? age % Mathf.Max(0.1f, m.duration) : Mathf.Min(age, m.duration); }
            stopped = shown > until; foreach (var p in emitters) { var e = p.emission; e.enabled = !stopped; }
            Forget();
        }
        private void Forget() { if (most != null) { for (int i = 0; i < every.Count; i++) if (every[i] != null) { var m = every[i].main; m.maxParticles = most[i]; } most = null; } now = earlier = null; last = float.NaN; if (cook != null && cook.shell.activeSelf) cook.shell.SetActive(false); }

        public void Hide() { if (shell != null && shell.activeSelf) shell.SetActive(false); shown = float.NaN; working = false; Forget(); }
        public void Destroy() { cook?.Destroy(); if (shell != null) Object.Destroy(shell); }

        private bool working;
        private void See(bool on) { if (seen == on) return; seen = on; foreach (var r in pictures) if (r != null) r.enabled = on; }

        /// <summary>
        /// Shows the fire at a moment. When that is not the next moment, everything since the oldest smoke still in the air has to be
        /// worked out first. That stops when the time is up and goes on in the next frame; until it is done, the fire is not shown.
        /// </summary>
        /// <param name="late">Whether the time for this frame is used up.</param>
        public void Show(float t, Func<bool> late)
        {
            if (!shell.activeSelf) shell.SetActive(true);
            Turn();
            if (!Follows(t) && !(working && t >= shown && t - shown < Memory * 2f))
            {
                working = true; Begin(t, t);
            }
            if (working)
            {
                while (t - shown > 0.05f)
                {
                    float step = Pace(shown, t);
                    Step(Mathf.Min(t, shown + step), Mathf.Min(t - shown, step), false);
                    if (t - shown > 0.05f && late()) { See(false); if (light != null) light.enabled = false; return; }
                }
                working = false; See(true);
            }
            if (t > shown) Step(t, t - shown, false); else Refresh();
            Lamp(t);
        }

        /// <summary>One big step up to where the oldest smoke still in sight began, then small ones. Debris has to hit the ground on its way, so that is followed from the beginning if it is recent.</summary>
        private void Begin(float t, float sight)
        {
            stopped = false; foreach (var p in emitters) { var e = p.emission; e.enabled = true; }
            shown = chunks && t - from < Memory ? from : Mathf.Max(from, sight - hangs);
            // Unity works through every second of such a step, a quarter of a millisecond each. A fire that had burned for ten minutes held up the
            // picture for a sixth of a second whenever a camera turned to it. It is enough to put the clock to where it would be by now.
            float old = shown - from; if (old <= Settle * 2f) { Step(shown, old, true); return; }
            Step(shown, Settle, true); foreach (var p in every) { var m = p.main; p.time = m.loop ? old % Mathf.Max(0.1f, m.duration) : Mathf.Min(old, m.duration); }
        }

        private float Pace(float at, float to) => chunks && at - from < 6f ? 0.08f : path(at).Vel.Length > 15f ? to - at > 8f ? 0.25f : 0.12f : 0.5f;

        private void Lamp(float t)
        {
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
            foreach (var p in tops) p.Simulate(seconds, true, again, false); if (!again && Filming.Stirs != null) Filming.Stirred(every, seconds);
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
