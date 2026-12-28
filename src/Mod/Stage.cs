using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>Freezes the real match, hides its units and screens, borrows the camera, and puts all of it back afterwards.</summary>
    internal sealed class Stage
    {
        private static readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        private struct Screen { public CanvasGroup Group; public bool Added, Clicks, Active; public float Alpha; }
        private readonly List<Screen> screens = new List<Screen>();
        private readonly List<(Light, float)> flashes = new List<(Light, float)>();
        private readonly List<Behaviour> stopped = new List<Behaviour>();
        private readonly List<Light> lights = new List<Light>();
        private readonly object cameraMode;
        private readonly float timeScale;
        private readonly bool audioPaused;
        private readonly Behaviour manager, cockpit;
        private readonly bool managerOn, cockpitOn;
        private readonly Transform parent;
        private readonly Vector3 localPos; private readonly Quaternion localRot;
        private readonly float fov, near, far;
        private readonly CursorLockMode cursorLock; private readonly bool cursorVisible;
        public readonly Camera Camera;

        /// <summary>Lets the match go on behind the replay. Only the self-test does that, to compare with the real thing.</summary>
        public static bool Flows;
        public static bool WasVisible(Renderer r) => hidden.Contains(r);
        public bool Broken => Camera == null;

        public Stage(Camera camera)
        {
            Camera = camera;
            cameraMode = GameBridge.CameraMode;
            timeScale = Time.timeScale; audioPaused = AudioListener.pause;
            cursorLock = Cursor.lockState; cursorVisible = Cursor.visible;
            manager = GameBridge.CameraManager; managerOn = manager != null && manager.enabled;
            cockpit = GameBridge.CockpitCamera; cockpitOn = cockpit != null && cockpit.enabled;
            var t = camera.transform;
            parent = t.parent; localPos = parent != null ? t.localPosition : t.position - GameBridge.Origin; localRot = t.localRotation; fov = camera.fieldOfView; near = camera.nearClipPlane; far = camera.farClipPlane;
        }

        /// <summary>Kept apart from the constructor, so Close() can undo it even when it fails half way.</summary>
        public void Open()
        {
            hidden.Clear();
            // Not GameBridge.Units(): that list leaves out wrecks.
            foreach (var u in GameBridge.UnitsInScene())
            {
                if (GameBridge.KindOf(u) == Core.UnitKind.Building) continue;
                foreach (var piece in GameBridge.Pieces(u))
                {
                    foreach (var r in piece.GetComponentsInChildren<Renderer>()) Hide(r);
                    foreach (var l in piece.GetComponentsInChildren<Light>()) if (l.enabled) { l.enabled = false; lights.Add(l); }
                }
            }
            // Smoke, fire and trails of the frozen match would otherwise hang in the air.
            foreach (var r in Object.FindObjectsOfType<ParticleSystemRenderer>()) Hide(r);
            foreach (var r in Object.FindObjectsOfType<TrailRenderer>()) Hide(r);
            // So would its mushroom clouds, scorch marks and ruins.
            try
            {
                foreach (var b in GameBridge.LiveFlashes()) if (b.enabled) { b.enabled = false; stopped.Add(b); foreach (var l in b.GetComponentsInChildren<Light>()) { flashes.Add((l, l.intensity)); l.intensity = 0f; } }   // even a hidden flash would keep the picture dark
                foreach (var c in new List<Component>(GameBridge.Leftovers()))
                {
                    if (c is Renderer r) Hide(r); else if (c is Light l) { if (l.enabled) { l.enabled = false; lights.Add(l); } } else if (c is Behaviour b && b.enabled) { b.enabled = false; stopped.Add(b); }
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Something of the match is still in the picture: " + e.Message); }
            // The game's screens are made see-through and not switched off: their scripts keep running and need them.
            HideScreens(); lateScreens = Time.unscaledTime + 10f;
            if (Patches.CanHoldCamera) Patches.CameraHeld = true; else if (manager != null) manager.enabled = false;
            if (cockpit != null) cockpit.enabled = false;
            Camera.transform.SetParent(null, true);
            Camera.nearClipPlane = 0.3f;
            // The game draws nothing beyond 80 km. That is enough from a cockpit, but not for a camera that looks at the whole battle.
            Camera.farClipPlane = Mathf.Max(far, 260000f); Plugin.Log.LogInfo("The game draws up to " + (far / 1000f).ToString("0") + " km away, the replay up to " + (Camera.farClipPlane / 1000f).ToString("0") + " km.");
            GameBridge.CameraMode = GameBridge.OutsideCameraMode;
            Hold();
        }

        private float lateScreens, nextLook;
        private void HideScreens()
        {
            foreach (var c in Object.FindObjectsOfType<Canvas>())
            {
                if (!c.isRootCanvas || !c.enabled || c.transform.root.name.StartsWith("Debrief")) continue;
                var group = c.GetComponent<CanvasGroup>();
                if (group != null && screens.Exists(s => s.Group == group)) continue;
                bool mine = group == null;
                if (mine) group = c.gameObject.AddComponent<CanvasGroup>();
                screens.Add(new Screen { Group = group, Added = mine, Alpha = group.alpha, Clicks = group.blocksRaycasts, Active = group.interactable });
            }
        }

        private static void Hide(Renderer r) { if (r.enabled) { r.enabled = false; hidden.Add(r); } }

        /// <summary>Called every frame, because the game's own menus also change these.</summary>
        public void Hold()
        {
            Time.timeScale = Flows ? 1f : 0f;
            AudioListener.pause = true;
            // A mission that has just started may still be putting up screens.
            if (Time.unscaledTime < lateScreens && Time.unscaledTime > nextLook) { nextLook = Time.unscaledTime + 0.5f; HideScreens(); }
            foreach (var s in screens) if (s.Group != null) { s.Group.alpha = 0f; s.Group.blocksRaycasts = false; s.Group.interactable = false; }
        }

        public void Aim(Vector3 pos, Quaternion rot, float lens)
        {
            if (Camera == null) return;
            // The game may load terrain detail around its own camera object, so that one comes along.
            if (manager != null) manager.transform.SetPositionAndRotation(pos, rot);
            Camera.transform.SetPositionAndRotation(pos, rot);
            Camera.fieldOfView = lens;
        }

        /// <summary>The game draws the inside of a cockpit with a second camera on top of the first.</summary>
        /// <param name="close">The camera stands among seats and helmets. What is closer than its near limit is cut open, so that limit has to be small there.</param>
        public void Inside(bool on, bool close)
        {
            if (Camera == null) return;
            Camera.nearClipPlane = on ? 0.2f : close ? 0.05f : 0.3f;
            if (!(cockpit is Camera second) || second == null) return;
            if (second.enabled != on) second.enabled = on;
            if (!on) return;
            second.transform.SetPositionAndRotation(Camera.transform.position, Camera.transform.rotation); second.fieldOfView = Camera.fieldOfView;
        }

        public void Close()
        {
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            foreach (var l in lights) if (l != null) l.enabled = true;
            foreach (var (l, bright) in flashes) if (l != null) l.intensity = bright;
            foreach (var b in stopped) if (b != null) b.enabled = true;
            GameBridge.CameraMode = cameraMode;
            foreach (var s in screens)
            {
                if (s.Group == null) continue;
                s.Group.alpha = s.Alpha; s.Group.blocksRaycasts = s.Clicks; s.Group.interactable = s.Active;
                if (s.Added) Object.Destroy(s.Group);
            }
            if (Camera != null)
            {
                var t = Camera.transform;
                t.SetParent(parent, false);
                t.localPosition = parent != null ? localPos : localPos + GameBridge.Origin; t.localRotation = localRot;
                Camera.fieldOfView = fov; Camera.nearClipPlane = near; Camera.farClipPlane = far;
            }
            if (cockpit != null) cockpit.enabled = cockpitOn;
            Patches.CameraHeld = false;
            if (manager != null && !Patches.CanHoldCamera) manager.enabled = managerOn;
            AudioListener.pause = audioPaused;
            Time.timeScale = timeScale;
            Cursor.lockState = cursorLock; Cursor.visible = cursorVisible;
            GameBridge.RefreshCursor();
        }
    }
}
