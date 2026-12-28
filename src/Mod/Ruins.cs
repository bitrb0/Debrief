using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// Buildings that come down. Up to the moment it was destroyed a building stands, and from then on its ruin does, with the pieces that fly off, the
    /// rubble that rises and the dust. All of it is worked out from the time since then, so going back puts every stone in its place again.
    /// </summary>
    internal sealed class Ruins
    {
        private sealed class Chunk { public Transform T; public Vector3[] At; public Quaternion Turn; public Vector3 Spin; public float Rests; }
        private sealed class Site
        {
            public float From; public Track Track; public Vector3 At; public Quaternion Turn; public Vector3 Size = Vector3.one; public GameObject Like, StandIn, Wreck; public Component Live; public bool Sinks, Built, Down, Quiet;
            public readonly List<Renderer> Skins = new List<Renderer>(); public readonly List<Chunk> Chunks = new List<Chunk>(); public readonly List<Plume> Dust = new List<Plume>();
            public Transform Rubble, Falls; public Vector3 RubbleAt, FallsAt, Topple; public Quaternion FallsTurn; public float Rise, RiseTime = 1f, Pace;
        }

        private const int MostDust = 24; private const float ChunkStep = 0.1f;
        private readonly List<Site> sites = new List<Site>(); private readonly Transform world, shelf; private readonly Recording rec; private readonly List<GameObject> hidden = new List<GameObject>();
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch(); private int dusty, errors;
        public int Count => sites.Count;

        public Ruins(Recording rec, Puppets puppets, Transform world, IEnumerable<(float T, Vector3 At, float Yield)> nuclear)
        {
            this.rec = rec; this.world = world; shelf = puppets.Shelf; var origin = world.position;
            // Those that belong to a side. Some stand on the map, others are look-alikes.
            var live = new Dictionary<string, List<Component>>();
            foreach (var u in GameBridge.UnitsInScene()) if (GameBridge.KindOf(u) == UnitKind.Building && !GameBridge.IsDisabled(u)) { string key = GameBridge.ModelKey(GameBridge.DefinitionOf(u)); if (!live.TryGetValue(key, out var list)) live[key] = list = new List<Component>(); list.Add(u); }
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Building || float.IsNaN(k.DestroyedAt) || k.Samples.Count == 0) continue; var at = U.V(k.Samples[0].Pos); Component here = null; float best = 900f;
                if (live.TryGetValue(k.ModelKey, out var all)) foreach (var u in all) { float d = (u.transform.position - origin - at).sqrMagnitude; if (d < best) { best = d; here = u; } }
                if (here == null && !puppets.Models.ContainsKey(k.ModelKey)) continue; var model = here != null ? here : puppets.Models[k.ModelKey] is GameObject m && m != null ? GameBridge.Find(m, "Building").Concat(GameBridge.Find(m, "Scenery")).FirstOrDefault() : null;
                if (model == null) continue; sites.Add(new Site { From = k.DestroyedAt, Track = k, At = here != null ? here.transform.position - origin : at, Turn = here != null ? here.transform.rotation : U.Q(k.Samples[0].Rot), Live = here, Like = GameBridge.RuinOf(model), Sinks = here != null && GameBridge.Sinks(model) });
            }
            Houses(origin, nuclear);
            foreach (var s in sites) if (s.Live != null) foreach (var r in s.Live.GetComponentsInChildren<Renderer>()) if (r.enabled) s.Skins.Add(r);
            if (sites.Count > 0) Plugin.Log.LogInfo("Buildings that come down: " + sites.Count(s => s.Track != null) + ", houses of the map: " + sites.Count(s => s.Track == null && s.From < 1e8f) + ", rebuilt: " + sites.Count(s => s.StandIn != null) + ".");
        }

        /// <summary>The houses that belong to nobody.</summary>
        private void Houses(Vector3 origin, IEnumerable<(float T, Vector3 At, float Yield)> nuclear)
        {
            var standing = GameBridge.Houses().ToList(); var gone = Remains.Fallen; var used = new HashSet<Component>(); var rebuilt = new HashSet<Remains.House>();
            void Falls(Vector3 place, float when)
            {
                Component house = null; float best = 4f; foreach (var h in standing) { float d = (h.transform.position - origin - place).sqrMagnitude; if (d < best && !used.Contains(h)) { best = d; house = h; } }
                if (house != null) { used.Add(house); sites.Add(new Site { From = when, At = place, Turn = house.transform.rotation, Size = house.transform.lossyScale, Live = house, Like = GameBridge.RuinOf(house) }); return; }
                foreach (var h in gone) if (!rebuilt.Contains(h) && (h.Place - place).sqrMagnitude < 4f) { rebuilt.Add(h); sites.Add(new Site { From = when, At = h.Place, Turn = h.Turn, Size = h.Size, StandIn = Rebuild(h), Like = h.Ruin }); return; }
            }
            foreach (var r in rec.Razed) Falls(U.V(r.Place), r.T < 1f ? -1f : r.T);
            // Older recordings do not say which houses fell. After a nuclear explosion that is most of them, by the game's own rule.
            if (rec.Format < 9)
                foreach (var (t, at, yield) in nuclear)
                {
                    float power = Mathf.Pow(yield, 0.3333f);
                    foreach (var h in standing) { if (used.Contains(h)) continue; var place = h.transform.position - origin; float far = (place - at).magnitude; if (GameBridge.Shaken(h, far, power) >= 100f) Falls(place, t + Mathf.Max(0f, far - power * 0.5f) / Shock.Speed); }
                }
            // Houses that fell in the match behind this replay, but not in the recording, stand.
            foreach (var h in gone) if (!rebuilt.Contains(h)) sites.Add(new Site { From = float.MaxValue, At = h.Place, Turn = h.Turn, StandIn = Rebuild(h) });
            // The ruins that lie there now are not part of the replay.
            if (gone.Count == 0) return; var names = new HashSet<string>(); foreach (var h in gone) if (h.Ruin != null) names.Add(h.Ruin.name + "(Clone)");
            foreach (var g in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (g.activeSelf && names.Contains(g.name)) { g.SetActive(false); hidden.Add(g); }
        }

        private GameObject Rebuild(Remains.House h)
        {
            var g = new GameObject("Debrief house"); g.transform.SetParent(world, false); g.transform.localPosition = h.Place; g.transform.localRotation = h.Turn;
            foreach (var s in h.Shapes)
            {
                var part = new GameObject("part") { layer = s.Layer }; part.transform.SetParent(g.transform, false); part.transform.SetPositionAndRotation(s.At + world.position, s.Turn); part.transform.localScale = s.Scale;
                part.AddComponent<MeshFilter>().sharedMesh = s.Mesh; part.AddComponent<MeshRenderer>().sharedMaterials = s.Looks;
            }
            return g;
        }

        public void Show(float t, Vector3 eye)
        {
            watch.Restart();
            foreach (var s in sites)
            {
                bool down = s.Track != null ? s.Track.LiesAt(t) : t >= s.From;
                if (down == s.Down && !down) continue;
                try
                {
                    if (down != s.Down) { s.Down = down; Stand(s, !down); if (s.Wreck != null) s.Wreck.SetActive(down); if (!down) { foreach (var d in s.Dust) d.Hide(); foreach (var c in s.Chunks) if (c.T != null) c.T.gameObject.SetActive(false); s.Quiet = false; if (s.Sinks && s.Live != null) s.Live.transform.position = s.At + world.position; continue; } foreach (var c in s.Chunks) if (c.T != null) c.T.gameObject.SetActive(true); }
                    float age = t - s.From;
                    if (!s.Built) { if (watch.Elapsed.TotalMilliseconds > 3.0 && age > 0.2f) continue; s.Built = true; Build(s, eye); }
                    if (s.Quiet && age > 60f) continue;
                    Pose(s, age, t); s.Quiet = age > 60f;
                }
                catch (Exception e) { s.Built = true; if (errors++ < 3) Plugin.Log.LogWarning("A ruin is missing: " + e); }
            }
        }

        private void Stand(Site s, bool on)
        {
            if (s.StandIn != null) s.StandIn.SetActive(on);
            // One without a ruin sinks away, in one piece.
            if (s.Live != null && (s.Like != null || on)) foreach (var r in s.Skins) if (r != null) r.enabled = on;
        }

        private void Build(Site s, Vector3 eye)
        {
            if (s.Like == null) return; var dice = new System.Random((int)(s.At.x * 13f + s.At.z * 7f)); float Any() => (float)dice.NextDouble() * 2f - 1f;
            // The ruin of a house takes over the size of the house, and stands in it the way it was made.
            var frame = new GameObject("Debrief ruin frame").transform; frame.SetParent(shelf, false); frame.localScale = s.Size; frame.SetPositionAndRotation(s.At + world.position, s.Turn);
            var g = s.Wreck = Object.Instantiate(s.Like, frame); g.name = "Debrief ruin"; if (s.Track != null) g.transform.SetPositionAndRotation(s.At + world.position, s.Turn); g.transform.SetParent(shelf, true); Object.Destroy(frame.gameObject);
            var how = GameBridge.Find(g, "FragmentManager").FirstOrDefault(); var pieces = new List<Transform>(); var dust = new List<(Transform On, string Kind, float For, float Flat, float Size, float Life, float Fast, float Gap)>(); float throws = 0f;
            if (how != null)
            {
                throws = GameBridge.Value(how, "ejectionSpeed"); foreach (var f in GameBridge.List(how, "fragments")) if (GameBridge.Place(f, "rb") is Transform p) pieces.Add(p);
                s.Rubble = GameBridge.Place(how, "mainDebris"); s.Rise = GameBridge.Value(how, "mainDebrisRiseAmount"); s.RiseTime = Mathf.Max(0.05f, GameBridge.Value(how, "mainDebrisAppearanceTime")); s.Falls = GameBridge.Place(how, "mainCollapser"); s.Pace = GameBridge.Value(how, "toppleSpeed");
                foreach (var d in GameBridge.List(how, "collapseDust")) if (GameBridge.Place(d, "emitTransform") is Transform on) dust.Add((on, GameBridge.Read(d, "effectType") as string ?? "", GameBridge.Value(d, "duration"), GameBridge.Value(d, "flatRadius"), GameBridge.Value(d, "size"), GameBridge.Value(d, "life"), GameBridge.Value(d, "emitSpeed"), GameBridge.Value(d, "emitInterval")));
                if (s.Rubble != null)
                {
                    if (GameBridge.Place(how, "castPoint") is Transform c && Ground(c.position, 1000f, out var hit)) { s.Rubble.rotation = Quaternion.LookRotation(g.transform.forward, hit.normal); s.Rubble.position = hit.point + Vector3.up * GameBridge.Value(how, "mainDebrisVerticalOffset"); }
                    s.RubbleAt = s.Rubble.position - world.position;
                }
                if (s.Falls != null) { s.FallsAt = s.Falls.position - world.position; s.FallsTurn = s.Falls.rotation; s.Topple = new Vector3(Any(), 0f, Any()).normalized; }
            }
            // Dust that nobody is near enough to see is not worth its cost, and neither is that of the hundredth house.
            if (dusty < MostDust && (s.At - eye).sqrMagnitude * U.Closer * U.Closer < 4e7f)
                foreach (var d in dust.Take(4))
                {
                    var like = GameBridge.Dust(d.Kind); if (like == null || d.For <= 0f) continue; dusty++;
                    var own = Object.Instantiate(like.gameObject, shelf); Shell.Strip(own); for (int i = own.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(own.transform.GetChild(i).gameObject);
                    own.transform.SetPositionAndRotation(d.On.position, Quaternion.identity); var at = d.On.position - world.position; float flat = d.Flat, big = Mathf.Max(1f, d.Size), life = Mathf.Max(1f, d.Life), fast = d.Fast; int salt = dice.Next(10000);
                    Core.Pose Path(float when) { var r = new System.Random((int)(when * 1000f) + salt); double turn = r.NextDouble() * 6.2831853, off = Math.Sqrt(r.NextDouble()) * flat; return new Core.Pose { Pos = U.V(at + new Vector3((float)(Math.Sin(turn) * off), 0f, (float)(Math.Cos(turn) * off))), Rot = Quat.Identity, Vel = new Vec3(0, fast * 2.5f, 0) }; }
                    s.Dust.Add(new Plume(own.GetComponent<ParticleSystem>(), own.transform, own.transform, world, Path, s.From, s.From + d.For, salt, 1f / Mathf.Clamp(d.Gap, 0.03f, 1f), false, true, (when, chance) => new Plume.Puff { Alpha = 0.6f + 0.4f * chance, Size = big * (1f + 0.3f * chance), Speed = fast * 6f, Life = life * (1f + 0.3f * chance) }, life * 1.3f));
                }
            Shell.Strip(g); foreach (var p in g.GetComponentsInChildren<ParticleSystem>(true)) p.gameObject.SetActive(false); g.transform.SetParent(world, true); g.SetActive(true);
            foreach (var p in pieces)
            {
                if (p == null) continue; p.SetParent(world, true); var c = new Chunk { T = p, Turn = p.rotation, Spin = new Vector3(Any(), Any(), Any()) * (40f + throws * 14f) }; s.Chunks.Add(c); if (s.Chunks.Count > 60) { c.At = new[] { p.position - world.position }; continue; }
                var way = new Vector3(Any(), Any(), Any()); if (way.sqrMagnitude > 1f) way.Normalize(); Vector3 v = way * throws, at = p.position; var path = new List<Vector3> { at - world.position }; float floor = Ground(at + Vector3.up * 3f, 400f, out var hit) ? hit.point.y + 0.3f : world.position.y;
                for (int i = 0; i < 120; i++)
                {
                    v += Vector3.down * 9.81f * ChunkStep; at += v * ChunkStep;
                    if (at.y < floor) { at.y = floor; if (v.y > -4f) { path.Add(at - world.position); break; } v = new Vector3(v.x * 0.45f, -v.y * 0.22f, v.z * 0.45f); }
                    path.Add(at - world.position);
                }
                c.At = path.ToArray(); c.Rests = (path.Count - 1) * ChunkStep;
            }
        }

        private static bool Ground(Vector3 from, float deep, out RaycastHit hit) => Physics.Raycast(from, Vector3.down, out hit, deep, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore);

        private void Pose(Site s, float age, float t)
        {
            var origin = world.position; if (s.Sinks && s.Live != null) s.Live.transform.position = s.At + origin + Vector3.down * 4.905f * Mathf.Min(age, 10f) * Mathf.Min(age, 10f);
            if (s.Rubble != null) s.Rubble.position = s.RubbleAt + origin - s.Rubble.up * s.Rise * (1f - Mathf.Clamp01(age / s.RiseTime));
            if (s.Falls != null) { float a = Mathf.Min(age, 12f); s.Falls.SetPositionAndRotation(s.FallsAt + origin + Vector3.down * 4.5f * a * a, Quaternion.AngleAxis(s.Pace * a, s.Topple) * s.FallsTurn); }
            foreach (var c in s.Chunks)
            {
                if (c.T == null) continue; float x = Mathf.Min(age / ChunkStep, c.At.Length - 1); int i = Mathf.Min((int)x, Mathf.Max(0, c.At.Length - 2)); var at = c.At.Length == 1 ? c.At[0] : Vector3.Lerp(c.At[i], c.At[i + 1], x - i); float turns = Mathf.Min(age, c.Rests);
                c.T.SetPositionAndRotation(at + origin, Quaternion.Euler(c.Spin * turns) * c.Turn);
            }
            foreach (var d in s.Dust) d.Show(t, origin);
        }

        /// <summary>How many lie in ruins at the moment, and how many ruins or hidden walls were left behind if this were the end of it. For the test.</summary>
        public int Fallen => sites.Count(s => s.Down);
        public bool AllStand => sites.All(s => !s.Down && s.Skins.All(r => r == null || r.enabled));

        public void Destroy()
        {
            foreach (var s in sites)
            {
                if (s.Live != null) { foreach (var r in s.Skins) if (r != null) r.enabled = true; if (s.Sinks) s.Live.transform.position = s.At + world.position; }
                foreach (var d in s.Dust) d.Destroy(); foreach (var c in s.Chunks) if (c.T != null) Object.Destroy(c.T.gameObject); if (s.Wreck != null) Object.Destroy(s.Wreck); if (s.StandIn != null) Object.Destroy(s.StandIn);
            }
            foreach (var g in hidden) if (g != null) g.SetActive(true);
        }
    }
}
