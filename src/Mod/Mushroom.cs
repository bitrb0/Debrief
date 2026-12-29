using System;
using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The mushroom cloud of a nuclear weapon or a very big bomb, made of the game's own parts: the fireball, the rolling cap, the stem that
    /// is drawn up, the dust at its foot and the rings of cloud around it. The game grows these from frame to frame. Here each of them is
    /// worked out from the time since the explosion, with the game's own curves, so it can stand at any moment and run backwards.
    /// </summary>
    internal sealed class Mushroom
    {
        private sealed class Ring { public Renderer Skin; public Material Look; public float Height, Most, Scroll; public AnimationCurve Glow; public Gradient Shade; }

        private static readonly int cloudColor = Shader.PropertyToID("_CloudColor"), scrollSpeed = Shader.PropertyToID("_ScrollSpeed"), glow = Shader.PropertyToID("_EmissiveStrength"), rough = Shader.PropertyToID("_EmissiveRoughness"),
            scrolled = Shader.PropertyToID("_ScrollPosition"), fireColor = Shader.PropertyToID("_FireballColor");

        private readonly Transform world; private readonly float scale, grounded; private readonly Vector3 zero, up = Vector3.up;
        private readonly List<Material> looks = new List<Material>();
        // The cap.
        private readonly Transform cap; private readonly Material capLook; private readonly ParticleSystem capSmoke; private readonly float capLife;
        private readonly AnimationCurve capGlow, capRough, capScroll, capWide, capTall, capRate, capRise; private readonly Gradient capShade; private readonly Vector3[] path; private const float PathStep = 0.1f;
        // The foot.
        private readonly ParticleSystem foot; private readonly AnimationCurve footWide, footRate, footSize; private readonly Gradient footShade; private readonly float footLife;
        // The stem, and the wind that draws it up.
        private readonly ParticleSystem stem; private readonly AnimationCurve stemRate, stemSize, stemLasts; private readonly Gradient stemShade; private readonly float stemLife;
        private readonly ParticleSystemForceField draught; private readonly AnimationCurve draughtOver; private readonly float pull, lift;
        // Light.
        private readonly MeshRenderer ball; private readonly Material ballLook; private readonly AnimationCurve ballSize, ballGlow; private readonly Gradient ballShade;
        private readonly Component flare; private readonly AnimationCurve flareOver; private readonly List<Ring> rings = new List<Ring>();
        private readonly bool drowned;

        /// <summary>The parts of the effect that this looks after. The rest of it is left to its owner.</summary>
        public readonly HashSet<ParticleSystem> Systems = new HashSet<ParticleSystem>(); public readonly HashSet<Renderer> Shapes = new HashSet<Renderer>();
        public Component Flare => flare; public Vector3 GroundZero => zero; public float Grounded => grounded;

        /// <param name="script">The game's script on the copy, which is about to be taken off it.</param>
        /// <param name="at">Where on the map.</param>
        /// <param name="wind">The wind at a moment after the explosion.</param>
        public Mushroom(Component script, Transform world, Vector3 at, Func<float, Vector3> wind, int seed, float lasts)
        {
            this.world = world; var dice = new System.Random(seed); float Chance() => (float)dice.NextDouble();
            scale = Mathf.Pow(GameBridge.Value(script, "yield") / 1e6f, 1f / 3f); var origin = world.position; Vector3 here = at + origin; int ground = GameBridge.GroundLayers;
            float water = GameBridge.Water(here), high = 0f, wet = 0f; Vector3 normal = Vector3.up;
            if (Physics.Raycast(here + Vector3.up * 0.5f, Vector3.down, out var hit, scale * 300f, ground, QueryTriggerInteraction.Ignore) && hit.point.y > water)
            {
                high = hit.distance; var p = new Vector3[3]; int found = 0;
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 120f * Mathf.Deg2Rad; var over = hit.point + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * scale * 200f;
                    if (Physics.Linecast(over + Vector3.up * scale * 200f, over - Vector3.up * scale * 200f, out var h, ground, QueryTriggerInteraction.Ignore)) { p[i] = h.point; found++; }
                }
                if (found == 3) { var plane = new Plane(p[0], p[1], p[2]); zero = plane.ClosestPointOnPlane(hit.point) - origin; normal = plane.normal; grounded = Mathf.Clamp01((scale * 250f - Vector3.Distance(hit.point, here)) / (scale * 150f)); }
            }
            if (grounded == 0f) { high = here.y - water; wet = Mathf.Clamp01((scale * 250f - high) / (scale * 250f)); }

            Material Own(Renderer r) { var m = new Material(r.sharedMaterial); r.sharedMaterial = m; looks.Add(m); Shapes.Add(r); return m; }
            ParticleSystem Take(object from, string name) { var s = GameBridge.Read(from, name) as ParticleSystem; if (s != null) Systems.Add(s); return s; }

            var c = GameBridge.Read(script, "cloud"); var skin = (MeshRenderer)GameBridge.Read(c, "meshRenderer"); cap = skin.transform; capLook = Own(skin); capSmoke = Take(c, "cloudParticles"); capLife = capSmoke.main.duration;
            capGlow = GameBridge.MaybeCurve(c, "emitOverTime"); capRough = GameBridge.MaybeCurve(c, "emitRoughnessOverTime"); capScroll = GameBridge.Curve(c, "scrollOverTime"); capWide = GameBridge.Curve(c, "horizontalSizeOverTime"); capTall = GameBridge.Curve(c, "relativeHeightOverTime");
            capRate = GameBridge.Curve(c, "particleRateOverTime"); capRise = GameBridge.Curve(c, "riseRateOverTime"); capShade = GameBridge.Shades(c, "colorOverTime");
            // Where the cap drifts to, worked out once: it rises at a pace that changes every second, and the wind takes it along.
            path = new Vector3[Mathf.CeilToInt(lasts / PathStep) + 2]; var now = cap.position - origin + Vector3.up * 25f * scale * grounded * grounded;
            for (int i = 0; i < path.Length; i++) { path[i] = now; float t = i * PathStep; now += (Vector3.up * capRise.Evaluate(Mathf.Floor(t)) + wind(t)) * PathStep; }

            foot = Take(GameBridge.Maybe(script, "baseCloud") ?? new object(), "system"); stem = Take(GameBridge.Maybe(script, "stem") ?? new object(), "system"); draught = GameBridge.Read(GameBridge.Maybe(script, "updraft") ?? new object(), "forceField") as ParticleSystemForceField;
            if (grounded == 0f) { foreach (var s in new[] { foot, stem }) if (s != null) { Systems.Remove(s); s.gameObject.SetActive(false); } foot = stem = null; if (draught != null) draught.gameObject.SetActive(false); draught = null; }
            if (foot != null)
            {
                var b = GameBridge.Maybe(script, "baseCloud"); var side = Vector3.Cross(normal, Vector3.up); foot.transform.rotation = Quaternion.LookRotation(side.sqrMagnitude < 1e-6f ? Vector3.forward : side, normal); foot.transform.position = zero + origin + foot.transform.up * 10f * scale;
                footWide = GameBridge.MaybeCurve(b, "radiusOverTime"); footRate = GameBridge.MaybeCurve(b, "rateOverTime"); footSize = GameBridge.MaybeCurve(b, "startSizeOverTime"); footShade = GameBridge.Shades(b, "colorOverTime"); footLife = foot.main.duration;
            }
            if (stem != null)
            {
                var s = GameBridge.Maybe(script, "stem"); stem.transform.rotation = Quaternion.identity; var place = new GameObject("Ground zero").transform; place.SetParent(world, false); place.localPosition = zero; extra.Add(place.gameObject);
                var main = stem.main; main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = place; stemLife = main.duration;
                stemRate = GameBridge.MaybeCurve(s, "rateOverTime"); stemSize = GameBridge.MaybeCurve(s, "startSizeOverTime"); stemLasts = GameBridge.MaybeCurve(s, "lifeOverTime"); stemShade = GameBridge.Shades(s, "startColorOverTime");
            }
            if (draught != null) { pull = draught.gravity.constant; lift = draught.directionY.constant; draughtOver = GameBridge.MaybeCurve(GameBridge.Maybe(script, "updraft"), "strengthOverTime"); draught.transform.SetPositionAndRotation(zero + origin, Quaternion.identity); }

            var f = GameBridge.Maybe(script, "fireball"); ball = f != null ? GameBridge.Read(f, "renderer") as MeshRenderer : null;
            if (ball != null) { ballLook = Own(ball); ballSize = GameBridge.Curve(f, "sizeOverTime"); ballGlow = GameBridge.Curve(f, "emitOverTime"); ballShade = GameBridge.Shades(f, "colorOverTime"); }
            flare = GameBridge.Read(script, "lensFlare") as Component; flareOver = GameBridge.Curve(script, "lensFlareIntensity");
            foreach (var r in GameBridge.List(script, "cloudRings"))
            {
                if (!(GameBridge.Read(r, "renderer") is Renderer shape) || shape == null) continue; float low = Mathf.Max(GameBridge.Value(r, "altitudeMin"), 200f - high), top = GameBridge.Value(r, "altitudeMax");
                var ring = new Ring { Skin = shape, Look = Own(shape), Height = Mathf.Lerp(-low, top, Chance()), Most = Mathf.Max(1f, GameBridge.Value(r, "maxRadius")), Scroll = GameBridge.Value(r, "scrollSpeed"), Glow = GameBridge.Curve(r, "emissionOverTime"), Shade = GameBridge.Shades(r, "colorOverRadius") };
                ring.Look.SetFloat(scrollSpeed, ring.Scroll); shape.transform.rotation = Quaternion.identity; shape.transform.localPosition = Vector3.up * ring.Height; rings.Add(ring);
            }
            if (wet > 0f && GameBridge.Maybe(script, "waterEffect") is object w)
            {
                void Float(string name) { foreach (var o in GameBridge.List(w, name)) if (o is GameObject g) { g.SetActive(true); var p = g.transform.position; g.transform.position = new Vector3(p.x, water, p.z); } }
                Float("surfaceEffects");
                if (wet == 1f) { drowned = true; Float("underwaterEffects"); foreach (var o in GameBridge.List(w, "aboveWaterEffects")) if (o is GameObject g) g.SetActive(false); foreach (var o in GameBridge.List(w, "aboveWaterRenderers")) if (o is Renderer r) Shapes.Remove(r); }
            }
        }
        private readonly List<GameObject> extra = new List<GameObject>();

        public Vector3 CapAt(float t) { float x = Mathf.Clamp(t / PathStep, 0f, path.Length - 1.001f); int i = (int)x; return Vector3.Lerp(path[i], path[i + 1], x - i); }
        public Transform Cap => cap;
        /// <summary>The smoke in numbers, for the self-test.</summary>
        public static string Smoke(IEnumerable<ParticleSystem> all, Vector3 zero)
        {
            var text = new List<string>(); foreach (var p in all) { if (p == null) continue; var a = new ParticleSystem.Particle[p.particleCount]; int n = p.GetParticles(a); float high = 0f, wide = 0f, size = 0f, seen = 0f; var space = p.main.simulationSpace == ParticleSystemSimulationSpace.Local ? p.transform : p.main.simulationSpace == ParticleSystemSimulationSpace.Custom ? p.main.customSimulationSpace : null; for (int i = 0; i < n; i++) { var at = (space != null ? space.TransformPoint(a[i].position) : a[i].position) - zero; high += at.y; wide += new Vector2(at.x, at.z).magnitude; size += a[i].GetCurrentSize(p); seen += a[i].GetCurrentColor(p).a; } text.Add(p.name + " " + n + " puffs, height " + (high / Mathf.Max(1, n)).ToString("0") + ", from the middle " + (wide / Mathf.Max(1, n)).ToString("0") + ", size " + (size / Mathf.Max(1, n)).ToString("0") + ", alpha " + (seen / Mathf.Max(1, n)).ToString("0")); }
            return string.Join("; ", text);
        }
        /// <summary>How high and how wide it stands at its end, from the ground up.</summary>
        public float Width(float t) => capWide.Evaluate(t);

        /// <summary>Everything about it that has a shape: this is all that the finished picture needs besides the smoke.</summary>
        public void Pose(float t)
        {
            float wide = capWide.Evaluate(t); cap.SetPositionAndRotation(world.position + CapAt(t), Quaternion.identity); cap.localScale = new Vector3(wide, wide * capTall.Evaluate(t), wide);
            if (capGlow != null) { capLook.SetFloat(glow, Mathf.Max(0f, capGlow.Evaluate(t))); if (capRough != null) capLook.SetFloat(rough, capRough.Evaluate(t)); }
            capLook.SetColor(cloudColor, capShade.Evaluate(t / capLife)); capLook.SetFloat(scrolled, capScroll.Evaluate(t));
            if (ball != null)
            {
                float over = ballGlow[ballGlow.length - 1].time; bool on = t <= over && !drowned; if (ball.enabled != on) ball.enabled = on;
                if (on) { ball.transform.localScale = Vector3.one * ballSize.Evaluate(t); ballLook.SetColor(fireColor, ballShade.Evaluate(t / over)); ballLook.SetFloat(glow, ballGlow.Evaluate(t)); }
            }
            foreach (var r in rings)
            {
                // Flat discs of the game that hang in the air at a height of their own. From the side they look like a plate. The dust along the ground takes their place.
                float reach = scale * 50f + 340f * t; bool on = false; if (r.Skin.enabled != on) r.Skin.enabled = on; if (!on) continue;
                float wideness = Mathf.Sqrt(reach * reach - r.Height * r.Height); r.Skin.transform.localScale = Vector3.one * wideness;
                r.Look.SetFloat(glow, r.Glow.Evaluate(t)); r.Look.SetColor(cloudColor, r.Shade.Evaluate((1f - reach / r.Most) * wideness / r.Most));
            }
            if (flare is Behaviour b && b != null && flareOver != null) { float shine = flareOver.Evaluate(t); b.enabled = shine > 0f; if (shine > 0f) GameBridge.Set(b, "intensity", shine); }
        }

        private float nextPuff; private int second = -1; private System.Random hand;
        /// <summary>What the game sets once a second while it makes smoke. Only for the run that is written down.</summary>
        public void Stoke(float t, int seed)
        {
            if (hand == null) hand = new System.Random(seed);
            if (foot != null && footWide != null) { var s = foot.shape; s.radius = footWide.Evaluate(t / footLife); }
            if (stem != null && t >= nextPuff)
            {
                Vector2 at; do at = new Vector2((float)hand.NextDouble() * 2f - 1f, (float)hand.NextDouble() * 2f - 1f); while (at.sqrMagnitude > 1f); at = at.normalized * at.sqrMagnitude; var away = new Vector3(at.x, 0f, at.y);
                stem.Emit(new ParticleSystem.EmitParams { randomSeed = (uint)hand.Next(1, int.MaxValue), position = away * scale * 300f + Vector3.up * scale * 10f, velocity = -(away * scale * 20f) + Vector3.up * 5f }, 1);
                nextPuff = t + 0.5f / Mathf.Max(0.01f, stemRate != null ? stemRate.Evaluate(t / (stemLife * grounded)) : 1f);
            }
            if ((int)t == second) return; second = (int)t; float part = Mathf.Clamp(grounded, 0.5f, 1f);
            ParticleSystem.MinMaxGradient Between(Color c, float a) => new ParticleSystem.MinMaxGradient(new Color(c.r * 1.2f, c.g * 1.2f, c.b * 1.2f, 1.2f * c.a * a), new Color(c.r * 0.8f, c.g * 0.8f, c.b * 0.8f, 0.8f * c.a * a));
            {
                var m = capSmoke.main; var e = capSmoke.emission; var c = capShade.Evaluate(t / capLife); m.startSize = capWide.Evaluate(t) * 0.5f; e.rateOverTime = capRate.Evaluate(t); m.startColor = new ParticleSystem.MinMaxGradient(c * 0.8f, c * 1.2f);
            }
            if (foot != null)
            {
                float u = t / (footLife * part); var m = foot.main; var e = foot.emission; m.startColor = Between(footShade.Evaluate(u), part);
                if (footSize != null) m.startSize = footSize.Evaluate(u); if (footRate != null) e.rateOverTime = grounded * footRate.Evaluate(u);
            }
            if (stem != null)
            {
                float u = t / (stemLife * grounded); var m = stem.main; var e = stem.emission; m.startColor = Between(stemShade.Evaluate(u), part);
                if (stemRate != null) e.rateOverTime = grounded * stemRate.Evaluate(u); if (stemSize != null) { float s = stemSize.Evaluate(u); m.startSize = new ParticleSystem.MinMaxCurve(s * 0.8f, s * 1.2f); }
                if (stemLasts != null) { float s = part * stemLasts.Evaluate(t); m.startLifetime = new ParticleSystem.MinMaxCurve(s * 0.6f, s * 1.2f); }
            }
            if (draught != null)
            {
                float much = draughtOver != null ? draughtOver.Evaluate(t) : 1f; var way = cap.position - draught.transform.position; var side = Vector3.Cross(up, way); if (side.sqrMagnitude > 1e-4f) draught.transform.rotation = Quaternion.LookRotation(side, way);
                draught.gravity = pull * much; draught.directionY = lift * much;
            }
        }

        public void Destroy() { foreach (var m in looks) if (m != null) Object.Destroy(m); foreach (var g in extra) if (g != null) Object.Destroy(g); }
    }

    /// <summary>Plays a mushroom cloud through out of sight, a little in every frame, and keeps what its smoke did.</summary>
    internal sealed class Kitchen
    {
        private readonly GameObject shell; private readonly Mushroom cloud; private readonly int seed; private readonly float lasts;
        private readonly List<(ParticleSystem Raw, ParticleSystem Shown, Bake Bake)> systems = new List<(ParticleSystem, ParticleSystem, Bake)>(); private float note;
        /// <summary>Until when it is known.</summary>
        public float Ready { get; private set; }
        public bool Done => Ready >= lasts; private bool gone;

        public Kitchen(GameObject shell, Mushroom cloud, List<ParticleSystem> raw, List<ParticleSystem> shown, int seed, float lasts)
        {
            this.shell = shell; this.cloud = cloud; this.seed = seed; this.lasts = lasts;
            for (int i = 0; i < raw.Count; i++) systems.Add((raw[i], shown[i], new Bake()));
            foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var p in shown) { var e = p.emission; e.enabled = false; }
            cloud.Pose(0f); cloud.Stoke(0f, seed); foreach (var s in systems) { s.Raw.Simulate(0f, false, true, false); s.Bake.Note(0f, s.Raw); } note = Bake.Step(0f);
        }

        /// <summary>Goes on until the time is known, or for as long as it may take.</summary>
        public void Work(float until, double milliseconds)
        {
            if (Done) return; var watch = System.Diagnostics.Stopwatch.StartNew(); until = Mathf.Min(until, lasts);
            while (Ready < until && watch.Elapsed.TotalMilliseconds < milliseconds)
            {
                float step = Ready < 6f ? 1f / 30f : 1f / 15f, t = Ready + step; cloud.Pose(t); cloud.Stoke(t, seed); bool write = t >= note; if (write) note = t + Bake.Step(t);
                foreach (var s in systems) { s.Raw.Simulate(step, false, false, false); if (write) s.Bake.Note(t, s.Raw); }
                Ready = t;
            }
            if (Done) { int puffs = 0; foreach (var s in systems) puffs += s.Bake.Count; Plugin.Log.LogInfo("A mushroom cloud is ready to run both ways: " + puffs + " puffs over " + lasts.ToString("0") + " s."); Free(); }
        }

        /// <summary>The smoke at a moment. As long as that is not known yet, the last moment that is.</summary>
        public void Show(float t) { foreach (var s in systems) s.Bake.Show(Mathf.Min(t, Ready), s.Shown); }
        private void Free() { if (gone) return; gone = true; cloud.Destroy(); if (shell != null) Object.Destroy(shell); }
        public void Destroy() => Free();
    }
}
