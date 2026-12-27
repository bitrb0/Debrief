using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What is always there: the wind around the camera, water at the shore, and whatever sounds the map itself has. The wind is the
    /// game's own. The game has no sound for a shore, so that is made from the water its ships push aside.
    /// </summary>
    internal sealed class Ambience
    {
        private sealed class Own { public AudioSource Out; public float Volume; public bool Through; }

        private static readonly float[] rings = { 0f, 20f, 45f, 80f, 130f, 200f };
        private readonly AudioSource wind, sea; private readonly List<Own> map = new List<Own>();
        private float gust, lap, wished, lookedAt = -99f; private Vector3 lastLook = Vector3.one * 1e9f;

        /// <param name="speaker">Makes a new source of sound that plays while the game is paused.</param>
        public Ambience(Recording rec, Puppets puppets, Func<string, AudioSource> speaker)
        {
            AudioSource Loop(string name, AudioSource like)
            {
                if (like == null || like.clip == null) return null;
                var s = speaker(name); s.clip = like.clip; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.outputAudioMixerGroup = like.outputAudioMixerGroup != null ? like.outputAudioMixerGroup : GameBridge.Mixer(false);
                return s;
            }
            wind = Loop("Wind", GameBridge.CameraManager != null ? GameBridge.Speaker(GameBridge.CameraManager, "windNoiseExternal") : null);
            var water = puppets.Models.Values.Where(m => m != null).SelectMany(m => GameBridge.Find(m, "Ship")).SelectMany(s => GameBridge.List(s, "waterSounds")).OfType<AudioSource>().FirstOrDefault(a => a != null && a.clip != null);
            sea = Loop("Shore", water);
            foreach (var a in UnityEngine.Object.FindObjectsOfType<AudioSource>())
            {
                if (!a.loop || a.clip == null || !a.enabled || a.spatialBlend < 0.5f || a.ignoreListenerPause || GameBridge.UnitAbove(a) != null) continue;
                if (a.outputAudioMixerGroup != null && a.outputAudioMixerGroup != GameBridge.Mixer(false) && a.outputAudioMixerGroup != GameBridge.Mixer(true)) continue;
                map.Add(new Own { Out = a, Volume = a.volume, Through = a.ignoreListenerPause });
            }
            Plugin.Log.LogInfo("Sounds around the camera: wind " + (wind != null ? "yes" : "no") + ", water " + (sea != null ? "yes" : "no") + ", from the map " + (map.Count == 0 ? "none" : map.Count + " (" + string.Join(", ", map.Select(m => m.Out.clip.name).Distinct().Take(12)) + ")") + ".");
        }

        public void Destroy()
        {
            // The two loops belong to whoever made them. What belongs to the map goes back to how it was.
            if (wind != null) wind.Stop(); if (sea != null) sea.Stop();
            foreach (var m in map) if (m.Out != null) { m.Out.ignoreListenerPause = m.Through; m.Out.volume = m.Volume; }
            map.Clear();
        }

        /// <param name="volume">0 while the replay is paused.</param>
        /// <param name="inside">In a cockpit, where none of this is heard.</param>
        public void Show(float t, float volume, Vector3 origin, Vector3 ear, Vector3 speed, bool inside)
        {
            float outside = inside ? 0f : volume, dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (wind != null)
            {
                // As the game does it for its own outside cameras, with a little left over for one that stands still.
                var air = GameBridge.Wind; float rush = Mathf.Clamp01((speed - air).magnitude / 340f), high = ear.y - origin.y, thin = Mathf.Exp(-Mathf.Max(0f, high) / 9000f);
                float blow = Mathf.Clamp(air.magnitude * 0.008f, 0.03f, 0.15f) * (0.6f + 0.8f * Mathf.PerlinNoise(t * 0.35f, 4.2f));
                gust = Mathf.MoveTowards(gust, Mathf.Max(rush, blow) * thin, dt * 0.8f); Set(wind, gust * outside, gust * 0.5f + 0.5f);
            }
            if (sea != null)
            {
                float real = Time.unscaledTime; if (real - lookedAt > 0.5f || (ear - origin - lastLook).sqrMagnitude > 400f && real - lookedAt > 0.1f) { lookedAt = real; lastLook = ear - origin; wished = Shore(ear - origin, origin); }
                lap = Mathf.MoveTowards(lap, wished, dt * 0.6f); Set(sea, lap * (0.75f + 0.5f * Mathf.PerlinNoise(t * 0.22f, 9.1f)) * outside, 0.8f + 0.1f * Mathf.PerlinNoise(t * 0.1f, 1.7f));
            }
            foreach (var m in map) if (m.Out != null) { bool on = outside > 0.001f; if (m.Out.ignoreListenerPause != on) { m.Out.ignoreListenerPause = on; if (on && !m.Out.isPlaying) m.Out.Play(); } m.Out.volume = m.Volume * outside; }
        }

        private static void Set(AudioSource s, float loud, float pitch)
        {
            bool on = loud > 0.002f; s.volume = Mathf.Clamp01(loud); s.pitch = pitch;
            if (on && !s.isPlaying) { s.Play(); s.time = UnityEngine.Random.value * s.clip.length * 0.9f; } else if (!on && s.isPlaying) s.Stop();
        }

        /// <summary>How loud the water is at a place on the map: loudest where land and sea meet, softer out on the open sea.</summary>
        private static float Shore(Vector3 at, Vector3 origin)
        {
            if (at.y > 150f || at.y < -1f) return 0f;
            bool Wet(Vector3 p) => CameraRig.Ground(p, origin) < 0.05f;
            bool here = Wet(at); float near = float.PositiveInfinity;
            for (int i = 0; i < 8; i++)
            {
                var way = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                for (int r = 1; r < rings.Length && rings[r] < near; r++) if (Wet(at + way * rings[r]) != here) { near = (rings[r - 1] + rings[r]) * 0.5f; break; }
            }
            float high = Mathf.Clamp01(1f - at.y / 150f), shore = float.IsPositiveInfinity(near) ? 0f : 0.45f * Mathf.Pow(1f - near / 200f, 2f);
            return Mathf.Max(shore, here ? 0.14f : 0f) * high * high;
        }
    }
}
