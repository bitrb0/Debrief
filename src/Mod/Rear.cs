using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// A screen for the back seat of a trainer. The game only made one for the front seat, and the back seat has a plain black panel. For the Canopy
    /// camera a smaller copy of the front screen is put there. It sits where the front one sits seen from the front pilot, moved so that it lies on
    /// the panel. The shape of that panel is read from the graphics card, because the game keeps no other copy of it.
    /// </summary>
    internal static class Rear
    {
        private const float Smaller = 0.75f;
        private static readonly string[] twoSeats = { "trainer", "VTOLTrainer1" };

        /// <returns>The new screen, switched off, or nothing when this aircraft needs none or when no good place was found.</returns>
        public static Renderer Fit(GameObject model, Transform eye, Renderer front)
        {
            if (eye == null || front == null || !Array.Exists(twoSeats, n => model.name.StartsWith(n)) || !(front.GetComponent<MeshFilter>() is MeshFilter f) || f.sharedMesh == null) return null;
            var root = model.transform; Vector3 Own(Vector3 world) => root.InverseTransformPoint(world);
            // Whoever sits further back is the second pilot.
            Vector3 first = default, second = default; float most = float.NegativeInfinity, least = float.PositiveInfinity;
            foreach (var p in GameBridge.Find(model, "Pilot")) { var at = Own(p.transform.position); if (at.z > most) { most = at.z; first = at; } if (at.z < least) { least = at.z; second = at; } }
            if (!(most - least > 0.6f && most - least < 4f)) return null;
            var shift = second - first; var from = Own(eye.position) + shift; var box = f.sharedMesh.bounds; var at4 = root.worldToLocalMatrix * front.transform.localToWorldMatrix; var middle = at4.MultiplyPoint3x4(box.center) + shift;
            var panel = new List<Vector3>();
            foreach (var m in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = m.name.ToLowerInvariant(); if (!n.StartsWith("cockpit_r") || n.Contains("lod") || m.sharedMesh == null) continue;
                var place = root.worldToLocalMatrix * m.transform.localToWorldMatrix; foreach (var v in Corners(m.sharedMesh)) panel.Add(place.MultiplyPoint3x4(v));
            }
            float near = float.PositiveInfinity; int hits = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    // The thinnest side of the box is the front of the screen.
                    var e = box.extents; var corner = e.x <= e.y && e.x <= e.z ? new Vector3(0f, e.y * y, e.z * x) : e.y <= e.z ? new Vector3(e.x * x, 0f, e.z * y) : new Vector3(e.x * x, e.y * y, 0f);
                    var to = middle + at4.MultiplyVector(corner) * Smaller; float d = Meets(panel, from, to - from); if (d < 0.3f || d > 2.2f) continue; hits++; near = Mathf.Min(near, d);
                }
            Plugin.Log.LogInfo("Back seat of " + model.name + ": " + panel.Count / 3 + " triangles, " + hits + " of 9 rays meet the panel, the nearest at " + near.ToString("0.00") + ".");
            if (hits < 6 || near < 0.55f || near > 1.7f) return null;
            near *= 0.985f; var copy = Object.Instantiate(front.gameObject, front.transform.parent, false); copy.name = "Debrief rear screen";
            for (int i = copy.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
            var c = copy.transform; c.localScale = front.transform.localScale * (Smaller * near); c.position += root.TransformPoint(from + (middle - from) * near) - c.TransformPoint(box.center);
            var own = copy.GetComponent<Renderer>(); own.enabled = false; return own;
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
