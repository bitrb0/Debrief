using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>What explosions do to the game's map: holes in the clouds, burnt ground, felled trees and houses that come down.</summary>
    internal static partial class GameBridge
    {
        public static void Set(object on, string name, object value) { if (!IsGone(on)) Write(on.GetType(), on, name, value); }
        private static Type TypeOf(string name) => types.TryGetValue(name, out var t) ? t : null;

        /// <summary>Own copies: the curves of the game go when the effect goes that they belong to.</summary>
        public static AnimationCurve Curve(object from, string name) => Read(from, name) is AnimationCurve c && c.length > 0 ? new AnimationCurve(c.keys) { preWrapMode = c.preWrapMode, postWrapMode = c.postWrapMode } : null;
        public static Gradient Shades(object from, string name)
        {
            if (!(Read(from, name) is Gradient g)) return null;
            var own = new Gradient { mode = g.mode }; own.SetKeys(g.colorKeys, g.alphaKeys); return own;
        }
        /// <summary>The game marks many values as "may be switched off". Nothing when it is.</summary>
        public static object Maybe(object from, string name) { var o = Read(from, name); return o != null && Read(o, "Enabled") is bool on && on ? Read(o, "Value") : null; }
        public static AnimationCurve MaybeCurve(object from, string name) { var o = Read(from, name); return o != null && Read(o, "Enabled") is bool on && on ? Curve(o, "Value") : null; }

        /// <summary>How long the game leaves an effect standing, or 0 when it does not say.</summary>
        public static float Deletion(GameObject effect) { foreach (var d in Find(effect, "TimedDeletion")) return Value(d, "deleteDelay"); return 0f; }
        public static GameObject ScorchMark => Read(Read(assets, null, "i"), "scorchMarkDecal") as GameObject is GameObject g && g != null ? g : null;
        /// <summary>Every button of the menu that can be seen now, no matter which mod put it there. In the measures of our own screen, from the top down.</summary>
        public static void MenuButtons(List<Rect> into, float scale, float height)
        {
            into.Clear(); var kind = TypeOf("UnityEngine.UI.Selectable") ?? Type.GetType("UnityEngine.UI.Selectable, UnityEngine.UI"); if (kind == null) return; var corners = new Vector3[4];
            foreach (var o in Object.FindObjectsOfType(kind))
            {
                if (!(o is Behaviour b) || !b.isActiveAndEnabled || !(b.transform is RectTransform r)) continue; var on = b.GetComponentInParent<Canvas>(); if (on == null || !on.isActiveAndEnabled) continue; on = on.rootCanvas; var cam = on.renderMode == RenderMode.ScreenSpaceOverlay ? null : on.worldCamera;
                r.GetWorldCorners(corners); float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; foreach (var c in corners) { var p = cam != null ? (Vector2)cam.WorldToScreenPoint(c) : (Vector2)c; x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
                // Something that fills the whole screen only catches clicks.
                if (x1 - x0 < 4f || y1 - y0 < 4f || (x1 - x0) * scale > 1500f && (y1 - y0) * scale > height * 0.6f) continue; into.Add(Rect.MinMaxRect(x0 * scale, height - y1 * scale, x1 * scale, height - y0 * scale));
            }
        }
        /// <summary>
        /// The game stops drawing marks on the ground at a distance that suits a cockpit. A camera with a long lens, or one high above, saw clean ground there.
        /// </summary>
        /// <returns>What puts it back.</returns>
        public static Action DecalsReach(float far)
        {
            var was = new List<(Object Of, object Set, float Reach)>(); void Again(Object of) => Write(of.GetType(), of, "m_RecreateSystems", true);
            var kind = TypeOf("UnityEngine.Rendering.Universal.DecalRendererFeature") ?? Type.GetType("UnityEngine.Rendering.Universal.DecalRendererFeature, Unity.RenderPipelines.Universal.Runtime"); if (kind == null) return () => { };
            foreach (var f in Resources.FindObjectsOfTypeAll(kind))
                if (f != null && Read(f, "m_Settings") is object draws && Read(draws, "maxDrawDistance") is float old && old < far) { was.Add((f, draws, old)); Write(draws.GetType(), draws, "maxDrawDistance", far); Again(f); }
            if (was.Count > 0) Plugin.Log.LogInfo("Marks on the ground are drawn up to " + far / 1000f + " km away, in the game " + was[0].Reach / 1000f + " km.");
            return () => { foreach (var (of, draws, old) in was) if (of != null) { Write(draws.GetType(), draws, "maxDrawDistance", old); Again(of); } };
        }
        public static bool IsDecal(Component c) => c != null && c.GetType().Name == "DecalProjector";
        public static Component DecalIn(GameObject g) { foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) if (IsDecal(c)) return c; return null; }

        // ---- the flash ----

        /// <summary>The game darkens the picture while the flash of a nuclear explosion is in sight, like an eye that narrows.</summary>
        public static void Blinds(Light light) { try { MethodOf("ExposureController", "RegisterBrightLight")?.Invoke(null, new object[] { light }); } catch (TargetInvocationException) { } }
        /// <summary>After a jump to another moment, the picture is as bright right away as it would be there in the end.</summary>
        public static void SettleExposure()
        {
            var now = Read(Read(exposure, null, "colorAdjustments"), "postExposure"); if (now == null || !(Read(exposure, null, "targetExposure") is float f)) return;
            Set(now, "value", f); Write(exposure, null, "adjustmentSpeed", 0f);
        }

        /// <summary>What the game does to its exposure in every frame, but in the time of a film. The game measures with a clock that knows nothing of it.</summary>
        public static void FilmExposure(ref float now, ref float speed, float passed)
        {
            var value = Read(Read(exposure, null, "colorAdjustments"), "postExposure"); if (value == null || !(Read(exposure, null, "targetExposure") is float aim)) return; if (float.IsNaN(now)) now = aim;
            if (passed > 0f) now = Mathf.SmoothDamp(now, aim, ref speed, aim < now ? 0.5f : 4f, 10f, passed); Set(value, "value", now); Write(exposure, null, "adjustmentSpeed", 0f);
        }

        /// <summary>How the edges of a camera's picture are smoothed: returns the present way, and sets another one, or none.</summary>
        public static object Smoothing(Camera camera, object to)
        {
            var data = camera.GetComponent("UniversalAdditionalCameraData"); var p = data?.GetType().GetProperty("antialiasing"); if (p == null) return null; var was = p.GetValue(data, null); p.SetValue(data, to ?? Enum.ToObject(p.PropertyType, 0), null); return was;
        }
        /// <summary>Whether a camera draws by itself, and not as a layer of another one.</summary>
        public static bool StandsAlone(Camera camera) { var data = camera.GetComponent("UniversalAdditionalCameraData"); var p = data?.GetType().GetProperty("renderType"); return p == null || Convert.ToInt32(p.GetValue(data, null)) == 0; }

        // ---- what the match behind the replay has left lying around ----

        /// <summary>Everything that explosions of the match have put into the world and that is still there: clouds, rings, scorch marks and rubble.</summary>
        public static IEnumerable<Component> Leftovers()
        {
            foreach (var name in new[] { "MushroomCloud", "Shockwave", "DecalSpawner", "LightAnimation" })
                if (TypeOf(name) is Type t) foreach (var o in Object.FindObjectsOfType(t)) if (o is Component c && !Ours(c)) foreach (var r in c.GetComponentsInChildren<Component>()) if (r is Renderer || r is Light || IsDecal(r)) yield return r;
            // Scorch marks are cut loose from their explosion and hang under the map's zero point.
            if (MapRoot is Transform root) foreach (var d in root.GetComponentsInChildren<MonoBehaviour>()) if (IsDecal(d) && d.GetComponentInParent(unit) == null && d.name.Contains("(Clone)")) yield return d;
            foreach (var u in UnitsInScene()) if (Read(u, "wreckageSpawn") is IEnumerable all) foreach (var o in all) if (o is GameObject g && g != null) foreach (var r in g.GetComponentsInChildren<Renderer>()) yield return r;
        }
        private static bool Ours(Component c) => c.transform.root.name.StartsWith("Debrief");
        public static IEnumerable<Behaviour> LiveFlashes() { if (TypeOf("LightAnimation") is Type t) foreach (var o in Object.FindObjectsOfType(t)) if (o is Behaviour b && !Ours(b)) yield return b; }

        // ---- holes in the clouds ----

        private static object CloudHoles => Read(Read(level, null, "i"), "CloudExplosions");
        /// <summary>The holes that the match behind the replay has in its clouds.</summary>
        public static List<object> Holes() { var list = new List<object>(); if (Read(CloudHoles, "explosions") is IEnumerable all) foreach (var o in all) list.Add(o); return list; }
        public static void SetHoles(List<object> holes)
        {
            var all = CloudHoles; var i = Read(level, null, "i"); var add = MethodOf("LevelInfo", "RegisterCloudExplosion"); if (all == null || add == null || IsGone(i)) return;
            Read(all, "Clear"); foreach (var h in holes) add.Invoke(i, new[] { h });
        }
        public static object Hole(Vector3 place, float age, float from, float to, float seconds, Component light)
        {
            var t = TypeOf("CloudExplosion"); if (t == null) return null; var h = Activator.CreateInstance(t);
            Write(t, h, "PositionFromDatum", place); Write(t, h, "StartTime", Time.time - age); Write(t, h, "InitialRadius", from); Write(t, h, "MaxRadius", to); Write(t, h, "ExpansionDuration", seconds);
            if (light != null) Write(t, h, "CloudLight", light); return h;
        }

        // ---- burnt ground and trees ----

        private static object Ground => Read(TypeOf("BlastManager"), null, "i");
        public static bool HasGround => !IsGone(Ground) && Read(Ground, "Texture") is RenderTexture t && t != null;

        internal sealed class Woodland { public RenderTexture Burnt; public readonly List<(GraphicsBuffer Buffer, Vector3[] Trees)> Trees = new List<(GraphicsBuffer, Vector3[])>(); }
        private static IEnumerable<Object> TreeRenderers() { var t = TypeOf("TreeRenderer"); return t == null ? new Object[0] : (IEnumerable<Object>)Object.FindObjectsOfType(t); }

        /// <summary>Keeps how the ground and the trees of the match look, to put them back later.</summary>
        public static Woodland KeepGround()
        {
            var now = Read(Ground, "Texture") as RenderTexture; var kept = new Woodland { Burnt = new RenderTexture(now.descriptor) }; Graphics.CopyTexture(now, kept.Burnt);
            foreach (var r in TreeRenderers())
                if (Read(r, "treePositionBuffer") is GraphicsBuffer b && b.IsValid()) { var trees = new Vector3[b.count]; b.GetData(trees); kept.Trees.Add((b, trees)); }
            return kept;
        }
        /// <summary>Every tree stands and nothing is burnt, as at the start of a mission.</summary>
        public static void FreshGround()
        {
            Forget(); Read(Ground, "ClearMap");
            foreach (var r in TreeRenderers())
                if (Read(r, "treePositionBuffer") is GraphicsBuffer b && b.IsValid() && Read(r, "PositionData") is TextAsset data)
                { var bytes = data.bytes; var trees = new Vector3[Mathf.Min(b.count, bytes.Length / 12)]; var numbers = new float[trees.Length * 3]; Buffer.BlockCopy(bytes, 0, numbers, 0, numbers.Length * 4); for (int i = 0; i < trees.Length; i++) trees[i] = new Vector3(numbers[i * 3], numbers[i * 3 + 1], numbers[i * 3 + 2]); b.SetData(trees); }
            Write(TypeOf("DetailRenderer"), null, "DatumShifted", true);
        }
        public static void RestoreGround(Woodland kept)
        {
            Forget(); if (HasGround && Read(Ground, "Texture") is RenderTexture now && kept.Burnt != null) Graphics.CopyTexture(kept.Burnt, now);
            foreach (var (b, trees) in kept.Trees) if (b != null && b.IsValid()) b.SetData(trees);
            if (kept.Burnt != null) { kept.Burnt.Release(); Object.Destroy(kept.Burnt); }
            Write(TypeOf("DetailRenderer"), null, "DatumShifted", true);
        }
        // What was asked for and not yet drawn.
        private static void Forget() { var q = Read(Ground, "Blasts"); q?.GetType().GetMethod("Clear")?.Invoke(q, null); }
        public static void BurnGround(Vector3 place, float radius)
        {
            var add = MethodOf("BlastManager", "AddBlast"); if (add == null) return;
            var at = add.GetParameters()[0].ParameterType.GetConstructor(new[] { typeof(float), typeof(float), typeof(float) });
            add.Invoke(Ground, new[] { at.Invoke(new object[] { place.x, place.y, place.z }), radius });
        }

        // ---- houses ----

        public static IEnumerable<Component> Houses() { var t = TypeOf("MapBuilding"); if (t != null) foreach (var o in Object.FindObjectsOfType(t)) if (o is Component c) yield return c; }
        /// <summary>What is left of a building or a house when it is destroyed.</summary>
        public static GameObject RuinOf(Component c) => (Read(c, "wreckage") ?? Read(c, "destroyedPrefab")) as GameObject is GameObject g && g != null ? g : null;
        /// <summary>A lamp post or a hangar without a ruin of its own sinks into the ground.</summary>
        public static bool Sinks(Component c) => scenery != null && scenery.IsInstanceOfType(c) || Read(c, "wreckage") == null && building != null && building.IsInstanceOfType(c);
        public static Transform MapRoot => Read(datum, null, "origin") as Transform;

        /// <summary>How much of a house a shock wave breaks: 100 or more brings it down.</summary>
        public static float Shaken(Component house, float distance, float power)
        {
            var armor = Read(house, "armorProperties"); if (armor == null) return 0f;
            float strong = Value(armor, "blastArmor"), size = Mathf.Max(1f, Value(house, "radius")), far = Mathf.Max(distance / power, 1f), press = 25000f / (far * far * far); if (press < 0.5f) return 0f;
            float reached = Mathf.Max(power, distance), share = Mathf.Clamp01(Mathf.Clamp(reached * reached / (Mathf.PI * size * size), 0f, 10f) / (1f + strong * 0.02f));
            return Mathf.Max(press - strong, 0f) * share / Mathf.Max(Value(armor, "blastTolerance"), 0.01f);
        }

        /// <summary>One of the shared dust and smoke systems of the game.</summary>
        public static ParticleSystem Dust(string name)
        {
            foreach (var s in List(Read(TypeOf("ParticleEffectManager"), null, "i"), "globalParticleSystems")) if (Text(Read(s, "name")) == name) return Read(s, "system") as ParticleSystem;
            return null;
        }
    }
}
