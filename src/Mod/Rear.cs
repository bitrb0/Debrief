using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// A screen for the back seat of a trainer. The game only made one for the front seat, and the back seat has a plain black panel. For the Canopy
    /// camera a flat screen with the same picture is put there. It lies on the first flat place in front of the second pilot,
    /// or hangs in front of them where there is none. The shape of that panel is read from the graphics card, because the game keeps no other copy of it.
    /// </summary>
    internal static class Rear
    {
        private static readonly string[] twoSeats = { "trainer" };   // the VT-7 has no panel in front of the back seat

        /// <returns>The new screen, switched off, or nothing when this aircraft needs none or when no good place was found.</returns>
        public static Renderer Fit(GameObject model, Transform eye, Renderer front)
        {
            if (eye == null || front == null || !Array.Exists(twoSeats, n => model.name.StartsWith(n))) return null;
            var root = model.transform; Vector3 Own(Vector3 world) => root.InverseTransformPoint(world);
            // Whoever sits further back is the second pilot.
            Vector3 first = default, second = default; float most = float.NegativeInfinity, least = float.PositiveInfinity;
            foreach (var p in GameBridge.Find(model, "Pilot")) { var at = Own(p.transform.position); if (at.z > most) { most = at.z; first = at; } if (at.z < least) { least = at.z; second = at; } }
            if (!(most - least > 0.6f && most - least < 4f)) return null;
            var from = Own(eye.position) + second - first; 
            var panel = new List<Vector3>(); int all = 0;
            foreach (var m in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = m.name.ToLowerInvariant(); if (!n.StartsWith("cockpit_") || n.Contains("lod") || n.Contains("simple") || m.sharedMesh == null) continue;
                var place = root.worldToLocalMatrix * m.transform.localToWorldMatrix; var three = new Vector3[3]; int at = 0;
                List<Vector3> points; try { points = new List<Vector3>(Corners(m.sharedMesh)); } catch (Exception e) { Plugin.Log.LogWarning("The shape of " + m.name + " is not known: " + e.Message); continue; }
                foreach (var v in points)
                {
                    three[at++] = place.MultiplyPoint3x4(v); if (at < 3) continue; at = 0; all++;
                    // Only what is within reach in front of the second pilot.
                    var low = Vector3.Min(Vector3.Min(three[0], three[1]), three[2]) - from; var high = Vector3.Max(Vector3.Max(three[0], three[1]), three[2]) - from;
                    if (high.x > -0.5f && low.x < 0.5f && high.y > -0.9f && low.y < 0.25f && high.z > 0.2f && low.z < 1.6f) panel.AddRange(three);
                }
            }
            var found = Seat(panel, from, Wide, Tall);
            Plugin.Log.LogInfo("Back seat of " + model.name + ": " + all + " triangles, " + panel.Count / 3 + " in front of the second pilot. The screen " + (found.OnPanel ? "lies on the panel" : "hangs free, because no flat place was found") + ", " + (found.At - from).magnitude.ToString("0.00") + " m from the eyes and " + (from.y - found.At.y).ToString("0.00") + " m below them, at " + (found.Size * 100f).ToString("0") + "% of its size.");
            // One flat sheet with the whole picture. The front screen is three panes at different depths, and in a copy of it the panel hid most of the largest one.
            var copy = new GameObject("Debrief rear screen") { layer = front.gameObject.layer }; var c = copy.transform; c.SetParent(front.transform.parent, false);
            c.rotation = root.rotation * Quaternion.LookRotation(-found.Faces, Vector3.Cross(found.Faces, Vector3.Cross(Vector3.up, found.Faces))); c.position = root.TransformPoint(found.At);
            var size = c.parent != null ? c.parent.lossyScale : Vector3.one; c.localScale = new Vector3(2f * Wide * found.Size / Mathf.Max(0.01f, size.x), 2f * Tall * found.Size / Mathf.Max(0.01f, size.y), 1f);
            copy.AddComponent<MeshFilter>().sharedMesh = Sheet(); var own = copy.AddComponent<MeshRenderer>(); own.sharedMaterial = Smooth(front.sharedMaterials); own.shadowCastingMode = ShadowCastingMode.Off; own.enabled = false; return own;
        }

        // Half its width and half its height in metres. The picture is twice as wide as it is high.
        private const float Wide = 0.27f, Tall = 0.135f;
        private static Mesh sheet; private static Material surface; private static RenderTexture picture; private static Texture source;
        private static Mesh Sheet()
        {
            if (sheet != null) return sheet; sheet = new Mesh { name = "Debrief rear screen", hideFlags = HideFlags.HideAndDontSave };
            sheet.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) }; sheet.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }; sheet.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            sheet.triangles = new[] { 0, 2, 1, 0, 3, 2 }; sheet.RecalculateBounds(); return sheet;
        }

        /// <summary>
        /// The look of the front screen with a picture of its own. From outside the canopy the screen is only some two hundred dots wide, and there the
        /// thin lines of the original break up into specks. This picture also has smaller versions of itself, made for just that.
        /// </summary>
        private static Material Smooth(Material[] front)
        {
            if (surface != null && picture != null) return surface; var from = Array.Find(front, m => m != null && m.name.StartsWith("tacScreen")) ?? front[0];
            surface = new Material(from) { name = from.name, hideFlags = HideFlags.HideAndDontSave };
            foreach (var n in from.GetTexturePropertyNames())
            {
                if (!(from.GetTexture(n) is RenderTexture t)) continue; source = t;
                if (picture == null) { picture = new RenderTexture(1024, 512, 0, t.format) { useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave }; picture.Create(); }
                surface.SetTexture(n, picture);
            }
            return surface;
        }

        /// <summary>Brings the picture up to date. Called while somebody looks into the cabin.</summary>
        public static void Refresh(Color shine) { if (picture == null || source == null || surface == null) return; Graphics.Blit(source, picture); surface.SetColor("_EmissionColor", shine * 1.7f); }

        internal struct Spot { public Vector3 At, Faces; public float Size; public bool OnPanel; }
        /// <summary>
        /// Looks for a flat place in front of a pilot that is large enough: straight ahead, from a little below the eyes to far down. Where there is none,
        /// the screen hangs in the air at arm's length, turned towards the pilot, so that there is one in any case.
        /// </summary>
        /// <param name="wide">Half the width of the screen, and tall half its height, in metres.</param>
        internal static Spot Seat(List<Vector3> panel, Vector3 from, float wide, float tall)
        {
            float To(Vector3 at) { var way = at - from; float d = Meets(panel, from, way); return d < 0f ? float.PositiveInfinity : d * way.magnitude; }
            var best = default(Spot); float least = float.MaxValue;
            for (int down = 8; down <= 52; down += 4)
            {
                var way = Quaternion.Euler(down, 0f, 0f) * Vector3.forward; float d = Meets(panel, from, way); if (d < 0.38f || d > 1.35f) continue;
                Vector3 middle = from + way * d, side = Vector3.Cross(Vector3.up, way).normalized, above = Vector3.Cross(way, side);
                // How it is tilted follows from the places just beside.
                Vector3 Beside(Vector3 step) { var w = way * d + step; float x = Meets(panel, from, w); return x < 0f ? middle + step : from + w * x; }
                var flat = Vector3.Cross(Beside(above * 0.05f) - Beside(-above * 0.05f), Beside(side * 0.05f) - Beside(-side * 0.05f)).normalized; if (Vector3.Dot(flat, way) > 0f) flat = -flat;
                flat.x = 0f; flat = flat.sqrMagnitude > 0.1f ? flat.normalized : -way; if (Vector3.Dot(flat, way) > -0.4f) flat = -way;
                var upward = Vector3.Cross(flat, side).normalized; if (upward.y < 0f) upward = -upward;
                foreach (float size in new[] { 0.75f, 0.6f, 0.48f })
                {
                    // Forward until no corner is behind anything, but not far: then it would stand on a stick.
                    float lift = 0.012f; int lies = 0;
                    for (float x = -1f; x <= 1f; x += 0.25f) for (float y = -1f; y <= 1f; y += 0.5f) { var at = middle + side * (x * wide * size) + upward * (y * tall * size); float off = (at - from).magnitude - To(at); if (off > 0f) lift = Mathf.Max(lift, off + 0.012f); if (Mathf.Abs(off) < 0.06f) lies++; }
                    if (lift > 0.09f) continue;
                    float cost = Mathf.Abs(down - 24f) * 0.02f + (0.75f - size) * 1.5f + (1f - lies / 45f) * 1.08f + lift * 3f; if (cost >= least) continue;
                    least = cost; best = new Spot { At = middle + flat * lift, Faces = flat, Size = size, OnPanel = true };
                }
            }
            if (best.OnPanel) return best;
            var ahead = Quaternion.Euler(24f, 0f, 0f) * Vector3.forward; float room = 0.68f;
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) { var w = (ahead * 0.68f + Vector3.right * (x * wide * 0.6f) + Vector3.up * (y * tall * 0.6f)).normalized; float d = Meets(panel, from, w); if (d > 0.3f) room = Mathf.Min(room, d - 0.02f); }
            return new Spot { At = from + ahead * room, Faces = -ahead, Size = 0.6f * room / 0.68f };
        }

        /// <returns>How many lengths of the way it is to the first triangle, or -1.</returns>
        internal static float Meets(List<Vector3> triangles, Vector3 from, Vector3 way)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                Vector3 a = triangles[i], p = triangles[i + 1] - a, q = triangles[i + 2] - a, h = Vector3.Cross(way, q); float det = Vector3.Dot(p, h); if (Mathf.Abs(det) < 1e-9f) continue;
                Vector3 s = from - a; float u = Vector3.Dot(s, h) / det; if (u < 0f || u > 1f) continue; var k = Vector3.Cross(s, p); float v = Vector3.Dot(way, k) / det; if (v < 0f || u + v > 1f) continue;
                float d = Vector3.Dot(q, k) / det; if (d > 0.01f && d < best) best = d;
            }
            return float.IsInfinity(best) ? -1f : best;
        }

        /// <summary>The three corners of every triangle.</summary>
        private static IEnumerable<Vector3> Corners(Mesh mesh)
        {
            Vector3[] points; int[] order;
            if (mesh.isReadable) { points = mesh.vertices; order = mesh.triangles; }
            else
            {
                int stream = mesh.GetVertexAttributeStream(VertexAttribute.Position), into = mesh.GetVertexAttributeOffset(VertexAttribute.Position), size = mesh.GetVertexBufferStride(stream); var format = mesh.GetVertexAttributeFormat(VertexAttribute.Position);
                if (stream < 0 || format != VertexAttributeFormat.Float32 && format != VertexAttributeFormat.Float16) throw new InvalidOperationException("the panel has an unknown shape");
                var raw = new byte[size * mesh.vertexCount]; using (var b = mesh.GetVertexBuffer(stream)) b.GetData(raw); points = new Vector3[mesh.vertexCount];
                for (int i = 0; i < points.Length; i++)
                {
                    int at = i * size + into; float V(int n) => format == VertexAttributeFormat.Float32 ? BitConverter.ToSingle(raw, at + n * 4) : Mathf.HalfToFloat(BitConverter.ToUInt16(raw, at + n * 2));
                    points[i] = new Vector3(V(0), V(1), V(2));
                }
                var list = new List<int>();
                using (var b = mesh.GetIndexBuffer())
                {
                    bool small = mesh.indexFormat == IndexFormat.UInt16; var bytes = new byte[b.count * b.stride]; b.GetData(bytes);
                    for (int s = 0; s < mesh.subMeshCount; s++) { var part = mesh.GetSubMesh(s); if (part.topology != MeshTopology.Triangles) continue; for (int i = part.indexStart; i < part.indexStart + part.indexCount; i++) list.Add((small ? BitConverter.ToUInt16(bytes, i * 2) : BitConverter.ToInt32(bytes, i * 4)) + part.baseVertex); }
                }
                order = list.ToArray();
            }
            foreach (int i in order) if (i >= 0 && i < points.Length) yield return points[i];
        }
    }
}
