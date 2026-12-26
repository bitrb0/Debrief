using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Look-alikes of the game's units. A puppet is only the visible shape: none of the game's scripts, physics or
    /// weapons are copied, so a replay cannot change the match behind it.
    /// </summary>
    internal sealed class Puppets
    {
        private readonly GameObject root, shelf;
        private readonly Dictionary<string, GameObject> models, templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<Track, GameObject> made = new Dictionary<Track, GameObject>();
        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly Dictionary<Track, Rig> moving = new Dictionary<Track, Rig>();
        private readonly HashSet<string> missing = new HashSet<string>();
        public int StandIns { get; private set; }

        public Puppets()
        {
            root = new GameObject("Debrief puppets");
            shelf = new GameObject("Debrief templates"); shelf.SetActive(false);
            models = GameBridge.Models();
            Plugin.Log.LogInfo("Found models for " + models.Count + " unit types.");
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root);
            if (shelf != null) Object.Destroy(shelf);
        }

        /// <summary>Puts every puppet where its unit was at time t.</summary>
        public void Show(Recording rec, float t, Vector3 origin, Track hide)
        {
            float started = Time.realtimeSinceStartup;
            foreach (var track in rec.Tracks)
            {
                if (track.Kind == UnitKind.Building) continue;   // the map's own buildings stay in place
                bool visible = track.ExistsAt(t) && track != hide;
                if (track.Kind == UnitKind.Missile && t > Mathf.Min(track.LastSample + 0.1f, float.IsNaN(track.DestroyedAt) ? float.MaxValue : track.DestroyedAt)) visible = false;
                if (!made.TryGetValue(track, out var g))
                {
                    // Build at most a few milliseconds' worth per frame, so a big battle does not freeze on opening.
                    if (!visible || Time.realtimeSinceStartup - started > 0.006f) continue;
                    made[track] = g = Make(track);
                }
                if (g == null) continue;
                if (g.activeSelf != visible) g.SetActive(visible);
                if (!visible) continue;
                var p = track.At(t);
                g.transform.SetPositionAndRotation(U.V(p.Pos) + origin, U.Q(p.Rot));
                if (moving.TryGetValue(track, out var rig)) rig.Pose(track, t);
            }
        }

        private GameObject Make(Track track)
        {
            // One template per side, because the sides wear different paint.
            string key = track.ModelKey + (track.IsFlyer ? "|" + track.Side : "");
            if (!templates.TryGetValue(key, out var template))
            {
                Rig made = null;
                template = models.TryGetValue(track.ModelKey, out var model) && model != null ? Copy(model, track, out made) : null;
                if (template != null) { templates[key] = template; if (made != null) rigs[key] = made; }
                else if (missing.Add(track.ModelKey)) Plugin.Log.LogWarning("No model for '" + track.ModelKey + "' (" + track.TypeLabel + "), using a plain shape.");
            }
            GameObject g;
            if (template != null)
            {
                g = Object.Instantiate(template, root.transform);
                if (rigs.TryGetValue(key, out var rig)) moving[track] = rig.For(template.transform, g.transform);
            }
            else { g = StandIn(track); StandIns++; }
            g.name = "Replay " + track.Label;
            return g;
        }

        private GameObject StandIn(Track track)
        {
            var g = new GameObject(); g.transform.SetParent(root.transform);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(g.transform, false);
            float s = Mathf.Clamp(track.Size, 1f, 200f);
            body.transform.localScale = new Vector3(s * 0.25f, s * 0.15f, s);
            body.GetComponent<Renderer>().sharedMaterial = new Material(U.FlatShader) { color = Palette.Of(track.Side) };
            return g;
        }

        private GameObject Copy(GameObject model, Track track, out Rig rig)
        {
            rig = null;
            var map = new Dictionary<Transform, Transform>();
            var renderers = new Dictionary<Renderer, Renderer>();
            var top = CopyBranch(model.transform, shelf.transform, map, renderers);
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null || !map.TryGetValue(skin.transform, out var at)) continue;
                var c = at.gameObject.AddComponent<SkinnedMeshRenderer>();
                c.sharedMesh = skin.sharedMesh;
                var bones = skin.bones; var mine = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++) mine[i] = bones[i] != null && map.TryGetValue(bones[i], out var b) ? b : at;
                c.bones = mine;
                if (skin.rootBone != null && map.TryGetValue(skin.rootBone, out var rootBone)) c.rootBone = rootBone;
                c.localBounds = skin.localBounds;
                Style(skin, c, renderers);
            }
            if (renderers.Count == 0) { Object.Destroy(top.gameObject); return null; }
            foreach (var group in model.GetComponentsInChildren<LODGroup>(true))
            {
                if (!map.TryGetValue(group.transform, out var at)) continue;
                var lods = group.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var list = new List<Renderer>();
                    foreach (var r in lods[i].renderers) if (r != null && renderers.TryGetValue(r, out var c)) list.Add(c);
                    lods[i].renderers = list.ToArray();
                }
                var copy = at.gameObject.AddComponent<LODGroup>();
                copy.SetLODs(lods);
                copy.size = group.size; copy.localReferencePoint = group.localReferencePoint; copy.fadeMode = group.fadeMode;
            }
            if (track.IsFlyer)
            {
                // The model holds both an inside and an outside view of the cockpit. The game shows one at a time.
                foreach (var r in GameBridge.RenderersNamed(model, "cockpitRenderers")) if (renderers.TryGetValue(r, out var c)) c.enabled = false;
                foreach (var r in GameBridge.RenderersNamed(model, "exteriorRenderers")) if (renderers.TryGetValue(r, out var c)) c.enabled = true;
                foreach (var kv in GameBridge.Paint(model, track.ModelKey, track.Side)) if (renderers.TryGetValue(kv.Key, out var c)) c.sharedMaterial = kv.Value;
                // Moving parts are a bonus: a mod aircraft built in an unusual way must still show up.
                try { rig = Rig.Of(model, map, renderers); }
                catch (System.Exception e) { Plugin.Log.LogWarning("Gear and propellers of " + track.TypeLabel + " will not move: " + e.Message); }
            }
            top.localPosition = Vector3.zero; top.localRotation = Quaternion.identity;
            top.gameObject.SetActive(true);
            return top.gameObject;
        }

        private static Transform CopyBranch(Transform from, Transform parent, Dictionary<Transform, Transform> map, Dictionary<Renderer, Renderer> renderers)
        {
            var g = new GameObject(from.name) { layer = from.gameObject.layer };
            var t = g.transform;
            t.SetParent(parent, false);
            t.localPosition = from.localPosition; t.localRotation = from.localRotation; t.localScale = from.localScale;
            map[from] = t;
            var filter = from.GetComponent<MeshFilter>(); var look = from.GetComponent<MeshRenderer>();
            if (filter != null && look != null && filter.sharedMesh != null)
            {
                g.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                Style(look, g.AddComponent<MeshRenderer>(), renderers);
            }
            for (int i = 0; i < from.childCount; i++) CopyBranch(from.GetChild(i), t, map, renderers);
            g.SetActive(from.gameObject.activeSelf);
            return t;
        }

        private static void Style(Renderer from, Renderer to, Dictionary<Renderer, Renderer> renderers)
        {
            to.sharedMaterials = from.sharedMaterials;
            to.shadowCastingMode = from.shadowCastingMode; to.receiveShadows = from.receiveShadows;
            // Live units are hidden while a replay runs, so a copy of one must not copy "hidden" (see Stage).
            to.enabled = from.enabled || Stage.WasVisible(from);
            renderers[from] = to;
        }
    }

    internal static class U
    {
        public static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Quaternion Q(Quat q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        private static Shader flat;
        /// <summary>Always included in Unity games, needs no lighting and supports see-through colours.</summary>
        public static Shader FlatShader => flat != null ? flat : flat = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("UI/Default");
    }

    internal static class Palette
    {
        private static readonly List<string> sides = new List<string>();
        private static readonly Color[] colors = { new Color(0.35f, 0.7f, 1f), new Color(1f, 0.4f, 0.35f), new Color(0.5f, 0.9f, 0.5f), new Color(1f, 0.8f, 0.3f) };
        /// <summary>The recording player's own side is always blue.</summary>
        public static void Reset(string home) { sides.Clear(); if (!string.IsNullOrEmpty(home)) sides.Add(home); }
        public static Color Of(string side)
        {
            if (string.IsNullOrEmpty(side)) return new Color(0.8f, 0.8f, 0.8f);
            int i = sides.IndexOf(side);
            if (i < 0) { i = sides.Count; sides.Add(side); }
            return colors[i % colors.Length];
        }
    }
}
