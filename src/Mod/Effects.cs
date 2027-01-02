using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Smoke, flight trails and explosions. They are drawn from the recording for the exact moment on screen instead of
    /// being played like normal game effects, which is why they also run backwards.
    /// </summary>
    internal sealed class Effects
    {
        private sealed class Blast { public float T, Size; public Vector3 At; public GameObject Fire, Smoke; public Material FireLook, SmokeLook; public Light Light; public string ModelKey; public Explosion Real, Spray; public Plume Fall; public Track Shell; public GameObject Effect, Water; public Vector3 Spot, Surface, Way; public Quaternion Facing; public bool Tried, Dud; public Detonation? Exact; public float Lasts = 40f, Yield; }

        private const int Points = 48;
        private readonly GameObject root = new GameObject("Debrief effects");
        private readonly Dictionary<Track, LineRenderer> lines = new Dictionary<Track, LineRenderer>();
        private readonly List<Blast> blasts = new List<Blast>();
        private readonly Vector3[] buffer = new Vector3[Points]; private readonly float[] reach = new float[Points]; private readonly Keyframe[] keys = new Keyframe[Points]; private readonly AnimationCurve widths = new AnimationCurve();
        private readonly Material lineLook;
        private readonly Texture2D glow;
        private readonly Mesh quad;
        public bool Trails = true;
        /// <summary>Whether the picture comes from the camera in the nose of something, with its dark, grainy filter.</summary>
        public bool Recorder;
        /// <summary>Hides what is drawn larger than it is, while another camera takes its picture.</summary>
        public void Veil(bool on) => beacons.Veil(on);
        private readonly Gunfire guns;
        private readonly Transform world = new GameObject("Debrief explosions").transform;
        private readonly Puppets puppets;
        private readonly Recording rec;
        private readonly Fires fires; private readonly Beacons beacons; private const float Reach = 3e4f;
        private readonly Splashes splashes; private readonly Flares flares;
        /// <summary>Units whose damage was recorded, so that nothing has to be made up for them.</summary>
        /// <summary>What is left on the ground.</summary>
        public Scars Scars { get; }
        private readonly List<object> holes, noHoles = new List<object>(); private bool holed; private bool Big(Blast b) => b.Yield >= 2e5f || b.Real != null && b.Real.Towers;
        private readonly Tires tires;
        private readonly HashSet<int> told = new HashSet<int>();
        private Vector3 lastEye; private float lastTime = -1;

        public Effects(Recording rec, Puppets puppets, List<Splash> wet = null, Dictionary<Track, List<float>> landed = null)
        {
            this.puppets = puppets; this.rec = rec;
            lineLook = new Material(U.FlatShader);
            glow = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float r = Mathf.Clamp01(1f - new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f);
                    glow.SetPixel(x, y, new Color(1, 1, 1, r * r * (3 - 2 * r)));
                }
            glow.Apply();
            quad = new Mesh
            {
                vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(-1, 1), new Vector3(1, 1) },
                uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
                colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 2, 1, 2, 3, 1 }
            };
            quad.RecalculateBounds();
            guns = new Gunfire(rec, quad, glow); fires = new Fires(rec, puppets, world); beacons = new Beacons(rec, quad, glow, lineLook);
            try { splashes = new Splashes(rec, puppets, world, wet); if (splashes.Count > 0) Plugin.Log.LogInfo("Water splashes: " + splashes.Count + "."); } catch (System.Exception e) { Plugin.Log.LogWarning("No water splashes: " + e); }
            try { flares = new Flares(rec, puppets, world); if (flares.Count > 0) Plugin.Log.LogInfo("Flares: " + flares.Count + "."); } catch (System.Exception e) { Plugin.Log.LogWarning("No flares: " + e); }
            try { tires = new Tires(rec, puppets, world, landed); if (tires.Count > 0) Plugin.Log.LogInfo("Landings that may leave tire smoke: " + tires.Count + "."); } catch (System.Exception e) { Plugin.Log.LogWarning("No tire smoke: " + e); }
            foreach (var b in rec.Fires) told.Add(b.Unit);
            foreach (var k in rec.Tracks)
            {
                if (k.Samples.Count == 0) continue;
                float t = k.DestroyedAt;
                // Where a warhead went off is known exactly in newer recordings, and a missile that merely disappeared was never one.
                if (k.Kind == UnitKind.Missile && rec.Format >= 9) continue;
                if (k.Kind == UnitKind.Missile) { if (float.IsNaN(t)) t = k.RemovedAt; }
                if (float.IsNaN(t)) continue;
                // Newer recordings hold every effect the game made when something was destroyed, so nothing is made up on top of that.
                if (k.Kind != UnitKind.Missile && (told.Contains(k.Index) || rec.Fires.Count > 0)) continue;
                blasts.Add(new Blast { T = t, At = U.V(k.At(Mathf.Min(t, k.LastSample)).Pos), Size = k.Kind == UnitKind.Missile ? 9f : Mathf.Clamp(k.Size * 1.3f, 8f, 90f), ModelKey = k.Kind == UnitKind.Missile ? k.ModelKey : "", Dud = k.FellUnexploded, Shell = k, Way = k.Kind == UnitKind.Missile ? U.V(k.At(Mathf.Max(k.Start, Mathf.Min(t, k.LastSample) - 0.15f)).Vel) : Vector3.zero });
            }
            foreach (var d in rec.Detonations)
            {
                var k = d.Missile >= 0 && d.Missile < rec.Tracks.Count ? rec.Tracks[d.Missile] : null;
                blasts.Add(new Blast { T = d.T, At = U.V(d.Place), Size = 9f, ModelKey = k != null ? k.ModelKey : "", Dud = !d.Armed, Shell = k, Exact = d, Way = k != null && k.Samples.Count > 0 ? U.V(k.At(Mathf.Clamp(d.T - 0.15f, k.Start, k.LastSample)).Vel) : Vector3.zero });
            }
            Scars = new Scars(world); world.position = GameBridge.Origin; holes = GameBridge.Holes(); if (holes.Count > 0) GameBridge.SetHoles(noHoles); int big = 0;
            foreach (var b in blasts)
                try
                {
                    if (b.ModelKey != "" && puppets.Models.TryGetValue(b.ModelKey, out var m)) b.Yield = GameBridge.Yield(m);
                    if (!Choose(b)) continue; b.Lasts = Explosion.LastsOf(b.Effect); if (b.Yield >= 2e5f) big++; if (!b.Dud) Scars.Add(b.Effect, b.T, b.Spot);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("One explosion was not looked at: " + e.Message); }
            foreach (var (g, when, place) in fires.Bursts()) if (place.y > -0.5f) try { Scars.Add(g, when, place); } catch (System.Exception e) { if (scarred++ < 3) Plugin.Log.LogWarning("A burst was not looked at: " + e.Message); }   // tanks that go up in a crash scorch the ground as well
            try { Scars.Begin(); } catch (System.Exception e) { Plugin.Log.LogWarning("No burnt land: " + e); }
            try { Ruins = new Ruins(rec, puppets, world, new List<(float, Vector3, float)>(Nuclear())); } catch (System.Exception e) { Plugin.Log.LogWarning("Buildings stay up: " + e); }
            if (big > 0) Plugin.Log.LogInfo("Nuclear explosions: " + big + ".");
        }

        /// <summary>The nuclear explosions, with what the weapon was called and where it went off on the map.</summary>
        public IEnumerable<(float T, Vector3 At, float Yield)> Nuclear() { foreach (var b in blasts) if (Big(b) && !b.Dud) yield return (b.T, b.At, b.Yield); }
        /// <summary>Tells the cameras and the director about them.</summary>
        public void Tell(Analysis analysis) { foreach (var b in blasts) if (b.Yield >= 2e5f && !b.Dud && b.Shell != null) foreach (var s in analysis.Shots) if (s.Weapon == b.Shell) { s.Burst = b.T; s.BurstAt = U.V(b.At); s.Yield = b.Yield; } }
        public string Smoke() { foreach (var b in blasts) if (Big(b) && b.Real != null) return b.Real.Smoke(); return ""; }
        /// <summary>The buildings that come down.</summary>
        public Ruins Ruins { get; private set; }

        public void Destroy()
        {
            try { Ruins?.Destroy(); } catch (System.Exception e) { Plugin.Log.LogError(e); }
            Scars?.Destroy(); try { if (holed || holes.Count > 0) GameBridge.SetHoles(holes); } catch (System.Exception e) { Plugin.Log.LogWarning("The holes in the clouds were not put back: " + e.Message); }
            foreach (var b in blasts) { b.Real?.Destroy(); b.Spray?.Destroy(); b.Fall?.Destroy(); }
            guns.Destroy(); fires.Destroy(); beacons.Destroy(); splashes?.Destroy(); flares?.Destroy(); tires?.Destroy(); if (world != null) Object.Destroy(world.gameObject);
            Object.Destroy(root); Object.Destroy(glow); Object.Destroy(quad); Object.Destroy(lineLook);
            foreach (var b in blasts) { if (b.FireLook != null) Object.Destroy(b.FireLook); if (b.SmokeLook != null) Object.Destroy(b.SmokeLook); }
        }

        public void Show(Recording rec, float t, Vector3 origin, Camera cam, bool film)
        {
            Settle(); world.position = origin; Cost.Begin();
            Vector3 eye = cam.transform.position - origin; float gone = Mathf.Abs(t - lastTime);
            Vector3 pace = gone > (Rides ? 1e-4f : 0.001f) && gone < 0.2f ? (eye - lastEye) / (t - lastTime) : Vector3.zero;
            lastEye = eye; lastTime = t;
            if (pace.sqrMagnitude >= 4e6f) pace = Vector3.zero; eyeSpeed = pace; guns.Show(rec, t, origin, cam, pace); Cost.Was("guns");
            fires.Show(t, eye, cam.transform.forward, cam.fieldOfView); Cost.Was("fires"); splashes?.Show(t, eye); Cost.Was("splashes"); flares?.Show(t, eye); Cost.Was("flares"); tires?.Show(t, eye); Cost.Was("tires");
            foreach (var k in rec.Tracks)
            {
                bool missile = k.Kind == UnitKind.Missile;
                if (!missile && !k.IsFlyer) continue;
                bool wreck = !missile && t >= k.DestroyedAt;
                // Missile smoke hangs in the air for a while after the missile is gone.
                float linger = missile ? 25f : 0f, length = missile ? 14f : wreck ? 10f : 25f;
                float end = Mathf.Min(k.End, k.LastSample);
                bool on = t > k.Start && t < end + linger + 0.1f && (wreck ? !film && !told.Contains(k.Index) : (missile ? !film || !puppets.Knows(k) : Trails && !film));
                if (!lines.TryGetValue(k, out var line))
                {
                    if (!on) continue;
                    lines[k] = line = NewLine(k);
                }
                if (line.gameObject.activeSelf != on) line.gameObject.SetActive(on);
                if (!on) continue;
                float newest = Mathf.Min(t, end), oldest = Mathf.Max(k.Start, t - length);
                if (newest <= oldest) { line.positionCount = 0; continue; }
                for (int i = 0; i < Points; i++) buffer[i] = U.V(k.At(Mathf.Lerp(newest, oldest, i / (Points - 1f))).Pos) + origin;
                line.positionCount = Points; line.SetPositions(buffer);
                float fresh = missile ? Mathf.Clamp01(1f - (t - newest) / linger) : 1f;
                Color c = missile ? film ? new Color(0.92f, 0.92f, 0.92f, 0.75f * fresh) : WithAlpha(Color.Lerp(Palette.Of(k.Side), Color.white, 0.55f), fresh) : wreck ? new Color(0.12f, 0.11f, 0.1f, 0.85f) : Palette.Of(k.Side);
                if (!missile && !wreck) c.a = 1f;
                // In Tactical the old end stays readable too, and a dark edge keeps the line apart from bright sky.
                line.startColor = c; c.a *= film || wreck ? 0f : 0.3f; line.endColor = c; Edge(k, line, !film && !wreck, fresh);
                // Thin lines vanish at a distance, so trails widen a little with it.
                if (!film && !wreck && cam != null)
                {
                    // The same thickness on the screen everywhere, however near the camera is or how far it is zoomed in.
                    float dot = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight) * (cam.pixelHeight / 1080f) * Settings.TrailWidth.Value * (missile ? 2.2f : 3f);
                    Vector3 from = cam.transform.position; float along = 0; reach[0] = 0;
                    for (int i = 1; i < Points; i++) reach[i] = along += Vector3.Distance(buffer[i - 1], buffer[i]);
                    int used = 0;
                    for (int i = 0; i < Points; i++)
                    {
                        // Keys at the same place would confuse the curve.
                        float place = along > 0.01f ? reach[i] / along : i / (Points - 1f);
                        if (i > 0 && place <= keys[used - 1].time + 1e-5f) continue;
                        keys[used++] = new Keyframe(place, Mathf.Max(0.005f, Vector3.Distance(from, buffer[i]) * dot));
                    }
                    for (int i = used; i < Points; i++) keys[i] = new Keyframe(1f + i * 0.01f, keys[used - 1].value);
                    for (int i = 0; i < used; i++)
                    {
                        // Straight from key to key.
                        if (i > 0) keys[i].inTangent = (keys[i].value - keys[i - 1].value) / (keys[i].time - keys[i - 1].time);
                        if (i < used - 1) keys[i].outTangent = (keys[i + 1].value - keys[i].value) / (keys[i + 1].time - keys[i].time);
                    }
                    widths.keys = keys; line.widthCurve = widths; line.widthMultiplier = 1f; if (edges.TryGetValue(k, out var rim)) { rim.positionCount = Points; rim.SetPositions(buffer); rim.widthCurve = widths; rim.widthMultiplier = missile ? 2.1f : 1.9f; }
                    continue;
                }
                float far = cam != null ? Vector3.Distance(cam.transform.position, buffer[0]) * 0.0012f * U.Closer : 0f;
                line.startWidth = Mathf.Max(missile ? 0.8f : wreck ? 3f : 0.25f, Mathf.Min(far, 12f)); line.endWidth = missile ? line.startWidth * 4f : line.startWidth;
            }
            Cost.Was("trails"); watch.Restart(); open.Clear(); try { Scars.Show(t, (cam != null ? cam.transform.position : origin) - origin); } catch (System.Exception e) { if (scarred++ < 3) Plugin.Log.LogWarning("Scorch marks: " + e); }
            try { Ruins?.Show(t, eye); } catch (System.Exception e) { if (scarred++ < 3) Plugin.Log.LogWarning("Ruins: " + e); }
            Cost.Was("land and ruins");
            // Only a gun camera sees far kills as flashes. In a clear picture they look drawn on, however far away they are.
            beacons.Begin(cam, origin); bool recorder = Recorder;
            foreach (var b in blasts)
            {
                if (recorder && t >= b.T && t < b.T + 9f && !Big(b)) beacons.Flash(b.At, t - b.T, b.Dud ? 4f : b.Size * 0.6f, b.Dud ? 3.5f : 6f, b.Dud ? 0.5f : 1.2f);
                double since = Cost.Now; bool had = b.Real != null, real = Real(b, t, eye); Cost.One(since, (had ? "showing " : "making ") + (b.Effect != null ? b.Effect.name : "a blast") + " of " + (t - b.T).ToString("0.0") + " s");
                if (!real) { b.Real?.Show(-1f); b.Spray?.Show(-1f); }
                if (b.Dud) { b.Fall?.Show(t, origin); continue; }
                Draw(b, real || U.Looks(b.At - eye) > Reach * Reach ? -1f : t, origin, cam);
                // The hole in the clouds stays longer than anything else.
                if (b.Real != null && t >= b.T && t < b.T + 400f && b.Real.Hole(t - b.T) is object hole) open.Add(hole);
            }
            Cost.Was("blasts"); if (recorder) beacons.Show(t); beacons.End(); Cost.Was("beacons");
            if (open.Count > 0 || holed) { holed = open.Count > 0; try { GameBridge.SetHoles(open); } catch (System.Exception e) { if (scarred++ < 3) Plugin.Log.LogWarning("Holes in the clouds: " + e.Message); } }
            if (Rides) Watch(t, eye);
        }

        // ---- several passes of a video in one frame ----

        /// <summary>Whether what flies has to go on between the passes of this frame.</summary>
        public bool Rides;
        private struct Mover { public Transform Body; public Vector3 At, Speed; public ParticleSystem[] Flames; }
        private readonly List<Mover> movers = new List<Mover>(); private Dictionary<Transform, Vector3> places = new Dictionary<Transform, Vector3>(), placesWere = new Dictionary<Transform, Vector3>(); private float placesAt = float.NaN; private Vector3 eyeSpeed;
        private readonly Dictionary<Transform, ParticleSystem[]> flamesOf = new Dictionary<Transform, ParticleSystem[]>();

        /// <summary>Finds what flies: fires on aircraft, flares. How fast follows from where each was in the frame before.</summary>
        private void Watch(float t, Vector3 eye)
        {
            float passed = t - placesAt; if (passed >= 0f && passed < 1e-5f) return; bool sure = passed > 0f && passed < 0.05f; (places, placesWere) = (placesWere, places); places.Clear(); placesAt = t;
            for (int i = 0, n = world.childCount; i < n; i++)
            {
                var c = world.GetChild(i); if (!c.gameObject.activeSelf) continue; var at = c.localPosition; places[c] = at; if (!sure || !placesWere.TryGetValue(c, out var was) || was == at) continue;
                var speed = (at - was) / passed; float fast = speed.sqrMagnitude; if (fast < 25f || fast > 4e6f || !Puppets.Matters(at - eye, U.Looks(at - eye), fast)) continue;
                if (!flamesOf.TryGetValue(c, out var flames)) flamesOf[c] = flames = System.Array.FindAll(c.GetComponentsInChildren<ParticleSystem>(true), p => p.main.simulationSpace == ParticleSystemSimulationSpace.Local);
                movers.Add(new Mover { Body = c, At = at, Speed = speed, Flames = flames });
            }
        }

        /// <summary>Between passes that are drawn in the same frame: moves on what flies. Smoke and explosions stay where they are.</summary>
        public void Ride(float t, Vector3 origin, Camera cam)
        {
            float on = t - lastTime;
            foreach (var m in movers) { if (m.Body == null) continue; m.Body.localPosition = m.At + m.Speed * on; foreach (var p in m.Flames) if (p != null && p.particleCount > 0 && p.gameObject.activeInHierarchy) p.Simulate(0f, false, false, false); }
            if (rec.Tracers.Count > 0) guns.Show(rec, t, origin, cam, eyeSpeed);
        }

        private void Settle() { foreach (var m in movers) if (m.Body != null) m.Body.localPosition = m.At; movers.Clear(); }
        /// <summary>The video is done.</summary>
        public void Rest() { Rides = false; Settle(); places.Clear(); placesWere.Clear(); flamesOf.Clear(); placesAt = float.NaN; }

        /// <summary>Builds one explosion that is about to be seen, so that the picture does not stop when it goes off.</summary>
        public bool Ahead(float t)
        {
            // A mushroom cloud has to be played through once before it can be shown, and it is seen from anywhere.
            foreach (var b in blasts)
                if (Big(b) && !b.Dud && b.T > t - b.Lasts && b.T < t + 45f) { if (b.Real == null && !(b.Tried && b.Effect == null)) { if (Build(b)) b.Real.Show(-1f); return true; } if (b.Real != null && b.Real.Ahead(5)) return true; }
            foreach (var b in blasts) if (b.Real == null && !(b.Tried && b.Effect == null) && b.T > t && b.T < t + 8f && U.Looks(b.At - lastEye) < Reach * Reach) { if (Build(b)) b.Real.Show(-1f); return true; }
            return fires.Ahead(t, lastEye);
        }

        private readonly List<object> open = new List<object>(); private int scarred;

        private bool Build(Blast b)
        {
            if (!Choose(b)) return false;
            try { b.Real = new Explosion(b.Effect, puppets.Shelf, world, b.Spot, b.Facing, (uint)(b.T * 1000f), b.Yield > 200f ? b.Yield * 1e-6f : 0f, age => rec.Skies.Count > 0 ? U.V(rec.SkyAt(b.T + age).Wind) : GameBridge.Wind); if (b.Dud && b.Shell != null) b.Fall = Falling(b); if (b.Water != null) b.Spray = new Explosion(b.Water, puppets.Shelf, world, b.Surface, Quaternion.identity, (uint)(b.T * 1000f) + 77u); }
            catch (System.Exception e) { b.Effect = null; Plugin.Log.LogWarning("Using a simple explosion: " + e.Message); return false; }
            b.Spray?.Show(-1f); return true;
        }

        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private bool Busy => !Pulse.Rendering && watch.Elapsed.TotalMilliseconds > 4;

        /// <summary>Shows the game's own explosion. False when there is none for this one, or it is over.</summary>
        private bool Real(Blast b, float t, Vector3 eye)
        {
            float age = t - b.T;
            // The smoke of a missile that was shot down hangs in the air for a long time.
            if (b.Dud) age = Lingering(age);
            if (age < 0 || age > b.Lasts) { b.Real?.Show(-1f); b.Spray?.Show(-1f); return b.Real != null; }
            if (b.Real == null)
            {
                if (!Big(b) && U.Looks(b.At - eye) > Reach * Reach) return false;
                // Right after a jump there can be dozens to make at once. The ones that are nearly over can wait a few frames.
                if (age > 0.3f && Busy && !b.Tried) return true;
                if (!Build(b)) return false;
            }
            if (age > 0.3f && Busy && !b.Real.Follows(age)) return true;
            b.Real?.Show(age, eye + world.position); b.Spray?.Show(age);
            return b.Real != null;
        }

        /// <summary>The burst itself goes at its own pace. From then on it goes ever slower, so that the smoke stays and thins out over most of a minute.</summary>
        private static float Lingering(float age) => age < 0.8f ? age : 0.8f + 2.5f * Mathf.Log(1f + (age - 0.8f) / 2.5f * 0.6f, 2.71828f);

        /// <summary>What is left of the missile draws a thinning trail of the same smoke on its way down.</summary>
        private Plume Falling(Blast b)
        {
            try
            {
                ParticleSystem best = null; float most = 0f;
                foreach (var p in b.Effect.GetComponentsInChildren<ParticleSystem>(true))
                {
                    // Smoke is what lives longest and grows large. Sparks and flashes are neither.
                    var m = p.main; float lives = m.startLifetime.Evaluate(0, 1), worth = lives * Mathf.Sqrt(Mathf.Max(0.01f, m.startSize.Evaluate(0, 1)));
                    if (lives > 0.8f && worth > most && p.GetComponent<ParticleSystemRenderer>() is ParticleSystemRenderer r && r != null && r.sharedMaterial != null && r.renderMode != ParticleSystemRenderMode.Mesh) { most = worth; best = p; }
                }
                if (best == null) return null;
                var own = Object.Instantiate(best.gameObject, puppets.Shelf); Shell.Strip(own);
                for (int i = own.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(own.transform.GetChild(i).gameObject);
                float size = Mathf.Clamp(best.main.startSize.Evaluate(0, 0.5f), 1.5f, 8f) * 0.8f, from = b.T, until = Mathf.Min(b.Shell.LastSample, b.T + 14f);
                own.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                return new Plume(own.GetComponent<ParticleSystem>(), own.transform, own.transform, world, b.Shell.At, from, until, b.Shell.Index, 14f, false, true, (t, chance) =>
                    new Plume.Puff { Alpha = 0.55f * Mathf.Clamp01(1f - (t - from) / 14f), Size = size * (0.7f + 0.6f * chance), Speed = 1.2f, Life = 14f + 10f * chance }, 24f);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("A shot-down missile falls without smoke: " + e.Message); return null; }
        }

        /// <summary>Finds out which of the game's explosions belongs here, and where on the ground.</summary>
        private bool Choose(Blast b)
        {
            if (b.Tried) return b.Effect != null;
            b.Tried = true;
            var from = b.ModelKey != "" && puppets.Models.TryGetValue(b.ModelKey, out var own) ? own : null;
            // Vehicles and aircraft have no single explosion of their own, so they borrow one from a missile of a fitting size.
            if (b.ModelKey == "") from = Borrowed(b.Size);
            // Shot down before the warhead was armed: the missile only breaks, and that has a small effect of its own.
            if (b.Dud) { b.Effect = GameBridge.Blast(from, "fizzleEffect"); b.Spot = b.At; b.Facing = b.Way.sqrMagnitude > 1f ? Quaternion.LookRotation(b.Way) : Quaternion.identity; return b.Effect != null; }
            Vector3 at = b.At + world.position; Vector3 up = Vector3.up; if (b.Exact is Detonation d) return Exactly(b, d, from, at);
            bool ground = Physics.Raycast(at + Vector3.up * 25f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null && hit.point.y > world.position.y + 0.5f;
            bool low = ground && at.y - hit.point.y < 8f; float water = GameBridge.Water(at) - world.position.y, over = b.At.y - water;
            bool under = !low && over < 0.1f;
            if (low) up = hit.normal;
            // What a direct hit on something solid looks like is much smaller than a hit on the ground next to it.
            var hitArmor = b.ModelKey != "" && Struck(b) ? GameBridge.Blast(from, "armorEffect") : null;
            b.Effect = hitArmor ?? (under ? GameBridge.Blast(from, "underwaterEffect") : low ? GameBridge.Blast(from, "terrainEffect") : null) ?? GameBridge.Blast(from, "airEffect") ?? GameBridge.Blast(from, "armorEffect");
            b.Surface = new Vector3(b.At.x, water, b.At.z); b.Spot = low ? hit.point - world.position : under ? b.Surface : b.At;
            // The game turns a burst in the air along the path of the missile, which decides which way its ring of fragments opens.
            b.Facing = under ? Quaternion.identity : Quaternion.LookRotation(!low && b.Way.sqrMagnitude > 1f ? b.Way : up);
            // A burst just above the water also whips up the surface. How close that is depends on the warhead.
            if (!ground && !under && from != null && over > 1f && over < Mathf.Pow(Mathf.Max(0f, GameBridge.Yield(from)), 0.3333f) * 2f) b.Water = GameBridge.Blast(from, "waterSurfaceEffect");
            return b.Effect != null;
        }

        /// <summary>The same choice as the game made, from the same numbers.</summary>
        private bool Exactly(Blast b, Detonation d, GameObject from, Vector3 at)
        {
            if (from == null) return false; float water = GameBridge.Water(at), sea = world.position.y, near = Mathf.Pow(Mathf.Max(0f, b.Yield), 0.3333f) * 2f; var normal = U.V(d.Normal); b.Surface = new Vector3(b.At.x, water - sea, b.At.z);
            if (at.y < water + 0.1f) { b.Effect = GameBridge.Blast(from, "underwaterEffect"); b.Spot = b.Surface; b.Facing = Quaternion.identity; return b.Effect != null; }
            b.Effect = (d.HitArmor ? GameBridge.Blast(from, "armorEffect") : null) ?? (d.HitGround ? GameBridge.Blast(from, "terrainEffect") : null) ?? GameBridge.Blast(from, "airEffect") ?? GameBridge.Blast(from, "terrainEffect") ?? GameBridge.Blast(from, "armorEffect");
            b.Spot = b.At; b.Facing = normal.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(normal) : Quaternion.identity;
            bool land = d.HitGround || Physics.Linecast(at, at - Vector3.up * near, out var hit, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore) && hit.point.y > sea;
            if (!land && at.y < sea + near && at.y > sea + 1f) b.Water = GameBridge.Blast(from, "waterSurfaceEffect");
            return b.Effect != null;
        }

        private bool Struck(Blast b)
        {
            foreach (var k in rec.Tracks)
                if (k.Kind != UnitKind.Missile && k.Kind != UnitKind.Building && k.ExistsAt(b.T) && Vector3.Distance(U.V(k.At(b.T).Pos), b.At) < k.Size * 0.6f) return true;
            return false;
        }

        /// <summary>Everything that goes off between two moments, for the sound.</summary>
        public IEnumerable<(GameObject Effect, float T, Vector3 At)> Bangs(float from, float to)
        {
            foreach (var b in blasts) if (b.T >= from && b.T <= to && Choose(b)) { yield return (b.Effect, b.T, b.At); if (b.Water != null) yield return (b.Water, b.T, b.Surface); }
            foreach (var b in fires.Bursts()) if (b.T >= from && b.T <= to) yield return b;
            if (splashes != null) foreach (var b in splashes.Between(from, to)) yield return b;
        }

        private GameObject Borrowed(float size)
        {
            float want = Mathf.Pow(size / 4f, 3f), best = float.MaxValue; GameObject found = null;
            foreach (var m in puppets.Models.Values)
            {
                float y = GameBridge.Yield(m);
                if (y <= 0 || y > 2000f || GameBridge.Blast(m, "airEffect") == null) continue;
                float off = Mathf.Abs(Mathf.Log(y / Mathf.Max(want, 1f)));
                if (off < best) { best = off; found = m; }
            }
            return found;
        }

        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }
        private readonly Dictionary<Track, LineRenderer> edges = new Dictionary<Track, LineRenderer>();
        private void Edge(Track k, LineRenderer line, bool on, float fresh)
        {
            if (!edges.TryGetValue(k, out var rim)) { if (!on) return; edges[k] = rim = NewLine(k); rim.transform.SetParent(line.transform, false); rim.sortingOrder = -1; }
            if (rim.enabled != on) rim.enabled = on; if (on) { rim.startColor = new Color(0.02f, 0.04f, 0.06f, 0.6f * fresh); rim.endColor = new Color(0.02f, 0.04f, 0.06f, 0.15f * fresh); }
        }

        private LineRenderer NewLine(Track k)
        {
            var g = new GameObject("Trail " + k.Label); g.transform.SetParent(root.transform);
            var l = g.AddComponent<LineRenderer>();
            l.sharedMaterial = lineLook; l.useWorldSpace = true; l.numCapVertices = 0;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.receiveShadows = false;
            return l;
        }

        private void Draw(Blast b, float t, Vector3 origin, Camera cam)
        {
            float age = t - b.T;
            bool on = age >= 0 && age < 9f && cam != null;
            if (b.Fire == null)
            {
                if (!on) return;
                b.Smoke = Billboard(out b.SmokeLook, 3000); b.Fire = Billboard(out b.FireLook, 3001);
                b.Light = b.Fire.AddComponent<Light>(); b.Light.type = LightType.Point; b.Light.color = new Color(1f, 0.65f, 0.3f);
            }
            if (b.Fire.activeSelf != on) { b.Fire.SetActive(on); b.Smoke.SetActive(on); }
            if (!on) return;
            float burn = Mathf.Clamp01(1f - age / 1.4f), grow = 1f - Mathf.Exp(-age * 5f), fade = Mathf.Clamp01(1f - age / 9f);
            Vector3 at = b.At + origin; var face = cam.transform.rotation;
            b.Fire.transform.SetPositionAndRotation(at, face);
            b.Fire.transform.localScale = Vector3.one * b.Size * (0.3f + 0.8f * grow);
            b.FireLook.color = new Color(5f, 2.2f + burn * 1.5f, 0.5f + burn, burn * burn);
            b.Light.range = b.Size * 12f; b.Light.intensity = burn * burn * 8f;
            b.Smoke.transform.SetPositionAndRotation(at + Vector3.up * age * b.Size * 0.12f, face);
            b.Smoke.transform.localScale = Vector3.one * b.Size * (0.4f + 0.9f * grow + age * 0.12f);
            b.SmokeLook.color = new Color(0.13f, 0.12f, 0.11f, 0.8f * fade * grow);
        }

        private GameObject Billboard(out Material look, int queue)
        {
            var g = new GameObject("Blast"); g.transform.SetParent(root.transform);
            g.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = look = new Material(U.FlatShader) { mainTexture = glow, renderQueue = queue };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return g;
        }
    }
}
