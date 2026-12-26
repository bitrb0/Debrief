using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// Turns a copy of one of the game's objects into an empty shell: everything you can see stays exactly as the game made it,
    /// everything that thinks, moves, collides or makes noise is taken out. The copy must sit under a switched-off parent, so
    /// that none of its scripts ever start.
    /// </summary>
    internal static class Shell
    {
        private static readonly Dictionary<Type, Type[]> needs = new Dictionary<Type, Type[]>();

        private static bool Visible(Component c) =>
            c is Transform || c is Renderer || c is MeshFilter || c is LODGroup || c is ParticleSystem || c is Light || c.GetType().Name == "UniversalAdditionalLightData";

        /// <param name="keep">One part that has to stay, such as the thing that plays animations.</param>
        public static void Strip(GameObject shell, Component keep = null)
        {
            foreach (var screen in shell.GetComponentsInChildren<Canvas>(true))
                if (screen != null && screen.gameObject != shell) Object.DestroyImmediate(screen.gameObject);
            // Unity refuses to remove a part that another one needs, so take out the dependent ones first.
            for (int pass = 0; pass < 10; pass++)
            {
                bool more = false;
                foreach (var t in shell.GetComponentsInChildren<Transform>(true))
                {
                    var parts = t.GetComponents<Component>();
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var c = parts[i];
                        if (c == null || Visible(c) || c == keep) continue;
                        bool needed = false;
                        for (int k = 0; k < parts.Length && !needed; k++)
                            if (k != i && parts[k] != null) foreach (var n in Needs(parts[k].GetType())) needed |= n.IsInstanceOfType(c);
                        if (needed) { more = true; continue; }
                        Object.DestroyImmediate(c);
                    }
                }
                if (!more) break;
            }
            foreach (var l in shell.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) if (r is TrailRenderer || r is LineRenderer) r.enabled = false;
        }

        /// <summary>Particle effects stay quiet until something draws them on purpose.</summary>
        public static void Quiet(GameObject shell)
        {
            foreach (var p in shell.GetComponentsInChildren<ParticleSystem>(true))
            {
                p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = p.main; main.playOnAwake = false;
                p.GetComponent<ParticleSystemRenderer>().enabled = false;
            }
        }

        private static Type[] Needs(Type t)
        {
            if (needs.TryGetValue(t, out var list)) return list;
            var found = new List<Type>();
            foreach (RequireComponent r in t.GetCustomAttributes(typeof(RequireComponent), true))
                foreach (var n in new[] { r.m_Type0, r.m_Type1, r.m_Type2 }) if (n != null) found.Add(n);
            return needs[t] = found.ToArray();
        }
    }
}
