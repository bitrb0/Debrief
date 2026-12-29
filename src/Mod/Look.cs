using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The film look of Cinematic mode: more detail at a distance, motion blur and depth of field. The game's own drawing
    /// resolution must stay as it is: its clouds keep the largest size they ever saw, and break for good when it changes. The parts of Unity that do this
    /// are not in the public reference files, so they are found by name. Whatever is not there is simply skipped.
    /// </summary>
    internal sealed class Look
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly GameObject host;
        private readonly object blur, focus, tone, grain, edge, split;
        private object gameTone, gameEdge; private readonly float lodBefore;
        private float detailShown = float.NaN;

        public Look(int layer)
        {
            lodBefore = QualitySettings.lodBias;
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
                object Add(string name) { var t = Find("UnityEngine.Rendering.Universal." + name, "Unity.RenderPipelines.Universal.Runtime"); return t == null ? null : add.Invoke(effects, new object[] { t, false }); }
                tone = Add("ColorAdjustments"); grain = Add("FilmGrain"); edge = Add("Vignette"); split = Add("ChromaticAberration");
                host.SetActive(false);
                if (GameBridge.LookVolume is object own) { gameTone = EffectIn(own, "ColorAdjustments"); gameEdge = EffectIn(own, "Vignette"); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Motion blur and depth of field are not available: " + (e.InnerException ?? e).Message); }
        }

        // A video has its own settings: its motion blur comes from real passes, and nothing far away is simplified.
        private static float Smear => Pulse.Rendering ? 0f : Settings.MotionBlur.Value; private static float Soft => Pulse.Rendering ? Settings.RenderFocus.Value : Settings.Focus.Value; private static float Fine => Pulse.Rendering ? 4f : Settings.Detail.Value;
        private bool broken; private Picture shown = Picture.Eye; private float strainShown;
        /// <param name="strain">How much of the sight a pilot loses under load, 0 to 1: the edges go dark first, then the colors.</param>
        /// <param name="through">The picture of an old gun camera is pale, greenish and soft. That of a seeker has no color, and a radar sees nothing of the land.</param>
        public void Show(bool film, float distance, float lens, Picture through, float strain = 0f, float pull = 0f)
        {
            if (broken) return;
            try { Apply(film, distance, lens, through, strain, pull); }
            catch (Exception e) { broken = true; Plugin.Log.LogWarning("The film look is off: " + e); Restore(); if (host != null) host.SetActive(false); }
        }

        private void Apply(bool film, float distance, float lens, Picture through, float strain, float pull)
        {
            bool gun = through != Picture.Eye, movie = through == Picture.Film;
            if (host != null) host.SetActive(gun || strain > 0f || film && (Smear > 0.01f || Soft > 0.01f || pull > 0.002f));
            if (film)
            {
                Override(blur, "intensity", Smear); Override(blur, "clamp", 0.05f); Override(blur, "quality", 2);
                float f = Soft; distance = Mathf.Max(0.5f, distance);
                Override(focus, "mode", f > 0.01f || pull > 0.002f ? 2 : 0);   // 2 is the camera-like one
                // How strong the lens blurs is its length squared by its opening. The blur of what is out of focus is that divided by the distance of what is in focus.
                float open = Mathf.Lerp(16f, 1f, f), length = Mathf.Clamp(12f / Mathf.Tan(lens * 0.5f * Mathf.Deg2Rad) * (1f + 4f * f), 1f, 300f), strength = f > 0.01f ? length * length / (1000f * open) : 0f, set = Core.FocusPull.Distance(distance, pull, ref strength);
                if (pull > 0.002f) { open = 1f; length = Mathf.Clamp(Mathf.Sqrt(strength * 1000f), 1f, 300f); }
                Override(focus, "focusDistance", Mathf.Max(0.3f, set)); Override(focus, "aperture", open); Override(focus, "focalLength", length);
            }
            // The game always has dark corners, and an exposure of its own. The pilot's eye starts from those, or the picture would jump at the first bit of load.
            if (!gun)
            {
                if (shown != Picture.Eye) { Override(blur, "intensity", 0f); if (!film) Override(focus, "mode", 0); }
                shown = Picture.Eye; strainShown = -1f; float eased = strain * strain * (3f - 2f * strain);
                Override(tone, "contrast", 0f, false); Override(tone, "colorFilter", Color.white, false); Override(grain, "intensity", 0f, false); Override(split, "intensity", 0f, false);
                Override(tone, "saturation", Mathf.Lerp(Current(gameTone, "saturation", 0f), -92f, eased), strain > 0f); Override(tone, "postExposure", Current(gameTone, "postExposure", 0f) - 0.9f * eased, strain > 0f);
                Override(edge, "intensity", Mathf.Lerp(Current(gameEdge, "intensity", 0f), 0.72f, eased), strain > 0f); Override(edge, "smoothness", Mathf.Lerp(Current(gameEdge, "smoothness", 0.2f), 0.9f, eased), strain > 0f);
            }
            else if (through != shown || Mathf.Abs(strain - strainShown) > 0.004f || strain == 0f && strainShown != 0f)
            {
                shown = through; strainShown = strain;
                float bright = through == Picture.Film ? 0.12f : through == Picture.Heat ? -1.5f : through == Picture.Dark ? -4.2f : 0f;
                Override(tone, "saturation", Mathf.Lerp(movie ? -62f : gun ? -100f : 0f, gun && !movie ? -100f : -92f, strain)); Override(tone, "contrast", movie ? -14f : through == Picture.Television ? 24f : through == Picture.Heat ? 38f : 0f); Override(tone, "postExposure", bright - 0.9f * strain * strain); Override(tone, "colorFilter", movie ? new Color(0.84f, 1f, 0.88f, 1f) : through == Picture.Dark ? new Color(0.55f, 1f, 0.7f, 1f) : Color.white);
                Override(grain, "intensity", gun ? 0.55f : 0f); Override(grain, "response", 0.5f); Override(edge, "intensity", Mathf.Lerp(gun ? 0.34f : 0f, 0.68f, strain)); Override(edge, "smoothness", Mathf.Lerp(0.55f, 0.9f, strain)); Override(split, "intensity", gun ? 0.35f : 0f);
            }
            // The softness of a small video picture. The game's own drawing size has to stay as it is.
            if (gun) { Override(focus, "mode", 1); Override(focus, "gaussianStart", 0f); Override(focus, "gaussianEnd", 0.1f); Override(focus, "gaussianMaxRadius", 0.55f); if (!film) Override(blur, "intensity", 0f); }
            float detail = film ? Mathf.Max(1f, Fine) : 1f;
            if (detail == detailShown) return;
            detailShown = detail; QualitySettings.lodBias = lodBefore * detail;
        }

        private void Restore() => QualitySettings.lodBias = lodBefore;

        public void Destroy() { Restore(); if (host != null) Object.Destroy(host); }

        private static Type Find(string name, string assembly) => Type.GetType(name + ", " + assembly);
        private static readonly Dictionary<(Type, string), PropertyInfo> props = new Dictionary<(Type, string), PropertyInfo>();
        private static PropertyInfo Prop(Type t, string name) { if (!props.TryGetValue((t, name), out var p)) { for (var c = t; c != null && p == null; c = c.BaseType) p = c.GetProperty(name, Any | BindingFlags.DeclaredOnly); props[(t, name)] = p; } return p; }
        private static void Set(object o, string name, object value)
        {
            if (o == null) return;
            var p = Prop(o.GetType(), name);
            if (p != null) p.SetValue(o, value, null); else o.GetType().GetField(name, Any)?.SetValue(o, value);
        }

        // A camera effect's setting has a value and a "use this" tick.
        internal static void Override(object effect, string setting, object value, bool use = true)
        {
            var s = effect?.GetType().GetField(setting, Any)?.GetValue(effect);
            if (s == null) return;
            var p = Prop(s.GetType(), "value");
            if (p == null) return;
            p.SetValue(s, p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, value) : value, null);
            Set(s, "overrideState", use);
        }

        /// <summary>What a camera effect is set to now.</summary>
        private static float Current(object effect, string setting, float otherwise)
        {
            var s = effect?.GetType().GetField(setting, Any)?.GetValue(effect); if (s == null) return otherwise;
            if (Prop(s.GetType(), "overrideState")?.GetValue(s, null) is bool on && !on) return otherwise; return Prop(s.GetType(), "value")?.GetValue(s, null) is float f ? f : otherwise;
        }

        /// <summary>One effect of a volume that the game made. What is changed there changes only that volume.</summary>
        internal static object EffectIn(object volume, string name)
        {
            var profile = Prop(volume.GetType(), "profile")?.GetValue(volume, null); if (profile == null) return null;
            if (profile.GetType().GetField("components", Any)?.GetValue(profile) is System.Collections.IEnumerable all) foreach (var e in all) if (e != null && e.GetType().Name == name) return e;
            return null;
        }
    }
}
