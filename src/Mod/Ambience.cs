using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What is always there: air that moves, waves at the shore, water out at sea, and whatever sounds the map itself has. The rush
    /// of a fast camera is the game's own. The game has no sound for calm air or a beach, so those are made here.
    /// </summary>
    internal sealed class Ambience
    {
        private sealed class Own { public AudioSource Out; public float Volume; public bool Through; }

        private static readonly float[] rings = { 0f, 20f, 45f, 80f, 130f, 200f, 300f, 450f };
        private readonly AudioSource wind, calm, surf, wash, sea; private readonly bool recorded; private readonly List<AudioClip> made = new List<AudioClip>(); private readonly List<Own> map = new List<Own>();
        private float gust, still, lap, open, wished, wishedOpen, lookedAt = -99f; private Vector3 lastLook = Vector3.one * 1e9f;

        /// <param name="speaker">Makes a new source of sound that plays while the game is paused.</param>
        public Ambience(Recording rec, Puppets puppets, Func<string, AudioSource> speaker, Func<string, AudioClip> clip)
        {
            AudioSource Loop(string name, AudioSource like)
            {
                if (like == null || like.clip == null) return null;
                var s = speaker(name); s.clip = like.clip; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.outputAudioMixerGroup = like.outputAudioMixerGroup != null ? like.outputAudioMixerGroup : GameBridge.Mixer(false);
                return s;
            }
            wind = Loop("Wind", GameBridge.CameraManager != null ? GameBridge.Speaker(GameBridge.CameraManager, "windNoiseExternal") : null);
            AudioSource Own(string name, float[] sound)
            {
                var clip = AudioClip.Create("Debrief " + name, sound.Length, 1, Rate, false); clip.SetData(sound, 0); made.Add(clip);
                var s = speaker(name); s.clip = clip; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.outputAudioMixerGroup = GameBridge.Mixer(false); s.gameObject.AddComponent<Boost>().Gain = 1.8f; return s;
            }
            // Water that was recorded sounds like water. The game has two such recordings, made for ships: slowed down, softened and swelling
            // in the rhythm of waves they are a shore. Only without them is it made from noise.
            AudioSource Water(string name, AudioClip sound, float dull)
            {
                var s = speaker(name); s.clip = sound; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.outputAudioMixerGroup = GameBridge.Mixer(false);
                s.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = dull; return s;
            }
            AudioClip roar = clip("ShipWake"), spray = clip("SeaSpray") ?? roar; recorded = roar != null;
            calm = Own("Calm air", Noise.Wind(Rate, 23f, 11));
            if (recorded) { surf = Water("Shore", roar, 1100f); wash = Water("Shore, the water running back", spray, 3800f); sea = Water("Open water", roar, 520f); }
            else { surf = Own("Shore", Noise.Surf(Rate, 31f, 5)); sea = Own("Open water", Noise.Lap(Rate, 19f, 8)); }
            // Engines and wheels of aircraft that are parked somewhere belong to those aircraft, even where the game keeps them apart from any unit.
            var machines = new HashSet<string>(puppets.Models.Values.Where(m => m != null).SelectMany(m => m.GetComponentsInChildren<AudioSource>(true)).Where(a => a.clip != null).Select(a => a.clip.name)); int left = 0;
            foreach (var a in UnityEngine.Object.FindObjectsOfType<AudioSource>())
            {
                if (!a.loop || a.clip == null || !a.enabled || a.spatialBlend < 0.5f || a.ignoreListenerPause || GameBridge.UnitAbove(a) != null) continue;
                if (a.outputAudioMixerGroup != null && a.outputAudioMixerGroup != GameBridge.Mixer(false) && a.outputAudioMixerGroup != GameBridge.Mixer(true)) continue;
                if (machines.Contains(a.clip.name) || Mechanical(a.clip.name) || a.GetComponentInParent<Rigidbody>() != null) { left++; continue; }
                map.Add(new Own { Out = a, Volume = a.volume, Through = a.ignoreListenerPause });
            }
            Plugin.Log.LogInfo("Sounds around the camera: wind " + (wind != null ? "yes" : "no") + ", left out as machines " + left + ", water " + (recorded ? "recorded" : "made") + ", from the map " + (map.Count == 0 ? "none" : map.Count + " (" + string.Join(", ", map.Select(m => m.Out.clip.name).Distinct().Take(12)) + ")") + ".");
        }

        public void Destroy()
        {
            // The loops belong to whoever made them. What belongs to the map goes back to how it was.
            foreach (var s in new[] { wind, calm, surf, wash, sea }) if (s != null) s.Stop();
            foreach (var c in made) UnityEngine.Object.Destroy(c); made.Clear();
            foreach (var m in map) if (m.Out != null) { m.Out.ignoreListenerPause = m.Through; m.Out.volume = m.Volume; }
            map.Clear();
        }

        /// <param name="volume">0 while the replay is paused.</param>
        /// <param name="inside">In a cockpit, where none of this is heard.</param>
        public void Show(float t, float volume, Vector3 origin, Vector3 ear, Vector3 speed, bool inside)
        {
            float outside = inside ? 0f : volume, dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var air = GameBridge.Wind; float high = ear.y - origin.y, thin = Mathf.Exp(-Mathf.Max(0f, high) / 9000f), rush = Mathf.Clamp01((speed - air).magnitude / 340f);
            // A camera that moves is in a stream of air, as the game does it for its own outside cameras. One that stands still only hears a breeze.
            if (wind != null) { gust = Mathf.MoveTowards(gust, Mathf.Clamp01((rush - 0.03f) * 1.03f) * thin, dt * 0.8f); Set(wind, Mathf.Sqrt(gust) * outside, gust * 0.5f + 0.5f); }
            still = Mathf.MoveTowards(still, (0.6f + Mathf.Clamp(air.magnitude * 0.03f, 0f, 0.4f)) * thin * Mathf.Clamp01(1f - rush * 3f), dt * 0.3f);
            Set(calm, still * (0.6f + 0.8f * Mathf.PerlinNoise(t * 0.12f, 4.2f)) * outside, 0.95f + 0.15f * Mathf.PerlinNoise(t * 0.08f, 2.6f));
            float real = Time.unscaledTime; if (real - lookedAt > 0.5f || (ear - origin - lastLook).sqrMagnitude > 400f && real - lookedAt > 0.1f) { lookedAt = real; lastLook = ear - origin; wished = Shore(ear - origin, origin, out wishedOpen); }
            lap = Mathf.MoveTowards(lap, wished, dt * 0.6f); open = Mathf.MoveTowards(open, wishedOpen, dt * 0.4f);
            if (recorded)
            {
                Set(surf, lap * outside * 0.42f * Noise.Swell(t, false), 0.72f); Set(wash, lap * lap * outside * 0.3f * Noise.Swell(t, true), 0.9f);
                Set(sea, open * outside * 0.16f * (0.7f + 0.6f * Mathf.PerlinNoise(t * 0.21f, 8.8f)), 0.6f);
            }
            else { Set(surf, lap * outside * 0.45f, 1f); Set(sea, open * outside * 0.45f, 1f); }
            foreach (var m in map) if (m.Out != null) { bool on = outside > 0.001f; if (m.Out.ignoreListenerPause != on) { m.Out.ignoreListenerPause = on; if (on && !m.Out.isPlaying) m.Out.Play(); } m.Out.volume = m.Volume * outside; }
        }

        private static void Set(AudioSource s, float loud, float pitch)
        {
            if (s == null) return; bool on = loud > 0.002f; s.volume = Mathf.Clamp01(loud); s.pitch = pitch;
            if (on && !s.isPlaying) { s.Play(); s.time = UnityEngine.Random.value * s.clip.length * 0.9f; } else if (!on && s.isPlaying) s.Stop();
        }

        private const int Rate = 24000;
        private static readonly string[] machine = { "jet", "turb", "engine", "wheel", "airbrake", "rotor", "prop", "exhaust", "intake", "afterburner", "fan", "hydraul", "gear", "motor", "servo", "scrape", "apu" };
        private static bool Mechanical(string clip) => machine.Any(w => clip.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>How loud the waves are at a place on the map: loudest where land and sea meet. Out at sea the water only laps.</summary>
        private static float Shore(Vector3 at, Vector3 origin, out float open)
        {
            open = 0f; if (at.y > 400f || at.y < -1f) return 0f;
            bool Wet(Vector3 p) => CameraRig.Ground(p, origin) < 0.05f;
            bool here = Wet(at); float near = float.PositiveInfinity;
            for (int i = 0; i < 8; i++)
            {
                var way = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                for (int r = 1; r < rings.Length && rings[r] < near; r++) if (Wet(at + way * rings[r]) != here) { near = (rings[r - 1] + rings[r]) * 0.5f; break; }
            }
            float high = Mathf.Clamp01(1f - at.y / 400f), shore = float.IsPositiveInfinity(near) ? 0f : Mathf.Pow(1f - near / rings[rings.Length - 1], 1.5f);
            if (here) open = 0.8f * high * high * (1f - 0.6f * Mathf.Clamp01(shore * 2f));
            return shore * high * high;
        }
    }
}
