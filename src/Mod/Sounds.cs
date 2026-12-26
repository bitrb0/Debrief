using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The replay's sound, made from the game's own recordings: engines, rockets, guns and explosions. The game's sound is
    /// paused meanwhile. Loudness and pitch follow from the replay time; explosions are heard when their sound arrives.
    /// </summary>
    internal sealed class Sounds
    {
        private const int Voices = 28, Units = 10;
        private const float Speed = 343f;

        /// <summary>One continuous sound of a type of unit: how loud and high it is at a moment. Facing is 1 straight behind it, 0 in front.</summary>
        private sealed class Loop { public AudioSource Like; public AudioClip Clip; public Func<Track, float, float, (float Volume, float Pitch)> Play; public bool Once; public Func<Track, float> Since; }
        private sealed class Voice { public AudioSource Out; public Track Track; public Loop Loop; public bool Used; }
        private struct Burst { public float From, To; }

        private readonly GameObject root = new GameObject("Debrief sounds");
        private readonly Dictionary<string, List<Loop>> types = new Dictionary<string, List<Loop>>();
        private readonly List<Voice> voices = new List<Voice>();
        private readonly Dictionary<Track, List<Burst>> firing = new Dictionary<Track, List<Burst>>();
        private readonly Dictionary<Track, float> range = new Dictionary<Track, float>(), ranges = new Dictionary<Track, float>();
        private readonly List<KeyValuePair<float, Track>> near = new List<KeyValuePair<float, Track>>();
        private readonly Dictionary<GameObject, List<(AudioSource, AudioClip[])>> bangs = new Dictionary<GameObject, List<(AudioSource, AudioClip[])>>();
        private readonly HashSet<(float, Vector3)> heard = new HashSet<(float, Vector3)>();
        private readonly List<AudioSource> shots = new List<AudioSource>();
        private readonly Puppets puppets; private readonly Recording rec; private readonly Effects effects;
        private readonly UnityEngine.Audio.AudioMixerGroup mixer;
        private float last = float.NaN;
        private int nextShot;

        public Sounds(Recording rec, Puppets puppets, Effects effects)
        {
            this.rec = rec; this.puppets = puppets; this.effects = effects;
            mixer = GameBridge.Mixer(false); GameBridge.ClearHearing();
            foreach (var r in rec.Tracers)
            {
                if (r.Shooter < 0 || r.Shooter >= rec.Tracks.Count) continue;
                var k = rec.Tracks[r.Shooter];
                if (!firing.TryGetValue(k, out var list)) firing[k] = list = new List<Burst>();
                // Only some rounds glow, so a short gap still belongs to the same burst.
                if (list.Count > 0 && r.Start - list[list.Count - 1].To < 0.35f) { var b = list[list.Count - 1]; b.To = r.Start; list[list.Count - 1] = b; }
                else list.Add(new Burst { From = r.Start, To = r.Start });
            }
        }

        public void Destroy() => Object.Destroy(root);

        /// <param name="pace">Seconds of replay per real second, 0 when paused, negative backwards.</param>
        public void Show(float t, float pace, Vector3 origin, Vector3 ear)
        {
            float volume = Settings.Volume.Value, dt = t - last;
            bool quiet = volume < 0.01f || pace <= 0f || pace > 4.1f, jumped = !(dt >= 0f && dt < 0.5f);
            if (jumped) heard.Clear();
            foreach (var v in voices) v.Used = false;
            if (!quiet)
            {
                near.Clear(); ranges.Clear();
                foreach (var k in rec.Tracks)
                {
                    if (!(k.IsFlyer || k.Kind == UnitKind.Missile || firing.ContainsKey(k)) || !k.ExistsAt(t) || k.Kind == UnitKind.Missile && t > k.LastSample) continue;
                    float d = Vector3.Distance(U.V(k.At(t).Pos) + origin, ear);
                    if (d < 6000f) near.Add(new KeyValuePair<float, Track>(d, k));
                }
                near.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = 0; i < near.Count && i < Units; i++) Play(near[i].Value, near[i].Key, t, dt, jumped, pace, volume, origin, ear);
                range.Clear(); foreach (var r in ranges) range[r.Key] = r.Value;
                if (!jumped) Bang(t, pace, volume, origin, ear);
            }
            else range.Clear();
            foreach (var v in voices) if (!v.Used && v.Track != null) { v.Out.Stop(); v.Track = null; v.Loop = null; }
            last = t;
        }

        private void Play(Track k, float distance, float t, float dt, bool jumped, float pace, float volume, Vector3 origin, Vector3 ear)
        {
            ranges[k] = distance;
            // Sound from something coming closer is higher. A camera cut is not movement.
            float closing = !jumped && dt > 1e-4f && range.TryGetValue(k, out float before) ? (before - distance) / dt : 0f;
            if (Mathf.Abs(closing) > 1200f) closing = 0f;
            float shift = Mathf.Clamp(Speed / Mathf.Max(60f, Speed - closing), 0.5f, 2f) * Mathf.Clamp(pace, 0.25f, 2f);
            var p = k.At(t); Vector3 at = U.V(p.Pos) + origin;
            float behind = 0.5f - 0.5f * Vector3.Dot(U.Q(p.Rot) * Vector3.forward, (ear - at).normalized);
            foreach (var l in LoopsOf(k))
            {
                var (loud, pitch) = l.Play(k, t, behind);
                if (loud < 0.004f || distance > l.Like.maxDistance) continue;
                var v = Find(k, l);
                if (v == null) return;
                v.Used = true;
                v.Out.transform.position = at;
                v.Out.volume = Mathf.Clamp01(loud * volume);
                // Unity's own Doppler needs moving time, which stands still here.
                v.Out.pitch = Mathf.Clamp(pitch * shift, 0.05f, 3f);
                if (l.Once && jumped) { float into = t - l.Since(k); if (into < l.Clip.length) { if (!v.Out.isPlaying) v.Out.Play(); v.Out.time = Mathf.Max(0, into); } else v.Out.Stop(); }
            }
        }

        private Voice Find(Track k, Loop l)
        {
            Voice free = null;
            foreach (var v in voices) { if (v.Track == k && v.Loop == l) return v; if (v.Track == null && free == null) free = v; }
            if (free == null)
            {
                if (voices.Count >= Voices) return null;
                voices.Add(free = new Voice { Out = Speaker("Voice") });
            }
            free.Track = k; free.Loop = l;
            Copy(l.Like, free.Out); free.Out.clip = l.Clip; free.Out.loop = !l.Once;
            free.Out.volume = 0; free.Out.Play();
            // Two of the same engine must not run in step.
            if (!l.Once) free.Out.time = k.Index * 0.37f % Mathf.Max(0.1f, l.Clip.length - 0.05f);
            return free;
        }

        private AudioSource Speaker(string name)
        {
            var g = new GameObject(name); g.transform.SetParent(root.transform);
            var s = g.AddComponent<AudioSource>(); s.playOnAwake = false; s.ignoreListenerPause = true; s.dopplerLevel = 0f; s.bypassListenerEffects = true;
            return s;
        }

        private void Copy(AudioSource from, AudioSource to)
        {
            to.spatialBlend = 1f; to.spread = from.spread; to.priority = from.priority; to.rolloffMode = from.rolloffMode;
            to.minDistance = Mathf.Max(from.minDistance, 5f); to.maxDistance = from.maxDistance;
            if (from.rolloffMode == AudioRolloffMode.Custom) to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, from.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            to.outputAudioMixerGroup = from.outputAudioMixerGroup != null ? from.outputAudioMixerGroup : mixer;
        }

        // ---- explosions ----

        private void Bang(float t, float pace, float volume, Vector3 origin, Vector3 ear)
        {
            foreach (var (effect, when, place) in effects.Bangs(t - 30f, t))
            {
                float distance = Vector3.Distance(place + origin, ear), late = t - when - distance / Speed;
                if (late < 0 || late > 0.5f || !heard.Add((when, place))) continue;
                foreach (var (like, clips) in BangsOf(effect))
                {
                    if (clips.Length == 0 || distance > like.maxDistance) continue;
                    if (shots.Count < 10) shots.Add(Speaker("Bang"));
                    var s = shots[nextShot++ % shots.Count];
                    Copy(like, s); s.transform.position = place + origin; s.clip = clips[Mathf.Abs((int)(when * 977f)) % clips.Length];
                    s.volume = Mathf.Clamp01(like.volume * volume); s.pitch = Mathf.Clamp(like.pitch * Mathf.Clamp(pace, 0.4f, 1.5f), 0.1f, 3f); s.Play();
                }
            }
        }

        private List<(AudioSource, AudioClip[])> BangsOf(GameObject effect)
        {
            if (bangs.TryGetValue(effect, out var list)) return list;
            bangs[effect] = list = new List<(AudioSource, AudioClip[])>();
            foreach (var a in GameBridge.Find(effect, "ExplosionAudio"))
                foreach (var s in GameBridge.List(a, "explosionSounds"))
                    if (GameBridge.Speaker(s, "source") is AudioSource like && GameBridge.Read(s, "clips") is AudioClip[] clips) list.Add((like, Array.FindAll(clips, c => c != null)));
            // Smaller effects simply start their own sound.
            if (list.Count == 0) foreach (var s in effect.GetComponentsInChildren<AudioSource>(true)) if (s.clip != null && s.playOnAwake && !s.loop) list.Add((s, new[] { s.clip }));
            return list;
        }

        // ---- what each type of unit sounds like ----

        private List<Loop> LoopsOf(Track k)
        {
            string key = k.ModelKey + "|" + k.Loadout + (firing.ContainsKey(k) ? "|fires" : "");
            if (types.TryGetValue(key, out var list)) return list;
            types[key] = list = new List<Loop>();
            if (!puppets.Models.TryGetValue(k.ModelKey, out var model) || model == null) return list;
            try { if (k.Kind == UnitKind.Missile) Rockets(model, list); else if (k.IsFlyer) Engines(model, list); } catch (Exception e) { Plugin.Log.LogWarning("Some sounds of " + k.TypeLabel + " are missing: " + e.Message); }
            try { if (k.Kind != UnitKind.Missile && firing.ContainsKey(k)) Guns(model, k.Loadout, list); } catch (Exception e) { Plugin.Log.LogWarning("Gun sound of " + k.TypeLabel + " is missing: " + e.Message); }
            return list;
        }

        private static void Add(List<Loop> list, AudioSource like, AudioClip clip, Func<Track, float, float, (float, float)> play)
        {
            clip = clip != null ? clip : like != null ? like.clip : null;
            if (like != null && clip != null) list.Add(new Loop { Like = like, Clip = clip, Play = play });
        }

        // Engines answer a little late, as in the game.
        private static float Power(Track k, float t)
        {
            if (t >= k.DestroyedAt) return 0f;
            float sum = 0; for (int i = 0; i < 4; i++) sum += k.ControlsAt(t - i * 0.3f, out var c) ? c.Throttle : 0.75f;
            return Mathf.Clamp01(sum / 4f);
        }

        private static void Engines(GameObject model, List<Loop> list)
        {
            float V(object o, string n) => GameBridge.Value(o, n);
            foreach (var type in new[] { "Turbojet", "Turbofan" })
                foreach (var e in GameBridge.Find(model, type))
                {
                    float low = V(e, "turbineAudioBasePitch"), wide = V(e, "turbineAudioPitchRange"), loud = V(e, "turbineAudioVolume");
                    (float, float) Whine(Track k, float t, float much)
                    {
                        float rpm = 0.35f + 0.65f * Power(k, t);
                        return t >= k.DestroyedAt ? (0f, 1f) : (Mathf.Max(0.12f, (1f - Mathf.Pow(1f - rpm, 4f) - rpm * 0.95f) * 2.05f) * loud * much, low + (rpm - 0.3f) / 0.7f * wide);
                    }
                    Add(list, GameBridge.Speaker(e, "turbineSpoolAudio"), GameBridge.Clip(e, "exteriorSpoolSound"), (k, t, behind) => Whine(k, t, 1f));
                    Add(list, GameBridge.Speaker(e, "turbineIntakeAudio"), null, (k, t, behind) => Whine(k, t, 1f - behind));
                }
            foreach (var n in GameBridge.Find(model, "JetNozzle"))
                foreach (var a in GameBridge.List(n, "afterburners"))
                {
                    float from = V(a, "throttleStart"), to = V(a, "throttleEnd"), loud = V(a, "afterburnerVolume");
                    float Roar(Track k, float t, float behind) => Mathf.Clamp01((Power(k, t) - from) / Mathf.Max(1e-4f, to - from)) * loud * Mathf.Lerp(0.5f, 1f, behind);
                    Add(list, GameBridge.Speaker(a, "source"), GameBridge.Clip(a, "exteriorSound"), (k, t, behind) => (Roar(k, t, behind), 1f));
                    Add(list, GameBridge.Speaker(a, "distantSource"), null, (k, t, behind) => (Roar(k, t, behind), 1f));
                }
            foreach (var e in GameBridge.Find(model, "TurbineEngine"))
            {
                float loud = V(e, "volume");
                Add(list, e.GetComponent<AudioSource>(), null, (k, t, behind) => (t >= k.DestroyedAt ? 0f : (0.25f + 0.75f * Power(k, t)) * loud, 1f));
            }
            foreach (var e in GameBridge.Find(model, "DuctedFan"))
            {
                float calm = V(e, "unthrottledVolume"), full = V(e, "throttledVolume"), pitch = V(e, "pitch");
                Add(list, GameBridge.Speaker(e, "fanSource"), GameBridge.Clip(e, "exteriorSound"), (k, t, behind) => (t >= k.DestroyedAt ? 0f : calm + Power(k, t) * full, pitch));
            }
            foreach (var e in GameBridge.Find(model, "PropFan"))
            {
                float loud = V(e, "volumeBase") + V(e, "rpmVolumePortion"), pitch = V(e, "pitchMultiplier") * V(e, "rpmPitchPortion");
                Add(list, GameBridge.Speaker(e, "source"), GameBridge.Clip(e, "exteriorSound"), (k, t, behind) => (t >= k.DestroyedAt ? 0f : loud, pitch));
            }
            foreach (var e in GameBridge.Find(model, "ConstantSpeedProp"))
            {
                float loud = V(e, "volumeBase") + V(e, "rpmModifyVolume"), pitch = V(e, "pitchBase") + V(e, "rpmModifyPitch");
                Add(list, GameBridge.Speaker(e, "propAudio"), GameBridge.Clip(e, "exteriorSound"), (k, t, behind) => (t >= k.DestroyedAt ? 0f : loud, pitch));
            }
            foreach (var e in GameBridge.Find(model, "RotorShaft"))
            {
                float loud = V(e, "volume"), pitch = V(e, "pitch");
                Add(list, GameBridge.Speaker(e, "rotorSource"), GameBridge.Clip(e, "exteriorSound"), (k, t, behind) => (t >= k.DestroyedAt ? 0f : loud, pitch));
            }
        }

        private static void Rockets(GameObject model, List<Loop> list)
        {
            foreach (var m in GameBridge.Find(model, "Missile"))
            {
                float at = 0;
                foreach (var motor in GameBridge.List(m, "motors"))
                {
                    float from = at + Mathf.Max(0, GameBridge.Value(motor, "delayTimer")), to = from + GameBridge.Value(motor, "burnTime");
                    at = to;
                    foreach (var o in GameBridge.List(motor, "audioSources"))
                    {
                        if (!(o is AudioSource s) || s.clip == null) continue;
                        float loud = s.volume, pitch = s.pitch, until = s.loop ? to : from + s.clip.length;
                        list.Add(new Loop { Like = s, Clip = s.clip, Once = !s.loop, Since = k => k.Start + from, Play = (k, t, behind) => (t >= k.Start + from && t <= k.Start + until ? loud : 0f, pitch) });
                    }
                }
                Add(list, GameBridge.Speaker(m, "flightSound"), null, (k, t, behind) => (Mathf.Clamp01((k.At(t).Vel.Length - 50f) / 600f) * 0.7f, 1f));
            }
        }

        private void Guns(GameObject model, string loadout, List<Loop> list)
        {
            foreach (var g in GameBridge.GunsOf(model, loadout))
            {
                var speakers = g.GetComponents<AudioSource>();
                float loud = GameBridge.Value(g, "volume"), pitch = GameBridge.Value(g, "pitch");
                var clip = GameBridge.Clip(g, "fireSustained");
                if (clip == null && GameBridge.Read(g, "fireSounds") is AudioClip[] single && single.Length > 0) clip = single[0];
                if (speakers.Length == 0 || clip == null) continue;
                Add(list, speakers[0], clip, (k, t, behind) =>
                {
                    if (firing.TryGetValue(k, out var bursts)) foreach (var b in bursts) if (t >= b.From && t <= b.To + 0.12f) return (loud, pitch);
                    return (0f, pitch);
                });
                return;   // one is enough: the recording does not say which gun fired
            }
        }
    }
}
