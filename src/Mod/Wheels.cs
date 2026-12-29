using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What an aircraft sounds like on the ground: tires that roll, chirp at touchdown and scrub in a turn, the legs that fold, and the rattle of
    /// everything loose in the cockpit. The rules and the sounds are the game's. Outside they are heard from close by, and in the Cockpit and Nose
    /// cameras always, because there they come through the metal.
    /// </summary>
    internal sealed class Wheels
    {
        private const float Near = 450f; private const int Most = 4;
        private sealed class Legs
        {
            /// <summary>How far the wheels hang below the middle of the aircraft.</summary>
            public float Low; public float Fold = 3f, FoldLoud, LatchLoud, Floor = -0.4f, Scrub = 1f; public AudioClip Folds, Latches; public bool Any;
        }
        private sealed class State { public bool On; public float Pace, Shake, Seen; public AudioSource Roll, Skid, Rattle, Clank; public bool Inside, Used; public float RollTo, SkidTo, ShakeTo; }

        private readonly Dictionary<string, Legs> legs = new Dictionary<string, Legs>(); private readonly Dictionary<Track, State> all = new Dictionary<Track, State>();
        private readonly Puppets puppets; private readonly Func<string, AudioSource> speaker; private readonly AudioClip road, slide, rattle, dirt, scrape;

        public Wheels(Puppets puppets, Func<string, AudioSource> speaker, Func<string, AudioClip> clip)
        {
            this.puppets = puppets; this.speaker = speaker; road = clip("wheelRollingRoad"); slide = clip("wheelSlidingRoad"); dirt = clip("wheelRollingDirt"); scrape = clip("wheelSlidingDirt"); rattle = clip("cockpit_rattles");
            Plugin.Log.LogInfo("Sounds of the wheels: rolling " + (road != null && dirt != null ? "yes" : "MISSING") + ", tires " + (slide != null && scrape != null ? "yes" : "MISSING") + ", rattling " + (rattle != null ? "yes" : "MISSING") + ".");
        }

        private Legs Of(Track k)
        {
            if (legs.TryGetValue(k.ModelKey, out var l)) return l; l = legs[k.ModelKey] = new Legs();
            if (!puppets.Models.TryGetValue(k.ModelKey, out var model) || model == null) return l; float V(object o, string n) => GameBridge.Value(o, n);
            try
            {
                foreach (var g in GameBridge.Find(model, "LandingGear"))
                {
                    var stop = GameBridge.Place(g, "castPoint") ?? GameBridge.Place(g, "bumpStop"); if (stop == null) continue; l.Any = true;
                    l.Low = Mathf.Min(l.Low, model.transform.InverseTransformPoint(stop.position).y - V(g, "suspensionTravel"));
                    if (V(g, "foldSpeed") > 0f) l.Fold = Mathf.Abs(V(g, "foldDegrees")) / V(g, "foldSpeed"); l.FoldLoud = V(g, "foldVolume"); l.LatchLoud = V(g, "latchVolume"); l.Folds = GameBridge.Clip(g, "foldSound") ?? l.Folds; l.Latches = GameBridge.Clip(g, "latchSound") ?? l.Latches;
                    l.Floor = V(g, "skidVolumeFloor"); l.Scrub = V(g, "skidPitchMult") > 0f ? V(g, "skidPitchMult") : 1f;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("The wheels of " + k.TypeLabel + " are silent: " + e.Message); }
            return l;
        }

        /// <param name="near">Aircraft with their distance, the nearest first.</param>
        /// <param name="crewed">The one that the camera is in, if any.</param>
        public void Show(List<KeyValuePair<float, Track>> near, Track crewed, float t, float dt, bool jumped, float pace, float volume, Vector3 origin)
        {
            foreach (var s in all.Values) s.Used = false; int n = 0; bool quiet = volume < 0.01f || pace <= 0f || pace > 4.1f;
            if (!quiet)
            {
                if (crewed != null && crewed.AliveAt(t)) One(crewed, true, t, dt, jumped, pace, volume, origin);
                foreach (var a in near) { if (a.Key > Near || n >= Most) break; if (a.Value == crewed || !a.Value.IsFlyer || !a.Value.AliveAt(t)) continue; n++; One(a.Value, false, t, dt, jumped, pace, volume, origin); }
            }
            foreach (var s in all.Values)
            {
                if (!s.Used) { s.RollTo = s.SkidTo = s.ShakeTo = 0f; if (quiet) { Stop(s.Roll); Stop(s.Skid); Stop(s.Rattle); Stop(s.Clank); continue; } }
                Fade(s.Roll, s.RollTo, 5f); Fade(s.Skid, s.SkidTo, 14f); Fade(s.Rattle, s.ShakeTo, 9f);
            }
        }
        public void Mute() { foreach (var s in all.Values) { s.RollTo = s.SkidTo = s.ShakeTo = 0f; Stop(s.Roll); Stop(s.Skid); Stop(s.Rattle); Stop(s.Clank); } }
        private static void Stop(AudioSource s) { if (s != null && s.isPlaying) s.Stop(); if (s != null) s.volume = 0f; }
        private static void Fade(AudioSource s, float to, float quick) { if (s == null) return; s.volume = Mathf.MoveTowards(s.volume, to, Pulse.Delta * quick); if (s.volume <= 0.001f && to <= 0f) { if (s.isPlaying) s.Stop(); } else if (!s.isPlaying && s.clip != null) { s.Play(); } }

        private void One(Track k, bool inside, float t, float dt, bool jumped, float pace, float volume, Vector3 origin)
        {
            var l = Of(k); if (!l.Any && !inside) return; if (!all.TryGetValue(k, out var s)) all[k] = s = new State { Seen = -99f }; s.Used = true;
            var p = k.At(t); var rot = U.Q(p.Rot); Vector3 at = U.V(p.Pos) + origin, vel = U.V(p.Vel); bool down = k.GearDown(t, out float since); float speed = vel.magnitude, tempo = Mathf.Clamp(pace, 0.4f, 1.6f);
            if (s.Roll == null || s.Inside != inside)
            {
                s.Inside = inside; s.Roll = s.Roll ?? speaker("Wheels"); s.Skid = s.Skid ?? speaker("Tires"); s.Clank = s.Clank ?? speaker("Gear"); s.Rattle = s.Rattle ?? speaker("Rattle"); s.Rattle.clip = rattle; s.Roll.clip = s.Roll.clip ?? road; s.Skid.clip = s.Skid.clip ?? slide;
                foreach (var a in new[] { s.Roll, s.Skid, s.Clank, s.Rattle })
                {
                    a.loop = a != s.Clank; a.volume = a == s.Clank ? 1f : 0f; a.spatialBlend = inside ? 0f : 1f; a.bypassListenerEffects = inside && !Microphone.On; a.minDistance = 16f; a.maxDistance = Near; a.spread = 25f; a.rolloffMode = AudioRolloffMode.Logarithmic;
                    // In there it all comes through the frame and a helmet: louder than from outside, but dull.
                    var dull = a.GetComponent<AudioLowPassFilter>(); if (dull == null && inside) dull = a.gameObject.AddComponent<AudioLowPassFilter>(); if (dull != null) { dull.enabled = inside; dull.cutoffFrequency = a == s.Rattle ? 2600f : 1300f; dull.lowpassResonanceQ = 1f; }
                    var louder = a.GetComponent<Boost>(); if (louder == null && inside) louder = a.gameObject.AddComponent<Boost>(); if (louder != null) louder.Gain = inside ? a == s.Rattle ? 1.3f : 1.7f : 1f;
                    a.outputAudioMixerGroup = inside ? GameBridge.MixerNamed("InterfaceMixer") ?? GameBridge.Mixer(false) : GameBridge.Mixer(false);
                }
            }
            foreach (var a in new[] { s.Roll, s.Skid, s.Clank }) a.transform.position = at + rot * new Vector3(0f, l.Low, 0f);
            bool fresh = jumped || Mathf.Abs(t - s.Seen) > 0.5f; s.Seen = t;
            // ---- do the wheels touch? ----
            bool touches = false, tarmac = true;
            if (l.Any && down && since > l.Fold + 0.5f && speed < 160f)
            {
                float lean = Vector3.Dot(rot * Vector3.up, Vector3.up), feet = at.y + l.Low * Mathf.Max(0.3f, lean); var from = new Vector3(at.x, at.y + 1f, at.z);
                if (Physics.Raycast(from, Vector3.down, out var hit, 60f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore)) { touches = feet - hit.point.y < 0.12f; tarmac = !(hit.collider is TerrainCollider); }
                // A ship in the replay is only a picture, without anything to touch: there it goes by how level the way is.
                else touches = Mathf.Abs(vel.y) < 0.5f && speed < 25f;
                if (!touches && speed < 25f && Mathf.Abs(vel.y) < 0.15f) touches = true;
            }
            var ahead = rot * Vector3.forward; float along = Vector3.Dot(vel, ahead);
            // The game turns a wheel up to speed by a hundred metres a second in every second. Until then it slides, and that is the chirp.
            if (fresh) s.Pace = touches ? along : 0f; else if (touches) s.Pace += Mathf.Clamp(along - s.Pace, -100f * dt, 100f * dt); else s.Pace = Mathf.Max(0f, s.Pace - (s.Pace * 0.1f + 1f) * dt);
            if (touches && !s.On && !fresh) s.Shake = Mathf.Max(s.Shake, Mathf.Clamp(0.35f + -p.Vel.Y * 0.18f, 0.35f, 1f)); s.On = touches;
            float slip = touches ? Mathf.Abs(along - s.Pace) : 0f, side = touches && speed > 3f ? Mathf.Min(10f, Mathf.Abs(Mathf.Atan2(Vector3.Dot(vel, rot * Vector3.right), along)) * Mathf.Rad2Deg) : 0f;
            var rolls = tarmac ? road : dirt; var slides = tarmac ? slide : scrape; if (s.Roll.clip != rolls && rolls != null) { s.Roll.Stop(); s.Roll.clip = rolls; } if (s.Skid.clip != slides && slides != null) { s.Skid.Stop(); s.Skid.clip = slides; }
            s.RollTo = touches && along > 0.4f ? Mathf.Clamp01(along * 0.03f) * (inside ? 0.75f : 0.9f) * volume : 0f; s.Roll.pitch = Mathf.Clamp((0.5f + along * 0.015f) * tempo, 0.3f, 2.5f);
            s.SkidTo = touches && speed > 1f ? Mathf.Clamp01(Mathf.Max(l.Floor + side * 0.1f, slip * 0.1f)) * (inside ? 0.75f : 1f) * volume : 0f; s.Skid.pitch = Mathf.Clamp(Mathf.Min((0.75f + side * along * 0.0004f + slip * 0.003f) * l.Scrub, 3f) * tempo, 0.3f, 3f);
            // ---- the legs ----
            if (!fresh && dt > 0f && !float.IsInfinity(since))
            {
                if (since <= dt * 1.01f && l.Folds != null) Clank(s, l.Folds, Mathf.Max(0.5f, l.FoldLoud), inside, tempo, volume);
                float locks = l.Fold + 1f; if (since >= locks && since - dt < locks) { s.Clank.Stop(); if (l.Latches != null) Clank(s, l.Latches, Mathf.Max(0.6f, l.LatchLoud), inside, tempo, volume); if (inside) s.Shake = Mathf.Max(s.Shake, 0.35f); }
            }
            // ---- what is loose in the cockpit ----
            if (!inside) { s.ShakeTo = 0f; return; }
            float jerk = 0f; for (int i = 0; i < 8; i++) { float then = t - i * 0.08f; if (then - 0.1f < k.Start) break; jerk = Mathf.Max(jerk, Mathf.Abs(k.LoadFactor(then) - k.LoadFactor(then - 0.1f)) * 10f * Mathf.Exp(-i * 0.4f)); }
            // The snapshots are too far apart to hold every joint of a runway, so those are added by the speed.
            float bumps = touches && along > 2f ? Mathf.Clamp01(along / 60f) * (0.10f + 0.16f * Mathf.PerlinNoise(t * 5.3f, k.Index)) : 0f;
            s.Shake = Mathf.Lerp(s.Shake, 0f, 1f - Mathf.Exp(-3.5f * Mathf.Max(0f, dt))); s.ShakeTo = Mathf.Clamp01(Mathf.Max(s.Shake, Mathf.Max(bumps, jerk * 0.012f - 0.04f))) * 0.85f * volume; s.Rattle.pitch = tempo;
        }

        private static void Clank(State s, AudioClip clip, float loud, bool inside, float tempo, float volume) { s.Clank.pitch = tempo; s.Clank.volume = 1f; s.Clank.PlayOneShot(clip, Mathf.Clamp01(loud * (inside ? 0.9f : 1f)) * volume); }
    }
}
