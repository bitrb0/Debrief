using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What an explosion, a burning wreck and its debris look like from very far away. A fireball of 20 metres is one dot on the screen at 20 km, and in
    /// a picture that thin it is gone, although the eye would see the flash at once. So from a few kilometres on, the light and the smoke get at least a
    /// few dots of the screen. Close by, the game's own effects take over.
    /// </summary>
    internal sealed class Beacons
    {
        private const float Near = 2500f, Full = 7000f, Furthest = 150000f, Burns = 90f, Tail = 30f;
        private sealed class Wreck { public Track Of; public bool Flies; public readonly List<Piece> Pieces = new List<Piece>(); }

        private readonly GameObject root = new GameObject("Debrief beacons");
        private readonly List<(GameObject G, Material M, MeshRenderer R)> lights = new List<(GameObject, Material, MeshRenderer)>(); private readonly List<LineRenderer> smokes = new List<LineRenderer>();
        private readonly List<Wreck> wrecks = new List<Wreck>(); private readonly Mesh quad; private readonly Texture2D glow; private readonly Material line;
        private readonly Vector3[] buffer = new Vector3[24];
        private int usedLights, usedSmokes; private Vector3 eye, origin; private Quaternion face; private float dot;

        public Beacons(Recording rec, Mesh quad, Texture2D glow, Material line)
        {
            this.quad = quad; this.glow = glow; this.line = line;
            foreach (var k in rec.Tracks)
            {
                if (float.IsNaN(k.DestroyedAt) || k.Samples.Count == 0 || !k.IsFlyer && k.Kind != UnitKind.Ship && k.Kind != UnitKind.Vehicle) continue;
                var w = new Wreck { Of = k, Flies = k.IsFlyer };
                if (k.IsFlyer) foreach (var p in k.Pieces) if (w.Pieces.Count < 6 && p.Path.Samples.Count > 3 && p.Path.LastSample - p.Path.Start > 1.5f) w.Pieces.Add(p);
                wrecks.Add(w);
            }
            wrecks.Sort((a, b) => a.Of.DestroyedAt.CompareTo(b.Of.DestroyedAt));
        }

        public void Begin(Camera cam, Vector3 origin)
        {
            usedLights = usedSmokes = 0; eye = cam.transform.position; face = cam.transform.rotation; this.origin = origin; dot = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 1080f;
        }

        /// <summary>How much of this is needed at a distance: nothing close by, all of it far away.</summary>
        private float Needed(float far) => far > Furthest ? 0f : Mathf.InverseLerp(Near, Full, far * U.Closer);

        /// <summary>The flash of something that went off.</summary>
        /// <param name="big">Its size in metres.</param>
        /// <param name="dots">And in dots of the screen, at least.</param>
        public void Flash(Vector3 at, float age, float big, float dots, float lasts)
        {
            float hangs = lasts * 6f; if (age < 0f || age > hangs) return; int seed = Mathf.Abs((int)(at.x * 7f) ^ (int)(at.z * 13f)); at += origin; float far = Vector3.Distance(at, eye), need = Needed(far); if (need <= 0f) return;
            float size = Mathf.Max(big, dots * dot * far), u = age / lasts; Vector3 right = face * Vector3.right, up = face * Vector3.up;
            // One round spot looks painted on. Several small ones of different sizes, each a little off the middle, make a ball of fire with an uneven edge.
            for (int i = 0; i < Lobes; i++)
            {
                float way = (i + Any(seed, i) * 0.8f) / Lobes * 6.2831853f, off = i == 0 ? 0f : 0.16f + 0.16f * Any(seed, i + 20), own = i == 0 ? 1.45f : 0.7f + 0.5f * Any(seed, i + 40); var aside = (right * Mathf.Cos(way) + up * Mathf.Sin(way)) * (size * off);
                // First the smoke, which grows and hangs in the air after the fire is gone.
                float grown = Mathf.Sqrt(age / hangs), thick = Mathf.Clamp01(u * 1.6f) * (1f - age / hangs) * 0.5f, grey = 0.07f + 0.09f * grown;
                Light(at + aside * (0.6f + 0.9f * grown) + Vector3.up * (size * 0.5f * grown), size * own * (0.5f + 0.9f * grown), new Color(grey, grey * 0.96f, grey * 0.92f, thick * need), far, 3002);
                float heat = 1f - u / own; if (heat <= 0f) continue;
                // Yellow in the first moment, then orange, and dark red at the end.
                Light(at + aside * (0.45f + 0.75f * Mathf.Sqrt(u)), size * own * (0.45f + 0.35f * Mathf.Sqrt(u)), new Color(Mathf.Lerp(0.9f, 2.4f, heat), Mathf.Lerp(0.16f, 1.35f, heat * heat), Mathf.Lerp(0.03f, 0.4f, heat * heat * heat), Mathf.Clamp01(heat * 1.8f) * 0.85f * need), far, 3003);
            }
            if (age < 0.16f) Light(at, size * 0.55f, new Color(5f, 4.4f, 3.2f, (1f - age / 0.16f) * need), far, 3004);
        }
        private const int Lobes = 6;
        private static float Any(int seed, int n) { uint h = (uint)(seed * 73856093 ^ (n + 1) * 19349663); h ^= h >> 13; h *= 1274126177u; h ^= h >> 16; return (h & 0xFFFF) / 65535f; }

        /// <summary>The camera of a targeting pod shows what is there and nothing that was made larger for the eye. Its own picture is drawn between these two calls.</summary>
        public void Veil(bool on)
        {
            for (int i = 0; i < usedLights; i++) lights[i].R.forceRenderingOff = on; for (int i = 0; i < usedSmokes; i++) smokes[i].forceRenderingOff = on;
        }

        public void Show(float t)
        {
            foreach (var w in wrecks)
            {
                var k = w.Of; float age = t - k.DestroyedAt; if (age < 0f) break; if (age > Burns) continue;
                var p = k.At(Mathf.Min(t, k.LastSample)); var at = U.V(p.Pos); float far = Vector3.Distance(at + origin, eye), need = Needed(far); if (need <= 0f) continue;
                Flash(U.V(k.At(k.DestroyedAt).Pos), age, Mathf.Clamp(k.Size, 8f, 60f), w.Flies ? 10f : 7f, w.Flies ? 1.7f : 1.2f);
                float fade = Mathf.Clamp01((Burns - age) / 20f), flicker = 0.75f + 0.5f * Mathf.PerlinNoise(t * 9f, k.Index * 0.37f);
                Light(at + origin, Mathf.Max(k.Size * 0.35f, (w.Flies ? 2.4f : 1.8f) * dot * far) * (0.8f + 0.2f * flicker), new Color(2.6f * flicker, 1.05f * flicker, 0.25f, fade * need), far, 3003);
                if (!w.Flies) continue;
                Smoke(k, k.DestroyedAt, Mathf.Min(t, k.LastSample), t, Tail, 4.5f, need * 0.8f);
                foreach (var x in w.Pieces)
                {
                    var path = x.Path; float since = t - path.Start; if (since < 0f || since > 25f || !x.FliesAt(t)) continue;
                    var there = U.V(path.At(Mathf.Min(t, path.LastSample)).Pos) + origin; float away = Vector3.Distance(there, eye), cool = Mathf.Clamp01(1f - since / 25f);
                    if (t < path.LastSample + 1f) Light(there, 1.5f * dot * away, new Color(2.2f * flicker, 0.85f * flicker, 0.2f, cool * need), away, 3003);
                    Smoke(path, path.Start, Mathf.Min(t, path.LastSample), t, 8f, 2f, need * cool * 0.6f);
                }
            }
        }

        public void End()
        {
            for (int i = usedLights; i < lights.Count; i++) if (lights[i].G.activeSelf) lights[i].G.SetActive(false);
            for (int i = usedSmokes; i < smokes.Count; i++) if (smokes[i].gameObject.activeSelf) smokes[i].gameObject.SetActive(false);
        }

        private void Light(Vector3 at, float size, Color c, float far, int order)
        {
            if (c.a <= 0.01f || usedLights >= 260) return;
            if (usedLights == lights.Count)
            {
                var g = new GameObject("Beacon"); g.transform.SetParent(root.transform); g.AddComponent<MeshFilter>().sharedMesh = quad; var r = g.AddComponent<MeshRenderer>();
                var m = new Material(U.FlatShader) { mainTexture = glow, renderQueue = 3003 }; r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; lights.Add((g, m, r));
            }
            var (o, look, _) = lights[usedLights++]; if (look.renderQueue != order) look.renderQueue = order; if (!o.activeSelf) o.SetActive(true);
            // A little towards the camera, so that the ground it lies on does not cut it in half.
            o.transform.SetPositionAndRotation(Vector3.MoveTowards(at, eye, Mathf.Min(size * 2f, far * 0.3f)), face); o.transform.localScale = Vector3.one * size; look.color = c;
        }

        /// <summary>A dark streak along the way it fell.</summary>
        private void Smoke(Track way, float from, float newest, float now, float tail, float dots, float strong)
        {
            float oldest = Mathf.Max(from, now - tail); if (newest - oldest < 0.1f || usedSmokes >= 40) return;
            if (usedSmokes == smokes.Count)
            {
                var g = new GameObject("Far smoke"); g.transform.SetParent(root.transform); var l = g.AddComponent<LineRenderer>(); l.sharedMaterial = line; l.useWorldSpace = true; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.receiveShadows = false; smokes.Add(l);
            }
            var s = smokes[usedSmokes++]; if (!s.gameObject.activeSelf) s.gameObject.SetActive(true);
            for (int i = 0; i < buffer.Length; i++) buffer[i] = U.V(way.At(Mathf.Lerp(newest, oldest, i / (buffer.Length - 1f))).Pos) + origin;
            s.positionCount = buffer.Length; s.SetPositions(buffer); float one = dot * Vector3.Distance(buffer[0], eye);
            s.startWidth = Mathf.Max(3f, one * dots * 0.45f); s.endWidth = Mathf.Max(9f, one * dots);
            s.startColor = new Color(0.09f, 0.08f, 0.07f, strong); s.endColor = new Color(0.2f, 0.19f, 0.18f, 0f);
        }

        public void Destroy() { foreach (var (_, m, _) in lights) Object.Destroy(m); Object.Destroy(root); }
    }
}
