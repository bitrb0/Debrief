using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What a camera could bump into: the ground, buildings, trees and other aircraft. The ground and the buildings can be asked by
    /// ray. The game draws its trees without anything that a ray could hit, so those are looked up in the list they are drawn from.
    /// Look-alikes have nothing solid either; for them the recording says where they are.
    /// </summary>
    internal sealed class Obstacles
    {
        private const float Cell = 64f;
        private readonly Recording rec;
        private readonly Dictionary<long, List<Vector3>> trees = new Dictionary<long, List<Vector3>>();   // where each tree is drawn, by square
        private float tall = 14f, wide = 4f, raised;   // how far the listed places are above the foot of a tree
        private readonly List<Track> near = new List<Track>(); private Track nearFor; private float nearAt = float.NaN;
        public int Trees { get; private set; }

        public Obstacles(Recording rec, IEnumerable<(byte[] Places, Vector3 Size)> woods)
        {
            this.rec = rec;
            foreach (var (places, size) in woods)
            {
                if (size.y > 1f) tall = Mathf.Clamp(Mathf.Max(Trees > 0 ? tall : 0f, size.y), 4f, 40f);
                if (size.x > 0.5f) wide = Mathf.Clamp(size.x * 0.5f, 2f, 8f);
                for (int i = 0; i + 12 <= places.Length; i += 12) Plant(new Vector3(BitConverter.ToSingle(places, i), BitConverter.ToSingle(places, i + 4), BitConverter.ToSingle(places, i + 8)));
            }
        }

        /// <summary>Compares some trees with the ground they should stand on. A list that means something else is not used.</summary>
        public string Check(Vector3 origin)
        {
            if (Trees == 0) return "";
            var off = new List<float>(); int skip = Mathf.Max(1, trees.Count / 40), i = 0;
            foreach (var l in trees.Values)
            {
                if (i++ % skip != 0) continue;
                var p = l[0] + origin;
                if (Physics.Raycast(p + Vector3.up * 400f, Vector3.down, out var hit, 2000f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore)) off.Add(p.y - hit.point.y);
            }
            if (off.Count == 0) return ", not checked";
            off.Sort(); float middle = off[off.Count / 2];
            // Some trees are listed by their middle and not by their foot.
            if (Mathf.Abs(middle) < 15f) { raised = Mathf.Max(0f, middle); return ", " + middle.ToString("0.0") + " m above the ground, " + tall.ToString("0") + " m tall and " + (wide * 2f).ToString("0") + " m wide"; }
            trees.Clear(); int n = Trees; Trees = 0; return ", because the " + n + " that the game lists are " + middle.ToString("0") + " m from the ground";
        }

        private static long Square(float x, float z) => (long)Mathf.FloorToInt(x / Cell) << 32 ^ (uint)Mathf.FloorToInt(z / Cell);
        private void Plant(Vector3 at) { long k = Square(at.x, at.z); if (!trees.TryGetValue(k, out var l)) trees[k] = l = new List<Vector3>(4); l.Add(at); Trees++; }

        /// <summary>Whether a place on the map is in the crown of a tree.</summary>
        public bool InTree(Vector3 at) => Within(at, wide + 1.5f);

        private bool Within(Vector3 at, float reach)
        {
            if (Trees == 0) return false;
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    // At most four squares, and mostly the same one four times.
                    float x = at.x + i * reach, z = at.z + j * reach;
                    if (i > -1 && Square(x, z) == Square(at.x - reach, z) || j > -1 && Square(x, z) == Square(x, at.z - reach)) continue;
                    if (!trees.TryGetValue(Square(x, z), out var l)) continue;
                    foreach (var p in l) if (at.y > p.y - raised - 3f && at.y < p.y - raised + tall + 1f && (p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z) < reach * reach) return true;
                }
            return false;
        }

        /// <summary>Trees right in front of the camera. Those further on only pass through the picture.</summary>
        public bool TreesBetween(Vector3 camera, Vector3 subject)
        {
            if (Trees == 0) return false;
            Vector3 way = subject - camera; float far = way.magnitude; if (far < 0.1f) return InTree(camera);
            for (float d = 0f; d < Mathf.Min(far * 0.7f, 60f); d += 5f) if (InTree(camera + way / far * d)) return true;
            return false;
        }

        /// <summary>Whether any tree stands in the way of a camera that does not move. With a long lens one far away hides as much as one close by.</summary>
        /// <param name="near">How close to the subject it no longer matters.</param>
        public bool Screened(Vector3 camera, Vector3 subject, float near)
        {
            if (TreesBetween(camera, subject)) return true;
            Vector3 way = subject - camera; float far = way.magnitude, until = Mathf.Min(far - near - wide, 3000f); if (Trees == 0 || far < 1f) return false;
            // Right in front of the lens a tree needs more room than further on, where it only has to be passed.
            float step = Mathf.Max(3f, wide * 0.8f);
            for (float d = 20f; d < until; d += step) if (Within(camera + way / far * d, wide * 0.7f)) return true;
            return false;
        }

        /// <summary>Whether a camera that flies from one place to another would go through a tree.</summary>
        public bool TreesAlong(Vector3 from, Vector3 to)
        {
            if (Trees == 0) return false;
            Vector3 way = to - from; float far = way.magnitude; if (far > 600f) return false;
            for (float d = 6f; d < far; d += 6f) if (InTree(from + way / far * d)) return true;
            return false;
        }

        /// <summary>Whether something at one place would be inside the ground, a building, a tree or another unit, or could not see its subject.</summary>
        public bool Blocks(Vector3 camera, Vector3 middle, Track subject, float t, Vector3 origin)
        {
            Vector3 way = camera - middle; float far = way.magnitude;
            if (far > 0.5f) foreach (var hit in Physics.RaycastAll(middle + origin, way / far, far + 2.5f, ~0, QueryTriggerInteraction.Ignore)) if (hit.rigidbody == null && hit.distance > 0.3f) return true;
            if (camera.y < 1.5f) return true;   // the sea
            if (TreesBetween(camera, middle)) return true;
            if (nearFor != subject || !(Mathf.Abs(t - nearAt) < 1f))
            {
                nearFor = subject; nearAt = t; near.Clear();
                foreach (var k in rec.Tracks)
                    if (k != subject && k.Kind != UnitKind.Missile && k.Kind != UnitKind.Building && k.Kind != UnitKind.Other && k.ExistsAt(t) && (U.V(k.At(t).Pos) - middle).magnitude < 900f + k.Size) near.Add(k);
            }
            foreach (var k in near)
                if (k.ExistsAt(t) && (U.V(k.At(t).Pos) - camera).magnitude < k.Size * 0.6f + 3f) return true;
            return false;
        }
    }
}
