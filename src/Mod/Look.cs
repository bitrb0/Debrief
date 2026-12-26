using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The film look of Cinematic mode: sharper rendering, motion blur and depth of field. The parts of Unity that do this
    /// are not in the public reference files, so they are found by name. Whatever is not there is simply skipped.
    /// </summary>
    internal sealed class Look
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly GameObject host;
        private readonly object blur, focus;
        private readonly Object pipeline;
        private readonly object scaleBefore, samplesBefore;
        private readonly float lodBefore;
        private float scaleShown = float.NaN; private bool filmShown;

        public Look(int layer)
        {
            pipeline = GraphicsSettings.currentRenderPipeline;
            scaleBefore = Get(pipeline, "renderScale"); samplesBefore = Get(pipeline, "msaaSampleCount"); lodBefore = QualitySettings.lodBias;
            try
            {
                Type volume = Find("UnityEngine.Rendering.Volume", "Unity.RenderPipelines.Core.Runtime"), profile = Find("UnityEngine.Rendering.VolumeProfile", "Unity.RenderPipelines.Core.Runtime"),
                    motion = Find("UnityEngine.Rendering.Universal.MotionBlur", "Unity.RenderPipelines.Universal.Runtime"), depth = Find("UnityEngine.Rendering.Universal.DepthOfField", "Unity.RenderPipelines.Universal.Runtime");
                if (volume == null || profile == null) throw new Exception("this game version has no camera effects to add to");
                host = new GameObject("Debrief look") { layer = layer };
                var v = host.AddComponent(volume); var effects = ScriptableObject.CreateInstance(profile);
                Set(v, "isGlobal", true); Set(v, "priority", 1000f); Set(v, "sharedProfile", effects);
                var add = profile.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
                if (motion != null) blur = add.Invoke(effects, new object[] { motion, false });
                if (depth != null) focus = add.Invoke(effects, new object[] { depth, false });
                host.SetActive(false);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Motion blur and depth of field are not available: " + (e.InnerException ?? e).Message); }
        }

        private bool broken;
        public void Show(bool film, float distance, float lens)
        {
            if (broken) return;
            try { Apply(film, distance, lens); }
            catch (Exception e) { broken = true; Plugin.Log.LogWarning("The film look is off: " + e); Restore(); if (host != null) host.SetActive(false); }
        }

        private void Apply(bool film, float distance, float lens)
        {
            if (host != null) host.SetActive(film && (Settings.MotionBlur.Value > 0.01f || Settings.Focus.Value > 0.01f));
            if (film)
            {
                Override(blur, "intensity", Settings.MotionBlur.Value); Override(blur, "clamp", 0.05f); Override(blur, "quality", 2);
                float f = Settings.Focus.Value;
                Override(focus, "mode", f > 0.01f ? 2 : 0);   // 2 is the camera-like one
                Override(focus, "focusDistance", Mathf.Max(0.5f, distance)); Override(focus, "aperture", Mathf.Lerp(16f, 1f, f)); Override(focus, "focalLength", Mathf.Clamp(12f / Mathf.Tan(lens * 0.5f * Mathf.Deg2Rad) * (1f + 4f * f), 1f, 300f));
            }
            float scale = film ? Settings.Sharpness.Value : float.NaN;
            if (film == filmShown && (scale == scaleShown || !film)) return;
            filmShown = film; scaleShown = scale;
            if (film) { Set(pipeline, "renderScale", Mathf.Clamp((scaleBefore is float s ? s : 1f) * scale, 0.5f, 2f)); if (samplesBefore is int n) Set(pipeline, "msaaSampleCount", Mathf.Max(4, n)); QualitySettings.lodBias = Mathf.Max(lodBefore, 4f); }
            else Restore();
        }

        private void Restore()
        {
            if (scaleBefore != null) Set(pipeline, "renderScale", scaleBefore);
            if (samplesBefore != null) Set(pipeline, "msaaSampleCount", samplesBefore);
            QualitySettings.lodBias = lodBefore;
        }

        public void Destroy() { Restore(); if (host != null) Object.Destroy(host); }

        private static Type Find(string name, string assembly) => Type.GetType(name + ", " + assembly);
        private static readonly Dictionary<(Type, string), PropertyInfo> props = new Dictionary<(Type, string), PropertyInfo>();
        private static PropertyInfo Prop(Type t, string name) { if (!props.TryGetValue((t, name), out var p)) { for (var c = t; c != null && p == null; c = c.BaseType) p = c.GetProperty(name, Any | BindingFlags.DeclaredOnly); props[(t, name)] = p; } return p; }
        private static object Get(object o, string name) => o == null ? null : Prop(o.GetType(), name)?.GetValue(o, null);
        private static void Set(object o, string name, object value)
        {
            if (o == null) return;
            var p = Prop(o.GetType(), name);
            if (p != null) p.SetValue(o, value, null); else o.GetType().GetField(name, Any)?.SetValue(o, value);
        }

        // A camera effect's setting has a value and a "use this" tick.
        private static void Override(object effect, string setting, object value)
        {
            var s = effect?.GetType().GetField(setting, Any)?.GetValue(effect);
            if (s == null) return;
            var p = Prop(s.GetType(), "value");
            if (p == null) return;
            p.SetValue(s, p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, value) : value, null);
            Set(s, "overrideState", true);
        }
    }
}
