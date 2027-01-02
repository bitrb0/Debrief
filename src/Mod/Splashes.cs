using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The game's own water splashes, where aircraft, their pieces and shot down missiles fall into the water.</summary>
    internal sealed class Splashes
    {
        private const int Most = 24;
        private const float Reach = 9000f;

        private sealed class Spray { public Splash What; public GameObject Effect; public Explosion Real; public float Lasts, Distance; public bool Tried; }

        private readonly List<Spray> all = new List<Spray>(), near = new List<Spray>();
        private readonly HashSet<Spray> shown = new HashSet<Spray>();
        private readonly Transform world, shelf;

        /// <param name="ready">Found while the recording was read, or null.</param>
        public Splashes(Recording rec, Puppets puppets, Transform world, List<Splash> ready)
        {
            this.world = world; shelf = puppets.Shelf;
            GameObject big = GameBridge.Splash, small = GameBridge.SmallSplash;
            if (big == null) return;
            var origin = GameBridge.Origin; float top = GameBridge.HighestWater;
            foreach (var s in ready ?? Splash.Find(rec, top, p => p.Y < top ? GameBridge.Water(U.V(p) + origin) - origin.y : 0f))
                all.Add(new Spray { What = s, Effect = s.Small && small != null ? small : big });
        }

        public int Count => all.Count;
        public void Destroy() { foreach (var s in all) s.Real?.Destroy(); }

        /// <summary>What can be heard, with when and where.</summary>
        public IEnumerable<(GameObject Effect, float T, Vector3 At)> Between(float from, float to)
        {
            foreach (var s in all) { if (s.What.T > to) yield break; if (s.What.T >= from && Wet(s)) yield return (s.Effect, s.What.T, U.V(s.What.Place)); }
        }

        public void Show(float t, Vector3 eye)
        {
            near.Clear();
            foreach (var s in all)
            {
                float age = t - s.What.T;
                if (age < 0f) break;
                if (age > (s.Tried ? s.Lasts : 20f)) continue;
                s.Distance = U.Looks(U.V(s.What.Place) - eye);
                if (s.Distance < Reach * Reach) near.Add(s);
            }
            if (near.Count > Most) { near.Sort((a, b) => a.Distance.CompareTo(b.Distance)); near.RemoveRange(Most, near.Count - Most); }
            foreach (var s in shown) if (!near.Contains(s)) s.Real?.Show(-1f);
            shown.Clear();
            // Making one takes a moment, so a big crash is spread over a few frames.
            int fresh = 0;
            foreach (var s in near)
            {
                if (!s.Tried) { if (!Wet(s)) continue; if (fresh++ >= 3) continue; Build(s); }
                if (s.Real == null) continue;
                shown.Add(s); s.Real.Show(t - s.What.T);
            }
        }

        private readonly Dictionary<Spray, bool> wet = new Dictionary<Spray, bool>();
        /// <summary>The sea goes on below the land, so make sure that there is no ground above it here.</summary>
        private bool Wet(Spray s)
        {
            if (wet.TryGetValue(s, out bool known)) return known;
            Vector3 at = U.V(s.What.Place) + world.position; bool land = false;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 3000f, Vector3.down, 2999.8f, ~0, QueryTriggerInteraction.Ignore)) land |= hit.rigidbody == null;
            if (land) { s.Tried = true; s.Lasts = 0f; }
            return wet[s] = !land;
        }

        private void Build(Spray s)
        {
            s.Tried = true; s.Lasts = 3f;
            foreach (var p in s.Effect.GetComponentsInChildren<ParticleSystem>(true)) { var m = p.main; s.Lasts = Mathf.Max(s.Lasts, Mathf.Min(20f, m.duration + m.startDelay.constantMax + m.startLifetime.constantMax)); }
            try { s.Real = new Explosion(s.Effect, shelf, world, U.V(s.What.Place), Quaternion.LookRotation(Vector3.up + U.V(s.What.Drift) * 0.1f), (uint)(s.What.T * 1000f) + (uint)Mathf.Abs((int)s.What.Place.X)); }
            catch (Exception e) { s.Lasts = 0f; Plugin.Log.LogWarning("A water splash failed: " + e.Message); }
        }
    }
}
