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
        /// <summary>The newest ones. The game keeps fewer, but there nobody comes back to a crash later. One crash alone leaves up to twenty.</summary>
        private const int Most = 150;
        private sealed class Mark { public float T, Fades, Size, Burns, Across; public Vector3 At; public bool Flat, Burnt, Tried; public Material Look; public GameObject Decal; public Component Projector; }

        private readonly List<Mark> marks = new List<Mark>(); private readonly List<Mark> burns = new List<Mark>(); private readonly Transform world;
        private GameBridge.Woodland before; private int burnt; private int first, last = -1; private bool broken;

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
            marks.RemoveAll(m => !Under(m, out _));
            foreach (var m in marks) if (m.Burnt && Under(m, out _)) burns.Add(m); burns.Sort((a, b) => (a.T + a.Fades).CompareTo(b.T + b.Fades));
            // The match behind the replay may have burnt ground of its own.
            if (GameBridge.HasGround) { before = GameBridge.KeepGround(); GameBridge.FreshGround(); }
            if (marks.Count > 0) Plugin.Log.LogInfo("Scorch marks: " + marks.Count + ", burnt land: " + burns.Count + ".");
        }

        private bool Under(Mark m, out RaycastHit hit) { Vector3 at = m.At + world.position, half = Vector3.up * m.Size * 0.5f; return Physics.Linecast(at + half, at - half, out hit, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore); }

        public void Show(float t)
        {
            if (broken) return;
            int n = marks.Count; int now = -1; int lo = 0, hi = n; while (lo < hi) { int mid = (lo + hi) / 2; if (marks[mid].T <= t) lo = mid + 1; else hi = mid; } now = lo - 1; int from = Mathf.Max(0, now - Most + 1);
            for (int i = first; i <= last; i++) if (i < from || i > now) if (marks[i].Decal != null && marks[i].Decal.activeSelf) marks[i].Decal.SetActive(false);
            for (int i = from; i <= now; i++)
            {
                var m = marks[i]; if (!m.Tried) { m.Tried = true; try { Make(m); } catch (Exception e) { Plugin.Log.LogWarning("A scorch mark is missing: " + e.Message); } }
                if (m.Decal == null) continue; if (!m.Decal.activeSelf) m.Decal.SetActive(true);
                float much = m.Fades > 0f ? Mathf.Clamp01((t - m.T) / m.Fades) : 1f; if (much != m.Across) { m.Across = much; GameBridge.Set(m.Projector, "fadeFactor", much); }
            }
            first = from; last = now;
            if (before == null) return;
            int want = 0; while (want < burns.Count && burns[want].T + burns[want].Fades <= t) want++;
            if (want == burnt) return;
            try { if (want < burnt) { GameBridge.FreshGround(); burnt = 0; } for (; burnt < want; burnt++) GameBridge.BurnGround(burns[burnt].At, burns[burnt].Burns); }
            catch (Exception e) { broken = true; Plugin.Log.LogWarning("The burnt land stays as it is: " + e); }
        }

        private void Make(Mark m)
        {
            var like = GameBridge.ScorchMark; if (like == null || m.Look == null || !Under(m, out var hit)) return;
            var g = m.Decal = Object.Instantiate(like, world); m.Projector = GameBridge.DecalIn(g); if (m.Projector == null) { Object.Destroy(g); m.Decal = null; return; }
            g.name = "Debrief scorch mark"; GameBridge.Set(m.Projector, "size", new Vector3(m.Size, m.Size, m.Size * 0.2f)); GameBridge.Set(m.Projector, "material", m.Look); m.Across = -1f;
            g.transform.SetPositionAndRotation(hit.point, m.Flat ? Quaternion.LookRotation(Vector3.up) : Quaternion.LookRotation(-hit.normal));
        }

        /// <summary>What there is on the ground at the moment, for the test.</summary>
        public (int Marks, int Burnt) Now => (marks.Count(m => m.Decal != null && m.Decal.activeSelf), burnt);

        public void Destroy()
        {
            foreach (var m in marks) if (m.Decal != null) Object.Destroy(m.Decal);
            if (before != null) try { GameBridge.RestoreGround(before); } catch (Exception e) { Plugin.Log.LogWarning("The ground was not put back: " + e); } before = null;
        }
    }
}
