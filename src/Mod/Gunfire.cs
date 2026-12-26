using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Gun rounds and the flashes at the muzzle and where they land.</summary>
    internal sealed class Gunfire
    {
        private const int Most = 400;
        private const float Flash = 0.035f;
        private readonly GameObject root = new GameObject("Debrief gunfire");
        private readonly List<GameObject> rounds = new List<GameObject>(), flashes = new List<GameObject>();
        private readonly List<Renderer> looks = new List<Renderer>();
        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private readonly Material flashLook;
        private readonly Mesh quad;
        private readonly GameObject model;
        private readonly float longest;

        public Gunfire(Recording rec, Mesh quad, Texture2D glow)
        {
            this.quad = quad; model = GameBridge.TracerModel;
            flashLook = new Material(U.FlatShader) { mainTexture = glow, renderQueue = 3002, color = new Color(2.4f, 1.6f, 0.8f, 0.8f) };
            foreach (var r in rec.Tracers) longest = Mathf.Max(longest, r.Seconds);
        }

        public void Destroy() { Object.Destroy(root); Object.Destroy(flashLook); foreach (var m in materials.Values) Object.Destroy(m); }

        public void Show(Recording rec, float t, Vector3 origin, Camera cam, Vector3 camVelocity)
        {
            int n = 0, f = 0;
            var list = rec.Tracers;
            // The rounds are in order of firing, so start at the first that can still be flying.
            int lo = 0, hi = list.Count; float since = t - longest - Flash;
            while (lo < hi) { int mid = (lo + hi) / 2; if (list[mid].Start < since) lo = mid + 1; else hi = mid; }
            Vector3 eye = cam.transform.position;
            for (int i = lo; i < list.Count && list[i].Start <= t && n < Most; i++)
            {
                var r = list[i]; float age = t - r.Start;
                if (age < Flash) Blink(f++, Muzzle(rec, r, t) + origin, Mathf.Clamp(r.Size * 0.18f, 0.2f, 1.5f), eye);
                if (age > r.Seconds) { if (age < r.Seconds + Flash) Blink(f++, U.V(r.To) + origin, Mathf.Clamp(r.Size * 0.35f, 0.3f, 2.5f), eye); continue; }
                Vector3 at = U.V(r.At(t)) + origin; float far = Vector3.Distance(at, eye);
                if (far * U.Closer > 15000f) continue;
                var fly = U.V((r.At(t + 0.02f) - r.At(t)) * 50f) - camVelocity;
                if (fly.sqrMagnitude < 1f) continue;
                var g = Round(n, new Color(r.R, r.G, r.B)); n++;
                float w = r.Size * 0.45f + Mathf.Sqrt(far) * 0.002f * cam.fieldOfView;   // the game's own rule for how thick a round looks
                g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fly));
                g.transform.localScale = new Vector3(w, w, fly.magnitude / 60f);
            }
            for (int i = n; i < rounds.Count; i++) if (rounds[i].activeSelf) rounds[i].SetActive(false);
            for (int i = f; i < flashes.Count; i++) if (flashes[i].activeSelf) flashes[i].SetActive(false);
        }

        /// <summary>The flash stays at the gun while the aircraft flies on.</summary>
        private static Vector3 Muzzle(Recording rec, Tracer r, float t)
        {
            Vector3 at = U.V(r.From);
            if (r.Shooter < 0 || r.Shooter >= rec.Tracks.Count || rec.Tracks[r.Shooter].Samples.Count == 0) return at;
            Core.Pose then = rec.Tracks[r.Shooter].At(r.Start), now = rec.Tracks[r.Shooter].At(t);
            return U.V(now.Pos) + U.Q(now.Rot) * (Quaternion.Inverse(U.Q(then.Rot)) * (at - U.V(then.Pos)));
        }

        private GameObject Round(int i, Color color)
        {
            if (i == rounds.Count)
            {
                GameObject g;
                if (model != null) { g = Object.Instantiate(model, root.transform); foreach (var c in g.GetComponentsInChildren<Collider>()) Object.Destroy(c); }
                else { g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(g.GetComponent<Collider>()); g.transform.SetParent(root.transform); }
                rounds.Add(g); looks.Add(g.GetComponentInChildren<Renderer>());
            }
            if (!rounds[i].activeSelf) rounds[i].SetActive(true);
            var look = looks[i];
            if (look == null) return rounds[i];
            if (!materials.TryGetValue(color, out var m))
            {
                m = model != null ? new Material(look.sharedMaterial) : new Material(U.FlatShader) { color = color };
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color);
                materials[color] = m;
            }
            if (look.sharedMaterial != m) look.sharedMaterial = m;
            return rounds[i];
        }

        private void Blink(int i, Vector3 at, float size, Vector3 eye)
        {
            if (i >= 60) return;
            if (i == flashes.Count)
            {
                var g = new GameObject("Flash"); g.transform.SetParent(root.transform);
                g.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = flashLook; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flashes.Add(g);
            }
            if (!flashes[i].activeSelf) flashes[i].SetActive(true);
            var away = at - eye;
            flashes[i].transform.SetPositionAndRotation(at, Quaternion.LookRotation(away.sqrMagnitude > 0.01f ? away : Vector3.forward));
            flashes[i].transform.localScale = Vector3.one * size;
        }
    }
}
