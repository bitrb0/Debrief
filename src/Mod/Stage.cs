using System.Collections.Generic;
using UnityEngine;

namespace Debrief
{
    /// <summary>Freezes the real match, hides its units and screens, borrows the camera, and puts all of it back afterwards.</summary>
    internal sealed class Stage
    {
        private static readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        private readonly List<Canvas> canvases = new List<Canvas>();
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
            timeScale = Time.timeScale; audioPaused = AudioListener.pause;
            cursorLock = Cursor.lockState; cursorVisible = Cursor.visible;
            manager = GameBridge.CameraManager; managerOn = manager != null && manager.enabled;
            cockpit = GameBridge.CockpitCamera; cockpitOn = cockpit != null && cockpit.enabled;
            var t = camera.transform;
            parent = t.parent; localPos = t.localPosition; localRot = t.localRotation; fov = camera.fieldOfView; near = camera.nearClipPlane;
        }

        /// <summary>Kept apart from the constructor, so Close() can undo it even when it fails half way.</summary>
        public void Open()
        {
            hidden.Clear();
            foreach (var u in GameBridge.Units())
            {
                if (GameBridge.KindOf(u) == Core.UnitKind.Building) continue;
                foreach (var r in u.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            foreach (var c in Object.FindObjectsOfType<Canvas>()) if (c.isRootCanvas && c.enabled) { c.enabled = false; canvases.Add(c); }
            if (manager != null) manager.enabled = false;
            if (cockpit != null) cockpit.enabled = false;
            Camera.transform.SetParent(null, true);
            Camera.nearClipPlane = 0.3f;
            Hold();
        }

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
            foreach (var c in canvases) if (c != null) c.enabled = true;
            if (Camera != null)
            {
                var t = Camera.transform;
                t.SetParent(parent, false);
                t.localPosition = localPos; t.localRotation = localRot;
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
