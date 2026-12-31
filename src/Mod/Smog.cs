using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// The smoke of videos. The game still works out where each puff is, and how large and how thick. Then its pictures of them are left out, and
    /// lit ones that wake turbulence can tear apart are drawn in their place.
    /// </summary>
    internal sealed class Smog
    {
        private const float Close = 3200f; private const int Room = 9000;
        private readonly Billow billow = new Billow(); private readonly Smoke smoke = new Smoke(); private readonly Mesh mesh; private readonly GameObject shell; private readonly Material skin; private Texture2D paint; private Kiln kiln;
        private readonly HashSet<ParticleSystemRenderer> hidden = new HashSet<ParticleSystemRenderer>(), kept = new HashSet<ParticleSystemRenderer>(); private readonly Dictionary<(int, int), float> ground = new Dictionary<(int, int), float>();
        private ParticleSystem.Particle[] some = new ParticleSystem.Particle[1024]; private readonly List<Vector4> flames = new List<Vector4>(); private Vec3[] points = new Vec3[0]; private Tone[] tones = new Tone[0]; private float made = float.NaN; private int rays; private Vec3 facing;
        /// <summary>For the test: the most puffs in one picture, and the most that an aircraft tore up.</summary>
        public int MostPuffs, MostTorn, MostSystems; public double Took, Reading, Winding, Shading, Painting, Laying; public int Times;

        public Smog()
        {
            mesh = new Mesh { name = "Debrief smoke", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); skin = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3001 };
            shell = new GameObject("Debrief smoke") { hideFlags = HideFlags.HideAndDontSave }; shell.AddComponent<MeshFilter>().sharedMesh = mesh; var r = shell.AddComponent<MeshRenderer>(); r.sharedMaterial = skin; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
            if (Settings.RenderCard.Value) kiln = Kiln.Create(billow); else Plugin.Log.LogInfo("The processor paints the smoke, because the settings keep the graphics card out of it.");
        }

        public void Destroy() { Release(); kiln?.Dispose(); kiln = null; UnityEngine.Object.Destroy(mesh); UnityEngine.Object.Destroy(shell); UnityEngine.Object.Destroy(skin); if (paint != null) UnityEngine.Object.Destroy(paint); }
        private void Release() { foreach (var r in hidden) if (r != null) r.forceRenderingOff = false; hidden.Clear(); kept.Clear(); }

        /// <summary>Whether something is smoke, dust or steam, going by what the game calls the material it is drawn with.</summary>
        public static bool IsSmoke(ParticleSystemRenderer r)
        {
            if (r == null || r.renderMode == ParticleSystemRenderMode.Mesh || r.renderMode == ParticleSystemRenderMode.HorizontalBillboard) return false; 
            // The trail of a missile: one ribbon from puff to puff. Pieces of wreckage that each drag their own ribbon stay as the game draws them.
            if (Ribbon(r, out var band)) return band.name.StartsWith("smokeRibbon", StringComparison.Ordinal) && r.name.IndexOf("vortex", StringComparison.OrdinalIgnoreCase) < 0 && r.name.IndexOf("apor", StringComparison.OrdinalIgnoreCase) < 0;
            var m = r.sharedMaterial; if (m == null || r.renderMode == ParticleSystemRenderMode.None) return false;
            // Mushroom clouds are kilometres high, and good as they are.
            if (r.name == "MushroomCloud" || r.name == "stemParticles" || r.name == "BaseCloud") return false;
            // The vapor of the game's wings is made of the same thing.
            return (m.name.StartsWith("smoke_", StringComparison.Ordinal) || m.name.StartsWith("steam", StringComparison.Ordinal)) && r.name.IndexOf("apor", StringComparison.OrdinalIgnoreCase) < 0;
        }
        private static bool Ribbon(ParticleSystemRenderer r, out Material band) { band = null; if (r.renderMode != ParticleSystemRenderMode.None) return false; var p = r.GetComponent<ParticleSystem>(); if (p == null) return false; var trails = p.trails; if (!trails.enabled || trails.mode != ParticleSystemTrailMode.Ribbon) return false; band = r.trailMaterial; return band != null; }
        private static bool IsFlame(ParticleSystemRenderer r) => r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("fire_billowy", StringComparison.Ordinal);
        /// <summary>Which flames are drawn anew. Those of a mushroom cloud are kilometres high, and stay.</summary>
        private static bool IsFire(ParticleSystemRenderer r) => r.renderMode != ParticleSystemRenderMode.None && r.name != "MushroomCloud" && r.name != "stemParticles" && r.name != "BaseCloud";
        private readonly bool smoky = Settings.RenderSmoke.Value, fiery = Settings.RenderFlames.Value; /// <summary>For the test: the most flames in one picture.</summary>
        public int MostFlames; private int burning; private float hot = 1f;

        /// <summary>For comparing: works everything out anew in every pass, as up to 0.15.2.</summary>
        public static bool Always; public int Passes; public double Total;
        public const float Holds = 0.0019f; private float laid = float.NaN, lensWas; private Vector3 eyeWas, wayWas; private readonly List<ParticleSystem> lit = new List<ParticleSystem>(); private readonly Dictionary<uint, Vec3> homes = new Dictionary<uint, Vec3>(), moved = new Dictionary<uint, Vec3>();

        /// <summary>
        /// Up to 32 passes make one picture, all within a few thousandths of a second. Smoke hangs in the air and does not change in that time, so it is
        /// worked out a few times for every picture and stays where it is in between. What moves in between is the camera, and flames, which fly with what burns.
        /// </summary>
        public void Show(Stir air, float t, Vector3 origin, Camera camera)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); Passes++; var place = camera.transform; var eye = place.position - origin; float lens = camera.fieldOfView;
            bool same = !Always && t >= laid && t - laid < Holds && (eye - eyeWas).sqrMagnitude < 9f && Vector3.Angle(place.forward, wayWas) < 2f && Mathf.Abs(lens - lensWas) < 0.03f * lens;
            if (same) { if (shell.activeSelf) Onward(origin); } else { laid = t; eyeWas = eye; wayWas = place.forward; lensWas = lens; Renew(air, t, origin, camera); }
            Total += watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Between passes that are drawn in the same frame. The smoke stays where it hangs. Flames that fly close to the camera go along with what burns, and
        /// only when there are any is it worth handing the whole of it to the graphics card again.
        /// </summary>
        public void Ride(Vector3 origin, Vector3 eye)
        {
            if (Always || lit.Count == 0 || !shell.activeSelf) return;
            foreach (var p in lit)
            {
                if (p == null || p.particleCount == 0) continue; int n = Read(p); var (turn, _) = Room3(p); uint salt = (uint)p.randomSeed * 31u + 11u;
                for (int i = 0; i < n; i++)
                {
                    uint seed = some[i].randomSeed * 2654435761u ^ salt; if (!homes.TryGetValue(seed, out var home)) continue; var at = turn.MultiplyPoint3x4(some[i].position); if (U.Looks(at - eye) > 3.6e5f) break;
                    var off = U.V(at - origin) - home; if (off.Length > 60f) continue; if (moved.TryGetValue(seed, out var was)) off -= was; if (off.Length > 0.03f) { Onward(origin); return; } break;   // the others of this fire move the same way
                }
            }
        }

        /// <summary>The smoke stays, and only the flames move on.</summary>
        private void Onward(Vector3 origin)
        {
            shell.transform.SetPositionAndRotation(origin, Quaternion.identity); if (lit.Count == 0) return; moved.Clear(); bool any = false;
            foreach (var p in lit)
            {
                if (p == null) continue; int n = Read(p); var (turn, _) = Room3(p); uint salt = (uint)p.randomSeed * 31u + 11u;
                for (int i = 0; i < n; i++) { uint seed = some[i].randomSeed * 2654435761u ^ salt; if (!homes.TryGetValue(seed, out var home)) continue; var off = U.V(turn.MultiplyPoint3x4(some[i].position) - origin) - home; float far = off.Length; if (far > 60f) continue; moved[seed] = off; any |= far > 0.01f; }
            }
            if (!any || smoke.Squares == 0) return;
            foreach (var (seed, from, many) in smoke.Fires) if (moved.TryGetValue(seed, out var off)) for (int i = from * 4, end = (from + many) * 4; i < end; i++) points[i] = smoke.Points[i] + off;
            mesh.SetVertexBufferData(points, 0, 0, smoke.Squares * 4, 0, Quiet);
        }

        private readonly List<(float Far, ParticleSystem System, ParticleSystemRenderer Picture)> use = new List<(float, ParticleSystem, ParticleSystemRenderer)>(); private readonly HashSet<ParticleSystemRenderer> now = new HashSet<ParticleSystemRenderer>();
        private void Renew(Stir air, float t, Vector3 origin, Camera camera)
        {
            Cover.Look(t); lit.Clear(); homes.Clear(); moved.Clear(); var watch = System.Diagnostics.Stopwatch.StartNew(); smoke.Clear(); flames.Clear(); burning = 0; { var lamp = RenderSettings.sun; hot = Mathf.Max(0.55f, lamp != null && lamp.isActiveAndEnabled ? (lamp.color.linear * lamp.intensity).maxColorComponent : 0f); } rays = 0; var eye = camera.transform.position; float lens = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / 0.577f; use.Clear(); now.Clear(); int systems = 0;
            foreach (var p in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (p.particleCount == 0) continue; var r = p.GetComponent<ParticleSystemRenderer>(); if (r == null || !r.enabled || (camera.cullingMask & 1 << r.gameObject.layer) == 0 || r.forceRenderingOff && !hidden.Contains(r)) continue; bool flame = IsFlame(r) && r.renderMode != ParticleSystemRenderMode.Mesh; if (!flame && !(smoky && IsSmoke(r))) continue;
                float far = Mathf.Sqrt(r.bounds.SqrDistance(eye)); if (flame) { if (far < Close && smoky) Burn(p, origin); if (!fiery || !IsFire(r)) continue; } use.Add((far * lens * (hidden.Contains(r) ? 0.75f : 1f), p, r));
            }
            use.Sort((a, b) => a.Far.CompareTo(b.Far));
            foreach (var (far, p, r) in use)
            {
                // Far away, and behind clouds, the game's own smoke is as good. Once chosen, it stays that way as long as possible.
                bool was = hidden.Contains(r); if (far > (was ? Close : kept.Contains(r) ? Close * 0.7f : Close) || smoke.Count + p.particleCount > (was ? Room * 1.3f : Room)) { kept.Add(r); continue; }
                if (IsFlame(r)) Light(p, r, t, origin); else Take(p, r, t, origin); now.Add(r); kept.Remove(r); systems++;
            }
            foreach (var r in hidden) if (r != null && !now.Contains(r)) r.forceRenderingOff = false; foreach (var r in now) r.forceRenderingOff = true; hidden.Clear(); hidden.UnionWith(now);
            MostFlames = Math.Max(MostFlames, burning); MostPuffs = Math.Max(MostPuffs, smoke.Count); MostSystems = Math.Max(MostSystems, systems); if (smoke.Count == 0) { if (shell.activeSelf) shell.SetActive(false); return; }
            var skylight = Skylight.Now(); var light = skylight.ToSun; var shine = skylight.Sun; float dusk = 1f + 3.3f * Skylight.Dusk(light.y); var high = skylight.High * dusk; var low = skylight.Low * dusk; Vec3 V(Color q) => new Vec3(q.r, q.g, q.b); var from = U.V(eye - origin);
            double before = watch.Elapsed.TotalMilliseconds; smoke.Wind(air, t); Winding += watch.Elapsed.TotalMilliseconds - before; Reading += before; MostTorn = Math.Max(MostTorn, smoke.Split); double worked = watch.Elapsed.TotalMilliseconds; smoke.Shade(U.V(light), 1f, t); Shading += watch.Elapsed.TotalMilliseconds - worked; worked = watch.Elapsed.TotalMilliseconds;
            if (float.IsNaN(made) || t < made || t - made > 0.028f || kiln != null && kiln.Lost)
            {
                made = t; var middle = new Vec3(0, 0, 0); for (int i = 0; i < smoke.Count; i++) { ref var q = ref smoke.Of[i]; var to = q.Pos - from; float d = to.Length; if (d > 0.5f && Vector3.Dot(U.V(to), camera.transform.forward) > 0.3f * d) middle += to * (q.Alpha * q.Size * q.Size / (d * d * d)); } if (middle.Length < 1e-9f) middle = U.V(camera.transform.forward);
                int lines = camera.targetTexture != null ? camera.targetTexture.height : camera.pixelHeight; 
                // The view of the smoke turns slowly. When some of it comes into the picture or leaves it, that must not turn all the rest at once.
                middle = middle.Normalized; float off = facing.Length < 0.5f ? 180f : Vector3.Angle(U.V(facing), U.V(middle)); facing = off < 0.01f ? facing : (facing + (middle - facing) * Mathf.Clamp(off / 25f, 0.12f, 1f)).Normalized; Paint(facing, U.V(light), V(shine) * 0.42f, V(high), V(low), lines >= 1400 ? 192 : 128, MostFlames > 0 ? 2 : 1);
            }
            double painted = watch.Elapsed.TotalMilliseconds; Painting += painted - worked;
            float haze = !RenderSettings.fog ? 0f : RenderSettings.fogMode == FogMode.Exponential ? RenderSettings.fogDensity : RenderSettings.fogMode == FogMode.ExponentialSquared ? -RenderSettings.fogDensity : 0f; float day = Mathf.Max(0.5f, shine.maxColorComponent);
            smoke.Lay(from, billow.Mean, V(RenderSettings.fogColor.linear), haze, new Vec3(1.5f, 0.40f, 0.07f) * day, q => q.Y - Ground(q.X, q.Z, origin)); Upload(origin); if (!shell.activeSelf) shell.SetActive(true); Laying += watch.Elapsed.TotalMilliseconds - painted; Took += watch.Elapsed.TotalMilliseconds; Times++;
        }

        /// <summary>The pictures of the puffs, from the graphics card, or from the processor when it cannot do it.</summary>
        private void Paint(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low, int tile, int fine)
        {
            if (kiln != null)
                try { kiln.Paint(ahead, toSun, shine, high, low, tile, fine); skin.mainTexture = kiln.Picture; return; }
                catch (Exception e) { Plugin.Log.LogWarning("The graphics card cannot paint the smoke any more, so the processor does: " + e.Message); kiln.Dispose(); kiln = null; }
            billow.Draw(ahead, toSun, shine, high, low, tile, fine);
            int w = billow.Tile * Billow.Across, h = billow.Tile * Billow.Down; if (paint == null || paint.width != w) { if (paint != null) UnityEngine.Object.Destroy(paint); paint = new Texture2D(w, h, TextureFormat.RGBAHalf, true, true) { name = "Debrief smoke", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; skin.mainTexture = paint; } paint.SetPixelData(billow.Paint, 0); paint.Apply(true, false);
        }

        /// <summary>What a corner of a square has besides its place.</summary>
        private struct Tone { public Vec3 Tint; public float Solid, U, V; }
        /// <summary>Places lie apart from the rest, because flames move on alone.</summary>
        private static readonly VertexAttributeDescriptor[] layout = { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4, 1), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1) };
        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

        private void Upload(Vector3 origin)
        {
            int n = smoke.Squares * 4; var all = new Bounds(Vector3.zero, Vector3.one * 400000f);
            if (points.Length < Math.Max(4, n))
            {
                // Which corners make a square is always the same, so that is only handed over when there is more smoke than ever before.
                int room = Mathf.NextPowerOfTwo(Math.Max(1024, n)); points = new Vec3[room]; tones = new Tone[room]; var faces = new int[room / 4 * 6]; for (int i = 0, v = 0, f = 0; i < room / 4; i++, v += 4) { faces[f++] = v; faces[f++] = v + 2; faces[f++] = v + 1; faces[f++] = v + 1; faces[f++] = v + 2; faces[f++] = v + 3; }
                mesh.Clear(); mesh.SetVertexBufferParams(room, layout); mesh.SetIndexBufferParams(faces.Length, IndexFormat.UInt32); mesh.SetIndexBufferData(faces, 0, 0, faces.Length, Quiet); mesh.subMeshCount = 1;
            }
            if (n > 0)
            {
                Array.Copy(smoke.Points, points, n); System.Threading.Tasks.Parallel.For(0, (n + 8191) / 8192, part => { for (int i = part * 8192, end = Math.Min(n, i + 8192); i < end; i++) tones[i] = new Tone { Tint = smoke.Tint[i], Solid = smoke.Solid[i], U = smoke.U[i], V = smoke.V[i] }; });
                mesh.SetVertexBufferData(points, 0, 0, n, 0, Quiet); mesh.SetVertexBufferData(tones, 0, 0, n, 1, Quiet);
            }
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, n / 4 * 6) { bounds = all, firstVertex = 0, vertexCount = n }, Quiet); mesh.bounds = all; shell.transform.SetPositionAndRotation(origin, Quaternion.identity);
        }

        private static (Matrix4x4 Turn, float Size) Room3(ParticleSystem p)
        {
            var main = p.main; var place = main.simulationSpace == ParticleSystemSimulationSpace.Local ? p.transform : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null; float size = main.scalingMode == ParticleSystemScalingMode.Hierarchy ? p.transform.lossyScale.x : main.scalingMode == ParticleSystemScalingMode.Local ? p.transform.localScale.x : 1f;
            return (place != null ? Matrix4x4.TRS(place.position, place.rotation, main.simulationSpace == ParticleSystemSimulationSpace.Local ? Vector3.one * size : place.lossyScale) : Matrix4x4.identity, Mathf.Abs(size));
        }

        private int Read(ParticleSystem p) { if (some.Length < p.particleCount) some = new ParticleSystem.Particle[p.particleCount + 256]; return p.GetParticles(some); }

        private void Take(ParticleSystem p, ParticleSystemRenderer r, float t, Vector3 origin)
        {
            int n = Read(p), from = smoke.Count; var (turn, scale) = Room3(p); bool ribbon = Ribbon(r, out var m); if (!ribbon) m = r.sharedMaterial; Color own = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").linear : Color.white; var trails = p.trails; var wide = ribbon ? trails.widthOverTrail : default;
            uint salt = (uint)p.randomSeed * 31u + 7u; bool still = p.name == Tires.Trail;
            for (int i = 0; i < n; i++)
            {
                ref var q = ref some[i]; Color c = q.GetCurrentColor(p); if (c.a < 0.004f) continue; float lives = Mathf.Max(0.05f, q.startLifetime), age = Mathf.Clamp(lives - q.remainingLifetime, 0f, lives), size = q.GetCurrentSize(p) * scale; if (ribbon) size *= 0.62f * wide.Evaluate(Mathf.Clamp01(age / lives), 0.5f);   // the ribbon's picture is empty near its edges if (size < 0.02f) continue; c = c.linear;
                var at = U.V(turn.MultiplyPoint3x4(q.position) - origin); float glow = 0f; foreach (var f in flames) { float x = at.X - f.x, y = at.Y - f.y, z = at.Z - f.z, near = f.w * f.w / (x * x + y * y + z * z + f.w * f.w * 0.5f); if (near > 0.02f) glow += near * 0.05f; }
                at = Smoke.Land(at, U.V(q.velocity), size, q.randomSeed, Ground(at.X, at.Z, origin));
                // Smoke that is spread very wide is thin to begin with, and never lumpy.
                // Black smoke is soot: denser, and it swallows the light that wanders about in white smoke.
                float soot = 1f - Core.Damp.Rise(0.04f, 0.45f, Mathf.Max(c.r * own.r, Mathf.Max(c.g * own.g, c.b * own.b)));
                smoke.Add(new Puff { Pos = at, Dim = 1f - Cover.Of(U.V(at) + origin), Color = new Vec3(c.r * own.r, c.g * own.g, c.b * own.b) * (0.86f - 0.50f * soot), Size = size, Alpha = 1f - Mathf.Pow(1f - Mathf.Clamp(c.a * own.a, 0f, 0.98f), 1f + 1.2f * soot), Age = age / lives, Lives = lives, Left = t - age, Seed = q.randomSeed * 2654435761u ^ salt, Still = still, Glow = 0.028f * (1f - Mathf.Exp(-glow * 4f)) });
            }
            smoke.Join(from, !ribbon);
        }

        /// <summary>The flames of the game, each as a tongue of fire of our own.</summary>
        private void Light(ParticleSystem p, ParticleSystemRenderer r, float t, Vector3 origin)
        {
            int n = Read(p); var (turn, scale) = Room3(p); var m = r.sharedMaterial; float own = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").a : 1f; uint salt = (uint)p.randomSeed * 31u + 11u; bool ball = !p.main.loop;   // one blow, not a fire that goes on burning
            lit.Add(p);
            for (int i = 0; i < n; i++)
            {
                ref var q = ref some[i]; Color c = q.GetCurrentColor(p); float size = q.GetCurrentSize(p) * scale; if (c.a < 0.004f || size < 0.02f) continue; float lives = Mathf.Max(0.05f, q.startLifetime), age = Mathf.Clamp(lives - q.remainingLifetime, 0f, lives), part = age / lives; uint seed = q.randomSeed * 2654435761u ^ salt; var at = U.V(turn.MultiplyPoint3x4(q.position) - origin); var flies = turn.MultiplyVector(q.velocity + q.animatedVelocity);
                // Heat pulls a flame upwards. What flies fast is drawn out along its way instead.
                var way = Vector3.up * (size * 0.35f) + Vector3.ClampMagnitude(flies * 0.10f, size * 0.9f); float flicker = 0.86f + 0.28f * Core.Grain.At(t * 5f + (seed & 255), (seed >> 8 & 255) * 0.37f, 1.3f); c = c.linear;
                // The game paints a flame darker and darker until it is soot. Here it cools down as well.
                homes[seed] = at; float glow = hot * flicker * (0.62f + 0.38f * Mathf.Clamp01(Mathf.Max(c.r, Mathf.Max(c.g, c.b)))) * 1.9f; smoke.Add(new Puff { Pos = at, Dim = 1f - Cover.Of(U.V(at) + origin), Size = size * 1.12f, Alpha = Mathf.Clamp(c.a * own * 1.15f, 0f, 0.97f), Age = part, Lives = lives, Left = t - age, Seed = seed, Fire = glow, Ball = ball, Long = U.V(way), Color = new Vec3(1f, 1f, 1f) }); burning++;
            }
        }

        private void Burn(ParticleSystem p, Vector3 origin)
        {
            int n = Read(p); var (turn, scale) = Room3(p); int skip = Mathf.Max(1, n / 12);
            for (int i = 0; i < n && flames.Count < 90; i += skip) { ref var q = ref some[i]; Color c = q.GetCurrentColor(p); if (c.a < 0.1f) continue; var at = turn.MultiplyPoint3x4(q.position) - origin; flames.Add(new Vector4(at.x, at.y, at.z, q.GetCurrentSize(p) * scale * Mathf.Sqrt(c.a) * 0.9f)); }
        }

        /// <summary>How high the ground is, without steps from one place to the next.</summary>
        private float Ground(float x, float z, Vector3 origin)
        {
            const float cell = 6f; x = x / cell - 0.5f; z = z / cell - 0.5f; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(z); float u = x - i, v = z - j, a = Post(i, j, origin), b = Post(i + 1, j, origin), c = Post(i, j + 1, origin), d = Post(i + 1, j + 1, origin);
            if (a < -9000f || b < -9000f || c < -9000f || d < -9000f) return a; return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }
        /// <summary>Looked up once for every few metres.</summary>
        private float Post(int i, int j, Vector3 origin)
        {
            const float cell = 6f; var at = (i, j); if (ground.TryGetValue(at, out float high)) return high; if (rays++ > 9000) return -10000f; if (ground.Count > 150000) ground.Clear();
            high = Physics.Raycast(new Vector3((i + 0.5f) * cell, 9000f, (j + 0.5f) * cell) + origin, Vector3.down, out var hit, 12000f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore) ? hit.point.y - origin.y : -10000f; return ground[at] = high;
        }
    }
}
