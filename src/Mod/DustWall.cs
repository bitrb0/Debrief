using System;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The wall of dust that a big shock wave tears off the ground. It runs outwards along the land, over hills and through valleys, and as white spray over
    /// water. Everything follows from how long ago the explosion was, so it runs back in when time does.
    /// </summary>
    internal sealed class DustWall
    {
        private const int Ways = 72, Rows = 40, Around = 150, Layers = 5, Many = Around * Layers;
        private static Texture2D billow; private readonly float radius, start, speed; private readonly Vector3 at; private readonly GameObject shell; private readonly Mesh mesh; private readonly Material look; private readonly float[] high = new float[Ways * Rows], wet = new float[Ways * Rows]; private bool known;
        private readonly Vector3[] points = new Vector3[Many * 4]; private readonly Color[] colors = new Color[Many * 4]; private readonly Transform world;

        /// <param name="at">Where the explosion is on the map.</param> <param name="start">How wide it is at first, in metres.</param>
        public DustWall(Transform world, Vector3 at, float start, float radius, float speed)
        {
            this.world = world; this.at = at; this.start = start; this.radius = radius; this.speed = speed; if (billow == null) billow = Paint();
            mesh = new Mesh { name = "Debrief dust wall", hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); var places = new Vector2[Many * 4]; var faces = new int[Many * 6];
            for (int i = 0; i < Many; i++)
            {
                int p = (int)(Chance(i, 1) * 3.999f); bool turned = Chance(i, 2) > 0.5f; for (int k = 0; k < 4; k++) places[i * 4 + k] = new Vector2(((p & 1) + ((k & 1) == 1 != turned ? 0.995f : 0.005f)) * 0.5f, ((p >> 1) + ((k >> 1) == 1 ? 0.995f : 0.005f)) * 0.5f);
                int f = i * 6, v = i * 4; faces[f] = v; faces[f + 1] = v + 2; faces[f + 2] = v + 1; faces[f + 3] = v + 1; faces[f + 4] = v + 2; faces[f + 5] = v + 3;
            }
            mesh.vertices = points; mesh.uv = places; mesh.colors = colors; mesh.SetTriangles(faces, 0, false); look = new Material(U.FlatShader) { mainTexture = billow, renderQueue = 3001, hideFlags = HideFlags.HideAndDontSave };
            shell = new GameObject("Dust wall"); shell.transform.SetParent(world, false); shell.transform.localPosition = at; shell.AddComponent<MeshFilter>().sharedMesh = mesh; var r = shell.AddComponent<MeshRenderer>(); r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; shell.SetActive(false);
        }
        /// <summary>For how long there is something to see.</summary>
        public float Lasts => (radius - start) / speed + 14f;
        private static float Chance(int i, int salt) { uint h = (uint)i * 2654435761u + (uint)salt * 668265263u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFF) / 1048576f; }

        private static Texture2D Paint()
        {
            const int n = 256, half = n / 2; var c = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int which = x / half + y / half * 2; float u = (x % half + 0.5f) / half * 2f - 1f, v = (y % half + 0.5f) / half * 2f - 1f, own = which * 5.3f;
                // Like a head of cauliflower: round lumps with dark folds, lighter towards the top.
                float a = Grain.At(u * 1.1f + own, v * 1.1f, 1.7f), b = Grain.At(u * 2.6f + own, v * 2.6f, 4.1f), d = Grain.At(u * 6f + own, v * 6f, 8.3f), lump = 1f - Mathf.Abs(b * 2f - 1f), edge = 1f - Mathf.Sqrt(u * u + v * v) + (a - 0.5f) * 0.55f + (b - 0.5f) * 0.35f + (d - 0.5f) * 0.14f - 0.10f;
                float rim = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 6f), solid = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.42f)) * rim, bright = 0.62f + 0.22f * lump + 0.12f * v + 0.16f * (d - 0.5f); byte g = (byte)(Mathf.Clamp01(bright) * 255f); c[y * n + x] = new Color32(g, g, g, (byte)(solid * 255f));
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "Debrief dust", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; t.SetPixels32(c); t.Apply(true, true); return t;
        }

        private void Survey()
        {
            known = true; var here = at + world.position; int hits = 0;
            for (int w = 0; w < Ways; w++) for (int r = 0; r < Rows; r++)
            {
                float turn = w * Mathf.PI * 2f / Ways, far = radius * (r + 0.5f) / Rows; var p = new Vector3(here.x + Mathf.Sin(turn) * far, here.y, here.z + Mathf.Cos(turn) * far); float y = float.MinValue, sea = GameBridge.Water(p);
                if (Physics.Raycast(new Vector3(p.x, 9000f, p.z), Vector3.down, out var hit, 14000f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore)) { y = hit.point.y; hits++; }
                int n = w * Rows + r; wet[n] = sea > y ? 1f : 0f; high[n] = Mathf.Max(y, sea) - here.y;
            }
            if (hits == 0) Plugin.Log.LogInfo("A shock wave ran over water only.");
        }
        private float Read(float[] from, float turn, float far)
        {
            float w = Mathf.Repeat(turn / (Mathf.PI * 2f), 1f) * Ways, r = Mathf.Clamp(far / radius * Rows - 0.5f, 0f, Rows - 1.001f); int i = (int)w % Ways, j = (int)r, k = (i + 1) % Ways; w -= (int)w; r -= j;
            return Mathf.Lerp(Mathf.Lerp(from[i * Rows + j], from[i * Rows + j + 1], r), Mathf.Lerp(from[k * Rows + j], from[k * Rows + j + 1], r), w);
        }

        public void Show(float t, Vector3 eye)
        {
            bool on = t >= 0f && t < Lasts; if (shell.activeSelf != on) shell.SetActive(on); if (!on) return; if (!known) Survey();
            var from = eye - at - world.position; var sun = RenderSettings.sun; float day = sun != null && sun.isActiveAndEnabled ? Mathf.Max(0f, -sun.transform.forward.y) : 0f; Color shine = sun != null && sun.isActiveAndEnabled ? sun.color.linear * sun.intensity : Color.black; var ways = new[] { Vector3.up }; var sky = new Color[1]; RenderSettings.ambientProbe.Evaluate(ways, sky); if (sky[0].maxColorComponent < 0.0001f) sky[0] = RenderSettings.ambientLight.linear;
            var lit = shine * (0.10f + 0.22f * Mathf.Sqrt(day)) + sky[0] * 0.8f; float over = (radius - start) / speed;
            for (int i = 0; i < Many; i++)
            {
                // The first layers run with the wave itself, the later ones are what it leaves hanging behind it.
                int layer = i / Around; float a = Chance(i, 3), b = Chance(i, 4), c = Chance(i, 5), turn = (i % Around + a * 0.9f) * Mathf.PI * 2f / Around, late = layer < 2 ? 0f : (layer - 1 + b) * 0.45f, front = Mathf.Min(start + speed * Mathf.Min(t, over) , radius), back = layer < 2 ? b * (12f + front * 0.018f) : front * (0.02f + 0.035f * late), stay = Mathf.Max(0f, t - over), far = Mathf.Max(1f, front - back + stay * 14f * (1f - 0.4f * b));
                float wide = (22f + front * 0.050f) * (layer < 2 ? 0.75f + 0.6f * c : 1.05f + 0.8f * c) * (1f + stay * 0.05f), tall = wide * (layer < 2 ? 0.62f : 0.85f), sea = Read(wet, turn, far), y = Read(high, turn, far);
                float fade = Mathf.Clamp01(t * 4f) * (1f - 0.72f * front / radius) * Mathf.Clamp01(1f - stay / (7f + 7f * b)) * (layer < 2 ? 0.80f : 0.55f - 0.08f * layer); if (y > 400f && at.y < y - 1500f) fade = 0f;
                var foot = new Vector3(Mathf.Sin(turn) * far, y + tall * 0.34f, Mathf.Cos(turn) * far); var to = foot - from; to.y *= 0.6f; var right = Vector3.Cross(Vector3.up, to).normalized; var up = Vector3.Slerp(Vector3.up, Vector3.Cross(to, right).normalized, 0.75f); float near = to.magnitude / Mathf.Max(1f, wide); fade *= Mathf.Clamp01(near * 1.5f - 0.3f);
                var col = Color.Lerp(new Color(0.62f, 0.52f, 0.40f), new Color(0.90f, 0.93f, 0.95f), sea) * lit * (0.85f + 0.3f * c); col.a = fade; right *= wide * 0.5f; up *= tall * 0.5f;
                int v = i * 4; points[v] = foot - right - up; points[v + 1] = foot + right - up; points[v + 2] = foot - right + up; points[v + 3] = foot + right + up; colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = col;
            }
            mesh.vertices = points; mesh.colors = colors; mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (radius * 3f + 4000f));
        }

        public void Destroy() { if (shell != null) Object.Destroy(shell); if (mesh != null) Object.Destroy(mesh); if (look != null) Object.Destroy(look); }
    }
}
