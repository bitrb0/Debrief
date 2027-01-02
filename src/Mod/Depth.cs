using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// How far away an aircraft is at every point of the picture. The graphics card draws it once more, with nothing but its distance. Without that nobody
    /// could tell which part of the vapor is in front of a wing and which behind it.
    /// </summary>
    internal static class Depth
    {
        private const int Mark = 5;
        /// <summary>What is needed for one size of picture. Several aircraft of different size may take turns, so all sizes stay until the end of the film.</summary>
        private sealed class Pane
        {
            public RenderTexture Deep, Flat; public Texture2D Copy;
            public void Destroy() { if (Deep != null) { Deep.Release(); UnityEngine.Object.Destroy(Deep); } if (Flat != null) { Flat.Release(); UnityEngine.Object.Destroy(Flat); } if (Copy != null) UnityEngine.Object.Destroy(Copy); }
        }
        private static readonly Dictionary<int, Pane> panes = new Dictionary<int, Pane>(); private static readonly Vector3[] corners = new Vector3[8]; private static readonly int[] squares = { 0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6 }; private static readonly List<Material> looks = new List<Material>();
        private static Material paint; private static Mesh marks; private static CommandBuffer cmd; private static int failed; private static float one, two, end;
        /// <summary>For the log and the test: how much of the last picture the aircraft took up, or -1 when it could not be measured. The graphics card only tells now and then, and a little later.</summary>
        public static float Share { get; private set; } = -1f;
        public static int Times { get; private set; }

        /// <returns>Metres straight ahead for every point from the bottom left, and a huge number where there is no aircraft. Nothing when it did not work.</returns>
        public static float[] Of(Camera camera, Mist.Window w, int n, List<Renderer> parts, float[] into)
        {
            if (failed > 5 || parts.Count == 0) return null;
            try { return Read(Draw(camera, w, n, parts), n, into); } catch (Exception e) { Broken(e); return null; }
        }

        /// <summary>The same, but the distances stay on the graphics card, where the mist is painted next. Nothing has to wait for it.</summary>
        /// <returns>False when the distances are not known.</returns>
        public static bool Of(Haar card, Camera camera, Mist.Window w, int n, List<Renderer> parts)
        {
            if (failed > 5 || parts.Count == 0) return false; Pane pane; try { pane = Draw(camera, w, n, parts); } catch (Exception e) { Broken(e); return false; }
            card.Measure(pane.Flat, n, one, two, end, Share < 0f || Times % 32 == 0); Times++; return true;
        }

        private static void Broken(Exception e) { failed = 99; Plugin.Log.LogWarning("The distance of aircraft cannot be measured, so vapor may show through them: " + e); }
        private static void Unread(float a, float b, float c, float d) { if (failed++ < 2) Plugin.Log.LogWarning("The distance of an aircraft could not be read: " + a + ", " + b + ", " + c + ", " + d + "."); Share = -1f; }

        /// <summary>What the graphics card found when it measured by itself.</summary>
        /// <param name="share">How much of the picture the aircraft took up, or below 0 when the marks could not be read.</param>
        public static void Heard(float share, float a, float b, float c, float d) { if (failed > 5) return; if (share < 0f) { Unread(a, b, c, d); return; } Share = share; failed = 0; }

        private static Pane Draw(Camera camera, Mist.Window w, int n, List<Renderer> parts)
        {
            if (paint == null) { paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; paint.SetInt("_SrcBlend", (int)BlendMode.One); paint.SetInt("_DstBlend", (int)BlendMode.Zero); paint.SetInt("_Cull", (int)CullMode.Off); paint.SetInt("_ZWrite", 1); paint.SetInt("_ZTest", (int)CompareFunction.LessEqual); cmd = new CommandBuffer { name = "Debrief depth" }; marks = new Mesh { hideFlags = HideFlags.HideAndDontSave }; marks.MarkDynamic(); }
            if (!panes.TryGetValue(n, out var pane))
            {
                panes[n] = pane = new Pane(); pane.Deep = new RenderTexture(n, n, 32, RenderTextureFormat.Depth) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave }; pane.Flat = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave }; pane.Deep.Create(); pane.Flat.Create();
            }
            float near = Mathf.Max(0.12f, w.Near * 0.45f), far = w.Far * 1.6f + 40f; var at = camera.transform; var view = Matrix4x4.TRS(at.position, at.rotation, new Vector3(1f, 1f, -1f)).inverse; var lens = Matrix4x4.Frustum(w.L * near, w.R * near, w.B * near, w.T * near, near, far);
            // Two small squares of known distance in the lower corners tell which way up the picture arrives, and what its numbers mean.
            one = near * 1.3f; two = near * 4f; end = far * 0.96f; float px = (w.R - w.L) / n, py = (w.T - w.B) / n; for (int i = 0; i < 8; i++) { bool right = i >= 4; float d = right ? two : one; corners[i] = new Vector3(right ? w.R - ((i & 1) == 0 ? Mark * px : 0f) : w.L + ((i & 1) == 0 ? 0f : Mark * px), w.B + ((i & 2) == 0 ? 0f : Mark * py), -1f) * d; }
            marks.Clear(); marks.vertices = corners; marks.triangles = squares;
            cmd.Clear(); cmd.SetRenderTarget(pane.Deep); cmd.ClearRenderTarget(true, true, Color.clear); cmd.SetViewProjectionMatrices(view, lens);
            foreach (var r in parts)
            {
                if (r is MeshRenderer) { var m = r.TryGetComponent<MeshFilter>(out var shape) ? shape.sharedMesh : null; if (m == null) continue; if (!r.isPartOfStaticBatch) { var where = r.localToWorldMatrix; for (int i = 0; i < m.subMeshCount; i++) cmd.DrawMesh(m, where, paint, i, 0); continue; } }
                r.GetSharedMaterials(looks); for (int i = 0; i < looks.Count; i++) cmd.DrawRenderer(r, paint, i, 0);
            }
            looks.Clear(); cmd.SetViewProjectionMatrices(Matrix4x4.identity, lens); cmd.DrawMesh(marks, Matrix4x4.identity, paint, 0, 0);
            var was = RenderTexture.active; try { Graphics.ExecuteCommandBuffer(cmd); Graphics.Blit(pane.Deep, pane.Flat); } finally { RenderTexture.active = was; } return pane;
        }

        /// <summary>Waits until the graphics card is done, and works out the distances. Mist.compute does the same with its kernel Metres.</summary>
        private static float[] Read(Pane pane, int n, float[] into)
        {
            if (pane.Copy == null) pane.Copy = new Texture2D(n, n, TextureFormat.RFloat, false, true) { hideFlags = HideFlags.HideAndDontSave };
            var was = RenderTexture.active; try { RenderTexture.active = pane.Flat; pane.Copy.ReadPixels(new Rect(0, 0, n, n), 0, 0, false); } finally { RenderTexture.active = was; }
            var data = pane.Copy.GetRawTextureData<float>(); float A(bool top) => data[(top ? n - 3 : 2) * n + 2]; float B(bool top) => data[(top ? n - 3 : 2) * n + n - 3];
            // What is written down is one number for "very near", another for "very far", and in between it goes with one over the distance.
            bool Fits(bool top) { float p = A(top), q = B(top); return Mathf.Abs(p - q) > 0.05f && p >= 0f && p <= 1f && q >= 0f && q <= 1f; } bool flip = !Fits(false); if (flip && !Fits(true)) { Unread(A(false), B(false), A(true), B(true)); return null; }
            float slope = (A(flip) - B(flip)) / (1f / one - 1f / two), rest = A(flip) - slope / one; if (into == null || into.Length != n * n) into = new float[n * n]; int hits = 0;
            for (int y = 0; y < n; y++) { int row = (flip ? n - 1 - y : y) * n; for (int x = 0; x < n; x++) { float over = (data[row + x] - rest) / slope, d = over > 1e-5f ? 1f / over : 1e9f; bool hit = d < end && !(y < Mark + 1 && (x < Mark + 1 || x > n - Mark - 2)); into[y * n + x] = hit ? d : 1e9f; if (hit) hits++; } }
            Share = hits / (float)(n * n); Times++; failed = 0; return into;
        }

        public static void Destroy() { foreach (var p in panes.Values) p.Destroy(); panes.Clear(); if (paint != null) UnityEngine.Object.Destroy(paint); if (marks != null) UnityEngine.Object.Destroy(marks); cmd?.Release(); paint = null; marks = null; cmd = null; failed = 0; Times = 0; Share = -1f; }

        /// <summary>For the test: measures a tilted box in one corner of the picture both ways, and tells in words how far apart the distances are.</summary>
        internal static string Compare(Haar card)
        {
            const int n = 192; GameObject eye = null, box = null; var w = new Mist.Window { L = -0.5f, R = 0.4f, B = -0.4f, T = 0.5f, Near = 4f, Far = 14f };
            try
            {
                eye = new GameObject("Debrief measure") { hideFlags = HideFlags.HideAndDontSave }; var camera = eye.AddComponent<Camera>(); camera.enabled = false; eye.transform.SetPositionAndRotation(new Vector3(0f, 3000f, 0f), Quaternion.Euler(10f, 30f, 0f));
                box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.hideFlags = HideFlags.HideAndDontSave; box.transform.SetPositionAndRotation(eye.transform.TransformPoint(new Vector3(1f, 1.4f, 8f)), Quaternion.Euler(35f, 20f, 50f)); box.transform.localScale = new Vector3(2f, 1f, 3f);
                var parts = new List<Renderer> { box.GetComponent<Renderer>() }; var a = Of(camera, w, n, parts, null); if (a == null) return "distances: the processor could not measure them, see the log"; if (!Of(card, camera, w, n, parts)) return "distances: the graphics card could not measure them, see the log";
                var b = new float[n * n]; card.Distances(b); int hits = 0, apart = 0, unread = 0; float most = 0f; double high = 0; for (int i = 0; i < b.Length; i++) { bool p = a[i] < 1e8f, q = b[i] < 1e8f; if (b[i] < 0f) unread++; if (p) { hits++; high += i / n; } if (p != q) apart++; else if (p) most = Mathf.Max(most, Mathf.Abs(a[i] - b[i])); }
                if (unread > 0) return "distances: THE GRAPHICS CARD COULD NOT READ THE MARKS"; return "distances: " + hits + " points of a box, " + (hits > 0 && high / hits > n * 0.5 ? "in the upper half as it should be" : "NOT WHERE IT SHOULD BE") + ", " + apart + " only seen by one of the two, the others at most " + most.ToString("0.00000") + " m apart";
            }
            finally { foreach (var g in new[] { box, eye }) if (g != null) { g.SetActive(false); UnityEngine.Object.Destroy(g); } }
        }
    }
}
