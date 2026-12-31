using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Follows what moves on an aircraft, its weapons or a missile without the game knowing about it. Mods bring their own scripts for that, each in its own way, and
    /// a replay cannot run them. But it can be seen what they do: the place, the turn, and whether a part is shown. Written down only while something moves.
    /// </summary>
    internal sealed class Watcher
    {
        private sealed class Part { public string Name; public Transform T; public Renderer Look; public Vector3 Pos; public Quaternion Rot; public bool Shown, Body; public int Number = -1, Count; public float Since = -99f, First = -1f; }
        private const int Most = 240, Named = 250; private readonly List<Part> parts = new List<Part>(); private int named;

        public static bool Shown(Transform t) { var r = t.GetComponent<Renderer>(); return t.gameObject.activeSelf && (r == null || r.enabled); }

        /// <summary>Nothing when there is nothing to watch.</summary>
        public static Watcher Of(Component unit, bool missile)
        {
            var w = new Watcher(); var home = unit.transform;
            if (missile) { if (!Modded(home)) return null; var known = new HashSet<Transform>(); foreach (var c in home.GetComponentsInChildren<Component>(true)) if (c != null && c is MonoBehaviour && GameBridge.FromGame(c.GetType())) Reach(c, known); w.Take("m", home, home, null, known); return w.parts.Count > 0 ? w : null; }
            var hung = new List<Transform>();
            foreach (var (place, root, pattern) in GameBridge.HangingOf(unit)) { hung.Add(root); var rails = new HashSet<Transform>(); foreach (var g in root.GetComponentsInChildren<Transform>(true)) if (GameBridge.MissileOn(g.gameObject) is Component m) { rails.Add(g); if (GameBridge.Place(m, "rotaryTransform") is Transform drum) rails.Add(drum); foreach (var d in GameBridge.List(m, "bayDoors")) if (d is Component door && door != null) rails.Add(door.transform); } w.Take(place, root, root, pattern, rails); }
            w.Body(unit, hung); return w.parts.Count > 0 ? w : null;
        }

        /// <summary>The body of the aircraft: what no script of the game holds in its hands.</summary>
        private void Body(Component unit, List<Transform> hung)
        {
            var known = new HashSet<Transform>(); var all = new HashSet<Transform>(unit.GetComponentsInChildren<Transform>(true)); var own = new HashSet<Transform>();
            // In flight the game takes an aircraft apart into its pieces.
            foreach (var (p, _) in GameBridge.PartsOf(unit)) if (p != null) { known.Add(p.transform); foreach (var t in p.GetComponentsInChildren<Transform>(true)) all.Add(t); }
            foreach (var h in hung) foreach (var t in h.GetComponentsInChildren<Transform>(true)) all.Remove(t);
            foreach (var t in all) foreach (var c in t.GetComponents<MonoBehaviour>()) if (c != null) Reach(c, GameBridge.FromGame(c.GetType()) ? known : own);
            var names = new Dictionary<string, int>(); foreach (var t in all) names[t.name] = names.TryGetValue(t.name, out int n) ? n + 1 : 1;
            foreach (var t in all)
            {
                if (parts.Count >= Most) return; if (t == unit.transform || names[t.name] != 1 || known.Contains(t) && !own.Contains(t) || t.GetComponent<Rigidbody>() != null || !Seeable(t)) continue;
                parts.Add(new Part { Name = "*|" + t.name, T = t, Body = true, Pos = t.localPosition, Rot = t.localRotation, Shown = true });
            }
        }

        private void Take(string place, Transform root, Transform top, Transform pattern, HashSet<Transform> known)
        {
            foreach (Transform t in top)
            {
                if (parts.Count >= Most) return; Take(place, root, t, pattern, known); if (known.Contains(t) || t.GetComponent<Rigidbody>() != null || !Seeable(t)) continue;
                string way = Way(root, t); var p = new Part { Name = place + "|" + way, T = t, Look = t.GetComponent<Renderer>(), Pos = t.localPosition, Rot = t.localRotation, Shown = Shown(t) };
                // Some are put into another pose when they are hung on.
                var like = pattern != null ? Find(pattern, way) : null; if (like != null) { p.Pos = like.localPosition; p.Rot = like.localRotation; p.Shown = Shown(like); } parts.Add(p);
            }
        }

        private static bool Seeable(Transform t) => (t.GetComponentInChildren<MeshRenderer>(true) != null || t.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) && t.GetComponentInParent<Canvas>() == null;
        private static bool Modded(Transform root) { foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true)) if (c != null && !GameBridge.FromGame(c.GetType())) return true; return root.GetComponentInChildren<Animator>(true) != null || root.GetComponentInChildren<Animation>(true) != null; }

        // ---- names ----

        private static string Way(Transform root, Transform t) { var s = t.name; var way = ""; for (; t != root && t != null; t = t.parent) way = t.GetSiblingIndex() + "/" + way; return way + s; }
        private static Transform Find(Transform root, string way)
        {
            var steps = way.Split('/'); var t = root; for (int i = 0; i + 1 < steps.Length; i++) { if (!int.TryParse(steps[i], out int n) || n >= t.childCount) return null; t = t.GetChild(n); } return t.name == steps[steps.Length - 1] ? t : null;
        }
        /// <summary>The names of all parts of a fresh copy of a model, as a recording gives them.</summary>
        public static Dictionary<string, Transform> Index(Transform model, Dictionary<string, Transform> hung, bool missile)
        {
            var all = new Dictionary<string, Transform>(); if (missile) { foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t != model) all["m|" + Way(model, t)] = t; return all; }
            var skip = new HashSet<Transform>(); foreach (var h in hung) foreach (var t in h.Value.GetComponentsInChildren<Transform>(true)) { skip.Add(t); if (t != h.Value) all[h.Key + "|" + Way(h.Value, t)] = t; }
            var twice = new HashSet<string>(); foreach (var t in model.GetComponentsInChildren<Transform>(true)) { if (skip.Contains(t)) continue; string n = "*|" + t.name; if (all.ContainsKey(n)) twice.Add(n); else all[n] = t; } foreach (string n in twice) all.Remove(n); return all;
        }

        // ---- what a script holds ----

        private static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
        private static FieldInfo[] FieldsOf(Type t)
        {
            if (fields.TryGetValue(t, out var f)) return f; var all = new List<FieldInfo>();
            for (var b = t; b != null && b != typeof(MonoBehaviour) && b != typeof(object) && b != typeof(ValueType); b = b.BaseType) foreach (var x in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) if (Holds(x.FieldType)) all.Add(x);
            return fields[t] = all.ToArray();
        }
        private static bool Holds(Type t) => !t.IsPrimitive && !t.IsEnum && t != typeof(string) && !typeof(Delegate).IsAssignableFrom(t) && !t.IsPointer && t.Namespace != "System" && !(t.IsValueType && t.Namespace == "UnityEngine");
        private static void Reach(object from, HashSet<Transform> into, int depth = 0)
        {
            foreach (var f in FieldsOf(from.GetType())) { object o; try { o = f.GetValue(from); } catch (Exception) { continue; } Hold(o, into, depth); }
        }
        private static void Hold(object o, HashSet<Transform> into, int depth)
        {
            if (o == null || depth > 3) return; if (o is GameObject g) { if (g != null) into.Add(g.transform); return; } if (o is Component c) { if (c != null) into.Add(c.transform); return; } if (o is UnityEngine.Object) return;
            if (o is IList list) { int n = 0; foreach (var x in list) if (n++ < 200) Hold(x, into, depth + 1); else break; return; }
            var t = o.GetType(); if (o is IEnumerable || !(t.IsValueType || t.IsDefined(typeof(SerializableAttribute), false)) || t.Namespace != null && t.Namespace.StartsWith("System", StringComparison.Ordinal)) return; Reach(o, into, depth + 1);
        }

        // ---- while recording ----

        /// <param name="all">Now and then all of them are looked at, in between only those that have just moved.</param>
        public void Look(ReplayWriter to, int track, float clock, bool all)
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i]; if (!all && clock - p.Since > 0.7f) continue; if (p.T == null) { parts.RemoveAt(i); continue; }
                var pos = p.T.localPosition; var rot = p.T.localRotation; bool shown = p.Body || Shown(p.T);
                if (shown == p.Shown && (pos - p.Pos).sqrMagnitude < 1.6e-5f && Mathf.Abs(Quaternion.Dot(rot, p.Rot)) > 0.99999f) continue;
                // What never comes to rest is a fan or a needle. That would fill the file and says nothing.
                if (p.First < 0f || clock - p.First > 60f) { p.First = clock; p.Count = 0; } if (++p.Count > 500) { parts.RemoveAt(i); continue; }
                if (p.Number < 0) { if (named >= Named) { parts.RemoveAt(i); continue; } p.Number = named++; to.AddPart(track, p.Name); }
                p.Pos = pos; p.Rot = rot; p.Shown = shown; p.Since = clock; to.SetPart(track, p.Number, U.V(pos), new Quat(rot.x, rot.y, rot.z, rot.w), shown);
            }
        }
    }
}
