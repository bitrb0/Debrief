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
        private static Material paint; private static RenderTexture deep, flat; private static Texture2D copy; private static Mesh marks; private static CommandBuffer cmd; private static int failed;
        /// <summary>For the log and the test: how much of the last picture the aircraft took up, or -1 when it could not be measured.</summary>
        public static float Share { get; private set; } = -1f;
        public static int Times { get; private set; }

        /// <returns>Metres straight ahead for every point from the bottom left, and a huge number where there is no aircraft. Nothing when it did not work.</returns>
        public static float[] Of(Camera camera, Mist.Window w, int n, List<Renderer> parts, float[] into)
        {
            if (failed > 5 || parts.Count == 0) return null;
            try { return Draw(camera, w, n, parts, into); } catch (Exception e) { failed = 99; Plugin.Log.LogWarning("The distance of aircraft cannot be measured, so vapor may show through them: " + e); return null; }
        }

        private static float[] Draw(Camera camera, Mist.Window w, int n, List<Renderer> parts, float[] into)
        {
            if (paint == null) { paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; paint.SetInt("_SrcBlend", (int)BlendMode.One); paint.SetInt("_DstBlend", (int)BlendMode.Zero); paint.SetInt("_Cull", (int)CullMode.Off); paint.SetInt("_ZWrite", 1); paint.SetInt("_ZTest", (int)CompareFunction.LessEqual); cmd = new CommandBuffer { name = "Debrief depth" }; marks = new Mesh { hideFlags = HideFlags.HideAndDontSave }; marks.MarkDynamic(); }
            if (deep == null || deep.width != n)
            {
                Free(); deep = new RenderTexture(n, n, 32, RenderTextureFormat.Depth) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave }; flat = new RenderTexture(n, n, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave }; copy = new Texture2D(n, n, TextureFormat.RFloat, false, true) { hideFlags = HideFlags.HideAndDontSave }; deep.Create(); flat.Create();
            }
            float near = Mathf.Max(0.12f, w.Near * 0.45f), far = w.Far * 1.6f + 40f; var at = camera.transform; var view = Matrix4x4.TRS(at.position, at.rotation, new Vector3(1f, 1f, -1f)).inverse; var lens = Matrix4x4.Frustum(w.L * near, w.R * near, w.B * near, w.T * near, near, far);
            // Two small squares of known distance in the lower corners tell which way up the picture arrives, and what its numbers mean.
            float one = near * 1.3f, two = near * 4f; const int Mark = 5; float px = (w.R - w.L) / n, py = (w.T - w.B) / n; var c = new Vector3[8]; for (int i = 0; i < 8; i++) { bool right = i >= 4; float d = right ? two : one; c[i] = new Vector3(right ? w.R - ((i & 1) == 0 ? Mark * px : 0f) : w.L + ((i & 1) == 0 ? 0f : Mark * px), w.B + ((i & 2) == 0 ? 0f : Mark * py), -1f) * d; }
            marks.Clear(); marks.vertices = c; marks.triangles = new[] { 0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6 };
            cmd.Clear(); cmd.SetRenderTarget(deep); cmd.ClearRenderTarget(true, true, Color.clear); cmd.SetViewProjectionMatrices(view, lens);
            foreach (var r in parts)
            {
                if (r is MeshRenderer) { var m = r.TryGetComponent<MeshFilter>(out var shape) ? shape.sharedMesh : null; if (m == null) continue; if (r.isPartOfStaticBatch) { for (int i = 0; i < r.sharedMaterials.Length; i++) cmd.DrawRenderer(r, paint, i, 0); continue; } var where = r.localToWorldMatrix; for (int i = 0; i < m.subMeshCount; i++) cmd.DrawMesh(m, where, paint, i, 0); }
                else for (int i = 0; i < r.sharedMaterials.Length; i++) cmd.DrawRenderer(r, paint, i, 0);
            }
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, lens); cmd.DrawMesh(marks, Matrix4x4.identity, paint, 0, 0);
            var was = RenderTexture.active; try { Graphics.ExecuteCommandBuffer(cmd); Graphics.Blit(deep, flat); RenderTexture.active = flat; copy.ReadPixels(new Rect(0, 0, n, n), 0, 0, false); } finally { RenderTexture.active = was; }
            var data = copy.GetRawTextureData<float>(); float None(bool top) => data[(top ? n - 3 : 2) * n + n / 2]; float A(bool top) => data[(top ? n - 3 : 2) * n + 2]; float B(bool top) => data[(top ? n - 3 : 2) * n + n - 3];
            // What is written down is one number for "very near", another for "very far", and in between it goes with one over the distance.
            bool Fits(bool top) { float p = A(top), q = B(top); return Mathf.Abs(p - q) > 0.05f && p >= 0f && p <= 1f && q >= 0f && q <= 1f; } bool flip = !Fits(false); if (flip && !Fits(true)) { if (failed++ < 2) Plugin.Log.LogWarning("The distance of an aircraft could not be read: " + A(false) + ", " + B(false) + ", " + A(true) + ", " + B(true) + ", " + None(false) + "."); Share = -1f; return null; }
            float slope = (A(flip) - B(flip)) / (1f / one - 1f / two), rest = A(flip) - slope / one; if (into == null || into.Length != n * n) into = new float[n * n]; int hits = 0; float end = far * 0.96f;
            for (int y = 0; y < n; y++) { int row = (flip ? n - 1 - y : y) * n; for (int x = 0; x < n; x++) { float over = (data[row + x] - rest) / slope, d = over > 1e-5f ? 1f / over : 1e9f; bool hit = d < end && !(y < Mark + 1 && (x < Mark + 1 || x > n - Mark - 2)); into[y * n + x] = hit ? d : 1e9f; if (hit) hits++; } }
            Share = hits / (float)(n * n); Times++; failed = 0; return into;
        }

        private static void Free() { if (deep != null) { deep.Release(); UnityEngine.Object.Destroy(deep); } if (flat != null) { flat.Release(); UnityEngine.Object.Destroy(flat); } if (copy != null) UnityEngine.Object.Destroy(copy); deep = flat = null; copy = null; }
        public static void Destroy() { Free(); if (paint != null) UnityEngine.Object.Destroy(paint); if (marks != null) UnityEngine.Object.Destroy(marks); cmd?.Release(); paint = null; marks = null; cmd = null; failed = 0; Times = 0; Share = -1f; }
    }
}
