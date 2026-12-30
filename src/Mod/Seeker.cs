using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>What the target camera writes over its picture. NaN: not known.</summary>
    internal struct Sighting
    {
        public string Name, Pilot, Grid; public bool Friend, Neutral, Flies; public float Heading, Height, Above, Speed, Closing, Size, Hour, Light;
        public Vector3 At;   // in the world, as Unity counts it now
    }

    /// <summary>
    /// The camera below the nose that looks at the selected target. It is a second one of the game's own, with the same lettering and the
    /// same view in the dark, but it draws on a picture of its own and is aimed from the recording.
    /// </summary>
    internal sealed class Seeker
    {
        private const float Start = 10f, Narrowest = 0.25f, Widest = 20f, Behind = 135f;
        private readonly GameObject off = new GameObject("Debrief target camera (off)"); private readonly GameObject body, letters; private readonly Camera cam, over; private readonly RenderTexture picture;
        private readonly Behaviour volume; private readonly object colors; private readonly Transform corner; private readonly GameObject boxLike; private readonly Sprite hostile, friendly;
        private readonly Dictionary<string, Component> parts = new Dictionary<string, Component>(); private readonly Dictionary<Component, string> written = new Dictionary<Component, string>(); private readonly Component box;
        private readonly Vector3 front, rear; private readonly string model; private Track target; private float lens = Start, last = float.NaN, lettersAt = float.NaN; private bool heat, hazy, was; private int frame;

        public bool Belongs(Track k) => k != null && k.ModelKey == model;
        /// <summary>The picture, or nothing while there is no target.</summary>
        public Texture Picture => target != null ? picture : null;

        /// <summary>One for this type of aircraft, or nothing when it has no such camera.</summary>
        public static Seeker For(Track k, GameObject from)
        {
            if (from == null) return null;
            var script = GameBridge.Find(from, "TargetCam").FirstOrDefault(); var place = script == null ? null : GameBridge.Place(script, "camMountForward"); if (place == null) return null;
            return new Seeker(k, from.transform, place, GameBridge.Place(script, "camMountRear"));
        }

        private Seeker(Track k, Transform from, Transform mount, Transform back)
        {
            model = k.ModelKey; off.SetActive(false); front = from.InverseTransformPoint(mount.position); rear = back != null ? from.InverseTransformPoint(back.position) : front;
            try
            {
                var (camera, canvas) = GameBridge.TargetCamera; if (camera == null || canvas == null) throw new InvalidOperationException("the game has none");
                body = Object.Instantiate(camera, off.transform, false); Mirror.Strip(body); var both = body.GetComponentsInChildren<Camera>(true); if (both.Length < 2) throw new InvalidOperationException("it is built in another way");
                cam = both[0]; over = both[1]; var like = cam.targetTexture; var form = like != null ? like.descriptor : new RenderTextureDescriptor(360, 240, RenderTextureFormat.ARGB32, 24);
                // Twice as fine as in the game, because here it is also looked at from close by.
                int finer = form.width < 600 ? 2 : 1; form.width *= finer; form.height *= finer; picture = new RenderTexture(form) { name = "Debrief target camera", filterMode = FilterMode.Bilinear }; cam.targetTexture = over.targetTexture = picture;
                cam.nearClipPlane = 2f; cam.farClipPlane = 60000f; cam.enabled = over.enabled = false;
                volume = body.GetComponentsInChildren<Behaviour>(true).FirstOrDefault(b => b != null && b.GetType().Name == "Volume");
                if (volume != null) { volume.enabled = false; colors = Look.EffectIn(volume, "ColorAdjustments"); }

                letters = Object.Instantiate(canvas, off.transform, false); var script = GameBridge.Find(letters, "TargetScreenUI").FirstOrDefault(); if (script == null) throw new InvalidOperationException("it has no lettering");
                foreach (var n in new[] { "typeText", "pilotText", "distance", "heading", "altitude", "rel_altitude", "speed", "rel_speed", "noLock", "magText", "modeText", "bearingText", "gridText", "bearingImg" }) if (GameBridge.Read(script, n) is Component c && c != null) parts[n] = c;
                foreach (var n in new[] { "lasingIcon" }) if (GameBridge.Read(script, n) is GameObject g && g != null && g.transform.IsChildOf(letters.transform)) g.SetActive(false);
                foreach (var n in new[] { "aimingBoxBgd", "aimingBoxImg", "aimingDotImg" }) if (GameBridge.Read(script, n) is Component c && c != null) c.gameObject.SetActive(false);
                if (GameBridge.Read(GameBridge.Read(script, "gunCCIPDisplay"), "crosshair") is Component cross && cross != null) cross.gameObject.SetActive(false);
                corner = GameBridge.Place(script, "bottomLeft"); boxLike = GameBridge.Read(script, "targetLockBox") as GameObject; hostile = GameBridge.Read(script, "targetBoxSprite") as Sprite; friendly = GameBridge.Read(script, "friendlyBoxSprite") as Sprite;
                Mirror.Strip(letters); foreach (var p in parts) p.Value.gameObject.SetActive(p.Key != "noLock");
                if (corner != null && boxLike != null) { var g = Object.Instantiate(boxLike, off.transform, false); Mirror.Strip(g); g.transform.SetParent(corner, false); g.SetActive(true); box = g.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == "Image"); }
                var sheet = letters.GetComponent<Canvas>(); sheet.worldCamera = over; var scaler = letters.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "CanvasScaler");
                if (scaler != null && Convert.ToInt32(Mirror.Get(scaler, "uiScaleMode") ?? 0) == 0) Mirror.Set(scaler, "scaleFactor", (float)(Mirror.Get(scaler, "scaleFactor") ?? 1f) * finer); else if (scaler == null) sheet.scaleFactor = finer;
                body.transform.SetParent(null, false); body.SetActive(false); letters.transform.SetParent(null, false); letters.SetActive(false);
                RenderPipelineManager.beginCameraRendering += Before; RenderPipelineManager.endCameraRendering += After;
            }
            catch { Destroy(); throw; }
        }

        public void Destroy()
        {
            RenderPipelineManager.beginCameraRendering -= Before; RenderPipelineManager.endCameraRendering -= After; if (hazy) { RenderSettings.fog = was; hazy = false; }
            if (body != null) Object.Destroy(body); if (letters != null) Object.Destroy(letters); Object.Destroy(off); target = null;
            if (picture != null) { if (cam != null) cam.targetTexture = null; if (over != null) over.targetTexture = null; picture.Release(); Object.Destroy(picture); }
        }

        /// <summary>Called with true before this camera takes its picture, and with false after it.</summary>
        public static Action<bool> Veil;

        /// <summary>Nobody looks at its picture now.</summary>
        /// <summary>In a video its picture is needed once for every picture of the film, and not for every pass.</summary>
        public static bool Due;
        public void Rest() { target = null; if (body != null && body.activeSelf) body.SetActive(false); if (letters != null && letters.activeSelf) letters.SetActive(false); }

        // Haze stops visible light, not heat.
        private void Before(ScriptableRenderContext context, Camera which) { if (which == cam) Veil?.Invoke(true); if (which == cam && heat) { was = RenderSettings.fog; hazy = true; RenderSettings.fog = false; } }
        private void After(ScriptableRenderContext context, Camera which) { if (which == cam) Veil?.Invoke(false); if (which == cam && hazy) { hazy = false; RenderSettings.fog = was; } }

        /// <param name="place">Where the aircraft is in the world, and <paramref name="turn"/> how it lies there.</param>
        public void Show(float t, Track of, Sighting s, Vector3 place, Quaternion turn)
        {
            if (!body.activeSelf) { body.SetActive(true); letters.SetActive(true); }
            float dt = Mathf.Abs(t - last); bool other = of != target, jumped = !(dt < 0.5f); last = t;
            var way = s.At - place; bool behind = Vector3.Angle(turn * Vector3.forward, way) > Behind; var eye = place + turn * (behind ? rear : front); way = s.At - eye; float far = Mathf.Max(1f, way.magnitude);
            // It starts wide and closes in on a new target within a few seconds. After a jump in time that is long over.
            float want = Mathf.Clamp(s.Size * 75f / far, Narrowest, Widest); if (other && !jumped) lens = Start; lens = jumped ? want : Mathf.Lerp(lens, want, 1f - Mathf.Exp(-dt)); target = of;
            // It hangs in a gimbal, so its picture stays level however the aircraft rolls.
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(way, Mathf.Abs(way.y) < far * 0.999f ? Vector3.up : turn * Vector3.up)); cam.fieldOfView = lens;
            heat = !float.IsNaN(s.Hour) && (s.Hour < 6f || s.Hour > 18f) || far > 10000f;
            if (volume != null) { volume.enabled = true; float day = Mathf.InverseLerp(0.02f, 0.4f, s.Light); Look.Override(colors, "saturation", -100f, heat); Look.Override(colors, "postExposure", heat ? Mathf.Lerp(3f, -0.5f, day) : Mathf.Lerp(0.5f, -1f, day)); Look.Override(colors, "contrast", heat ? 1f : 5f); }
            // Every second picture is enough for a screen of this size, and costs half as much.
            bool draws = (Pulse.Rendering ? Due : frame++ % 2 == 0) || other || jumped; cam.enabled = over.enabled = draws; if (!draws) return;
            if (box != null)
            {
                var on = cam.WorldToViewportPoint(s.At); var sheet = (RectTransform)letters.transform; box.transform.localPosition = new Vector3(on.x * sheet.rect.width, on.y * sheet.rect.height, 0f);
                var sprite = s.Friend ? friendly : hostile; if (sprite != null && !ReferenceEquals(Mirror.Get(box, "sprite"), sprite)) Mirror.Set(box, "sprite", sprite);
            }
            float tenth = Mathf.Floor(t * 10f); if (tenth == lettersAt && !other) return; lettersAt = tenth;
            string U(string how, float v) => GameBridge.UnitText(how, v); string N(float v, string how) => v.ToString(how, CultureInfo.InvariantCulture);
            Write("typeText", s.Name); Write("distance", "RNG " + U("DistanceReading", far)); Write("magText", "Mag x" + N(10f / lens, "F1")); Write("modeText", heat ? "MODE: IR" : "MODE: COLOR"); Write("gridText", s.Grid == "" ? "GRID: -" : "GRID: " + s.Grid);
            if (parts.TryGetValue("typeText", out var name)) Mirror.Paint(name, s.Neutral ? Color.white : GameBridge.Theme(s.Friend ? "HudUnitFriendly" : "HudUnitHostile", s.Friend ? Color.cyan : Color.red));
            if (parts.TryGetValue("pilotText", out var pilot)) { bool known = !string.IsNullOrEmpty(s.Pilot); if (pilot.gameObject.activeSelf != known) pilot.gameObject.SetActive(known); if (known) Write("pilotText", "Pilot : " + s.Pilot); if (name != null) Mirror.Paint(pilot, (Color)Mirror.Get(name, "color")); }
            Write("heading", s.Flies ? "HDG " + N(Mathf.Repeat(s.Heading, 360f), "F0") + "°" : "HDG -"); Write("altitude", s.Flies ? "ALT " + U("AltitudeReading", s.Height) : "ALT -"); Write("rel_altitude", s.Flies ? "REL " + U("AltitudeReading", s.Above) : "REL -");
            Write("speed", s.Flies ? "SPD " + U("SpeedReading", s.Speed) : "SPD -"); Write("rel_speed", s.Flies ? "REL " + U("SpeedReading", s.Closing) : "REL -");
            var seen = Quaternion.Inverse(turn) * way; float bearing = Mathf.Repeat(Mathf.Atan2(seen.x, seen.z) * Mathf.Rad2Deg, 360f); Write("bearingText", N(bearing, "F0") + "°");
            if (parts.TryGetValue("bearingImg", out var arrow)) arrow.transform.localEulerAngles = new Vector3(0f, 0f, -bearing);
        }

        private void Write(string part, string text) { if (!parts.TryGetValue(part, out var c) || written.TryGetValue(c, out var had) && had == text) return; written[c] = text; Mirror.Set(c, "text", text); }
    }
}
