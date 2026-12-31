using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The light that smoke, vapor and cones in videos stand in, taken from the game's own sun and sky. The game lights its smoke mostly with the color of the
    /// horizon, because its puffs always face the camera. By day that is nearly the color of the sky above, but with a low sun it is what makes smoke orange and purple.
    /// </summary>
    internal struct Skylight
    {
        /// <summary>Towards the sun.</summary>
        public Vector3 ToSun; public Color Sun;
        /// <summary>The light of the sky from the right, left, top, bottom, front and back of the world.</summary>
        public Color[] Sky;
        /// <summary>What falls on the upper and on the lower side of a cloud.</summary>
        public Color High, Low;
        private static readonly Vector3[] ways = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        /// <summary>How much of the light comes from around instead of from above or below, by how low the sun stands: 0 for a high one, 1 at the horizon.</summary>
        public static float Dusk(float rise) => 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(rise) - 0.12f) / 0.33f);

        public static Skylight Now()
        {
            var s = new Skylight { ToSun = Vector3.up, Sun = Color.black, Sky = new Color[6] }; var sun = RenderSettings.sun; if (sun != null) { s.ToSun = -sun.transform.forward; if (sun.isActiveAndEnabled) s.Sun = sun.color.linear * sun.intensity; }
            RenderSettings.ambientProbe.Evaluate(ways, s.Sky); if (s.Sky[2].maxColorComponent <= 0.0001f) for (int i = 0; i < 6; i++) s.Sky[i] = RenderSettings.ambientLight.linear;
            float around = Mathf.Lerp(0.4f, 0.8f, Dusk(s.ToSun.y)); var side = (s.Sky[0] + s.Sky[1] + s.Sky[4] + s.Sky[5]) * 0.25f; s.High = s.Sky[2] * (1f - around) + side * around; s.Low = s.Sky[3] * (1f - around) + side * around; return s;
        }

        /// <summary>For the test: all of it in words.</summary>
        public static string Words()
        {
            string C(Color c) => c.r.ToString("0.000") + " " + c.g.ToString("0.000") + " " + c.b.ToString("0.000"); var s = Now(); var sun = RenderSettings.sun;
            return "clouds let through " + Cover.Last.ToString("0.00") + ", sun height " + s.ToSun.y.ToString("0.00") + ", light " + C(s.Sun) + (sun != null ? " (" + sun.intensity.ToString("0.00") + (sun.isActiveAndEnabled ? "" : ", off") + ")" : "") + "; probe up " + C(s.Sky[2]) + ", side " + C((s.Sky[0] + s.Sky[1] + s.Sky[4] + s.Sky[5]) * 0.25f) + ", down " + C(s.Sky[3]) + "; " + RenderSettings.ambientMode + " x " + RenderSettings.ambientIntensity.ToString("0.00") + ", sky " + C(RenderSettings.ambientSkyColor.linear) + ", equator " + C(RenderSettings.ambientEquatorColor.linear) + ", ground " + C(RenderSettings.ambientGroundColor.linear) + "; fog " + C(RenderSettings.fogColor.linear) + " x " + RenderSettings.fogDensity.ToString("0.000000");
        }
    }
}
