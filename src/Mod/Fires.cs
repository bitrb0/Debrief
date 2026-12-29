using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The game's own fires, smoke and bursts on damaged units, placed where the recording says they started. Unity runs the
    /// fires as it does in the game, with their own drag, wind and growth, only on the replay's clock.
    /// </summary>
    internal sealed class Fires
    {
        // Bursts and fires each have a limit of their own, so that a burning convoy cannot use up the room for the next hit.
        private const int MostBursts = 40, MostBlazes = 40, MostFar = 12;
        /// <summary>How long the fires may take in one frame, in milliseconds. After a jump there is much to work out, and that is spread over many frames.</summary>
        private const double Budget = 3.5, Paused = 14;
        /// <summary>How long a dead vehicle goes on burning. The game puts the fire out when it takes the vehicle away, after ten seconds or so.</summary>
        private const float Smoulders = 75f;
        private const float Reach = 9000f, Horizon = 30000f;   // everything within the first; within the second only what is in the picture

        private sealed class Fire
        {
            public Burning Source; public GameObject Effect; public Func<float, Core.Pose> Path; public float Lasts = 60f, Distance, Rank; public bool Burns;
            public bool Tried; public Blaze Blaze; public Explosion Burst;
        }

        private readonly List<Fire> all = new List<Fire>(), near = new List<Fire>();
        private readonly HashSet<Fire> shown = new HashSet<Fire>();
        private readonly HashSet<string> missing = new HashSet<string>();
        private readonly Recording rec;
        private readonly Puppets puppets;
        private readonly Transform world;
        private readonly Vector3 wind = GameBridge.Wind;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch(); private double budget; private float before = float.NaN;
        private bool Late() => !Pulse.Rendering && watch.Elapsed.TotalMilliseconds > budget;

        public Fires(Recording rec, Puppets puppets, Transform world)
        {
            this.rec = rec; this.puppets = puppets; this.world = world;
            if (rec.Fires.Count == 0) return;
            var effects = GameBridge.DamageEffects();
            foreach (var b in rec.Fires)
                if (effects.TryGetValue(b.Effect, out var g)) { if (b.Place.Y > -0.5f || GameBridge.IsFire(g)) all.Add(new Fire { Source = b, Effect = g, Burns = GameBridge.IsFire(g), Lasts = GameBridge.IsFire(g) ? 60f : 25f }); }   // under water the game shows a splash instead
                else if (missing.Add(b.Effect)) Plugin.Log.LogWarning("The game's effect '" + b.Effect + "' was not found, so it will not show.");
        }

        public void Destroy() { foreach (var f in all) { f.Burst?.Destroy(); f.Blaze?.Destroy(); } }

        /// <summary>Each game effect that makes a sound when it goes off, with when and where.</summary>
        public IEnumerable<(GameObject Effect, float T, Vector3 At)> Bursts() => all.Where(f => !GameBridge.IsFire(f.Effect)).Select(f => (f.Effect, f.Source.T, U.V(f.Source.Place)));

        public void Show(float t, Vector3 eye, Vector3 sight, float lens)
        {
            near.Clear(); float edge = Mathf.Cos(Mathf.Min(80f, lens * 1.1f + 4f) * Mathf.Deg2Rad);
            foreach (var f in all)
            {
                float age = t - f.Source.T;
                if (age < 0 || (f.Tried || !f.Burns) && age > f.Lasts || age > 900f) continue;
                var at = f.Path != null ? U.V(f.Path(t).Pos) : U.V(f.Source.Place);
                f.Distance = U.Looks(at - eye);
                bool seen = Vector3.Dot((at - eye).normalized, sight) > edge, far = f.Distance > Reach * Reach; if (f.Distance > Horizon * Horizon || far && !seen) continue;
                // What has just been hit matters more than what is a little closer.
                f.Rank = f.Distance * (age < 6f ? 0.1f : 1f);
                // What is in the picture comes first, and what already burns there does not go out for something a little closer.
                if (seen && !far) f.Rank *= 0.02f;
                if (shown.Contains(f)) f.Rank *= 0.3f;
                near.Add(f);
            }
            if (near.Count > MostFar)
            {
                near.Sort((a, b) => a.Rank.CompareTo(b.Rank)); int distant = 0; near.RemoveAll(f => f.Distance > Reach * Reach && ++distant > MostFar);
            }
            // A burning battlefield can hold hundreds of these; the closest ones matter.
            if (near.Count > MostBlazes)
            {
                near.Sort((a, b) => a.Rank.CompareTo(b.Rank)); int bursts = 0, blazes = 0;
                near.RemoveAll(f => f.Burns ? ++blazes > MostBlazes : ++bursts > MostBursts);
            }
            foreach (var f in shown) if (!near.Contains(f)) Hide(f);
            shown.Clear();
            // What is in the picture comes first. Those that go on from the frame before take next to no time and are never left out.
            near.Sort((x, y) => x.Rank.CompareTo(y.Rank)); budget = t == before ? Paused : Budget; before = t; watch.Restart();
            foreach (var f in near)
            {
                shown.Add(f); float age = t - f.Source.T; double since = Cost.Now; bool made = f.Tried;
                // One bad effect is no reason to end the whole replay.
                try
                {
                    if (!f.Tried) { if (Late() && age > 0.3f) continue; f.Tried = true; Build(f); }
                    if (f.Burst != null && (f.Burst.Follows(age) || age < 0.3f || !Late())) f.Burst.Show(age, eye + world.position);
                    if (f.Blaze != null && f.Blaze.Backwards(t)) f.Blaze.Rewind(t, Late);
                    else if (f.Blaze != null && (f.Blaze.Follows(t) || age < 0.3f || !Late())) f.Blaze.Show(t, Late);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Effect '" + f.Source.Effect + "' failed: " + e);
                    f.Burst?.Destroy(); f.Blaze?.Destroy(); f.Burst = null; f.Blaze = null; f.Lasts = 0;
                }
                Cost.One(since, (made ? "showing " : "making ") + f.Source.Effect + " of " + age.ToString("0.0") + " s");
            }
        }

        /// <summary>Makes one fire or burst that starts within the next seconds, so that it does not hold up the picture when it does.</summary>
        public bool Ahead(float t, Vector3 eye)
        {
            foreach (var f in all)
            {
                if (f.Tried || f.Source.T <= t || f.Source.T > t + 8f || U.Looks(U.V(f.Source.Place) - eye) > Reach * Reach) continue;
                f.Tried = true;
                try { Build(f); Hide(f); } catch (Exception e) { f.Burst?.Destroy(); f.Blaze?.Destroy(); f.Burst = null; f.Blaze = null; f.Lasts = 0; Plugin.Log.LogWarning("Effect '" + f.Source.Effect + "' failed: " + e.Message); }
                return true;
            }
            return false;
        }

        private static void Hide(Fire f) { f.Burst?.Show(-1f); f.Blaze?.Hide(); }

        private void Build(Fire f)
        {
            var b = f.Source;
            if (!GameBridge.IsFire(f.Effect))
            {
                var at = Path(b, false)(b.T);
                f.Path = t => new Core.Pose { Pos = b.Place, Rot = Quat.Identity };
                f.Lasts = 2f;
                foreach (var p in f.Effect.GetComponentsInChildren<ParticleSystem>(true)) { var m = p.main; f.Lasts = Mathf.Max(f.Lasts, Mathf.Min(25f, m.duration + m.startDelay.constantMax + m.startLifetime.constantMax)); }
                f.Burst = new Explosion(f.Effect, puppets.Shelf, world, U.V(b.Place), U.Q(at.Rot), (uint)(b.T * 1000f));
                return;
            }
            f.Path = Path(b, GameBridge.Read(GameBridge.Find(f.Effect, "DamageParticles").First(), "orientUpward") is bool u && u);
            f.Blaze = new Blaze(f.Effect, puppets.Shelf, world, f.Path, b.T, LastMoment(b), wind);
            f.Lasts = f.Blaze.Lasts;
        }

        private Track UnitOf(Burning b) => b.Unit >= 0 && b.Unit < rec.Tracks.Count && rec.Tracks[b.Unit].Samples.Count > 0 && rec.Tracks[b.Unit].Kind != UnitKind.Building ? rec.Tracks[b.Unit] : null;
        private float LastMoment(Burning b)
        {
            var unit = UnitOf(b); if (unit == null) return float.PositiveInfinity;
            var piece = b.Piece >= 0 && b.Piece < unit.Pieces.Count ? unit.Pieces[b.Piece] : null;
            if (unit.Kind == UnitKind.Vehicle) return float.IsPositiveInfinity(unit.End) ? unit.End : Mathf.Max(unit.End, b.T + Smoulders);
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
