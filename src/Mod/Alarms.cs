using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The warnings a pilot hears and sees: radars that sweep over the aircraft, the alarm for each kind of missile, and the voice that
    /// warns of the ground, a stall, too much speed, the gear, little fuel and a dead engine. The sounds are the game's own. They play inside the
    /// cockpit, so nothing from outside muffles them. The Nose camera hears them through the intercom.
    /// </summary>
    internal sealed class Alarms
    {
        private static readonly Dictionary<string, (string Alarm, string Alert)> names = new Dictionary<string, (string, string)>
        { { "ARH", ("Pitbull ARH alarm", "ARH alert") }, { "SARH", ("SARH and ARM alarm", "SARH alert") }, { "ARAD", ("SARH and ARM alarm", "ARM alert") }, { "IR", ("IR alarm", "IR alert") }, { "Optical", ("Optical alarm", "Optical alert") } };
        private static readonly (string Script, string Seeker)[] seekers = { ("ARHSeeker", "ARH"), ("SARHSeeker", "SARH"), ("ARMSeeker", "ARAD"), ("IRSeeker", "IR"), ("OpticalSeekerCruiseMissile", "Optical"), ("OpticalSeeker", "Optical"), ("LaserSeeker", "Optical") };

        private readonly Recording rec; private readonly Puppets puppets; private readonly Func<string, AudioClip> clip;
        private readonly Dictionary<Track, Warnings> known = new Dictionary<Track, Warnings>(); private readonly Dictionary<string, Warnings.Radar> radars = new Dictionary<string, Warnings.Radar>(); private readonly Dictionary<string, string> steers = new Dictionary<string, string>();
        private readonly Dictionary<string, AudioSource> loops = new Dictionary<string, AudioSource>(); private readonly AudioSource beeps, voice, calls; private readonly Func<string, AudioSource> speaker;
        private readonly List<Tape> tapes = new List<Tape>(); private AudioSource horn; private readonly Queue<AudioClip> waiting = new Queue<AudioClip>(); private float lowered = -99f;
        private sealed class Talk { public volatile Callouts When; public bool Told; public Callouts.Limits Limits; public readonly Dictionary<string, AudioClip> Sounds = new Dictionary<string, AudioClip>(); public readonly List<AudioClip> Engines = new List<AudioClip>(); }
        private readonly Dictionary<Track, Talk> talks = new Dictionary<Track, Talk>();
        private float told = -99f, spoken = -99f, looked = -99f, urgent; private Track lookedFor; private readonly HashSet<Track> announced = new HashSet<Track>();

        /// <summary>What the lights in the cockpit show now.</summary>
        public bool Missile { get; private set; }
        public bool Terrain { get; private set; }

        public Alarms(Recording rec, Puppets puppets, Func<string, AudioSource> speaker, Func<string, AudioClip> clip)
        {
            this.rec = rec; this.puppets = puppets; this.clip = clip; this.speaker = speaker;
            AudioSource Own(string name, string group) { var s = speaker(name); s.priority = 0; s.spatialBlend = 0f; s.bypassListenerEffects = true; s.outputAudioMixerGroup = GameBridge.MixerNamed(group); Taped(s); return s; }
            beeps = Own("Radar warning", "RadarWarningMixer"); voice = Own("Warning voice", "InterfaceMixer"); calls = Own("Missile alert", "MissileAlertMixer");
            int found = 0; foreach (var n in names.Values) if (clip(n.Alarm) != null) found++; bool pings = clip("radarblip2") != null && clip("radarblip_detected") != null;
            Plugin.Log.LogInfo("Warnings in the Nose and Cockpit cameras: radar " + (pings ? "yes" : "MISSING") + ", missile alarms " + found + " of " + names.Count + ", voice " + (clip("terrain") != null ? "yes" : "MISSING") + ".");
        }

        private AudioSource Taped(AudioSource s) { var t = s.gameObject.AddComponent<Tape>(); t.enabled = false; tapes.Add(t); return s; }

        private Talk TalkOf(Track k)
        {
            if (talks.TryGetValue(k, out var x)) return x; x = talks[k] = new Talk { Limits = new Callouts.Limits() };
            if (Model(k) is GameObject m && m != null) try { x.Limits = GameBridge.LimitsOf(m, x.Sounds, x.Engines); } catch (Exception e) { Plugin.Log.LogWarning("The cockpit voice of " + k.TypeLabel + " says less: " + e.Message); }
            // Goes through the whole flight. Beside the picture, because for a flight of an hour it takes longer than a few frames may.
            var limits = x.Limits; Task.Run(() => { try { x.When = new Callouts(k, limits); } catch (Exception e) { Plugin.Log.LogWarning("The cockpit voice is silent: " + e.Message); } });
            return x;
        }

        private static void Tell(Track k, Talk x)
        {
            x.Told = true; var l = x.Limits;
            Plugin.Log.LogInfo("Cockpit voice of " + k.TypeLabel + ": stall above " + l.StallAngle.ToString("0") + " degrees, overspeed above " + l.Overspeed.ToString("0") + " m/s, gear up above " + l.GearSpeed.ToString("0") + " m/s, fuel below " + l.Fuel.ToString("0") + "%, " + l.Engines.Count + " engines, sounds: " + string.Join(" ", x.Sounds.Keys) + ". In this flight it speaks " + x.When.Calls.Count + " times.");
        }

        /// <summary>The voice and the stall horn.</summary>
        private void Speak(Track k, float t, float dt, bool jumped, float volume, float tempo, float over)
        {
            var x = TalkOf(k); if (x.When == null) return; if (!x.Told) Tell(k, x); AudioClip Of(string key) => x.Sounds.TryGetValue(key, out var c) ? c : null;
            bool stalls = x.When.Sounds(t) && Of("horn") != null;
            if (stalls && horn == null) { horn = Taped(speaker("Stall horn")); horn.priority = 0; horn.spatialBlend = 0f; horn.loop = true; horn.bypassListenerEffects = true; horn.outputAudioMixerGroup = voice.outputAudioMixerGroup; }
            if (stalls) { if (horn.clip != Of("horn")) horn.clip = Of("horn"); horn.volume = 0.5f * volume; horn.pitch = tempo; if (!horn.isPlaying) horn.Play(); } else if (horn != null && horn.isPlaying) horn.Stop();
            if (jumped || dt <= 0f) { if (jumped) { waiting.Clear(); lowered = -99f; } return; }
            foreach (var c in x.When.Between(t - dt, t))
            {
                var words = c.Voice == Callouts.Voice.Engine ? c.Number < x.Engines.Count ? x.Engines[c.Number] : null : Of(c.Voice == Callouts.Voice.Stall ? "stall" : c.Voice == Callouts.Voice.Overspeed ? "overspeed" : c.Voice == Callouts.Voice.RaiseGear ? "raise" : "fuel");
                if (words != null && waiting.Count < 4) waiting.Enqueue(words);
            }
            // Low, slow, sinking and without power, but the wheels are still up.
            if (t < lowered) lowered = -99f;
            if (t - lowered > 60f && over < 30f && Of("lower") is AudioClip gear && !k.GearDown(t, out float since) && since > x.Limits.Fold)
            { var v = k.At(t).Vel; if (v.Y < -0.5f && v.Length < x.Limits.Takeoff * 1.5f && k.ControlsAt(t, out var hand) && hand.Throttle < 0.5f) { lowered = t; waiting.Enqueue(gear); } }
            // One after the other, as in the game. Two voices at once can't be understood.
            if (waiting.Count > 0 && !voice.isPlaying) { voice.pitch = tempo; voice.PlayOneShot(waiting.Dequeue(), volume); }
        }

        private GameObject Model(Track k) => puppets.Models.TryGetValue(k.ModelKey, out var m) ? m : null;

        private Warnings.Radar RadarOf(Track k)
        {
            if (radars.TryGetValue(k.ModelKey, out var r)) return r;
            if (Model(k) is GameObject m && m != null)
                foreach (var c in GameBridge.Find(m, "Radar"))
                {
                    var p = GameBridge.Read(c, "RadarParameters"); float range = GameBridge.Value(p, "maxRange"); if (!(range > r.Range)) continue;
                    r = new Warnings.Radar { Range = range, Every = GameBridge.Value(c, "checkInterval"), Cone = GameBridge.Value(c, "radarCone"), Least = GameBridge.Value(p, "minSignal"), Most = GameBridge.Value(p, "maxSignal") };
                }
            return radars[k.ModelKey] = r;
        }

        private string SeekerOf(Track k)
        {
            if (steers.TryGetValue(k.ModelKey, out var s)) return s; s = "";
            if (Model(k) is GameObject m && m != null) foreach (var (script, kind) in seekers) if (GameBridge.Find(m, script).GetEnumerator().MoveNext()) { s = kind; break; }
            return steers[k.ModelKey] = s;
        }

        private readonly Queue<(Track, Warnings)> ready = new Queue<(Track, Warnings)>(); private bool surveyed;
        private Warnings Of(Track k)
        {
            lock (ready) while (ready.Count > 0) { var (whose, made) = ready.Dequeue(); known[whose] = made; }
            if (known.TryGetValue(k, out var w)) return w;
            float echo = 1f; if (Model(k) is GameObject m && m != null) foreach (var a in GameBridge.Find(m, "Aircraft")) { float x = GameBridge.Value(a, "RCS"); if (x > 0f) echo = x; }
            // What everybody carries is looked up first, because only this thread may ask Unity. The rest is sums, and those run beside the picture.
            if (!surveyed) { surveyed = true; foreach (var u in rec.Tracks) if (u.Kind == UnitKind.Missile) SeekerOf(u); else RadarOf(u); }
            known[k] = null; Task.Run(() =>
            {
                Warnings made = null;
                try { made = new Warnings(rec, k, u => radars.TryGetValue(u.ModelKey, out var r) ? r : default, u => steers.TryGetValue(u.ModelKey, out var s) ? s : "", echo); }
                catch (Exception e) { Plugin.Log.LogWarning("No warnings for this aircraft: " + e.Message); }
                if (made != null) lock (ready) ready.Enqueue((k, made));
            });
            return null;
        }

        /// <param name="k">The aircraft that the camera sits in, or nothing.</param>
        /// <param name="over">How high it is above the ground.</param>
        /// <param name="nose">In the Nose camera, which hears it all through the intercom.</param>
        public void Show(Track k, float t, float dt, bool jumped, float pace, float volume, float over, Vector3 origin, bool nose)
        {
            foreach (var x in tapes) if (x != null && x.enabled != nose) x.enabled = nose;
            Missile = Terrain = false; if (k == null || !k.AliveAt(t)) { Quiet(); return; }
            var w = Of(k); if (w == null) { Quiet(); return; } bool heard = volume > 0.01f && pace > 0f && pace < 4.1f;
            Missile = w.Incoming(t) && Warnings.Lit(t);
            Ground(k, t, over, origin); Terrain = urgent > 0.2f;
            if (!heard) { Quiet(); return; }
            float tempo = Mathf.Clamp(pace, 0.5f, 1.5f);
            if (jumped) announced.Clear();
            // Each kind of missile has its own alarm, which goes on for as long as one is on its way.
            foreach (var n in names)
            {
                bool on = false;
                foreach (var x in w.Threats)
                {
                    if (x.Seeker != n.Key || t < x.From || t >= x.To) continue; on = true;
                    if (announced.Add(x.Missile) && t - x.From < 0.5f && clip(n.Value.Alert) is AudioClip call) calls.PlayOneShot(call, volume);
                }
                loops.TryGetValue(n.Key, out var loop);
                if (!on) { if (loop != null && loop.isPlaying) loop.Stop(); continue; }
                if (loop == null) { if (!(clip(n.Value.Alarm) is AudioClip sound)) continue; loops[n.Key] = loop = Taped(speaker("Alarm " + n.Key)); loop.priority = 0; loop.spatialBlend = 0f; loop.loop = true; loop.clip = sound; loop.bypassListenerEffects = true; loop.outputAudioMixerGroup = calls.outputAudioMixerGroup; }
                loop.volume = 0.8f * volume; loop.pitch = tempo; if (!loop.isPlaying) { loop.time = 0f; loop.Play(); }
            }
            Speak(k, t, dt, jumped, volume, tempo, over);
            if (jumped || dt <= 0f) return;
            foreach (var p in w.Between(t - dt, t))
            {
                // Two in the same moment are one sound, and a hill in between keeps the aircraft hidden.
                if (Time.unscaledTime - told < 0.07f || Hidden(p.From, k, t, origin)) continue;
                told = Time.unscaledTime; string name = p.Tone == Warnings.Tone.New ? "radarblip2" : p.Tone == Warnings.Tone.Aimed ? "radarblip_targeted" : p.Tone == Warnings.Tone.Seen ? "radarblip_detected" : "radarblip_undectected";
                if (clip(name) is AudioClip blip) { beeps.pitch = tempo; beeps.PlayOneShot(blip, volume); }
            }
            if (Terrain && urgent > 2f && (Time.unscaledTime - spoken > 15f) && clip("terrain") is AudioClip words) { spoken = Time.unscaledTime; waiting.Enqueue(words); }
        }

        private static bool Hidden(Track from, Track to, float t, Vector3 origin) =>
            Physics.Linecast(U.V(from.At(t).Pos) + origin + Vector3.up * Mathf.Max(4f, from.Size * 0.4f), U.V(to.At(t).Pos) + origin + Vector3.up * 2f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore);

        /// <summary>The game's own rule: it looks five seconds ahead twice a second, and every look that ends in the ground makes it more urgent.</summary>
        private void Ground(Track k, float t, float over, Vector3 origin)
        {
            if (k == lookedFor && Mathf.Abs(t - looked) < 0.2f && looked <= t) return;
            looked = t; lookedFor = k; urgent = 0f;
            if (!(over < 1000f && over > 1f) || k.GearDown(t, out _)) return;
            for (int i = 5; i >= 0; i--)
            {
                float s = t - i * 0.5f; if (s < k.Start + 0.3f) continue; var p = k.At(s); float speed = p.Vel.Length; if (speed < 20f) { urgent = 0f; continue; }
                float far = Mathf.Max(speed, 30f) * 5f; Vector3 at = U.V(p.Pos) + origin, way = U.V(p.Vel) / speed * far - Vector3.up * 0.1f; float hit = float.PositiveInfinity;
                if (p.Vel.Y < -0.1f && p.Pos.Y > 0f) { float sea = p.Pos.Y / (-p.Vel.Y / speed); if (sea < far) hit = sea; }
                if (Physics.Raycast(at + way.normalized * 2f, way.normalized, out var ground, far, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore)) hit = Mathf.Min(hit, ground.distance + 2f);
                urgent = hit < far ? urgent + Mathf.Clamp01(100f / Mathf.Min(speed, 200f)) * (0.5f * far / hit) : 0f;
            }
        }

        private void Quiet() { foreach (var l in loops.Values) if (l.isPlaying) l.Stop(); if (beeps.isPlaying) beeps.Stop(); if (calls.isPlaying) calls.Stop(); if (voice.isPlaying) voice.Stop(); if (horn != null && horn.isPlaying) horn.Stop(); waiting.Clear(); announced.Clear(); }
        public void Mute() { Missile = Terrain = false; Quiet(); }
    }

    /// <summary>Makes a sound come out of an intercom.</summary>
    internal sealed class Tape : MonoBehaviour
    {
        private readonly Radio radio = new Radio(); private volatile int rate = 48000;
        private void Awake() { rate = Mathf.Max(8000, AudioSettings.outputSampleRate); }
        private void OnAudioFilterRead(float[] data, int channels) => radio.Work(data, channels, rate, 0.7f);
    }
}
