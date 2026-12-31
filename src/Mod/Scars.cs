using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// What explosions leave on the ground: scorch marks, and after a nuclear one a burnt land where the trees are gone. The game only ever adds to
    /// this. Here it is worked out again when time goes back past an explosion, and the ground of the match is put back when the replay closes.
    /// </summary>
    internal sealed class Scars
    {
        /// <summary>So many at once, those closest to the camera. The game keeps the newest twenty, but there nobody comes back to a crash later. Here it was the newest 150, and in a long battle the marks of everything before were gone.</summary>
        private const int Most = 220; private const float Far = 25000f; private Action reach; private readonly List<Mark> shown = new List<Mark>(); private Mark[] close = new Mark[0]; private float[] ranks = new float[0]; private Vector3 stood; private int known = -1;
        private sealed class Mark { public float T, Fades, Size, Burns, Across; public Vector3 At; public bool Flat, Burnt, Tried, Shown; public Vector3 Ground, Up; public Material Look; public GameObject Decal; public Component Projector; }

        private readonly List<Mark> marks = new List<Mark>(); private readonly List<Mark> burns = new List<Mark>(); private readonly Transform world;
        private GameBridge.Woodland before; private int burnt; private bool broken;

        public Scars(Transform world) { this.world = world; }

        public void Add(GameObject effect, float t, Vector3 at)
        {
            foreach (var d in GameBridge.Find(effect, "DecalSpawner"))
                marks.Add(new Mark { T = t, At = at, Fades = GameBridge.Value(d, "fadeInTime"), Size = GameBridge.Value(d, "decalSize"), Look = GameBridge.Read(d, "decalMaterial") as Material, Flat = GameBridge.Read(d, "verticalProjection") is bool v && v, Burnt = GameBridge.Read(d, "drawBlastMap") is bool b && b, Burns = GameBridge.Value(d, "blastRadius") });
        }

        /// <summary>To be called once, when all of them are known.</summary>
        public void Begin()
        {
            marks.Sort((a, b) => a.T.CompareTo(b.T));
            // Only where there is ground close enough below, as in the game. What blew up in the air must not use up the room.
            marks.RemoveAll(m => { if (!Under(m, out var hit)) return true; m.Ground = hit.point - world.position; m.Up = hit.normal; return false; });
            foreach (var m in marks) if (m.Burnt) burns.Add(m); reach = GameBridge.DecalsReach(Far); burns.Sort((a, b) => (a.T + a.Fades).CompareTo(b.T + b.Fades));
            // The match behind the replay may have burnt ground of its own.
            if (GameBridge.HasGround) { before = GameBridge.KeepGround(); GameBridge.FreshGround(); }
            if (marks.Count > 0) Plugin.Log.LogInfo("Scorch marks: " + marks.Count + ", burnt land: " + burns.Count + ".");
        }

        private bool Under(Mark m, out RaycastHit hit) { Vector3 at = m.At + world.position, half = Vector3.up * m.Size * 0.5f; return Physics.Linecast(at + half, at - half, out hit, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore); }

        /// <param name="eye">The camera, on the map.</param>
        public void Show(float t, Vector3 eye)
        {
            if (broken) return;
            int n = marks.Count, lo = 0, hi = n; while (lo < hi) { int mid = (lo + hi) / 2; if (marks[mid].T <= t) lo = mid + 1; else hi = mid; }
            if (lo != known || (eye - stood).sqrMagnitude > 200f * 200f)
            {
                known = lo; stood = eye; foreach (var m in shown) m.Shown = false; var had = new List<Mark>(shown); shown.Clear(); if (close.Length < n) { close = new Mark[n]; ranks = new float[n]; }
                // A large mark is seen from further away.
                for (int i = 0; i < lo; i++) { close[i] = marks[i]; ranks[i] = (marks[i].Ground - eye).magnitude / Mathf.Max(5f, marks[i].Size); } if (lo > Most) Array.Sort(ranks, close, 0, lo);
                for (int i = 0; i < lo && i < Most; i++) { close[i].Shown = true; shown.Add(close[i]); } foreach (var m in had) if (!m.Shown && m.Decal != null && m.Decal.activeSelf) m.Decal.SetActive(false);
            }
            int made = 0;
            foreach (var m in shown)
            {
                if (!m.Tried) { if (made++ > 40) continue; m.Tried = true; try { Make(m); } catch (Exception e) { Plugin.Log.LogWarning("A scorch mark is missing: " + e.Message); } }
                if (m.Decal == null) continue; if (!m.Decal.activeSelf) m.Decal.SetActive(true);
                float much = m.Fades > 0f ? Mathf.Clamp01((t - m.T) / m.Fades) : 1f; if (much != m.Across) { m.Across = much; GameBridge.Set(m.Projector, "fadeFactor", much); }
            }
            if (before == null) return;
            int want = 0; while (want < burns.Count && burns[want].T + burns[want].Fades <= t) want++;
            if (want == burnt) return;
            try { if (want < burnt) { GameBridge.FreshGround(); burnt = 0; } for (; burnt < want; burnt++) GameBridge.BurnGround(burns[burnt].At, burns[burnt].Burns); }
            catch (Exception e) { broken = true; Plugin.Log.LogWarning("The burnt land stays as it is: " + e); }
        }

        private void Make(Mark m)
        {
            var like = GameBridge.ScorchMark; if (like == null || m.Look == null) return;
            var g = m.Decal = Object.Instantiate(like, world); m.Projector = GameBridge.DecalIn(g); if (m.Projector == null) { Object.Destroy(g); m.Decal = null; return; }
            g.name = "Debrief scorch mark"; GameBridge.Set(m.Projector, "size", new Vector3(m.Size, m.Size, m.Size * 0.2f)); GameBridge.Set(m.Projector, "material", m.Look); GameBridge.Set(m.Projector, "drawDistance", Far); m.Across = -1f;
            g.transform.localPosition = m.Ground; g.transform.localRotation = m.Flat ? Quaternion.LookRotation(Vector3.up) : Quaternion.LookRotation(-m.Up);
        }

        /// <summary>What there is on the ground at the moment, for the test.</summary>
        public (int Marks, int Burnt) Now => (marks.Count(m => m.Decal != null && m.Decal.activeSelf), burnt);

        public void Destroy()
        {
            foreach (var m in marks) if (m.Decal != null) Object.Destroy(m.Decal); try { reach?.Invoke(); } catch (Exception e) { Plugin.Log.LogWarning("How far marks on the ground are seen was not put back: " + e.Message); } reach = null;
            if (before != null) try { GameBridge.RestoreGround(before); } catch (Exception e) { Plugin.Log.LogWarning("The ground was not put back: " + e); } before = null;
        }
    }
}
