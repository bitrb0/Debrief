using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The laser weapons of one model: the game's own beam, its glow at the muzzle, and the sparks and smoke where it burns. The game lights the
    /// beam by a script; here the recording says when it is on and where it ends.
    /// </summary>
    internal sealed class Laser
    {
        /// <summary>The lasers of the open replay.</summary>
        public static Lasers Fired;

        private Renderer beam; private Material glow; private float thick; private Color color; private ParticleSystem[] muzzle; private GameObject sparksLike, sparks; private ParticleSystem[] burning; private int number;

        public static List<Laser> In(GameObject model)
        {
            var found = new List<Laser>(); int n = 0;
            foreach (var s in GameBridge.Find(model, "Laser"))
            {
                if (!(GameBridge.Read(s, "beamRenderer") is Renderer beam) || beam == null) { n++; continue; }
                // Somebody may just be firing the one that this was copied from.
                beam.enabled = false; var own = new List<ParticleSystem>(); foreach (var o in GameBridge.List(s, "muzzleParticles")) if (o is ParticleSystem p && p != null) own.Add(p);
                found.Add(new Laser { beam = beam, thick = beam.transform.localScale.x, color = GameBridge.Read(s, "color") is Color c ? c : Color.red, muzzle = own.ToArray(), sparksLike = GameBridge.Read(s, "hitEffectPrefab") as GameObject, number = n++ });
            }
            return found;
        }

        /// <summary>The same one in a copy of the model.</summary>
        public Laser For(Func<Transform, Transform> place)
        {
            if (beam == null || !(place(beam.transform) is Transform at) || at == null || !(at.GetComponent<Renderer>() is Renderer own)) return null;
            return new Laser { beam = own, thick = thick, color = color, sparksLike = sparksLike, number = number, muzzle = Array.ConvertAll(muzzle, m => m != null && place(m.transform) is Transform t && t != null ? t.GetComponent<ParticleSystem>() : null) };
        }

        public void Show(Track k, float t, Vector3 origin)
        {
            if (beam == null) return; float power = 0f; Vec3 end = default; bool hits = false; Lasers.Burst burst = null; bool on = Fired != null && !(t >= k.DestroyedAt) && Fired.At(k, number, t, out power, out end, out hits, out burst);
            if (beam.enabled != on) beam.enabled = on;
            if (!on) { foreach (var p in muzzle) if (p != null && p.particleCount > 0) p.Clear(false); if (sparks != null && sparks.activeSelf) sparks.SetActive(false); return; }
            var at = beam.transform; Vector3 there = U.V(end) + origin; float far = Vector3.Distance(at.position, there); if (far < 0.1f) return;
            at.LookAt(there); at.localScale = new Vector3(thick, thick, far);
            if (glow == null) glow = beam.material;
            // Thinner air scatters less of the light, so high up the beam is fainter. The numbers are the game's.
            float air = Mathf.Exp(-Mathf.Max(0f, end.Y) / 8500f); glow.SetVector("_WorldOffset", origin); glow.SetColor("_Color", color * power * air * 5f);
            float since = t - burst.From; foreach (var p in muzzle) if (p != null) Steam(p, since);
            if (sparks == null && sparksLike != null)
            {
                sparks = Object.Instantiate(sparksLike, beam.transform.root, false); Shell.Strip(sparks); sparks.name = "Debrief laser hit"; burning = sparks.GetComponentsInChildren<ParticleSystem>(true);
            }
            if (sparks == null) return; bool burns = hits && power > 0.1f; if (sparks.activeSelf != burns) sparks.SetActive(burns); if (!burns) return;
            sparks.transform.position = there; foreach (var p in burning) if (p != null) Steam(p, since);
        }

        /// <summary>The same picture for the same moment, also when paused and backwards.</summary>
        private static void Steam(ParticleSystem p, float since)
        {
            var main = p.main; if (p.useAutoRandomSeed) { p.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); p.useAutoRandomSeed = false; p.randomSeed = 7; }
            // The game starts these again in every step for as long as the beam is on, so they never run out.
            if (!main.loop) main.loop = true; float back = Mathf.Min(since, 2.5f); p.Simulate(back, false, true); p.Pause(false);
        }

        public void Destroy() { if (glow != null) Object.Destroy(glow); }
    }
}
