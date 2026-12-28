using System;
using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The game throws a house of the map away for good when it comes down. A replay of the same match has to show it standing, so just before it
    /// goes, a note is made of what it looked like. That costs next to nothing: the shapes themselves stay loaded with the map.
    /// </summary>
    internal static class Remains
    {
        internal struct Shape { public Mesh Mesh; public Material[] Looks; public Vector3 At, Scale; public Quaternion Turn; public int Layer; }
        internal sealed class House { public Vector3 Place, Size; public Quaternion Turn; public readonly List<Shape> Shapes = new List<Shape>(); public GameObject Ruin; }

        private static readonly List<House> fallen = new List<House>(); private static int scene; private static int errors;

        /// <summary>The houses that are gone from the map that is loaded now.</summary>
        public static List<House> Fallen { get { Check(); return fallen; } }
        private static void Check() { int now = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode(); var root = GameBridge.MapRoot; if (root != null) now = now * 31 + root.GetInstanceID(); if (now != scene) { scene = now; fallen.Clear(); } }

        public static void Keep(Component house)
        {
            Check(); if (house == null) return; var origin = GameBridge.Origin; var h = new House { Place = house.transform.position - origin, Turn = house.transform.rotation, Size = house.transform.lossyScale, Ruin = GameBridge.RuinOf(house) }; fallen.Add(h);
            foreach (var r in house.GetComponentsInChildren<MeshRenderer>())
            {
                // Shapes that Unity has joined into one with their neighbors cannot be told apart any more.
                if ((!r.enabled && !Stage.WasVisible(r)) || r.isPartOfStaticBatch || !(r.GetComponent<MeshFilter>() is MeshFilter f) || f == null || f.sharedMesh == null || Lower(r)) continue;
                h.Shapes.Add(new Shape { Mesh = f.sharedMesh, Looks = r.sharedMaterials, At = r.transform.position - origin, Turn = r.transform.rotation, Scale = r.transform.lossyScale, Layer = r.gameObject.layer });
            }
        }

        /// <summary>One of the coarse versions that are only drawn far away.</summary>
        private static bool Lower(Renderer r)
        {
            var group = r.GetComponentInParent<LODGroup>(); if (group == null) return false; var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; i++) if (Array.IndexOf(levels[i].renderers, r) >= 0) return i > 0;
            return false;
        }

        public static void Trouble(Exception e) { if (errors++ < 3) Plugin.Log.LogWarning("A house that fell was not remembered: " + e.Message); }
    }
}
