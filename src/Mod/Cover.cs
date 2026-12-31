using System;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// How much sun the clouds let through. The game lays their shadow over the world as a map on the sun, which darkens aircraft and ground. What Debrief
    /// draws in videos does not go through that, so vapor below a closed sky used to shine as if it stood in the sun, beside a dark aircraft.
    /// </summary>
    internal static class Cover
    {
        private const int N = 512; private static RenderTexture flat; private static Texture2D copy; private static float[] map; private static Matrix4x4 to; private static Vector2 at, size; private static Texture of; private static float when = float.NaN; private static bool on, tiled, failed;
        /// <summary>For the log and the test: how much sun reached the last place that was asked for.</summary>
        public static float Last { get; private set; } = 1f;

        /// <summary>Reads the map again when it has changed.</summary>
        public static void Look(float t)
        {
            if (failed) return;
            try
            {
                var sun = RenderSettings.sun; var cookie = sun != null && sun.isActiveAndEnabled ? sun.cookie : null; var more = cookie != null ? sun.GetComponent("UniversalAdditionalLightData") : null; if (more == null) { on = false; return; }
                to = sun.transform.worldToLocalMatrix; var kind = more.GetType(); at = (Vector2)kind.GetProperty("lightCookieOffset").GetValue(more); size = (Vector2)kind.GetProperty("lightCookieSize").GetValue(more); tiled = cookie.wrapMode == TextureWrapMode.Repeat; if (Mathf.Abs(size.x) < 1f || Mathf.Abs(size.y) < 1f) { on = false; return; }
                if (on && of == cookie && t >= when && t - when < 0.05f) return;
                if (flat == null) { flat = new RenderTexture(N, N, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { hideFlags = HideFlags.HideAndDontSave }; copy = new Texture2D(N, N, TextureFormat.RFloat, false, true) { hideFlags = HideFlags.HideAndDontSave }; map = new float[N * N]; }
                var was = RenderTexture.active; try { Graphics.Blit(cookie, flat); RenderTexture.active = flat; copy.ReadPixels(new Rect(0, 0, N, N), 0, 0, false); } finally { RenderTexture.active = was; }
                copy.GetRawTextureData<float>().CopyTo(map); of = cookie; when = t; on = true;
            }
            catch (Exception e) { failed = true; on = false; Plugin.Log.LogWarning("The shadow of the clouds cannot be read, so effects in videos ignore it: " + e.Message); }
        }

        /// <returns>1 in the sun, 0 where the clouds let none through.</returns>
        public static float Of(Vector3 world)
        {
            if (!on) return 1f; var p = to.MultiplyPoint3x4(world); float u = 0.5f + (p.x - at.x) / size.x, v = 0.5f + (p.y - at.y) / size.y; if (tiled) { u = Mathf.Repeat(u, 1f); v = Mathf.Repeat(v, 1f); }
            float x = Mathf.Clamp(u * N - 0.5f, 0f, N - 1.001f), y = Mathf.Clamp(v * N - 0.5f, 0f, N - 1.001f); int i = (int)x, j = (int)y; x -= i; y -= j; int n = j * N + i; float a = Mathf.Lerp(map[n], map[n + 1], x), b = Mathf.Lerp(map[n + N], map[n + N + 1], x); return Last = Mathf.Clamp01(Mathf.Lerp(a, b, y));
        }

        public static void Destroy() { if (flat != null) { flat.Release(); UnityEngine.Object.Destroy(flat); } if (copy != null) UnityEngine.Object.Destroy(copy); flat = null; copy = null; of = null; on = failed = false; when = float.NaN; Last = 1f; }
    }
}
