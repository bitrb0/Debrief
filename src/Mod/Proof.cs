using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// Takes one picture of every aircraft of the game from its Canopy camera, so that all of them can be checked without flying each one.
    /// It happens once for every version, and only while a replay is paused, because it takes a moment for each aircraft.
    /// </summary>
    internal sealed class Proof
    {
        private static string Place => Path.Combine(Plugin.Folder, "Canopy pictures " + Plugin.Version);

        private static string FileOf(string aircraft) { foreach (char c in Path.GetInvalidFileNameChars()) aircraft = aircraft.Replace(c, '_'); return Path.Combine(Place, aircraft + ".jpg"); }

        private const int Wide = 800, High = 450;
        private readonly Puppets puppets; private readonly string side; private readonly Queue<string> left; private readonly int all;
        private GameObject body, eye; private RenderTexture picture; private string of; private int waits, made; private float next;

        public Proof(Puppets puppets, string side) { this.puppets = puppets; this.side = side; left = new Queue<string>(puppets.Aircraft().Where(a => !File.Exists(FileOf(a)))); all = left.Count; }

        /// <returns>False when there is nothing left to do.</returns>
        public bool Work(Vector3 origin)
        {
            if (body != null) { if (--waits > 0) return true; Keep(); Clear(); next = Time.unscaledTime + 0.25f; return true; }
            if (left.Count == 0) { if (all > 0) Plugin.Log.LogInfo("Pictures of the Canopy camera: " + made + " of " + all + " aircraft."); return false; }
            if (Time.unscaledTime < next) return true;
            of = left.Dequeue();
            if (!(puppets.Sample(of, side) is var (g, at, eyes))) { Plugin.Log.LogInfo("No Canopy camera for " + of + "."); return true; }
            // High above the map, where nobody sees it.
            body = g; body.transform.SetPositionAndRotation(origin + new Vector3(0f, 9000f, 0f), Quaternion.identity); body.SetActive(true);
            if (picture == null) picture = new RenderTexture(Wide, High, 24);
            eye = new GameObject("Debrief proof"); var cam = eye.AddComponent<Camera>(); cam.targetTexture = picture; cam.nearClipPlane = 0.05f; cam.farClipPlane = 40000f; cam.fieldOfView = CameraRig.CanopyLens;
            eye.transform.SetPositionAndRotation(body.transform.position + at, CameraRig.Ahead(at, eyes)); waits = 3;
            return true;
        }

        private void Keep()
        {
            var before = RenderTexture.active; var copy = new Texture2D(Wide, High, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = picture; copy.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); copy.Apply();
                var write = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")?.GetMethod("EncodeToJPG", new[] { typeof(Texture2D), typeof(int) }); if (write == null) throw new InvalidOperationException("pictures cannot be written");
                Directory.CreateDirectory(Place); File.WriteAllBytes(FileOf(of), (byte[])write.Invoke(null, new object[] { copy, 85 })); made++;
            }
            finally { RenderTexture.active = before; Object.Destroy(copy); }
        }

        private void Clear() { if (body != null) Object.Destroy(body); if (eye != null) Object.Destroy(eye); body = eye = null; }
        public void Destroy() { Clear(); if (picture != null) { picture.Release(); Object.Destroy(picture); picture = null; } left.Clear(); }
    }
}
