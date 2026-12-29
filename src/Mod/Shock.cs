using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The shock wave of a big explosion as the game shows it: a shell of vapor that rushes outwards, a wall of dust along the ground, and the hole
    /// that it blows in the clouds. All of it follows from how long ago the explosion was, so it closes in again when time runs backwards.
    /// </summary>
    internal sealed class Shock
    {
        private static readonly int alpha = Shader.PropertyToID("_ShockwaveAlpha"), light = Shader.PropertyToID("_Emission"), size = Shader.PropertyToID("_Size"), soft = Shader.PropertyToID("_ShockwaveSoftness"),
            wide = Shader.PropertyToID("_decalSize"), solid = Shader.PropertyToID("_opacity"), spread = Shader.PropertyToID("_shockwaveExpansion");
        public const float Speed = 340f;

        private readonly float power, radius, detail, lit; private readonly Transform vapor; private readonly Renderer skin; private readonly Material vaporLook, dustLook; private readonly AnimationCurve fades; private readonly Behaviour dust; private readonly GameObject dustAt;
        private readonly Light lamp; private readonly bool parts; private readonly Vector3 at; public readonly Component CloudLight;
        private DustWall wall; public Renderer Skin => skin;
        /// <summary>When the wall of dust is all gone.</summary>
        public float Lasts => (radius - power * 0.5f) / Speed + 10f;

        /// <param name="kilotons">What the weapon itself says, or 0 for what the effect says.</param>
        public Shock(Component script, Transform world, Vector3 at, float kilotons)
        {
            this.at = at; if (kilotons <= 0f) kilotons = GameBridge.Value(script, "yieldKilotons"); power = Mathf.Pow(kilotons * 1e6f, 0.3333f); radius = power * 13f; detail = Mathf.Max(1f, GameBridge.Value(script, "vaporCloudDetailScale"));
            parts = GameBridge.Read(script, "disruptClouds") is bool b && b; if (parts) foreach (var c in GameBridge.Find(script.gameObject, "VolumetricCloudLocalLight")) { CloudLight = c; break; }
            if (GameBridge.Read(script, "vaporCloud") is GameObject v && v != null && v.GetComponent<Renderer>() is Renderer r && r != null)
            {
                vapor = v.transform; skin = r; r.sharedMaterial = vaporLook = new Material(r.sharedMaterial); fades = GameBridge.Curve(script, "vaporCloudAlpha"); lamp = GameBridge.Read(script, "vaporCloudEmissiveLight") as Light; lit = GameBridge.Value(script, "vaporCloudEmissiveFactor");
            }
            Vector3 here = at + world.position, half = Vector3.up * radius * 0.5f;
            if (GameBridge.Read(script, "groundDecal") is GameObject g && g != null)
            {
                dust = GameBridge.DecalIn(g) as Behaviour;
                if (dust != null && Physics.Linecast(here + half, here - half, out var hit, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore) && GameBridge.Read(dust, "material") is Material m && m != null)
                {
                    dustAt = g; g.transform.SetParent(world, true); g.transform.SetPositionAndRotation(hit.point, Quaternion.LookRotation(Vector3.down)); dustLook = new Material(m); dustLook.SetFloat(wide, radius * 2f); dustLook.SetFloat(solid, 1f);
                    GameBridge.Set(dust, "size", new Vector3(radius * 2f, radius * 2f, radius * 0.3f)); GameBridge.Set(dust, "material", dustLook);
                }
                else { g.SetActive(false); dust = null; }
            }
            // High up in the air the wave has nothing to pick up when it gets down.
            if (radius > 700f && at.y + world.position.y - Mathf.Max(GameBridge.Water(here), Physics.Raycast(here + Vector3.up * 5f, Vector3.down, out var below, 9000f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore) ? below.point.y : -9999f) < radius * 0.35f) try { wall = new DustWall(world, at, power * 0.5f, radius, Speed); } catch (System.Exception e) { Plugin.Log.LogWarning("A shock wave has no dust: " + e.Message); }
            if (GameBridge.Read(script, "waterDecal") is GameObject w && w != null && here.y < GameBridge.Water(here) + radius * 0.5f)
            {
                // The ring on the sea lies on the water, not at the height of the burst. In the game a script of its own lets it down there.
                w.transform.SetPositionAndRotation(new Vector3(here.x, GameBridge.Water(here), here.z), Quaternion.Euler(0f, w.transform.eulerAngles.y, 0f)); w.SetActive(true);
            }
        }

        public void Show(float t, Vector3 eye)
        {
            wall?.Show(t, eye); float reach = power * 0.5f + Speed * Mathf.Max(0f, t), over = (radius - power * 0.5f) / Speed; bool on = t >= 0f;
            if (dust != null)
            {
                float left = 1f - Mathf.Max(0f, t - over) * 0.1f; bool there = on && left > 0f; if (dustAt.activeSelf != there) dustAt.SetActive(there);
                if (there) { dustLook.SetFloat(spread, radius / reach); dustLook.SetFloat(solid, left); }
            }
            if (vapor == null) return;
            float shown = on && fades != null ? fades.Evaluate(t) : 0f; bool seen = shown > 0f; if (skin.enabled != seen) skin.enabled = seen; if (!seen) return;
            vapor.LookAt(eye); vapor.localScale = Vector3.one * reach; vaporLook.SetFloat(alpha, shown);
            if (lamp != null && lamp.isActiveAndEnabled && lamp.intensity * lit > 0f) vaporLook.SetFloat(light, lamp.intensity * lit);
            vaporLook.SetFloat(size, reach / detail); vaporLook.SetFloat(soft, 4f / reach);
        }

        /// <summary>The hole in the clouds, or nothing when this one makes none.</summary>
        public object Hole(float t) => parts && t >= 0f ? GameBridge.Hole(at, t, power * 0.5f, radius, (radius - power * 0.5f) / Speed, CloudLight) : null;

        public void Destroy() { wall?.Destroy(); if (vaporLook != null) Object.Destroy(vaporLook); if (dustLook != null) Object.Destroy(dustLook); if (dustAt != null) Object.Destroy(dustAt); }
    }
}
