using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>What a video shows and the game does not. All of it exists only while pictures are taken.</summary>
    internal static class Filming
    {
        /// <summary>Which of the game's own effects something is, so that a video can show a better one instead.</summary>
        public enum Veil : byte { None, Wing, Cone }

        public static bool On { get; private set; }
        /// <summary>The moment of the recording that is being drawn.</summary>
        public static float Now;
        /// <summary>What passing aircraft do to smoke, or nothing.</summary>
        public static Stir Stirs { get; private set; }
        public static bool Hides(Veil v) => On && (v == Veil.Wing && Settings.RenderVapor.Value || v == Veil.Cone && Settings.RenderCone.Value);

        private sealed class Cloud
        {
            public readonly Vapor Air = new Vapor(); public readonly Mesh Body, Tail; public readonly GameObject BodyShell, TailShell; public readonly Vector3[] Points, TailPoints; public readonly Color[] Colors, TailColors; public Track Of; public float Made = float.NaN; public int Used;
            public Cloud(Material look)
            {
                int m = Air.MapFrom, n = Air.Points.Length; Points = new Vector3[m]; Colors = new Color[m]; TailPoints = new Vector3[n - m]; TailColors = new Color[n - m]; var one = new List<int>(); var two = new List<int>(); foreach (int f in Air.Faces) if (f < m) one.Add(f); else two.Add(f - m);
                Body = Skin("Debrief vapor", Points, one, look, out BodyShell); Tail = Skin("Debrief wing tip vapor", TailPoints, two, look, out TailShell);
            }
            private static Mesh Skin(string name, Vector3[] points, List<int> faces, Material look, out GameObject shell)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); mesh.vertices = points; mesh.SetTriangles(faces, 0, false); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 80f);
                shell = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave }; shell.AddComponent<MeshFilter>().sharedMesh = mesh; var r = shell.AddComponent<MeshRenderer>(); r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; return mesh;
            }
            public void Hide() { if (BodyShell.activeSelf) BodyShell.SetActive(false); if (TailShell.activeSelf) TailShell.SetActive(false); }
            public void Destroy() { UnityEngine.Object.Destroy(Body); UnityEngine.Object.Destroy(Tail); UnityEngine.Object.Destroy(BodyShell); UnityEngine.Object.Destroy(TailShell); }
        }

        private static readonly List<Cloud> clouds = new List<Cloud>(); private static readonly Dictionary<string, Outline> outlines = new Dictionary<string, Outline>(); private static Material look; private static Puppets puppets; private static int number; private static Haze haze; private static bool failed;
        /// <summary>The most aircraft with vapor in one picture. The nearest come first.</summary>
        private const int Most = 6;
        /// <summary>What was shown in the last picture, for the log and the test.</summary>
        public static string Shown { get; private set; } = "";
        public static float Strongest { get; private set; }
        /// <summary>For the test: the densest air so far, in words.</summary>
        public static string Told = "";

        public static void Begin(Recording rec, Puppets of, float from, float to)
        {
            End(); On = true; failed = false; puppets = of; number = 0; Strongest = 0f; Shown = "";
            if (Settings.RenderStir.Value) try { Stirs = new Stir(rec, from - 45f, to + 1f, k => outlines.TryGetValue(Key(k, null), out var o) && o != null ? o.X[o.X.Length - 1] : 6f); Plugin.Log.LogInfo("Stirred smoke: " + Stirs.Count + " stretches of flight."); } catch (Exception e) { Stirs = null; Plugin.Log.LogWarning("Smoke is not stirred in this video: " + e); }
            if (Settings.RenderHeat.Value) try { haze = Haze.Of(); } catch (Exception e) { haze = null; Plugin.Log.LogWarning("No ground heat in this video: " + e); }
        }

        public static void End()
        {
            On = false; Stirs = null; foreach (var c in clouds) c.Destroy(); clouds.Clear(); if (look != null) UnityEngine.Object.Destroy(look); look = null; haze?.Destroy(); haze = null; puppets = null; outlines.Clear();
        }

        private static string Key(Track k, Rig rig) => k.ModelKey + "/" + (rig != null ? Mathf.RoundToInt(rig.SweepAt * 8f) : 0);

        public static void Show(Recording rec, float t, Vector3 origin, Camera camera)
        {
            if (failed || camera == null) return; number++;
            try
            {
                haze?.Show(t, origin, camera); if (!Settings.RenderVapor.Value && !Settings.RenderCone.Value) return; var eye = camera.transform.position; var near = new List<(float Far, Track Who, Damp Air, Rig Rig, GameObject Body)>();
                foreach (var k in rec.Tracks)
                {
                    if (k.Kind != UnitKind.Aircraft || !k.ExistsAt(t) || t >= k.DestroyedAt) continue; float far = U.Looks(U.V(k.At(t).Pos) + origin - eye); if (far > 2.5e7f) continue; var rig = puppets.RigOf(k); if (rig == null || !rig.HasVapor) continue; var d = At(k, t); if (d.Sheet < 0.01f && d.Rope < 0.01f && d.Tip < 0.01f && d.Cone < 0.01f) continue;
                    var body = puppets.BodyOf(k); if (body != null && body.activeInHierarchy) near.Add((far, k, d, rig, body));
                }
                near.Sort((a, b) => a.Far.CompareTo(b.Far)); if (near.Count > Most) near.RemoveRange(Most, near.Count - Most); Shown = ""; float most = Strongest;
                foreach (var (_, k, d, rig, body) in near)
                {
                    var c = clouds.Find(x => x.Of == k) ?? clouds.Find(x => x.Used < number - 1 && near.FindIndex(q => q.Who == x.Of) < 0); if (c == null) { if (look == null) look = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3010 }; clouds.Add(c = new Cloud(look)); } if (c.Of != k) { c.Of = k; c.Made = float.NaN; } c.Used = number; Put(c, k, d, rig, body, t, origin); Strongest = Mathf.Max(Strongest, Mathf.Max(d.Sheet, d.Cone)); Shown += k.Label + ": sheets " + d.Sheet.ToString("0.00") + ", ropes " + d.Rope.ToString("0.00") + ", tips " + d.Tip.ToString("0.00") + ", cone " + d.Cone.ToString("0.00") + ". ";
                }
                if (Strongest > most) Told = "at " + t.ToString("0.00") + " s " + Shown; foreach (var c in clouds) if (c.Used != number) c.Hide();
            }
            catch (Exception e) { failed = true; foreach (var c in clouds) c.Hide(); Plugin.Log.LogError("The vapor of videos is off: " + e); }
        }

        /// <summary>How damp the air around an aircraft is now. Vapor needs a moment to come and to go.</summary>
        public static Damp At(Track k, float t)
        {
            var sum = new Damp(); const int n = 5; for (int i = 0; i < n; i++)
            {
                float then = Mathf.Max(k.Start, t - 0.07f * i); var p = k.At(then); float fast = p.Vel.Length; if (fast < 20f) continue; var into = Quaternion.Inverse(U.Q(p.Rot)) * U.V(p.Vel); float angle = Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg; if (Mathf.Abs(angle) > 90f) continue;
                var d = Damp.Of(k.LoadFactor(then), angle, fast / Mathf.Max(290f, 340f - p.Pos.Y * 0.004f), p.Pos.Y); sum.Sheet += d.Sheet / n; sum.Rope += d.Rope / n; sum.Tip += d.Tip / n; sum.Cone += d.Cone / n;
            }
            if (!Settings.RenderVapor.Value) sum.Sheet = sum.Rope = sum.Tip = 0f; if (!Settings.RenderCone.Value) sum.Cone = 0f; return sum;
        }

        private static void Put(Cloud c, Track k, Damp d, Rig rig, GameObject body, float t, Vector3 origin)
        {
            var o = OutlineOf(k, rig, body); var p = k.At(t); var turn = U.Q(p.Rot); var at = U.V(p.Pos);
            var sun = RenderSettings.sun; Vector3 light = sun != null ? -sun.transform.forward : Vector3.up; Color shine = sun != null && sun.isActiveAndEnabled ? sun.color.linear * sun.intensity : Color.black; var probe = RenderSettings.ambientProbe; var sky = new Color[6]; var ways = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back }; probe.Evaluate(ways, sky);
            if (sky[2].maxColorComponent <= 0.0001f) for (int i = 0; i < 6; i++) sky[i] = RenderSettings.ambientLight.linear;
            // Shape and light of what sits on the aircraft change slowly. Once for every picture is enough, and it moves with the aircraft in between.
            if (float.IsNaN(c.Made) || t < c.Made || t - c.Made > 0.012f)
            {
                c.Made = t; c.Air.Make(o, d, t, k.Index); Light(c.Air, 0, c.Points, c.Colors, turn, Vector3.zero, light, shine, sky); c.Body.vertices = c.Points; c.Body.colors = c.Colors;
            }
            c.BodyShell.transform.SetPositionAndRotation(at + origin, turn); if (!c.BodyShell.activeSelf) c.BodyShell.SetActive(true);
            int last = o.X.Length - 1; var edge = new Vector3(o.X[last], o.Y[last], Mathf.Lerp(o.Rear[last], o.Front[last], 0.35f));
            c.Air.Trail(d, t, k.Index, (side, ago) => { var q = k.At(Mathf.Max(k.Start, t - ago)); return U.V(U.V(q.Pos) + U.Q(q.Rot) * new Vector3(side * edge.x, edge.y, edge.z) - at); });
            Light(c.Air, c.Air.MapFrom, c.TailPoints, c.TailColors, Quaternion.identity, Vector3.zero, light, shine, sky); c.Tail.vertices = c.TailPoints; c.Tail.colors = c.TailColors; c.Tail.bounds = new Bounds(Vector3.zero, Vector3.one * 1200f); c.TailShell.transform.SetPositionAndRotation(at + origin, Quaternion.identity); if (!c.TailShell.activeSelf) c.TailShell.SetActive(true);
        }

        /// <summary>Droplets pass much light on, so the side away from the sun is not dark, only greyer and closer to the color of the sky.</summary>
        private static void Light(Vapor air, int first, Vector3[] points, Color[] colors, Quaternion turn, Vector3 off, Vector3 sun, Color shine, Color[] sky)
        {
            var to = Quaternion.Inverse(turn); var s = to * sun; Vector3 x = turn * Vector3.right, y = turn * Vector3.up, z = turn * Vector3.forward;
            System.Threading.Tasks.Parallel.For(0, (points.Length + 4095) / 4096, part =>
            {
                for (int i = part * 4096, end = Math.Min(points.Length, i + 4096); i < end; i++)
                {
                    var p = air.Points[first + i]; points[i] = new Vector3(p.X, p.Y, p.Z) + off; float solid = air.Solid[first + i]; if (solid < 0.002f) { colors[i] = default; continue; }
                    var n = air.Normals[first + i]; float sunny = 0.12f + 0.80f * Mathf.Max(0f, 0.30f + 0.70f * (n.X * s.x + n.Y * s.y + n.Z * s.z)); float wx = x.x * n.X + y.x * n.Y + z.x * n.Z, wy = x.y * n.X + y.y * n.Y + z.y * n.Z, wz = x.z * n.X + y.z * n.Y + z.z * n.Z;
                    Color a = wx > 0 ? sky[0] : sky[1], b = wy > 0 ? sky[2] : sky[3], c = wz > 0 ? sky[4] : sky[5]; float xx = wx * wx, yy = wy * wy, zz = wz * wz, all = Mathf.Max(0.01f, xx + yy + zz); xx /= all; yy /= all; zz /= all;
                    colors[i] = new Color(0.92f * (shine.r * sunny + a.r * xx + b.r * yy + c.r * zz), 0.92f * (shine.g * sunny + a.g * xx + b.g * yy + c.g * zz), 0.92f * (shine.b * sunny + a.b * xx + b.b * yy + c.b * zz), solid);
                }
            });
        }

        private static Outline OutlineOf(Track k, Rig rig, GameObject body)
        {
            string key = Key(k, rig); if (outlines.TryGetValue(key, out var o)) return o;
            try { o = Look(body, rig); } catch (Exception e) { Plugin.Log.LogWarning("The wings of " + k.ModelKey + " could not be measured: " + e.Message); }
            if (o == null) { o = Outline.Usual(16f); Plugin.Log.LogWarning("Vapor on " + k.ModelKey + " uses the usual wing."); } else Plugin.Log.LogInfo("Wings of " + key + ": length " + o.Length.ToString("0.0") + " m, half span " + o.X[o.X.Length - 1].ToString("0.0") + " m, root " + o.X[0].ToString("0.0") + " m from " + o.Front[0].ToString("0.0") + " to " + o.Rear[0].ToString("0.0") + ", tip from " + o.Front[o.X.Length - 1].ToString("0.0") + " to " + o.Rear[o.X.Length - 1].ToString("0.0") + ".");
            return outlines[key] = o;
        }

        /// <summary>The game does not hand out the shapes of its models. So the graphics card draws the shadow of the aircraft, from above and from the front.</summary>
        private static Outline Look(GameObject body, Rig rig)
        {
            const int n = 256; var parts = new List<Renderer>(); float far = 1f; var t = body.transform; var home = Matrix4x4.TRS(t.position, t.rotation, Vector3.one).inverse;
            foreach (var r in body.GetComponentsInChildren<Renderer>(false)) { if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || rig.IsStore(r)) continue; var b = r.bounds; if (b.extents.magnitude > 60f) continue; var m = home.MultiplyPoint3x4(b.center); parts.Add(r); far = Mathf.Max(far, Mathf.Max(Mathf.Abs(m.x), Mathf.Max(Mathf.Abs(m.y), Mathf.Abs(m.z))) + b.extents.magnitude * 0.6f); }
            if (parts.Count == 0) return null; far = Mathf.Min(far, 45f) * 1.08f; float cell = 2f * far / n;
            var above = Shadow(n, far, parts, home, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 1, 0), new Vector4(0, 1, 0, -100f)); var ahead = Shadow(n, far, parts, home, new Vector4(1, 0, 0, 0), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 1, -100f)); if (above == null || ahead == null) return null;
            return Core.Shadow.Read((x, z) => above[z * n + n / 2 + x] || above[z * n + n / 2 - 1 - x], (x, y) => ahead[y * n + n / 2 + x] || ahead[y * n + n / 2 - 1 - x], n, cell);
        }

        private static bool[] Shadow(int n, float far, List<Renderer> parts, Matrix4x4 home, Vector4 x, Vector4 y, Vector4 z)
        {
            var paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; paint.SetInt("_SrcBlend", (int)BlendMode.One); paint.SetInt("_DstBlend", (int)BlendMode.One); paint.SetInt("_Cull", (int)CullMode.Off); paint.SetInt("_ZWrite", 0); paint.SetInt("_ZTest", (int)CompareFunction.Always); paint.SetColor("_Color", new Color(8f, 8f, 8f, 8f));
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); var was = RenderTexture.active; var quad = new Mesh(); var copy = new Texture2D(n, n, TextureFormat.RGBA32, false, true); var cmd = new CommandBuffer { name = "Debrief shadow" };
            try
            {
                var view = Matrix4x4.identity; view.SetRow(0, x); view.SetRow(1, y); view.SetRow(2, z); var lens = Matrix4x4.Ortho(-far, far, -far, far, 1f, 200f);
                // A mark in one corner tells which way up the picture arrives.
                float a = far * 0.94f; quad.vertices = new[] { new Vector3(a, a, 0), new Vector3(far, a, 0), new Vector3(far, far, 0), new Vector3(a, far, 0) }; quad.colors = new[] { Color.white, Color.white, Color.white, Color.white }; quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(true, true, Color.clear); cmd.SetViewProjectionMatrices(Matrix4x4.Translate(new Vector3(0, 0, -100f)), lens); cmd.DrawMesh(quad, Matrix4x4.identity, paint, 0, 0); cmd.SetViewProjectionMatrices(view * home, lens);
                foreach (var r in parts) for (int i = 0; i < r.sharedMaterials.Length; i++) cmd.DrawRenderer(r, paint, i, 0);
                Graphics.ExecuteCommandBuffer(cmd); RenderTexture.active = rt; copy.ReadPixels(new Rect(0, 0, n, n), 0, 0, false); var data = copy.GetPixels32();
                bool Mark(bool right, bool top) { int seen = 0; for (int i = 0; i < 6; i++) for (int j = 0; j < 6; j++) if (data[(top ? n - 1 - i : i) * n + (right ? n - 1 - j : j)].r > 40) seen++; return seen > 20; }
                bool flip = !Mark(true, true) && !Mark(false, true); if (flip && !Mark(true, false) && !Mark(false, false)) { Plugin.Log.LogWarning("The shadow of an aircraft stayed empty."); return null; }
                var o = new bool[n * n]; int lit = 0; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { bool on = data[(flip ? n - 1 - i : i) * n + j].r > 40 && !((i > n - 10) && (j < 9 || j > n - 10)); o[i * n + j] = on; if (on) lit++; }
                return lit > 200 ? o : null;
            }
            finally { cmd.Release(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(quad); UnityEngine.Object.Destroy(copy); UnityEngine.Object.Destroy(paint); }
        }

        private static ParticleSystem.Particle[] some = new ParticleSystem.Particle[0];
        /// <summary>Smoke that the game itself plays on, like that of fires and explosions, is carried along step by step.</summary>
        public static void Stirred(IEnumerable<ParticleSystem> all, float step)
        {
            if (Stirs == null || step <= 0f || step > 0.5f) return; var origin = GameBridge.Origin; float t = Now;
            foreach (var p in all)
            {
                if (p == null || p.particleCount == 0) continue; var place = p.transform; if (!Stirs.Near(U.V(place.position - origin), 120f, t)) continue; var main = p.main; var space = main.simulationSpace == ParticleSystemSimulationSpace.Local ? place : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
                if (some.Length < p.particleCount) some = new ParticleSystem.Particle[p.particleCount + 256]; int n = p.GetParticles(some); bool any = false;
                for (int i = 0; i < n; i++) { var at = space != null ? space.TransformPoint(some[i].position) : some[i].position; var push = Stirs.Pushed(U.V(at - origin), t, step); if (push.Length < 1e-4f) continue; at += U.V(push); some[i].position = space != null ? space.InverseTransformPoint(at) : at; any = true; }
                if (any) p.SetParticles(some, n);
            }
        }

        /// <summary>Warm air over the ground far away, made of the same shimmer that the game draws behind engines.</summary>
        private sealed class Haze
        {
            private const float Cell = 260f; private const int Room = 160; private ParticleSystem system; private readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Room]; private readonly Dictionary<(int, int), float> ground = new Dictionary<(int, int), float>(); private Color tint;
            public static Haze Of()
            {
                if (Rig.Shimmer == null) { Plugin.Log.LogWarning("No aircraft in this replay has the shimmer that ground heat is made of."); return null; }
                var own = UnityEngine.Object.Instantiate(Rig.Shimmer.gameObject); own.name = "Debrief ground heat"; own.hideFlags = HideFlags.HideAndDontSave; own.transform.SetParent(null, false); own.transform.localScale = Vector3.one; foreach (Transform c in own.transform) UnityEngine.Object.Destroy(c.gameObject); foreach (var b in own.GetComponents<MonoBehaviour>()) UnityEngine.Object.Destroy(b);
                var h = new Haze { system = own.GetComponent<ParticleSystem>() }; own.SetActive(true); h.system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); var main = h.system.main; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = Room; main.playOnAwake = false; h.tint = main.startColor.Evaluate(0, 0.5f); var e = h.system.emission; e.enabled = false; var col = h.system.collision; col.enabled = false; h.system.GetComponent<ParticleSystemRenderer>().enabled = true; h.system.Play(false); h.system.Pause(false); return h;
            }
            public void Destroy() { if (system != null) UnityEngine.Object.Destroy(system.gameObject); }

            public void Show(float t, Vector3 origin, Camera camera)
            {
                if (system == null) return; int layer = GameBridge.UnderClouds; if (layer >= 0) system.gameObject.layer = layer; var eye = camera.transform.position; var ahead = camera.transform.forward; float wide = Mathf.Atan(Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * camera.aspect) + 0.06f, turn = Mathf.Atan2(ahead.x, ahead.z); int n = 0; var home = eye - origin;
                // Rings of places on the map, so that nothing swims along with the camera. A long lens sees farther ones.
                float first = Mathf.Lerp(700f, 1800f, Mathf.InverseLerp(40f, 6f, camera.fieldOfView)), last = first * 3.5f;
                for (int i = 0; i < 420 && n < Room; i++)
                {
                    float far = Mathf.Lerp(first, last, (i % 21) / 21f), way = turn + wide * ((i / 21) / 9.5f - 1f); int x = Mathf.FloorToInt((home.x + Mathf.Sin(way) * far) / Cell), z = Mathf.FloorToInt((home.z + Mathf.Cos(way) * far) / Cell); bool twice = false; for (int k = 0; k < i % 21 && !twice; k++) { float f = Mathf.Lerp(first, last, k / 21f); twice = Mathf.FloorToInt((home.x + Mathf.Sin(way) * f) / Cell) == x && Mathf.FloorToInt((home.z + Mathf.Cos(way) * f) / Cell) == z; } if (twice) continue;
                    uint seed = (uint)x * 374761393u + (uint)z * 668265263u; seed = (seed ^ (seed >> 13)) * 1274126177u; float a = (seed & 1023) / 1023f, b = (seed >> 10 & 1023) / 1023f, c = (seed >> 20 & 1023) / 1023f, px = (x + a) * Cell, pz = (z + b) * Cell;
                    if (!ground.TryGetValue((x, z), out float high)) { if (ground.Count > 20000) ground.Clear(); high = Physics.Raycast(new Vector3(px, 9000f, pz) + new Vector3(origin.x, origin.y, origin.z), Vector3.down, out var hit, 12000f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore) ? hit.point.y - origin.y : float.NaN; ground[(x, z)] = high; }
                    if (float.IsNaN(high) || high < 0.5f) continue; float dx = px - home.x, dz = pz - home.z, flat = Mathf.Sqrt(dx * dx + dz * dz), steep = Mathf.Abs(home.y - high) / flat, strong = (1f - Mathf.InverseLerp(0.05f, 0.16f, steep)) * Mathf.InverseLerp(first * 0.7f, first * 1.3f, flat); if (strong < 0.03f) continue;
                    float lives = 2.4f + 1.5f * c, age = Mathf.Repeat(t + a * 7f, lives), part = age / lives, size = flat * 0.045f * (0.8f + 0.5f * b); var col = tint; col.a *= 0.45f * strong * Mathf.Sin(part * Mathf.PI);
                    shown[n++] = new ParticleSystem.Particle { position = new Vector3(px, high + size * 0.12f + age * flat * 0.0022f, pz) + origin, startLifetime = 100f, remainingLifetime = 50f, startColor = col, startSize = size, rotation = c * 360f, randomSeed = seed | 1u };
                }
                system.SetParticles(shown, n); system.Simulate(0f, false, false, false);
            }
        }
    }
}
