using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The doors of hangars and the lifts of carriers: they open for whoever appears inside, and close behind them.</summary>
    internal sealed class Gates
    {
        private sealed class Leaf { public Transform T; public Vector3 Angle, Pos, OpenAngle, OpenPos, WasAngle, WasPos; }
        private sealed class Door
        {
            public Track On; public Component Home; public Transform Spot; public List<Leaf> Leaves = new List<Leaf>(); public Gate Gate; public float Shown = -1f, Loud, Low = 1f, High = 1f, Room; public bool Lift, ByPace;
            public List<(Renderer, Light, bool)> Lamps = new List<(Renderer, Light, bool)>(); public AudioClip Moves;
        }
        private readonly List<Door> doors = new List<Door>(); private readonly Recording rec; private readonly HashSet<Track> known = new HashSet<Track>();
        private AudioSource motor; public int Count => doors.Count(d => d.Gate.Visits.Count > 0);

        public Gates(Recording rec, Vector3 origin)
        {
            this.rec = rec;
            foreach (var h in GameBridge.HangarsOnMap()) if (Read(h, h.transform) is Hatch x) Add(x, null, GameBridge.Value(GameBridge.Read(h, "doorState"), "openAmount"));
        }

        /// <summary>A building or ship that is only a look-alike brings its own doors.</summary>
        public void Add(Track k, List<Hatch> hatches) { if (hatches == null || k == null || !known.Add(k)) return; foreach (var h in hatches) if (h.Spot != null) Add(h, k); }

        /// <summary>One hangar as it was read from a model, before its scripts were taken out.</summary>
        internal sealed class Hatch { public Transform Spot; public Vector3 Place; public List<(Transform T, Vector3 Angle, Vector3 Pos)> Leaves = new List<(Transform, Vector3, Vector3)>(); public List<(Renderer, Light, bool)> Lamps = new List<(Renderer, Light, bool)>(); public float Speed, Room, Loud, Low, High; public bool Lift, ByPace; public AudioClip Moves;
            public Hatch For(Func<Transform, Transform> place)
            {
                var c = (Hatch)MemberwiseClone(); c.Spot = place(Spot); c.Leaves = new List<(Transform, Vector3, Vector3)>(); c.Lamps = new List<(Renderer, Light, bool)>();
                foreach (var l in Leaves) if (place(l.T) is Transform t && t != null) c.Leaves.Add((t, l.Angle, l.Pos));
                foreach (var (r, l, night) in Lamps) c.Lamps.Add((r != null && place(r.transform) is Transform a && a != null ? a.GetComponent<Renderer>() : null, l != null && place(l.transform) is Transform b && b != null ? b.GetComponent<Light>() : null, night));
                return c;
            }
        }

        public static List<Hatch> In(GameObject model) { var all = new List<Hatch>(); foreach (var h in GameBridge.Find(model, "Hangar")) if (Read(h, model.transform) is Hatch x) all.Add(x); return all; }

        private static Hatch Read(Component h, Transform root)
        {
            var spot = GameBridge.Place(h, "spawnTransform") ?? h.transform; var x = new Hatch { Spot = spot, Place = Quaternion.Inverse(root.rotation) * (spot.position - root.position), Speed = GameBridge.Value(h, "doorSpeed"), Room = GameBridge.Value(h, "clearDistance"), Loud = GameBridge.Value(h, "movingVolume"), Low = GameBridge.Value(h, "pitchMin"), High = GameBridge.Value(h, "pitchMax") };
            x.Lift = GameBridge.Read(h, "waitForOpenBeforeSpawn") is bool l && l; x.ByPace = GameBridge.Read(h, "speedPitch") is bool p && p; x.Moves = GameBridge.Clip(h, "movingSound");
            foreach (var d in GameBridge.List(h, "doors")) if (GameBridge.Place(d, "transform") is Transform t) x.Leaves.Add((t, GameBridge.Vector(d, "openAngle"), GameBridge.Vector(d, "openPos")));
            foreach (var o in GameBridge.List(h, "lights")) x.Lamps.Add((GameBridge.Read(o, "lightRenderer") as Renderer, GameBridge.Read(o, "light") as Light, GameBridge.Read(o, "onlyAtNight") is bool n && n));
            return x.Leaves.Count > 0 ? x : null;
        }

        /// <param name="ajar">How far it stands open right now in the match behind the replay.</param>
        private void Add(Hatch x, Track on, float ajar = 0f)
        {
            var d = new Door { On = on, Spot = x.Spot, Gate = new Gate(x.Speed), Lamps = x.Lamps, Moves = x.Moves, Loud = x.Loud, Low = x.Low, High = x.High, ByPace = x.ByPace, Lift = x.Lift };
            foreach (var (t, angle, pos) in x.Leaves) d.Leaves.Add(new Leaf { T = t, Angle = t.localEulerAngles - angle * ajar, Pos = t.localPosition - pos * ajar, WasAngle = t.localEulerAngles, WasPos = t.localPosition, OpenAngle = angle, OpenPos = pos });
            var still = x.Spot.position - GameBridge.Origin;
            // The place inside goes along with a ship, and its lift carries the aircraft up from where the deck is.
            d.Gate.Watch(rec.Tracks, t => { if (on == null) return U.V(still); var p = on.At(Mathf.Clamp(t, on.Start, on.LastSample)); return p.Pos + p.Rot.Rotate(U.V(x.Place)); }, x.Room, x.Lift);
            if (d.Gate.Visits.Count > 0 || on == null) doors.Add(d);
        }

        public void Show(float t, float pace, float volume, Vector3 ear, Func<string, AudioSource> speaker)
        {
            Door loud = null; float nearest = 260f, swift = 0f; bool dark = rec.Skies.Count > 0 && rec.SkyAt(t) is Sky s && (s.Hour < 6f || s.Hour > 18f);
            foreach (var d in doors)
            {
                if (d.Spot == null) continue; float open = d.Gate.At(t); if (d.Gate.Visits.Count == 0 && Mathf.Abs(d.Shown) < 1e-4f) continue;
                if (Mathf.Abs(open - d.Shown) > 1e-4f)
                {
                    d.Shown = open; foreach (var l in d.Leaves) if (l.T != null) { l.T.localEulerAngles = l.Angle + l.OpenAngle * open; l.T.localPosition = l.Pos + l.OpenPos * open; }
                }
                bool lit = open > 0.001f; foreach (var (r, l, night) in d.Lamps) { bool on = lit && (!night || dark); if (r != null && r.enabled != on) r.enabled = on; if (l != null && l.enabled != on) l.enabled = on; }
                float quick = Mathf.Abs(d.Gate.At(t + 0.1f) - d.Gate.At(t - 0.1f)) / 0.2f, far = Vector3.Distance(d.Spot.position, ear); if (quick < 0.002f) continue;
                if (d.Moves != null && far < nearest) { nearest = far; loud = d; swift = quick * d.Gate.Seconds * 0.7f; }
            }
            bool heard = loud != null && volume > 0.01f && pace > 0f && pace < 4.1f;
            if (!heard) { if (motor != null && motor.isPlaying) motor.Stop(); return; }
            if (motor == null) { motor = speaker("Hangar door"); motor.loop = true; motor.spatialBlend = 1f; motor.minDistance = 14f; motor.maxDistance = 300f; motor.rolloffMode = AudioRolloffMode.Logarithmic; motor.outputAudioMixerGroup = GameBridge.Mixer(false); }
            if (motor.clip != loud.Moves) { motor.Stop(); motor.clip = loud.Moves; }
            motor.transform.position = loud.Spot.position; motor.volume = Mathf.MoveTowards(motor.volume, Mathf.Clamp01(Mathf.Max(0.5f, loud.Loud) * Mathf.Clamp01(swift * 1.5f)) * volume, Time.unscaledDeltaTime * 3f); motor.pitch = Mathf.Clamp(pace, 0.4f, 1.6f) * (loud.ByPace ? Mathf.Lerp(loud.Low, loud.High, Mathf.Clamp01(swift)) : 1f); if (!motor.isPlaying) motor.Play();
        }

        /// <summary>The hangars of the map go on belonging to the match behind the replay, so they have to look as they did.</summary>
        public void Destroy()
        {
            foreach (var d in doors) if (d.On == null) { foreach (var l in d.Leaves) if (l.T != null) { l.T.localEulerAngles = l.WasAngle; l.T.localPosition = l.WasPos; } if (d.Shown > 0f) foreach (var (r, l, _) in d.Lamps) { if (r != null) r.enabled = false; if (l != null) l.enabled = false; } }
            doors.Clear(); if (motor != null) motor.Stop();
        }
    }
}
