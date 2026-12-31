using System;
using System.Collections.Generic;
using System.Linq;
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
        // The game plays 64 sounds at once and no more. Beyond that it swaps them from one moment to the next, and that crackles. So only those that
        // are heard best are played, some places stay free for sounds that fade out, and bangs, wind and warnings get the rest.
        private const int Voices = 32, Heardable = 26, Bangs = 16, Units = 20, Others = 6;
        private const float Speed = 340f, Farthest = 8300f;   // the game goes silent at the same distance

        /// <summary>Where the listener is: Behind is 1 straight behind the unit and 0 in front of it.</summary>
        private struct Ear
        {
            public float Behind, Distance;
            /// <summary>1 within this many metres, fading to 0 a little further out.</summary>
            public float Within(float metres) => Mathf.Clamp01((metres * 1.15f - Distance) / (metres * 0.3f));
        }

        /// <summary>One sound of a type of unit: how loud and high it is at a moment, and how much its speed towards the listener changes the pitch.</summary>
        private sealed class Loop
        {
            public AudioSource Like; public AudioClip Clip; public Func<Track, float, Ear, (float Volume, float Pitch)> Play; public Func<Ear, float> Doppler; public bool Once; public Func<Track, float> Since;
            /// <summary>For separate shots: what goes off between two moments. Such a sound has no clip of its own.</summary>
            public Func<Track, float, float, IEnumerable<AudioClip>> Shots; public float Vary;
            /// <summary>How much further it is heard at full strength than in the game.</summary>
            public float Reach = 1f; /// <summary>A gun: far away it is dull, loses its punch and echoes.</summary>
            public bool Bang;
            /// <summary>How much further away it can be heard at all. Its fading is stretched with that.</summary>
            public float Far = 1f; public AnimationCurve Curve;
            /// <summary>How much louder than its recording.</summary>
            public float Boost = 1f;
        }
        private sealed class Voice { public AudioSource Out; public Boost Boost; public Faraway Air; public Track Track; public Loop Loop; public bool Used, Fresh; public float Heard; }
        /// <summary>A sound that could be played now, and how well it would be heard.</summary>
        private struct Wish { public Track Track; public Loop Loop; public Ear Here; public Vector3 At; public float Loud, Pitch, Then, Closing, Tempo, Worth; }
        private readonly List<Wish> wishes = new List<Wish>(); private int most, dropped;
        private struct Burst { public float From, To; }

        private readonly GameObject root = new GameObject("Debrief sounds");
        private readonly Dictionary<string, List<Loop>> types = new Dictionary<string, List<Loop>>();
        private readonly List<Voice> voices = new List<Voice>();
        private readonly Dictionary<Track, List<Burst>> firing = new Dictionary<Track, List<Burst>>();
        private readonly Dictionary<Track, float> range = new Dictionary<Track, float>(), ranges = new Dictionary<Track, float>();
        private readonly List<KeyValuePair<float, Track>> near = new List<KeyValuePair<float, Track>>(), humming = new List<KeyValuePair<float, Track>>();
        private readonly Dictionary<GameObject, List<(AudioSource, AudioClip[])>> bangs = new Dictionary<GameObject, List<(AudioSource, AudioClip[])>>();
        private readonly HashSet<(float, Vector3)> heard = new HashSet<(float, Vector3)>();
        private readonly List<AudioSource> shots = new List<AudioSource>();
        private readonly Dictionary<Track, float> nearing = new Dictionary<Track, float>();
        private readonly Dictionary<Track, bool> outrun = new Dictionary<Track, bool>();   // whether a unit is ahead of its own sound
        private readonly AudioClip boom = GameBridge.SonicBoom; private AudioSource thunder;
        private readonly float[] filterBefore;
        private Vector3 lastEar, earWas;
        private readonly Puppets puppets; private readonly Recording rec; private readonly Effects effects;
        private readonly UnityEngine.Audio.AudioMixerGroup mixer;
        private float last = float.NaN;
        private int nextShot; private Track inside; private Ambience around; private readonly Crash[] crashes; private readonly Dictionary<Track, float> down = new Dictionary<Track, float>();
        private readonly float[] heardNow = new float[256]; private float gain = 1f, loudest;

        public Sounds(Recording rec, Puppets puppets, Effects effects, Gates gates)
        {
            this.gates = gates; beams = new Lasers(rec);
            this.rec = rec; this.puppets = puppets; this.effects = effects;
            mixer = GameBridge.Mixer(false); filterBefore = GameBridge.Hearing; GameBridge.SetHearing(22000f, 1f); crashes = Crash.All(rec).ToArray(); foreach (var c in crashes) if (c.First) down[c.Track] = c.T;
            foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>()) if (c != null && c.name != "") library[c.name] = c;
            try { around = new Ambience(rec, puppets, Speaker, n => library.TryGetValue(n, out var c) ? c : null); } catch (Exception e) { Plugin.Log.LogWarning("No sound of wind and water: " + e.Message); }
            try { alarms = new Alarms(rec, puppets, Speaker, n => library.TryGetValue(n, out var c) ? c : null); } catch (Exception e) { Plugin.Log.LogWarning("No warnings in the cockpit: " + e.Message); }
            try { wheels = new Wheels(puppets, Speaker, n => library.TryGetValue(n, out var c) ? c : null); } catch (Exception e) { Plugin.Log.LogWarning("No sound of wheels: " + e.Message); }
            crackle = Made("afterburner", Noise.Crackle(Rate, 11f, false, 61)); rolling = Made("afterburner far", Noise.Crackle(Rate, 13f, true, 62)); booster = Made("booster", Noise.Booster(Rate, 7f, 63));
            // How a jet on its afterburner carries: full strength up to some hundred metres, still a wall of sound after two kilometres, gone after ten.
            open = Speaker("Open air"); open.minDistance = 300f; open.maxDistance = 10000f; open.outputAudioMixerGroup = mixer; open.spread = 25f; open.priority = 40; open.rolloffMode = AudioRolloffMode.Custom;
            open.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.04f, 1f, 0f, -3f), new Keyframe(0.1f, 0.74f, -3.2f, -3.2f), new Keyframe(0.2f, 0.5f, -1.8f, -1.8f), new Keyframe(0.4f, 0.26f, -0.8f, -0.8f), new Keyframe(0.75f, 0.09f, -0.35f, -0.35f), new Keyframe(1f, 0f, -0.3f, 0f)));
            // On the listener, behind everything else: nothing reaches the loudspeaker louder than it can play.
            var ears = Object.FindObjectOfType<AudioListener>(); if (ears != null) guard = ears.gameObject.AddComponent<Guard>();
            blow = Made("blow", Noise.Blow(Rate, 2.6f, 3));
            far = Speaker("Far"); far.minDistance = 600f; far.maxDistance = 12000f; far.rolloffMode = AudioRolloffMode.Logarithmic; far.outputAudioMixerGroup = mixer;
            close = Speaker("Close"); close.minDistance = 130f; close.maxDistance = 2500f; close.rolloffMode = AudioRolloffMode.Logarithmic; close.outputAudioMixerGroup = mixer;
            foreach (var r in rec.Tracers)
            {
                if (r.Shooter < 0 || r.Shooter >= rec.Tracks.Count) continue;
                var k = rec.Tracks[r.Shooter];
                if (!firing.TryGetValue(k, out var list)) firing[k] = list = new List<Burst>();
                // Only some rounds glow, so a short gap still belongs to the same burst.
                if (list.Count > 0 && r.Start - list[list.Count - 1].To < 0.35f) { var b = list[list.Count - 1]; b.To = r.Start; list[list.Count - 1] = b; }
                else list.Add(new Burst { From = r.Start, To = r.Start });
            }
            try { Masks(); } catch (Exception e) { Plugin.Log.LogWarning("No breath: " + e.Message); }
        }

        private Guard guard; private Alarms alarms; private Wheels wheels; private readonly Lasers beams; private readonly Gates gates;
        /// <summary>What the warning lights of the cockpit show now.</summary>
        public (bool Missile, bool Terrain) Lights => alarms != null ? (alarms.Missile, alarms.Terrain) : (false, false);

        // ---- the pilot, in the nose and cockpit cameras ----

        private Breath breath; private AudioSource mask, rest, bedCalm, bedFast; private AudioClip[][] rounds; private int playing = -1; private float ease;
        private int muffled = -1;

        /// <summary>What reaches the ear: everything outside, through a canopy, or through the skin of the nose and a helmet.</summary>
        private void Hear(int how)
        {
            if (muffled == how) return; muffled = how;
            if (how == 0) GameBridge.SetHearing(22000f, 1f); else if (how == 1) GameBridge.SetHearing(1900f, 0.6f); else GameBridge.SetHearing(1200f, 0.34f);
        }

        /// <summary>The recorded breaths, read once when the replay opens. Doing it at the first look through the nose camera held up the picture.</summary>
        private void Masks()
        {
            mask = Channel("Mask", 1.9f); rest = Channel("Mask, the one before", 1.9f); mask.volume = rest.volume = 0f; bedCalm = Channel("Cockpit", 1.12f); bedFast = Channel("Cockpit fast", 1.12f);
            rounds = new AudioClip[Breath.Lengths.Length][];
            for (int i = 0; i < rounds.Length; i++) { rounds[i] = new AudioClip[Breath.Lengths[i].Length]; for (int j = 0; j < rounds[i].Length; j++) rounds[i][j] = Recorded(((Breath.Kind)i).ToString().ToLowerInvariant() + (j + 1)); }
            bedCalm.clip = Recorded("bed calm"); bedFast.clip = Recorded("bed fast"); bedCalm.loop = bedFast.loop = true;
        }

        /// <summary>
        /// What the recorder in the nose hears: the pilot in the mask, and the noise of the cockpit around them, both from a real recording.
        /// The noise grows with the speed and the load. A jump into the middle of a breath begins in the middle of it.
        /// </summary>
        private void Breathe(Breath of, float speed, float t, bool on, float pace, float volume, bool seated)
        {
            // In the seat the engines and the wind are there already, so the breath steps back a little and the noise of the recording a lot.
            float bed = seated ? 0.35f : 0.85f; if (seated) volume *= 0.8f;
            if (of != breath) { breath = of; playing = -1; }
            bool hear = of != null && on && pace <= 2.1f && pace >= Breath.Slowest; Fade();
            if (mask == null)
            {
                if (!hear) return;
                Masks();
            }
            float load = hear ? of.Load(t) : 1f, hard = Mathf.Clamp01(Mathf.InverseLerp(110f, 330f, speed) * 0.8f + Mathf.InverseLerp(2f, 7f, load) * 0.5f);
            Bed(bedCalm, hear ? Mathf.Sqrt(1f - hard) * bed * volume : 0f); Bed(bedFast, hear ? Mathf.Sqrt(hard) * bed * volume : 0f);
            int now = hear ? of.At(t) : -1; var p = now >= 0 ? of.Puffs[now] : default;
            if (now < 0) { playing = -1; return; }
            var clip = rounds[(int)p.Kind][p.Clip]; float into = t - p.T, off = mask.isPlaying && now == playing ? mask.time - into : 0f;
            // A breath that has started is never cut off and begun again because the picture stumbled: it catches up unheard. Only after a real jump it starts anew,
            // and then the old one fades out on the other speaker while the new one comes in.
            if (now != playing || !mask.isPlaying && into < clip.length - 0.15f || Mathf.Abs(off) > Breath.Apart)
            {
                off = 0f; if (mask.isPlaying) { var was = mask; mask = rest; rest = was; mask.Stop(); mask.volume = 0f; }
                playing = now; mask.clip = clip; mask.time = Mathf.Clamp(into, 0f, clip.length - 0.02f); mask.Play(); ease = into < 0.1f ? 1f : 0f;
            }
            ease = Mathf.MoveTowards(ease, 1f, Pulse.Delta * 15f);
            mask.pitch = Breath.Tempo(pace, off); mask.volume = Mathf.Clamp01(p.Force * volume) * ease * Mathf.Clamp01((p.Length - into) / 0.07f + 0.01f);
        }
        /// <summary>Whatever is no longer the breath of this moment goes away within a tenth of a second instead of at once, which would click.</summary>
        private void Fade()
        {
            if (mask == null) return;
            Out(rest); if (playing < 0) Out(mask);
            void Out(AudioSource s) { if (!s.isPlaying) return; s.volume = Mathf.MoveTowards(s.volume, 0f, Pulse.Delta * 12f); if (s.volume <= 0f) s.Stop(); }
        }
        private static void Bed(AudioSource s, float volume)
        {
            s.volume = Mathf.MoveTowards(s.volume, volume, Pulse.Delta * (volume <= 0f ? 10f : 3f));
            if (volume <= 0f) { if (s.isPlaying && s.volume <= 0f) s.Stop(); } else if (!s.isPlaying) s.Play();
        }
        /// <summary>The microphone sits in the mask, so what muffles the engines must not muffle this.</summary>
        private AudioSource Channel(string name, float gain) { var s = Speaker(name); s.priority = 0; s.spatialBlend = 0f; s.bypassListenerEffects = !Microphone.On; s.outputAudioMixerGroup = GameBridge.MixerNamed("InterfaceMixer") ?? mixer; s.gameObject.AddComponent<Boost>().Gain = gain; return s; }
        private static AudioClip Recorded(string name)
        {
            using (var file = typeof(Sounds).Assembly.GetManifestResourceStream("Sound." + name + ".wav")) { var sound = WaveFile.Load(file, out int rate); var c = AudioClip.Create("Debrief " + name, sound.Length, 1, rate, false); c.SetData(sound, 0); return c; }
        }
        private void Hush() { if (mask == null) return; playing = -1; foreach (var s in new[] { mask, rest, bedCalm, bedFast }) { s.Stop(); s.volume = 0f; } }

        public void Destroy() { power.Clear(); if (guard != null) { Plugin.Log.LogInfo("The loudest sound was " + guard.Loudest.ToString("0.00") + " before it was fitted in, and " + loudest.ToString("0.00") + " as measured."); Object.Destroy(guard); } around?.Destroy(); Object.Destroy(root); foreach (var c in new[] { blow, crackle, rolling, booster }) if (c != null) Object.Destroy(c); Plugin.Log.LogInfo("Sounds at the same time: up to " + most + " wished for, " + dropped + " times more than " + Heardable + "."); if (hissing != null) Object.Destroy(hissing); if (rounds != null) { foreach (var all in rounds) foreach (var c in all) Object.Destroy(c); Object.Destroy(bedCalm.clip); Object.Destroy(bedFast.clip); } if (filterBefore != null) GameBridge.SetHearing(filterBefore[0], filterBefore[1]); }

        /// <param name="pace">Seconds of replay per real second, 0 when paused, negative backwards.</param>
        /// <param name="seat">The aircraft in whose cockpit the listener sits, if any.</param>
        /// <param name="shown">Whoever the camera follows. What hits this one is heard.</param>
        /// <param name="attached">Whether the camera is fixed to it, so that a hit is felt through the metal.</param>
        /// <param name="pilot">Whose breath is heard, in the nose and cockpit cameras of an aircraft.</param>
        /// <param name="nose">In the nose camera, where everything outside is a little muffled.</param>
        /// <param name="warned">Whose warnings are heard: the aircraft that the camera is in.</param>
        /// <param name="over">How high that one is above the ground.</param>
        /// <param name="dead">For how long the camera has been without a signal, or less than 0.</param>
        /// <summary>The aircraft that the camera shows. Others far away must not drown it out.</summary>
        private Track followed;
        public void Show(float t, float pace, Vector3 origin, Vector3 ear, Track seat, Track shown, bool attached, float dead, Breath pilot = null, bool nose = false, Track warned = null, float over = 0f, bool muted = false)
        {
            Cost.Begin(); this.muted = muted; if (Static(dead, pace)) { Hush(); alarms?.Mute(); wheels?.Mute(); gates?.Show(t, 0f, 0f, ear, Speaker); last = t; return; }
            // The game has recordings of its own for the pilot's seat, and lets the canopy take the edge off what comes from outside.
            inside = seat; followed = shown; Hear(seat != null ? 1 : nose ? 2 : 0);
            float volume = muted ? 0f : Settings.Volume.Value, dt = t - last;
            bool quiet = volume < 0.01f || pace <= 0f || pace > 4.1f, jumped = !(dt >= 0f && dt < 0.5f);
            // Two pictures can fall on the same moment. Nothing has stopped then, and speeds are what they were.
            bool still = dt >= 0f && dt <= 1e-4f && pace > 0f; Vector3 earSpeed = still ? earWas : dt > 1e-4f && !jumped ? (ear - origin - lastEar) / dt : Vector3.zero; if (!still) lastEar = ear - origin; earWas = earSpeed;
            // A cut to another camera is no movement either, and nobody hears the boom of something they were not watching.
            if (earSpeed.magnitude > 3000f) { cutAt = Pulse.Now; earSpeed = earWas = Vector3.zero; outrun.Clear(); }
            if (jumped) { heard.Clear(); outrun.Clear(); cutAt = Pulse.Now; }
            foreach (var v in voices) v.Used = false; Hold(pace, dt, jumped);
            if (!quiet)
            {
                near.Clear(); humming.Clear(); ranges.Clear(); wishes.Clear(); Tame(); Cost.Was("level");
                foreach (var k in rec.Tracks)
                {
                    bool hums = !(k.IsFlyer || k.Kind == UnitKind.Missile || firing.ContainsKey(k));
                    if (hums && k.Kind != UnitKind.Vehicle && k.Kind != UnitKind.Ship || k.Samples.Count == 0 || t < k.Start) continue;
                    float d = Vector3.Distance(U.V(k.At(t).Pos) + origin, ear), then = t - Lag(k, d);
                    // What is gone is still heard for as long as its last sound is on the way.
                    if (then > k.End || then < k.Start || k.Kind == UnitKind.Missile && then > k.LastSample) continue;
                    if (d < (hums ? 1500f : Farthest)) (hums ? humming : near).Add(new KeyValuePair<float, Track>(d, k));
                }
                near.Sort((a, b) => a.Key.CompareTo(b.Key)); humming.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = 0; i < near.Count && i < Units; i++) Play(near[i].Value, near[i].Key, t, dt, jumped, pace, volume, origin, ear, earSpeed);
                for (int i = 0; i < humming.Count && i < Others; i++) Play(humming[i].Value, humming[i].Key, t, dt, jumped, pace, volume, origin, ear, earSpeed);
                Cost.Was("engines"); Choose(t, dt, jumped, volume); Cost.Was("choice");
                if (!still) { range.Clear(); foreach (var r in ranges) range[r.Key] = r.Value; }
                if (!jumped) Bang(t, pace, volume, origin, ear); Cost.Was("bangs");
            }
            else { range.Clear(); near.Clear(); }
            foreach (var v in voices)
            {
                if (v.Used || v.Track == null) continue;
                // Cut off in the middle of a wave, a sound clicks. A twentieth of a second is enough to prevent that.
                if (!quiet && v.Out.isPlaying && v.Out.volume > 0.01f) { v.Out.volume = Mathf.MoveTowards(v.Out.volume, 0f, Pulse.Delta * 20f); if (v.Out.volume > 0.01f) continue; }
                v.Out.Stop(); v.Track = null; v.Loop = null;
            }
            Cost.Was("quiet"); Breathe(pilot, shown != null ? U.V(shown.At(t).Vel).magnitude : 0f, t, !quiet, pace, volume, seat != null);
            Cost.Was("breath"); try { alarms?.Show(warned, t, dt, jumped, pace, volume, over, origin, nose); }
            catch (Exception e) { Plugin.Log.LogWarning("The warnings in the cockpit are off: " + e); alarms.Mute(); alarms = null; }
            Cost.Was("alarms"); try { wheels?.Show(near, warned, t, dt, jumped, pace, volume, origin); }
            catch (Exception e) { Plugin.Log.LogWarning("The wheels are silent: " + e); wheels.Mute(); wheels = null; }
            Cost.Was("wheels"); try { gates?.Show(t, pace, volume, ear, Speaker); } catch (Exception e) { if (gateTrouble++ < 3) Plugin.Log.LogWarning("Trouble with a hangar door: " + e); }
            Cost.Was("doors"); if (!quiet && !jumped) Struck(shown, attached, t, dt, pace, volume, origin, ear);
            try { around?.Show(t, quiet ? 0f : volume * gain, origin, ear, jumped ? Vector3.zero : earSpeed, inside != null); }
            catch (Exception e) { Plugin.Log.LogWarning("The sound of wind and water is off: " + e.Message); around.Destroy(); around = null; }
            Cost.Was("wind and knocks"); last = t;
        }

        /// <summary>How many separate sounds, like shots and explosions, can be heard right now.</summary>
        public int Going => shots.Count(s => s != null && s.isPlaying);
        private bool held; private readonly List<AudioSource> onHold = new List<AudioSource>();
        /// <summary>
        /// Bangs are played in one piece, and some of them roll on for ten seconds. When the replay stops they stop with it, and go on where they were. When
        /// the time jumps or is dragged, what was heard belongs to another moment, and is gone.
        /// </summary>
        private void Hold(float pace, float dt, bool jumped)
        {
            if (jumped || pace < 0f || pace == 0f && Mathf.Abs(dt) > 1e-4f) { foreach (var s in shots) s.Stop(); if (thunder != null) thunder.Stop(); onHold.Clear(); held = pace == 0f; return; }
            if (pace == 0f == held) return; held = pace == 0f;
            if (held) { onHold.Clear(); foreach (var s in shots) if (s.isPlaying) { s.Pause(); onHold.Add(s); } if (thunder != null && thunder.isPlaying) { thunder.Pause(); onHold.Add(thunder); } }
            else { foreach (var s in onHold) if (s != null) s.UnPause(); onHold.Clear(); }
        }

        /// <summary>
        /// Dozens of engines and explosions together can be louder than a loudspeaker can play, and then they crackle. This listens
        /// to the result and turns everything down before that happens, and slowly up again afterwards.
        /// </summary>
        private bool muted; private void Tame()
        {
            float peak = 0f;
            for (int side = 0; side < 2; side++) { AudioListener.GetOutputData(heardNow, side); foreach (float x in heardNow) peak = Mathf.Max(peak, Mathf.Abs(x)); }
            // The guard behind it fits in single bangs. Only what is far too much for a longer time is turned down here as well.
            loudest = Mathf.Max(loudest, peak);
            if (guard != null && guard.Loudest > 0.001f) { gain = Mathf.MoveTowards(gain, guard.Lately() > 3f ? 0.6f : 1f, Pulse.Delta * 0.8f); return; }
            // The game may pass its sound by the guard. Then only the measured result counts, and what comes close to the edge is turned down a little.
            if (peak > 0.97f) gain = Mathf.Max(0.7f, gain - Pulse.Delta * 1.5f); else gain = Mathf.MoveTowards(gain, 1f, Pulse.Delta * (peak < 0.85f ? 0.25f : 0f));
        }

        // ---- a camera without a signal ----

        private AudioSource hiss, open; private AudioClip hissing, blow, crackle, rolling, booster; private const int Rate = 24000;
        private AudioClip Made(string name, float[] sound) { var c = AudioClip.Create("Debrief " + name, sound.Length, 1, Rate, false); c.SetData(sound, 0); return c; }

        /// <summary>When the picture is gone the sound is gone in the same moment, and only static is left.</summary>
        private bool Static(float dead, float pace)
        {
            if (dead < 0f) { if (hiss != null && hiss.isPlaying) hiss.Stop(); return false; }
            foreach (var v in voices) if (v.Track != null) { v.Out.Stop(); v.Track = null; v.Loop = null; v.Used = false; }
            foreach (var s in shots) if (s.isPlaying) s.Stop();
            if (thunder != null && thunder.isPlaying) thunder.Stop();
            range.Clear(); outrun.Clear(); around?.Show(last, 0f, Vector3.zero, Vector3.zero, Vector3.zero, true);
            if (hiss == null) { hissing = Made("static", Noise.Static(Rate, 7f, 21)); hiss = Speaker("Static"); hiss.clip = hissing; hiss.loop = true; hiss.spatialBlend = 0f; hiss.bypassListenerEffects = !Microphone.On; hiss.outputAudioMixerGroup = mixer; }
            // Loud at the moment itself, as the picture is, and then at a level one can stand.
            hiss.volume = pace == 0f || muted ? 0f : Settings.Volume.Value * Mathf.Lerp(0.6f, 0.22f, Mathf.Clamp01(dead / 0.7f));
            if (hiss.volume > 0.001f) { if (!hiss.isPlaying) hiss.Play(); } else if (hiss.isPlaying) hiss.Stop();
            return true;
        }

        // ---- what hits the aircraft on the screen ----

        private readonly Dictionary<Track, List<Impacts.Hit>> struck = new Dictionary<Track, List<Impacts.Hit>>();
        private void Struck(Track k, bool attached, float t, float dt, float pace, float volume, Vector3 origin, Vector3 ear)
        {
            if (k == null || !k.IsFlyer || dt <= 0f) return;
            if (!struck.TryGetValue(k, out var hits)) struck[k] = hits = Impacts.On(rec, k, crashes);
            int n = 0;
            foreach (var h in hits)
            {
                Vector3 at = U.V(h.At) + origin; float after = attached ? 0f : Vector3.Distance(at, ear) / Speed;
                if (h.T + after <= t - dt || h.T + after > t || n++ >= 3) continue;
                if (attached) at = ear + (at - ear).normalized * 3f;
                if (h.Torn) { Start(close, Pick(Pool("metal_tear"), h.T), 0.5f + h.Force * 0.4f, 0.85f, at, h.T, 0f, after, pace, volume, attached ? 3f : 2f); continue; }
                float big = h.Force; string kind = big > 0.5f ? "cannonImpactLarge_armour" : big > 0.25f ? "cannonImpactMed_armour cannonImpactSmall_armour" : "bulletImpact_armour cannonImpactSmall_armour";
                Start(close, Pick(Pool(kind), h.T), 0.75f + big * 0.25f, big > 0.5f ? 0.8f : 0.95f, at, h.T, 0f, after, pace, volume, attached ? 2.2f + big * 2f : 2.5f);
                if (attached || big > 0.4f) Start(close, blow, Mathf.Clamp01(0.35f + big), 1.7f - big * 0.6f, at, h.T, 0f, after, pace, volume, 1.5f + big * 2.5f);
                if (big > 0.6f) Start(close, Pick(Pool("metal_tear"), h.T + 0.3f), 0.8f, 0.9f, at, h.T, 0f, after, pace, volume, 2f);
            }
        }

        private float cutAt = -9f; private int gateTrouble; private readonly Dictionary<Track, float> boomed = new Dictionary<Track, float>();
        /// <summary>Something faster than sound is only heard once its cone has passed, and that begins with a bang.</summary>
        private bool Outruns(Track k, Vector3 at, Vector3 velocity, float height, float pace, float volume, Vector3 ear, Vector3 earSpeed, bool jumped)
        {
            float sound = Mathf.Max(290f, 340f - height * 0.005f), mach = velocity.magnitude / sound; bool silent = false;
            float cone = mach > 1f ? Mathf.Asin(1f / mach) * Mathf.Rad2Deg : 180f;
            bool was = outrun.TryGetValue(k, out bool before) && before;
            // Who stands still hears nothing until the cone has passed. A camera that flies along would be ahead of the cone for ever, also well behind
            // the aircraft, and a film would be silent there. For that one the sound begins as soon as it falls behind the wings, and with the same bang.
            bool rides = (earSpeed - velocity).magnitude < velocity.magnitude * 0.45f; if (rides) cone = Mathf.Max(cone, 84f);
            if (mach > 1f && (at - ear).magnitude > k.Size * 0.6f) silent = Vector3.Angle(at - ear, velocity) > cone + (was ? -2f : 2f);
            outrun[k] = silent;
            if (silent || !was || jumped || mach <= 1f || boom == null || Pulse.Now - cutAt < 0.25f || boomed.TryGetValue(k, out float last) && Pulse.Now - last < 3f) return silent;
            boomed[k] = Pulse.Now;
            if (thunder == null) { thunder = Speaker("Sonic boom"); thunder.outputAudioMixerGroup = GameBridge.Mixer(true); thunder.spatialBlend = 1f; thunder.minDistance = 1000f; thunder.maxDistance = 5000f; thunder.spread = 20f; }
            thunder.transform.position = at + Vector3.Project(at - ear, -velocity); thunder.pitch = Mathf.Clamp(pace, 0.4f, 1.5f);
            thunder.PlayOneShot(boom, volume);
            return false;
        }

        private void Play(Track k, float distance, float t, float dt, bool jumped, float pace, float volume, Vector3 origin, Vector3 ear, Vector3 earSpeed)
        {
            ranges[k] = distance;
            // Sound from something coming closer is higher. A camera cut is not movement.
            float closing = !jumped && dt > 1e-4f && range.TryGetValue(k, out float before) ? (before - distance) / dt : 0f;
            if (Mathf.Abs(closing) > 1200f) closing = 0f; if (!jumped && dt >= 0f && dt <= 1e-4f && nearing.TryGetValue(k, out float same)) closing = same;
            var p = k.At(t); Vector3 at = U.V(p.Pos) + origin;
            // Measured from one picture to the next it trembles, and so would the pitch of every engine.
            if (nearing.TryGetValue(k, out float had) && !jumped && Mathf.Abs(closing - had) < 150f) closing = Mathf.Lerp(had, closing, 1f - Mathf.Exp(-Pulse.Delta * 9f)); nearing[k] = closing;
            // The game gives only aircraft a sonic boom. With one for every missile too, a battle sounds like nothing else.
            if (k.IsFlyer && Outruns(k, at, U.V(p.Vel), p.Pos.Y, pace, volume, ear, earSpeed, jumped)) return;
            float tempo = Mathf.Clamp(pace, 0.25f, 2f);
            // Sound takes its time: from three kilometres away a launch or a burst of fire is heard nine seconds after it is seen.
            float then = t - Lag(k, distance);
            var here = new Ear { Behind = 0.5f - 0.5f * Vector3.Dot(U.Q(p.Rot) * Vector3.forward, (ear - at).normalized), Distance = distance };
            foreach (var l in LoopsOf(k, k == inside))
            {
                if (distance > l.Like.maxDistance * l.Far) continue;
                var (loud, pitch) = l.Play(k, then, here); if (k.IsFlyer && k != followed && k != inside) loud *= Hearing.Engine(distance); if (l.Bang) loud *= Hearing.Gun(distance); if (loud < 0.004f) continue;
                float worth = loud * Mathf.Min(l.Boost, 3f) * Fades(l, distance); if (worth < 0.0006f) continue;
                // What plays already goes on, unless something clearly louder needs its place. Otherwise two that are equally loud would take turns.
                if (voices.Exists(v => v.Track == k && v.Loop == l)) worth *= 1.7f; if (l.Shots != null) worth *= 1.5f;
                wishes.Add(new Wish { Track = k, Loop = l, Here = here, At = at, Loud = loud, Pitch = pitch, Then = then, Closing = closing, Tempo = tempo, Worth = worth });
            }
        }

        /// <summary>How long a sound is on its way. A launch seen from the ground would only be heard when the picture has long changed, so that comes sooner.</summary>
        private static float Lag(Track k, float distance) => k.Kind == UnitKind.Missile ? Mathf.Min(distance / Speed, 0.5f + distance / 1700f) : distance / Speed;

        /// <summary>What is left of a sound at a distance, 0 to 1.</summary>
        private static float Fades(Loop l, float distance)
        {
            var s = l.Like; float end = s.maxDistance * l.Far;
            if (s.rolloffMode == AudioRolloffMode.Custom) return Mathf.Clamp01((l.Curve ?? (l.Curve = s.GetCustomCurve(AudioSourceCurveType.CustomRolloff))).Evaluate(distance / Mathf.Max(1f, end)));
            float start = Mathf.Max(1f, s.minDistance * l.Reach); return s.rolloffMode == AudioRolloffMode.Linear ? Mathf.InverseLerp(end, start, distance) : Mathf.Min(1f, start / Mathf.Max(distance, 1f));
        }

        /// <summary>Plays the sounds that are heard best, and leaves out what would be lost behind them.</summary>
        private void Choose(float t, float dt, bool jumped, float volume)
        {
            wishes.Sort((a, b) => b.Worth.CompareTo(a.Worth)); most = Mathf.Max(most, wishes.Count); if (wishes.Count > Heardable) dropped++;
            for (int i = 0; i < wishes.Count && i < Heardable; i++)
            {
                var w = wishes[i]; var l = w.Loop; var k = w.Track; float then = w.Then, loud = w.Loud, pitch = w.Pitch;
                var v = Find(k, l); if (v == null) return;
                v.Used = true;
                v.Out.transform.position = w.At; if (l.Bang) { v.Air.Distance = w.Here.Distance; v.Boost.Ease(1f + (l.Boost - 1f) * Hearing.Punch(w.Here.Distance)); }
                loud = Mathf.Clamp01(loud * volume * gain);
                // Sudden steps in loudness click.
                v.Out.volume = l.Shots != null || l.Once && v.Fresh ? loud : Mathf.MoveTowards(v.Out.volume, loud, Pulse.Delta * (v.Fresh || jumped || Mathf.Abs(loud - v.Out.volume) > 0.5f ? 20f : 6f));
                float since = v.Fresh || jumped || then - v.Heard > 0.5f || then < v.Heard ? then - dt : v.Heard; v.Heard = then;
                // Unity's own Doppler needs moving time, which stands still here.
                float shift = Mathf.Clamp(Speed / Mathf.Max(60f, Speed - w.Closing * (l.Doppler != null ? Mathf.Clamp01(l.Doppler(w.Here)) : 1f)), 0.5f, 2f) * w.Tempo;
                v.Out.pitch = Mathf.Clamp(pitch * shift, 0.05f, 3f);
                if (l.Shots != null)
                {
                    if (jumped || dt <= 0f) continue;
                    int n = 0;
                    foreach (var clip in l.Shots(k, since, then))
                    {
                        if (clip == null || n++ >= 3) continue;
                        if (l.Vary > 0) v.Out.pitch = Mathf.Clamp((pitch + UnityEngine.Random.Range(-l.Vary, l.Vary)) * shift, 0.05f, 3f);
                        v.Out.PlayOneShot(clip);
                    }
                }
                else if (l.Once && (jumped || v.Fresh)) { float into = then - l.Since(k); if (into < l.Clip.length) { if (!v.Out.isPlaying) v.Out.Play(); v.Out.time = Mathf.Max(0, into); } else v.Out.Stop(); }
                v.Fresh = false;
            }
        }

        private Voice Find(Track k, Loop l)
        {
            Voice free = null;
            foreach (var v in voices) { if (v.Track == k && v.Loop == l) return v; if (v.Track == null && free == null) free = v; }
            if (free == null)
            {
                if (voices.Count >= Voices) return null;
                voices.Add(free = new Voice { Out = Speaker("Voice") }); free.Boost = free.Out.gameObject.AddComponent<Boost>(); free.Air = free.Out.gameObject.AddComponent<Faraway>();
            }
            free.Boost.Gain = l.Boost; free.Air.Clear(); free.Track = k; free.Loop = l; free.Fresh = true;
            Copy(l.Like, free.Out, l.Shots == null && k == inside); free.Out.minDistance *= l.Reach; free.Out.maxDistance *= l.Far; free.Out.clip = l.Clip; free.Out.loop = !l.Once && l.Shots == null;
            free.Out.volume = 0; if (l.Shots != null) return free;
            free.Out.Play();
            // Two of the same engine must not run in step.
            if (!l.Once) free.Out.time = k.Index * 0.37f % Mathf.Max(0.1f, l.Clip.length - 0.05f);
            return free;
        }

        private AudioSource Speaker(string name)
        {
            var g = new GameObject(name); g.transform.SetParent(root.transform);
            var s = g.AddComponent<AudioSource>(); s.playOnAwake = false; s.priority = 96; s.ignoreListenerPause = true; s.dopplerLevel = 0f;
            return s;
        }

        private void Copy(AudioSource from, AudioSource to, bool clear)
        {
            to.spatialBlend = 1f; to.spread = from.spread; to.priority = Mathf.Min(from.priority, clear ? 8 : 64); to.rolloffMode = from.rolloffMode;
            to.minDistance = Mathf.Max(from.minDistance, 1f); to.maxDistance = from.maxDistance;
            if (from.rolloffMode == AudioRolloffMode.Custom) to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, from.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            // The own machine is recorded from the seat. Only what comes from outside has to pass the canopy.
            to.outputAudioMixerGroup = clear ? GameBridge.MixerNamed("InterfaceMixer") ?? mixer : from.outputAudioMixerGroup != null ? from.outputAudioMixerGroup : mixer;
        }

        // ---- explosions ----

        // Most explosions of the game share a single recording, which gets old when they are the main thing to be heard. It has many more
        // that fit, used for guns and for burning wrecks. Which one is played depends on the moment, so a replay always sounds the same.
        private readonly Dictionary<string, AudioClip> library = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, AudioClip[]> pools = new Dictionary<string, AudioClip[]>();
        private readonly Dictionary<string, AudioClip> lastOf = new Dictionary<string, AudioClip>();
        private AudioSource far, close;

        /// <summary>All recordings with one of these names, whatever number follows.</summary>
        private AudioClip[] Pool(string names)
        {
            if (pools.TryGetValue(names, out var pool)) return pool;
            var found = new List<AudioClip>(); foreach (var name in names.Split(' ')) for (int i = 0; i <= 10; i++) if (library.TryGetValue(i == 0 ? name : name + i, out var c) && c != null) found.Add(c);
            return pools[names] = found.ToArray();
        }

        private AudioClip[] Wider(AudioClip[] clips, float yield)
        {
            if (clips.Length == 0) return clips;
            string name = clips[0].name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            var pool = name == "explosion_large" ? Pool(yield > 400f ? "explosion_large Exp_SurfaceHuge Explosion_fireball_huge" : "explosion_large Exp_SurfaceLarge Explosion_fireball_large")
                : name == "explosion_med" ? Pool("explosion_med Explosion_fireball_med 57mmExplo Explosion_Ammo") : clips.Length < 5 ? Pool(name) : clips;
            return pool.Length > clips.Length ? pool : clips;
        }

        private AudioClip Pick(AudioClip[] pool, float when)
        {
            if (pool.Length == 0) return null;
            int n = Mathf.Abs((int)(when * 977f)) % pool.Length; string key = pool[0].name; if (pool.Length > 1 && lastOf.TryGetValue(key, out var was) && was == pool[n]) n = (n + 1) % pool.Length;
            return lastOf[key] = pool[n];
        }

        private void Bang(float t, float pace, float volume, Vector3 origin, Vector3 ear)
        {
            foreach (var (effect, when, place) in effects.Bangs(t - 75f, t))
            {
                // Only a nuclear explosion is heard from so far away that it takes more than half a minute.
                bool nuclear = GameBridge.LoudestYield(effect) >= 2e5f; if (when < t - 30f && !nuclear) continue;
                float distance = Vector3.Distance(place + origin, ear), yield = GameBridge.LoudestYield(effect), after = Mathf.Max(0f, distance - Mathf.Pow(yield, 0.3333f) * 0.5f) / Speed, late = t - when - after;
                if (late < 0 || late > 12f || !heard.Add((when, place))) continue;
                // The blast of a crash is part of the sound of that crash, further down.
                if (Array.Exists(crashes, c => c.First && Mathf.Abs(c.T - when) < 0.03f && (U.V(c.At) - place).sqrMagnitude < 1f)) continue;
                // The game makes them as loud as an engine. Real ones are the loudest thing for kilometres, so they grow with the size of the charge.
                float power = nuclear ? 8f : Mathf.Clamp(1.8f + Mathf.Pow(yield, 0.3333f) * 0.5f, 1.8f, 6f), size = Mathf.Pow(Mathf.Max(yield, 0.1f), 0.3333f);
                void Heard(AudioSource like, AudioClip clip, float loud, float pitch) => Start(like, clip, loud, pitch, place + origin, when, late, after, pace, volume, power);
                if (yield >= 1f) Heard(yield >= 20f ? far : close, blow, Mathf.Clamp01(0.45f + size * 0.09f), Mathf.Clamp(1.75f - size * 0.12f, 0.65f, 1.7f));
                foreach (var (like, clips) in BangsOf(effect)) Heard(like, Pick(Wider(clips, yield), when), like.volume, like.pitch);
                if (yield < 5f) continue;
                // A big one also has a body that rolls on after the crack, and from nearby pieces are heard that come down.
                if (yield > 40f) Heard(far, Pick(Pool(yield > 400f ? "Explosion_fireball_huge Explosion_fireball_large" : "Explosion_fireball_large Explosion_fireball_med"), when + 0.7f), 0.7f, 0.85f);
                if (distance > 900f) continue;
                bool metal = false; foreach (var k in rec.Tracks) if (k.Kind != UnitKind.Missile && Mathf.Abs(k.DestroyedAt - when) < 1f && (U.V(k.At(when).Pos) - place).sqrMagnitude < 3600f) { metal = true; break; }
                Heard(close, Pick(Pool(metal ? "debrisLarge_metal debrisMed_metal" : "debrisLarge_dirt"), when + 0.3f), metal ? 0.8f : 0.5f, 1f);
            }
            // An aircraft that comes down: the blow, the metal, and what breaks off. Every bounce afterwards is heard too.
            foreach (var c in crashes)
            {
                if (c.T < t - 30f || c.T > t) continue;
                var place = U.V(c.At); float distance = Vector3.Distance(place + origin, ear), after = distance / Speed, late = t - c.T - after;
                if (late < 0 || late > 12f || !heard.Add((c.T, place))) continue;
                float force = Mathf.Clamp(c.Force / 22f, 0.35f, 1f); bool hard = c.First || c.Force > 14f;
                void Heard(AudioSource like, string names, float loud, float pitch, float shift) => Start(like, Pick(Pool(names), c.T + shift), loud * force, pitch, place + origin, c.T, late, after, pace, volume, hard ? 5f : 2.5f);
                // Ten tons that stop within a few metres: first the ground gives way, and only then is there any metal to be heard.
                Start(far, blow, force, hard ? 0.7f : 1.05f, place + origin, c.T, late, after, pace, volume, hard ? 6f : 3f);
                if (hard) Start(far, blow, force, 1.25f, place + origin, c.T + 0.21f, late, after, pace, volume, 4f);
                Heard(far, hard ? "Exp_SurfaceHuge" : "Exp_SurfaceLarge", hard ? 1f : 0.6f, 0.6f, 0f);
                Heard(close, hard ? "cannonImpactLarge_armour" : "cannonImpactMed_armour", 1f, 0.75f, 0.1f); Heard(close, hard ? "debrisLarge_metal" : "debrisMed_metal", 1f, 0.9f, 0.2f);
                if (hard) Heard(close, "metal_tear", 0.8f, 0.8f, 0.3f);
            }
        }

        private void Start(AudioSource like, AudioClip clip, float loud, float pitch, Vector3 at, float when, float late, float after, float pace, float volume, float boost = 1f)
        {
            // After a cut to another place the sound may already have passed there. What is left is its rumble.
            if (clip == null || after * Speed > like.maxDistance || late > clip.length * 0.8f) return;
            var s = shots.Find(x => !x.isPlaying);
            if (s == null && shots.Count < Bangs) { shots.Add(s = Speaker("Bang")); s.gameObject.AddComponent<AudioLowPassFilter>(); s.gameObject.AddComponent<Boost>(); }
            if (s == null) s = shots[nextShot++ % shots.Count]; if (boost < 8f) loud *= Hearing.Blast(after * Speed);
            // Air takes the high tones out of a far bang.
            s.GetComponent<AudioLowPassFilter>().cutoffFrequency = Mathf.Clamp(22000f / Mathf.Max(after, 0.01f), 1600f, 22000f); s.bypassListenerEffects = !Microphone.On; s.GetComponent<Boost>().Gain = boost;
            Copy(like, s, false); if (boost > 1f && like != close && like != far) s.minDistance *= 2.5f; s.transform.position = at; s.clip = clip;
            s.volume = Mathf.Clamp01(loud * volume * Mathf.Max(gain, 0.8f)); s.pitch = Mathf.Clamp((pitch + Mathf.Repeat(when * 7.31f, 0.3f) - 0.15f) * Mathf.Clamp(pace, 0.4f, 1.5f), 0.1f, 3f); s.Play(); if (late > 0.15f) s.time = Mathf.Min(late, clip.length * 0.9f);
        }

        private List<(AudioSource, AudioClip[])> BangsOf(GameObject effect)
        {
            if (bangs.TryGetValue(effect, out var list)) return list;
            bangs[effect] = list = new List<(AudioSource, AudioClip[])>();
            foreach (var a in GameBridge.Find(effect, "ExplosionAudio"))
                foreach (var s in GameBridge.List(a, "explosionSounds"))
                    if (GameBridge.Speaker(s, "source") is AudioSource like && GameBridge.Read(s, "clips") is AudioClip[] clips) list.Add((like, Array.FindAll(clips, c => c != null)));
            // A splash picks one of several sounds.
            if (list.Count == 0) foreach (var s in GameBridge.Find(effect, "RandomSound"))
                if (GameBridge.Speaker(s, "source") is AudioSource like)
                    foreach (var name in new[] { "clips", "oneShotClips" }) if (GameBridge.Read(s, name) is AudioClip[] some && some.Length > 0) list.Add((like, Array.FindAll(some, c => c != null)));
            // Smaller effects simply start their own sound, and the biggest have one of those as well.
            if (list.Count == 0 || GameBridge.LoudestYield(effect) >= 2e5f) foreach (var s in effect.GetComponentsInChildren<AudioSource>(true)) if (s.clip != null && s.playOnAwake && !s.loop) list.Add((s, new[] { s.clip }));
            return list;
        }

        // ---- what each type of unit sounds like ----

        private List<Loop> LoopsOf(Track k, bool seated)
        {
            string key = k.ModelKey + "|" + k.Loadout + (firing.ContainsKey(k) ? "|fires" : "") + (beams.Has(k) ? "|laser" : "") + (seated ? "|seat" : "");
            if (types.TryGetValue(key, out var list)) return list;
            types[key] = list = new List<Loop>();
            if (!puppets.Models.TryGetValue(k.ModelKey, out var model) || model == null) return list;
            try { if (k.Kind == UnitKind.Missile) Rockets(model, list); else if (k.IsFlyer) { Engines(model, list, seated); if (!seated) Scrape(model, list); } else if (k.Kind == UnitKind.Vehicle) Wheels(model, list); else if (k.Kind == UnitKind.Ship) Hull(model, list); } catch (Exception e) { Plugin.Log.LogWarning("Some sounds of " + k.TypeLabel + " are missing: " + e.Message); }
            try { if (k.Kind != UnitKind.Missile && firing.ContainsKey(k)) Guns(model, k.Loadout, list); } catch (Exception e) { Plugin.Log.LogWarning("Gun sound of " + k.TypeLabel + " is missing: " + e.Message); }
            try { if (k.IsFlyer && k.Loadout.IndexOf("JATO", StringComparison.OrdinalIgnoreCase) >= 0) Boosters(k.Loadout, model, list); } catch (Exception e) { Plugin.Log.LogWarning("Rocket sound of " + k.TypeLabel + " is missing: " + e.Message); }
            try { if (beams.Has(k)) Rays(model, k.Loadout, list); } catch (Exception e) { Plugin.Log.LogWarning("Laser sound of " + k.TypeLabel + " is missing: " + e.Message); }
            return list;
        }

        private static void Add(List<Loop> list, AudioSource like, AudioClip clip, Func<Track, float, Ear, (float, float)> play, Func<Ear, float> doppler = null, float reach = 1f, float boost = 1f)
        {
            clip = clip != null ? clip : like != null ? like.clip : null;
            if (like != null && clip != null) list.Add(new Loop { Like = like, Clip = clip, Play = play, Doppler = doppler, Reach = reach, Boost = boost });
        }

        /// <summary>The tearing crackle behind a jet at high power is what one feels in the chest, so it is a little stronger than in the game.</summary>
        private const float Crackle = 2.1f;

        // Engines answer a little late, as in the game.
        private static float Power(Track k, float t)
        {
            if (t >= k.DestroyedAt) return 0f;
            if (power.TryGetValue(k, out var known) && known.T == t) return known.Now;
            // The throttle of an aircraft flown by the computer jumps from one position to another. An engine has mass and does not:
            // what is heard is the past two seconds, the last one most, without a single step.
            float sum = 0f, all = 0f; for (int i = 0; i < 32; i++) { float age = (i + 0.5f) / 32f, much = age * (1f - age) * (1f - age); all += much; sum += much * (k.ControlsAt(t - age * 2.2f, out var c) ? c.Throttle : 0.75f); }
            float now = Mathf.Clamp01(sum / all); power[k] = (t, now); return now;
        }
        private static readonly Dictionary<Track, (float T, float Now)> power = new Dictionary<Track, (float, float)>();

        private void Engines(GameObject model, List<Loop> list, bool seated)
        {
            // In the seat: the same machines, as the game recorded them from there, and nothing of what the air outside carries.
            string place = seated ? "interior" : "exterior";
            float V(object o, string n) => GameBridge.Value(o, n);
            foreach (var type in new[] { "Turbojet", "Turbofan" })
                foreach (var e in GameBridge.Find(model, type))
                {
                    float low = V(e, "turbineAudioBasePitch"), wide = V(e, "turbineAudioPitchRange"), loud = V(e, "turbineAudioVolume");
                    (float, float) Whine(Track k, float t, float share)
                    {
                        float rpm = 0.35f + 0.65f * Power(k, t);
                        return t >= k.DestroyedAt ? (0f, 1f) : (Mathf.Max(0.12f, (1f - Mathf.Pow(1f - rpm, 4f) - rpm * 0.95f) * 2.05f) * loud * share, low + (rpm - 0.3f) / 0.7f * wide);
                    }
                    Add(list, GameBridge.Speaker(e, "turbineSpoolAudio"), GameBridge.Clip(e, place + "SpoolSound"), (k, t, ear) => Whine(k, t, 1f));
                    if (!seated) Add(list, GameBridge.Speaker(e, "turbineIntakeAudio"), null, (k, t, ear) => Whine(k, t, 1f - ear.Behind));
                }
            // The game makes a propeller louder with the angle of its blades, which is not in a recording. Without that the CI-22 was too quiet, so it gets it here, and carries a little further.
            bool screw = GameBridge.Find(model, "ConstantSpeedProp").Any(); float much = screw ? seated ? 1.5f : 2.2f : 1f, carries = screw && !seated ? 1.6f : 1f;
            foreach (var a in GameBridge.Find(model, "Aircraft")) Air(a, list, seated);
            bool torn = false; float Mild(Ear ear) => 0.6f;
            foreach (var n in GameBridge.Find(model, "JetNozzle"))
                foreach (var a in GameBridge.List(n, "afterburners"))
                {
                    float from = V(a, "throttleStart"), to = V(a, "throttleEnd"), loud = V(a, "afterburnerVolume");
                    float Roar(Track k, float t, Ear ear) => Mathf.Clamp01((Power(k, t) - from) / Mathf.Max(1e-4f, to - from)) * loud * (seated ? 1f : ear.Behind);
                    Add(list, GameBridge.Speaker(a, "source"), GameBridge.Clip(a, place + "Sound"), (k, t, ear) => (Roar(k, t, ear), 1f), null, 1f, seated ? 1f : Crackle);
                    if (!seated) Add(list, GameBridge.Speaker(a, "distantSource"), null, (k, t, ear) => (Roar(k, t, ear), 1f), null, 1f, Crackle);
                    if (list.Count > 0 && !seated) list[list.Count - 1].Far = 1.6f;
                    if (seated || torn) continue; torn = true;
                    // The part of it that is felt in the feet. The game has nothing like it, so it is made, and one is enough for all engines of an aircraft.
                    float Fury(Track k, float t, Ear ear) => Mathf.Clamp01((Power(k, t) - from + 0.04f) / Mathf.Max(0.04f, (to - from) * 0.5f)) * Mathf.Lerp(0.05f, 1f, Mathf.SmoothStep(0f, 1f, (ear.Behind - 0.3f) / 0.5f));
                    list.Add(new Loop { Like = open, Clip = crackle, Play = (k, t, ear) => (Fury(k, t, ear) * (1f - Mathf.SmoothStep(0f, 1f, (ear.Distance - 500f) / 1500f)), 1f), Boost = 2f, Doppler = Mild });
                    list.Add(new Loop { Like = open, Clip = rolling, Play = (k, t, ear) => (Fury(k, t, ear) * Mathf.Lerp(0.25f, 1f, (ear.Distance - 500f) / 1500f), 1f), Boost = 1.9f, Doppler = Mild });
                }
            foreach (var e in GameBridge.Find(model, "TurbineEngine"))
            {
                float loud = V(e, "volume");
                Add(list, e.GetComponent<AudioSource>(), null, (k, t, ear) => (t >= k.DestroyedAt ? 0f : (0.25f + 0.75f * Power(k, t)) * loud, 1f), null, carries, much);
            }
            foreach (var e in GameBridge.Find(model, "DuctedFan"))
            {
                float calm = V(e, "unthrottledVolume"), full = V(e, "throttledVolume"), pitch = V(e, "pitch");
                Add(list, GameBridge.Speaker(e, "fanSource"), GameBridge.Clip(e, place + "Sound"), (k, t, ear) => (t >= k.DestroyedAt ? 0f : calm + Power(k, t) * full, pitch));
            }
            foreach (var e in GameBridge.Find(model, "PropFan"))
            {
                float loud = V(e, "volumeBase") + V(e, "rpmVolumePortion"), pitch = V(e, "pitchMultiplier") * V(e, "rpmPitchPortion");
                Add(list, GameBridge.Speaker(e, "source"), GameBridge.Clip(e, place + "Sound"), (k, t, ear) => (t >= k.DestroyedAt ? 0f : loud, pitch));
            }
            foreach (var e in GameBridge.Find(model, "ConstantSpeedProp"))
            {
                float loud = V(e, "volumeBase") + V(e, "rpmModifyVolume"), pitch = V(e, "pitchBase") + V(e, "rpmModifyPitch");
                Add(list, GameBridge.Speaker(e, "propAudio"), GameBridge.Clip(e, place + "Sound"), (k, t, ear) => (t >= k.DestroyedAt ? 0f : loud * (0.7f + 0.3f * Power(k, t)), pitch), null, carries, much);
            }
            foreach (var e in GameBridge.Find(model, "RotorShaft"))
            {
                float loud = V(e, "volume"), pitch = V(e, "pitch");
                Add(list, GameBridge.Speaker(e, "rotorSource"), GameBridge.Clip(e, place + "Sound"), (k, t, ear) => (t >= k.DestroyedAt ? 0f : loud, pitch));
            }
        }

        private static float Rpm(Track k, float t) => t >= k.DestroyedAt ? 0f : 0.35f + 0.65f * Power(k, t);

        /// <summary>The roar of the exhaust and the hiss of the intakes and the air, which make up most of what a jet sounds like. The numbers are the game's.</summary>
        private static void Air(Component a, List<Loop> list, bool seated)
        {
            float loud = GameBridge.Value(a, "flightSoundVolume"), low = GameBridge.Value(a, "turbineAirBasePitch"), wide = GameBridge.Value(a, "turbineAirPitchRange");
            if (!(GameBridge.Read(a, "useDirectionalAudio") is bool jet && jet))
            {
                if (seated) return;
                Add(list, GameBridge.Speaker(a, "distantAudio"), null, (k, t, ear) => (Mathf.Clamp01(Rpm(k, t) * 2f), 1.1f * Rpm(k, t)));
                return;
            }
            if (seated) { Add(list, GameBridge.Speaker(a, "turbineAirAudio"), GameBridge.Clip(a, "turbineAirInteriorSound"), (k, t, ear) => (Rpm(k, t) * Rpm(k, t), low + wide * Rpm(k, t))); return; }
            float Rush(Track k, float t) { float v = k.At(t).Vel.Length; return (0.5f + 0.5f * Power(k, t)) * Mathf.Min(v * v * 0.0001f, 1f) * loud; }
            float Ahead(Ear ear) => Mathf.Lerp(1f, 0.01f, ear.Behind);
            // A jet without an afterburner has only this to be heard by, and from a kilometre away it still drowns out a voice.
            bool burns = GameBridge.Find(a.gameObject, "JetNozzle").Any(n => GameBridge.List(n, "afterburners").Any()); void Farther() { if (list.Count > 0) list[list.Count - 1].Far = 1.5f; }
            Add(list, GameBridge.Speaker(a, "turbineAirAudio"), GameBridge.Clip(a, "turbineAirExteriorSound"), (k, t, ear) => (Rpm(k, t) * Rpm(k, t) * loud * ear.Within(526f), low + wide * Power(k, t)));
            Add(list, GameBridge.Speaker(a, "exhaustAirMinAudio"), null, (k, t, ear) => { float p = Power(k, t); return ((1f - Mathf.Pow(1f - p, 4f) - p) * 2.1f * ear.Behind * ear.Within(526f), 1f); });
            Add(list, GameBridge.Speaker(a, "exhaustAirMaxAudio"), null, (k, t, ear) => (Power(k, t) * ear.Behind * loud * ear.Within(1100f), 1f), ear => Mathf.Max(1f - 2f * ear.Behind, 0.01f), 1f, burns ? Crackle : 3.3f);
            Add(list, GameBridge.Speaker(a, "intakeAirAudio"), null, (k, t, ear) => (Rush(k, t) * (1f - ear.Behind) * ear.Within(1100f), 1f), ear => 1f - Ahead(ear));
            Add(list, GameBridge.Speaker(a, "intakeAirDistantAudio"), null, (k, t, ear) => (Rush(k, t) * (1f - ear.Behind) * (1f - ear.Within(526f)), 1f), ear => 1f - Ahead(ear), 1f, burns ? 2f : 4f); Farther();
            Add(list, GameBridge.Speaker(a, "exhaustAirDistantAudio"), null, (k, t, ear) => (Rush(k, t) * ear.Behind * (1f - ear.Within(526f)), 1f), Ahead, 1f, burns ? 3f : 5.5f); Farther();
        }

        /// <summary>A wreck, or an aircraft without wheels, that slides over the ground. The game plays this up to a hundred metres away; a camera with a long lens is further off.</summary>
        private void Scrape(GameObject model, List<Loop> list)
        {
            foreach (var a in GameBridge.Find(model, "Aircraft"))
            {
                var clip = GameBridge.Clip(a, "scrapeSound"); var like = a.GetComponentsInChildren<AudioSource>(true); if (clip == null || like.Length == 0) continue;
                var own = Speaker("Scrape"); own.minDistance = 20f; own.maxDistance = 700f; own.rolloffMode = AudioRolloffMode.Linear; own.outputAudioMixerGroup = like[0].outputAudioMixerGroup;
                list.Add(new Loop { Like = own, Clip = clip, Play = (k, t, ear) => (Crash.Slides(k, t, down.TryGetValue(k, out float hit) ? hit : float.NaN) * 0.35f * Settles(k, t), 0.8f) });
                return;
            }
        }

        /// <summary>The blow comes first. The scraping only rises when that has died away.</summary>
        private float Settles(Track k, float t) => Mathf.Clamp01((t - (down.TryGetValue(k, out float hit) ? hit : k.DestroyedAt) - 0.8f) / 1.6f);

        private static void Wheels(GameObject model, List<Loop> list)
        {
            foreach (var v in GameBridge.Find(model, "GroundVehicle"))
            {
                float low = GameBridge.Value(v, "engineMinPitch"), high = GameBridge.Value(v, "engineMaxPitch"), gain = GameBridge.Value(v, "enginePitchMult"), top = Mathf.Max(1f, GameBridge.Value(v, "topSpeedOnroad"));
                float Speeds(Track k, float t) => k.At(t).Vel.Length;
                // Heard from further off than in the game, where nobody watches a tank from fifty metres away.
                const float Reach = 2.2f;
                // The engine of a vehicle that was hit dies within two seconds.
                float Lives(Track k, float t) => !(t >= k.DestroyedAt) ? 1f : Mathf.Clamp01(1f - (t - k.DestroyedAt) * 0.5f);
                Add(list, GameBridge.Speaker(v, "engineIdleSound"), null, (k, t, ear) => (0.9f * Mathf.Clamp01(1f - (Speeds(k, t) - 2f) / 3f) * Lives(k, t), 1f), null, Reach);
                Add(list, GameBridge.Speaker(v, "engineDriveSound"), null, (k, t, ear) => { float pitch = Mathf.Clamp(Speeds(k, t) * gain / top, low, high); return ((0.7f + 0.3f * pitch) * Mathf.Clamp01((Speeds(k, t) - 1f) / 3f) * Lives(k, t), pitch * (0.5f + 0.5f * Lives(k, t))); }, null, Reach);
            }
        }

        private static void Hull(GameObject model, List<Loop> list)
        {
            float Alive(Track k, float t) => t >= k.DestroyedAt ? 0f : 1f;
            foreach (var p in GameBridge.Find(model, "ShipPropulsion"))
            {
                Add(list, GameBridge.Speaker(p, "engineSound"), null, (k, t, ear) => { float v = k.At(t).Vel.Length, pitch = Mathf.Min(0.5f + v * 0.005f + 0.35f * Mathf.Clamp01(v / 12f), 1.5f); return (pitch * Alive(k, t), pitch); });
                Add(list, GameBridge.Speaker(p, "thrustSound"), null, (k, t, ear) => (Mathf.Clamp01((k.At(t).Vel.Length - 1f) / 5f) * Alive(k, t), 1f));
            }
            foreach (var s in GameBridge.Find(model, "Ship"))
            {
                // There may be a dozen of them along the hull; two are enough to be heard.
                int n = 0; foreach (var o in GameBridge.List(s, "waterSounds")) if (n < 2 && o is AudioSource a && a != null) { n++; Add(list, a, null, (k, t, ear) => { float v = k.At(t).Vel.Length; return (Mathf.Clamp01(v * v * 0.005f), 1f); }); }
                n = 0; foreach (var o in GameBridge.List(s, "hullSounds")) if (n < 1 && o is AudioSource a && a != null) { n++; Add(list, a, null, (k, t, ear) => (0.25f + Mathf.Clamp01(k.At(t).Vel.Length * 0.05f), 1f)); }
            }
        }

        /// <summary>The rockets of a rocket-assisted take-off, heard for as long as they burn. Eight at once would only be louder than a loudspeaker can play, so two are enough.</summary>
        private void Boosters(string loadout, GameObject model, List<Loop> list)
        {
            var like = GameBridge.ArmsOf(model, loadout).Select((w, i) => (Weapon: w, Number: i)).Where(w => w.Weapon != null && GameBridge.Find(w.Weapon, "MountedJATO").Any()).ToList(); var which = like.Select(w => w.Number).ToList(); if (like.Count == 0) return;
            foreach (var (weapon, number) in new[] { like[0], like[like.Count - 1] }.Distinct())
            {
                var m = GameBridge.Find(weapon, "MountedJATO").First(); float wait = Mathf.Max(0f, GameBridge.Value(m, "ignitionDelay")), burns = Mathf.Max(0.5f, GameBridge.Value(m, "burnTime")); int own = number;
                float Age(Track k, float t) { float age = -1f; if (Rig.Boosted != null && Rig.Boosted(k, which).TryGetValue(own, out var times)) foreach (float s in times) if (t >= s + wait) age = t - s - wait; return age >= 0f && age <= burns && t < k.DestroyedAt ? age : -1f; }
                Add(list, GameBridge.Speaker(m, "audioSource"), null, (k, t, ear) => { float age = Age(k, t); return (age < 0f ? 0f : Mathf.Min(1f, (burns - age) / 0.3f), 1f); }, null, 1f, 1.4f); if (list.Count > 0) list[list.Count - 1].Far = 3f;
                list.Add(new Loop { Like = open, Clip = booster, Far = 0.85f, Boost = 1.05f, Doppler = ear => 0.7f, Play = (k, t, ear) => { float age = Age(k, t); return age < 0f ? (0f, 1f) : (Mathf.Min(1f, (burns - age) / 0.35f) * (0.6f + 0.4f * Mathf.Exp(-age * 1.6f)), 0.85f); } });
            }
        }

        private void Rockets(GameObject model, List<Loop> list)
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
                        float loud = Mathf.Min(1f, s.volume * 1.3f), pitch = s.pitch, until = s.loop ? to : from + s.clip.length;
                        list.Add(new Loop { Like = s, Clip = s.clip, Once = !s.loop, Since = k => k.Start + from, Boost = 1.35f, Far = s.loop ? 4f : 4.5f, Play = (k, t, ear) => (t >= k.Start + from && t <= k.Start + until ? loud : 0f, pitch) });
                    }
                    // Far off, the game's recordings are gone. What is left in reality is the tearing sound of the booster, for as long as it burns.
                    if (to - from > 0.3f) list.Add(new Loop { Like = open, Clip = booster, Far = 0.85f, Boost = 1.05f, Doppler = ear => 0.7f, Play = (k, t, ear) => { float s = t - k.Start - from, left = k.Start + to - t; return s < 0f || left < 0f || t > k.DestroyedAt ? (0f, 1f) : (Mathf.Min(1f, left / 0.35f) * (0.55f + 0.45f * Mathf.Exp(-s * 1.6f)), 0.92f + 0.2f * Mathf.Exp(-s * 2.5f)); } });
                }
                float low = GameBridge.Value(m, "basePitch"), wide = GameBridge.Value(m, "pitchRange"), top = Mathf.Max(1f, GameBridge.Value(m, "maxPitchSpeed"));
                Add(list, GameBridge.Speaker(m, "flightSound"), null, (k, t, ear) => { float fast = Mathf.Clamp01((k.At(t).Vel.Length - 50f) / top); return (Mathf.Min(fast, t - k.Start), wide * fast + low); });
            }
        }

        /// <summary>A laser weapon: the snap when it goes on, the hum for as long as it burns, and the relay when it goes off. In the game it is lost after fifty metres.</summary>
        private void Rays(GameObject model, string loadout, List<Loop> list)
        {
            foreach (var g in GameBridge.LasersOf(model, loadout))
            {
                AudioClip start = GameBridge.Clip(g, "fireStart"), going = GameBridge.Clip(g, "fireSustained"), end = GameBridge.Clip(g, "fireEnd"); float loud = Mathf.Max(0.8f, GameBridge.Value(g, "volume")), pitch = Mathf.Max(0.1f, GameBridge.Value(g, "pitch")), high = Mathf.Max(1f, GameBridge.Value(g, "startPitchMultiplier")), falls = Mathf.Max(1f, GameBridge.Value(g, "pitchFallRate"));
                var own = Speaker("Laser"); own.minDistance = 22f; own.maxDistance = 1500f; own.rolloffMode = AudioRolloffMode.Logarithmic; own.spread = 20f; own.outputAudioMixerGroup = mixer; float Slightly(Ear ear) => 0.35f;
                Lasers.Burst On(Track k, float t) { foreach (var b in beams.Of(k)) if (t >= b.From && t < b.To) return b; return null; }
                if (going != null) list.Add(new Loop { Like = own, Clip = going, Boost = 2.2f, Doppler = Slightly, Play = (k, t, ear) => { var b = On(k, t); if (b == null || t >= k.DestroyedAt) return (0f, pitch); float s = t - b.From; return (s < 0.2f ? 0f : Mathf.Min(1f, loud), Mathf.Max(pitch, pitch * high - (s - 0.2f) * falls)); } });
                IEnumerable<AudioClip> Edges(Track k, float a, float c) { foreach (var b in beams.Of(k)) { if (b.From > a && b.From <= c && start != null) yield return start; if (b.To > a && b.To <= c && end != null) yield return end; } }
                list.Add(new Loop { Like = own, Shots = Edges, Boost = 2f, Doppler = Slightly, Play = (k, t, ear) => { foreach (var b in beams.Of(k)) if (t > b.From - 0.1f && t < b.To + 2f) return (Mathf.Min(1f, loud), 1f); return (0f, 1f); } });
                return;
            }
        }

        private void Guns(GameObject model, string loadout, List<Loop> list)
        {
            foreach (var g in GameBridge.GunsOf(model, loadout))
            {
                // A round is over before its pitch could follow the aircraft, and the ear takes a full shift for a different gun.
                float Slightly(Ear ear) => 0.35f;
                const float Carries = 7f, Punch = 11f;   // the game mixes guns below the engines; next to a real one nothing else is heard
                var speakers = g.GetComponents<AudioSource>();
                if (speakers.Length == 0) continue;
                float loud = Mathf.Min(1f, GameBridge.Value(g, "volume") * 1.5f), pitch = GameBridge.Value(g, "pitch"), gap = 60f / Mathf.Clamp(GameBridge.Value(g, "fireRate"), 30f, 6000f);
                AudioClip start = GameBridge.Clip(g, "fireStart"), going = GameBridge.Clip(g, "fireSustained"), end = GameBridge.Clip(g, "fireEnd");
                bool At(Track k, float t, float rest) { if (firing.TryGetValue(k, out var bursts)) foreach (var b in bursts) if (t >= b.From && t <= b.To + rest) return true; return false; }
                if (speakers.Length > 1 && going != null)
                {
                    Add(list, speakers[1], going, (k, t, ear) => (At(k, t, 0.1f) ? loud : 0f, pitch), Slightly, Carries); list[list.Count - 1].Boost = Punch; list[list.Count - 1].Bang = true;
                    IEnumerable<AudioClip> Edges(Track k, float a, float b)
                    {
                        foreach (var x in firing[k]) { if (x.From > a && x.From <= b) yield return start; if (x.To + 0.1f > a && x.To + 0.1f <= b) yield return end; }
                    }
                    list.Add(new Loop { Like = speakers[0], Play = (k, t, ear) => (At(k, t, 3f) ? loud : 0f, pitch), Shots = Edges, Reach = Carries, Boost = Punch, Bang = true, Doppler = Slightly });
                }
                else if (GameBridge.Read(g, "fireSounds") is AudioClip[] single && single.Length > 0)
                {
                    IEnumerable<AudioClip> Each(Track k, float a, float b)
                    {
                        foreach (var x in firing[k])
                        {
                            if (b < x.From || a > x.To + gap) continue;
                            int first = Mathf.Max(0, Mathf.CeilToInt((a - x.From) / gap)), last = Mathf.FloorToInt((Mathf.Min(b, x.To + 0.001f) - x.From) / gap);
                            for (int i = first; i <= last; i++) if (x.From + i * gap > a || i == 0) { yield return single[(i * 7 + (int)(x.From * 10f)) % single.Length]; if (gap > 0.35f) yield return blow; }
                        }
                    }
                    list.Add(new Loop { Like = speakers[0], Play = (k, t, ear) => (At(k, t, 2f) ? loud : 0f, pitch), Shots = Each, Vary = GameBridge.Value(g, "pitchVariation"), Reach = Carries, Boost = gap > 0.35f ? Punch * 1.5f : Punch, Bang = true, Doppler = Slightly });
                }
                else continue;
                return;   // one is enough: the recording does not say which gun fired
            }
        }
    }
}
