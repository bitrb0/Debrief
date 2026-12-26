using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>The game's own fires, smoke and bursts on damaged units, placed where the recording says they started.</summary>
    internal sealed class Fires
    {
        private const int Most = 10;
        private const float Reach = 9000f;

        private sealed class Fire
        {
            public Burning Source; public GameObject Effect; public Func<float, Core.Pose> Path; public float Until, Lasts = 60f;
            public bool Tried; public readonly List<Plume> Plumes = new List<Plume>(); public Light Light; public float Bright, LightFor; public Explosion Burst; public float Distance;
        }

        private readonly List<Fire> all = new List<Fire>(), near = new List<Fire>();
        private readonly HashSet<Fire> shown = new HashSet<Fire>();
        private readonly HashSet<string> missing = new HashSet<string>();
        private readonly Recording rec;
        private readonly Puppets puppets;
        private readonly Transform world;
        private readonly GameObject air = new GameObject("Debrief fires");

        public Fires(Recording rec, Puppets puppets, Transform world)
        {
            this.rec = rec; this.puppets = puppets; this.world = world;
            if (rec.Fires.Count == 0) return;
            var effects = GameBridge.DamageEffects();
            foreach (var b in rec.Fires)
                if (effects.TryGetValue(b.Effect, out var g)) all.Add(new Fire { Source = b, Effect = g });
                else if (missing.Add(b.Effect)) Plugin.Log.LogWarning("The game's effect '" + b.Effect + "' was not found, so it will not show.");
        }

        public void Destroy() { foreach (var f in all) f.Burst?.Destroy(); Object.Destroy(air); }

        /// <summary>Each game effect that makes a sound when it goes off, with when and where.</summary>
        public IEnumerable<(GameObject Effect, float T, Vector3 At)> Bursts() => all.Where(f => !GameBridge.IsFire(f.Effect)).Select(f => (f.Effect, f.Source.T, U.V(f.Source.Place)));

        public void Show(float t, Vector3 origin, Vector3 eye)
        {
            near.Clear();
            foreach (var f in all)
            {
                float age = t - f.Source.T;
                if (age < 0 || f.Tried && age > f.Lasts || age > 900f) continue;
                var at = f.Path != null ? U.V(f.Path(Mathf.Min(t, f.Until)).Pos) : U.V(f.Source.Place);
                f.Distance = (at - eye).sqrMagnitude;
                if (f.Distance < Reach * Reach) near.Add(f);
            }
            // A burning battlefield can hold hundreds of these; the closest ones matter.
            if (near.Count > Most) { near.Sort((a, b) => a.Distance.CompareTo(b.Distance)); near.RemoveRange(Most, near.Count - Most); }
            foreach (var f in shown) if (!near.Contains(f)) Hide(f);
            shown.Clear();
            foreach (var f in near)
            {
                if (!f.Tried) { f.Tried = true; try { Build(f); } catch (Exception e) { Plugin.Log.LogWarning("Effect '" + f.Source.Effect + "' failed: " + e); f.Plumes.Clear(); f.Lasts = 0; } }
                shown.Add(f);
                // One bad effect is no reason to end the whole replay.
                try { Show(f, t, origin); }
                catch (Exception e) { Plugin.Log.LogWarning("Effect '" + f.Source.Effect + "' failed: " + e); Hide(f); f.Plumes.Clear(); f.Burst = null; f.Light = null; f.Lasts = 0; }
            }
        }

        private static void Show(Fire f, float t, Vector3 origin)
        {
            f.Burst?.Show(t - f.Source.T);
            foreach (var p in f.Plumes) p.Show(t, origin);
            if (f.Light == null) return;
            bool on = t - f.Source.T < f.LightFor;
            f.Light.enabled = on;
            if (!on) return;
            f.Light.transform.position = U.V(f.Path(t).Pos) + origin;
            f.Light.intensity = f.Bright * Mathf.PerlinNoise(f.Source.T + t * 3f, 0.5f);
        }

        private static void Hide(Fire f)
        {
            f.Burst?.Show(-1f);
            foreach (var p in f.Plumes) p.Hide();
            if (f.Light != null) f.Light.enabled = false;
        }

        private void Build(Fire f)
        {
            var b = f.Source;
            if (!GameBridge.IsFire(f.Effect))
            {
                var at = Path(b, false)(b.T);
                f.Path = t => new Core.Pose { Pos = b.Place, Rot = Quat.Identity };
                f.Until = b.T; f.Lasts = 20f;
                f.Burst = new Explosion(f.Effect, puppets.Shelf, world, U.V(b.Place), U.Q(at.Rot), (uint)(b.T * 1000f));
                return;
            }
            var shell = Object.Instantiate(f.Effect, puppets.Shelf);
            shell.transform.localPosition = Vector3.zero; shell.transform.localRotation = Quaternion.identity;
            var script = GameBridge.Find(shell, "DamageParticles").First();
            bool upright = GameBridge.Read(script, "orientUpward") is bool u && u, stops = GameBridge.Read(script, "stopWhenParentCulled") is bool s && s;
            f.Path = Path(b, upright);
            float gone = LastMoment(b);
            var systems = new List<(ParticleSystem, float, float, float, float)>();
            foreach (var o in GameBridge.List(script, "systemBehaviours"))
                if (GameBridge.Read(o, "system") is ParticleSystem p && p != null)
                    systems.Add((p, GameBridge.Value(o, "fadeDuration"), GameBridge.Value(o, "increaseRateWithSpeed"), GameBridge.Value(o, "reduceOpacityWithSpeed"), GameBridge.Value(o, "reduceLifeWithSpeed")));
            f.Light = GameBridge.Read(script, "fireLight") as Light; f.LightFor = GameBridge.Value(script, "fireLifetime");
            if (f.Light != null) { f.Bright = f.Light.intensity; if (f.LightFor <= 0) f.LightFor = 30f; }
            Shell.Strip(shell); Shell.Quiet(shell);
            if (f.Light != null) f.Light.transform.SetParent(air.transform, true);
            float fastest = Mathf.Clamp(f.Path(b.T).Vel.Length, 0f, 400f);
            f.Until = b.T; f.Lasts = 0;
            foreach (var (system, fade, moreRate, lessOpacity, lessLife) in systems)
            {
                var main = system.main; var emission = system.emission;
                float length = main.loop && fade <= 0 ? 600f : main.duration, baseRate = emission.rateOverTime.Evaluate(0, 0.5f) + emission.rateOverDistance.Evaluate(0, 0.5f) * fastest, most = baseRate + fastest * moreRate;
                if (most < 0.01f) continue;
                float until = stops ? Mathf.Min(b.T + length, gone) : b.T + length;
                f.Until = Mathf.Max(f.Until, until); f.Lasts = Mathf.Max(f.Lasts, until - b.T + Mathf.Min(40f, main.startLifetime.Evaluate(0, 1f)));
                var path = f.Path;
                f.Plumes.Add(new Plume(system, system.transform, shell.transform, air.transform, path, b.T, until, (int)(b.T * 100f) + f.Plumes.Count, most, false, false, true, (t, chance) =>
                {
                    float speed = path(t).Vel.Length;
                    if (chance * most > baseRate + speed * moreRate) return default;
                    float left = fade > 0 ? Mathf.Clamp01((b.T + length - t) / fade) : 1f;
                    var puff = Plume.Puff.Of(left / (1f + lessOpacity * speed * 0.01f)); puff.Shorten = speed * lessLife;
                    return puff;
                }));
            }
            // In some of these effects the outermost object is itself a flame or smoke. That one lives on; an empty shell can go.
            if (!f.Plumes.Exists(p => p.Uses(shell))) Object.Destroy(shell);
        }

        private Track UnitOf(Burning b) => b.Unit >= 0 && b.Unit < rec.Tracks.Count && rec.Tracks[b.Unit].Samples.Count > 0 && rec.Tracks[b.Unit].Kind != UnitKind.Building ? rec.Tracks[b.Unit] : null;
        private float LastMoment(Burning b)
        {
            var unit = UnitOf(b); if (unit == null) return float.PositiveInfinity;
            var piece = b.Piece >= 0 && b.Piece < unit.Pieces.Count ? unit.Pieces[b.Piece] : null;
            return piece != null && piece.Path.Samples.Count > 0 ? piece.Path.LastSample : unit.End;
        }

        /// <summary>Where the effect is at any moment: on its unit, or on the piece of it that may have broken off.</summary>
        private Func<float, Core.Pose> Path(Burning b, bool upright)
        {
            var unit = UnitOf(b); var offset = U.V(b.Offset); var turn = U.Q(b.Turn);
            if (unit == null) { var fixedPose = new Core.Pose { Pos = b.Place, Rot = upright ? Quat.Identity : b.Turn }; return t => fixedPose; }
            var piece = b.Piece >= 0 && b.Piece < unit.Pieces.Count ? unit.Pieces[b.Piece] : null;
            Vector3 seat = Vector3.zero; Quaternion seatTurn = Quaternion.identity;
            if (piece != null && puppets.Models.TryGetValue(unit.ModelKey, out var model) && model != null)
                foreach (var (p, name) in GameBridge.PartsIn(model))
                    if (name == piece.Name)
                    {
                        var back = Quaternion.Inverse(model.transform.rotation);
                        seat = back * (p.transform.position - model.transform.position); seatTurn = back * p.transform.rotation;
                    }
            return t =>
            {
                bool loose = piece != null && piece.FliesAt(t);
                var on = loose ? piece.Path.At(t) : unit.At(t); var rot = U.Q(on.Rot); var pos = U.V(on.Pos);
                if (!loose) { pos += rot * seat; rot *= seatTurn; }
                pos += rot * offset; rot = upright ? Quaternion.identity : rot * turn;
                on.Pos = U.V(pos); on.Rot = new Quat(rot.x, rot.y, rot.z, rot.w);
                return on;
            };
        }
    }
}
