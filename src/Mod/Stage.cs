using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>Freezes the real match, hides its units and screens, borrows the camera, and puts all of it back afterwards.</summary>
    internal sealed class Stage
    {
        private static readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        private readonly List<Canvas> canvases = new List<Canvas>();
        private readonly List<Light> lights = new List<Light>();
        private readonly object cameraMode;
        private readonly float timeScale;
        private readonly bool audioPaused;
        private readonly Behaviour manager, cockpit;
        private readonly bool managerOn, cockpitOn;
        private readonly Transform parent;
        private readonly Vector3 localPos; private readonly Quaternion localRot;
        private readonly float fov, near;
        private readonly CursorLockMode cursorLock; private readonly bool cursorVisible;
        public readonly Camera Camera;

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
            parent = t.parent; localPos = parent != null ? t.localPosition : t.position - GameBridge.Origin; localRot = t.localRotation; fov = camera.fieldOfView; near = camera.nearClipPlane;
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
            foreach (var c in Object.FindObjectsOfType<Canvas>()) if (c.isRootCanvas && c.enabled) { c.enabled = false; canvases.Add(c); }
            if (manager != null) manager.enabled = false;
            if (cockpit != null) cockpit.enabled = false;
            Camera.transform.SetParent(null, true);
            Camera.nearClipPlane = 0.3f;
            GameBridge.CameraMode = GameBridge.OutsideCameraMode;
            Hold();
        }

        private static void Hide(Renderer r) { if (r.enabled) { r.enabled = false; hidden.Add(r); } }

        /// <summary>Called every frame, because the game's own menus also change these.</summary>
        public void Hold()
        {
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        public void Aim(Vector3 pos, Quaternion rot, float lens)
        {
            if (Camera == null) return;
            // The game may load terrain detail around its own camera object, so that one comes along.
            if (manager != null) manager.transform.SetPositionAndRotation(pos, rot);
            Camera.transform.SetPositionAndRotation(pos, rot);
            Camera.fieldOfView = lens;
        }

        public void Close()
        {
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            foreach (var l in lights) if (l != null) l.enabled = true;
            GameBridge.CameraMode = cameraMode;
            foreach (var c in canvases) if (c != null) c.enabled = true;
            if (Camera != null)
            {
                var t = Camera.transform;
                t.SetParent(parent, false);
                t.localPosition = parent != null ? localPos : localPos + GameBridge.Origin; t.localRotation = localRot;
                Camera.fieldOfView = fov; Camera.nearClipPlane = near;
            }
            if (cockpit != null) cockpit.enabled = cockpitOn;
            if (manager != null) manager.enabled = managerOn;
            AudioListener.pause = audioPaused;
            Time.timeScale = timeScale;
            Cursor.lockState = cursorLock; Cursor.visible = cursorVisible;
            GameBridge.RefreshCursor();
        }
    }
}
