using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Look-alikes of the game's units. A puppet is only the visible shape: none of the game's scripts, physics or
    /// weapons are copied, so a replay cannot change the match behind it.
    /// </summary>
    internal sealed class Puppets
    {
        private readonly GameObject root, shelf;
        private readonly Dictionary<string, GameObject> models, templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<Track, GameObject> made = new Dictionary<Track, GameObject>();
        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly Dictionary<Track, Rig> moving = new Dictionary<Track, Rig>();
        private readonly HashSet<string> missing = new HashSet<string>();
        public int StandIns { get; private set; }

        private readonly Transform air;
        private readonly Dictionary<Track, KeyValuePair<Vector3, Quaternion>> parked = new Dictionary<Track, KeyValuePair<Vector3, Quaternion>>();
        private Vector3 lastOrigin; private int frame;
        public Dictionary<string, GameObject> Models => models;
        /// <summary>A switched-off place to build things in.</summary>
        public Transform Shelf => shelf.transform;

        public Puppets()
        {
            air = new GameObject("Debrief air").transform;
            root = new GameObject("Debrief puppets");
            shelf = new GameObject("Debrief templates"); shelf.SetActive(false);
            models = GameBridge.Models();
            Plugin.Log.LogInfo("Found models for " + models.Count + " unit types.");
        }

        public void Destroy()
        {
            pilots?.Destroy(); freight?.Destroy();
            if (root != null) Object.Destroy(root);
            if (air != null) Object.Destroy(air.gameObject);
            if (shelf != null) Object.Destroy(shelf);
        }

        private Freight freight; public Freight Freight => freight;
        /// <summary>What stands for a unit on the screen, if it has been made.</summary>
        public GameObject BodyOf(Track k) => made.TryGetValue(k, out var g) ? g : null;
        /// <summary>One more copy of a unit, to put into something else.</summary>
        public GameObject Double(Track k, Transform into) { var t = Build(k); if (t == null) return null; var g = Object.Instantiate(t, into); g.name = "Cargo " + k.Label; foreach (var c in g.GetComponentsInChildren<Collider>(true)) Object.Destroy(c); return g; }
        private Pilots pilots; private readonly Dictionary<Track, GameObject> hulks = new Dictionary<Track, GameObject>();
        public bool IsPilot(Track k) => pilots != null ? pilots.Has(k) : k.Kind == UnitKind.Other && Models.TryGetValue(k.ModelKey, out var m) && GameBridge.IsPilot(m);
        /// <summary>Gets the pilots ready who leave their aircraft in this recording.</summary>
        public void Prepare(Recording rec)
        {
            try { pilots = new Pilots(rec, this); var place = GameObject.Find("Debrief pilots"); sky = place != null ? place.transform : null; if (pilots.Count > 0) Plugin.Log.LogInfo("Pilots outside their aircraft: " + pilots.Count + "."); }
            catch (System.Exception e) { pilots = null; Plugin.Log.LogWarning("Pilots show without parachutes: " + e); }
            try { freight = new Freight(rec, this); if (freight.Count > 0) Plugin.Log.LogInfo("Cargo that leaves transport aircraft: " + freight.Count + ", by parachute " + freight.Airborne + "."); }
            catch (System.Exception e) { freight = null; Plugin.Log.LogWarning("Holds stay empty: " + e); }
        }

        /// <summary>The burnt-out hulk of a vehicle. False when the game has none for it.</summary>
        private bool Hulk(Track track, bool on, float t, Vector3 origin)
        {
            if (!hulks.TryGetValue(track, out var g))
            {
                if (!on) return true;
                var source = models.TryGetValue(track.ModelKey, out var model) ? GameBridge.WreckOf(model) : null;
                if (source != null)
                    try { g = Object.Instantiate(source, shelf.transform); Shell.Strip(g); Shell.Quiet(g); g.transform.SetParent(root.transform, false); g.name = "Wreck of " + track.Label; g.SetActive(true); }
                    catch (System.Exception e) { if (g != null) Object.Destroy(g); g = null; Plugin.Log.LogWarning("No wreck for " + track.Label + ": " + e.Message); }
                hulks[track] = g;
            }
            if (g == null) return false;
            if (g.activeSelf != on) g.SetActive(on);
            if (on) { var p = track.At(Mathf.Min(t, track.LastSample)); g.transform.SetPositionAndRotation(U.V(p.Pos) + origin, U.Q(p.Rot)); }
            return true;
        }

        private readonly HashSet<string> decks = new HashSet<string>(); private Recording decksOf;
        /// <summary>Which ships somebody stands on or rolls over. Those keep what the game bumps into, so that wheels find the deck.</summary>
        private void FindDecks(Recording rec)
        {
            var ships = rec.Tracks.FindAll(k => k.Kind == UnitKind.Ship && k.Size > 60f && k.Samples.Count > 0); if (ships.Count == 0) return;
            foreach (var k in rec.Tracks)
            {
                if (!k.IsFlyer) continue;
                for (float t = k.Start + 0.1f; t < k.LastSample; t += 5f)
                {
                    var p = k.At(t); if (p.Pos.Y > 60f || p.Vel.Length > 90f) continue;
                    foreach (var s in ships) if (!decks.Contains(s.ModelKey) && s.ExistsAt(t) && Vec3.Distance(s.At(t).Pos, p.Pos) < s.Size * 0.6f) decks.Add(s.ModelKey);
                }
            }
            if (decks.Count > 0) Plugin.Log.LogInfo("Ships with a deck to stand on: " + string.Join(", ", decks) + ".");
        }

        /// <summary>Moves the ships first and tells the physics about it, which stands still in a replay and would not notice.</summary>
        private void Decks(Recording rec, float t, Vector3 origin)
        {
            bool any = false;
            foreach (var k in rec.Tracks) if (k.Kind == UnitKind.Ship && decks.Contains(k.ModelKey) && k.ExistsAt(t) && made.TryGetValue(k, out var g) && g != null) { var p = k.At(t); g.transform.SetPositionAndRotation(U.V(p.Pos) + origin, U.Q(p.Rot)); any = true; }
            if (any) Physics.SyncTransforms();
        }

        private readonly HashSet<Track> absent = new HashSet<Track>();
        /// <summary>Finds the recorded buildings that do not stand on the map now, because another mission put them there or they were destroyed since.</summary>
        public int FindAbsent(Recording rec)
        {
            var standing = GameBridge.Standing();
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Building || k.Samples.Count == 0 || !models.TryGetValue(k.ModelKey, out var model) || model == null) continue;
                var at = U.V(k.Samples[0].Pos);
                if (!standing.TryGetValue(k.ModelKey, out var places) || !places.Exists(p => (p - at).sqrMagnitude < 900f)) absent.Add(k);
            }
            return absent.Count;
        }

        /// <summary>Puts every puppet where its unit was at time t.</summary>
        public void Show(Recording rec, float t, Vector3 origin, Vector3 eye, bool film)
        {
            float started = Time.realtimeSinceStartup;
            bool shifted = origin != lastOrigin; lastOrigin = origin; frame++; riding = 0; shownAt = t;
            // When the game slides its world along, it pushes this folder away as well, after a while by tens of kilometres. What is in it is then only
            // placed to within some millimetres, a little different in every frame, and a camera inside the cabin sees that as a tremble.
            if (root.transform.position != Vector3.zero) { root.transform.position = Vector3.zero; shifted = true; }
            if (decksOf != rec) { decksOf = rec; FindDecks(rec); }
            if (decks.Count > 0) Decks(rec, t, origin);
            foreach (var track in rec.Tracks)
            {
                if (track.Kind == UnitKind.Building && !absent.Contains(track)) continue;   // the map's own buildings stay in place
                if (pilots != null && pilots.Has(track)) continue;
                bool visible = track.ExistsAt(t) && !(track.Kind == UnitKind.Building && track.LiesAt(t));
                if (track.Kind == UnitKind.Missile && t > Mathf.Min(track.LastSample + 0.1f, float.IsNaN(track.DestroyedAt) || Fell(track) ? float.MaxValue : track.DestroyedAt)) visible = false;
                if (track.Kind == UnitKind.Vehicle && track.DestroyedAt <= t)
                {
                    bool burnt = t >= track.WreckAt();
                    if (Hulk(track, burnt, t, origin)) visible &= !burnt;
                }
                else if (hulks.Count > 0 && hulks.ContainsKey(track)) Hulk(track, false, t, origin);
                if (!made.TryGetValue(track, out var g))
                {
                    // Build at most a few milliseconds' worth per frame, so a big battle does not freeze on opening.
                    if (!visible || !Pulse.Rendering && Time.realtimeSinceStartup - started > 0.006f) continue;
                    made[track] = g = Make(track);
                }
                if (g == null) continue;
                moving.TryGetValue(track, out var rig);
                var p = track.At(t);
                if (rig != null && rig.HasSmoke) rig.Drift(t, origin, film && (track.Kind == UnitKind.Missile || visible) && U.Looks(U.V(p.Pos) + origin - eye) < (track.Kind == UnitKind.Missile ? 9e8f : 3.6e7f));
                if (g.activeSelf != visible) g.SetActive(visible);
                if (!visible) { parked.Remove(track); continue; }
                Vector3 at = U.V(p.Pos); var turn = U.Q(p.Rot); float far = U.Looks(at + origin - eye);
                // Most ground units stand still. Moving hundreds of models to where they already are costs a lot, so that is skipped.
                bool still = !shifted && parked.TryGetValue(track, out var was) && was.Key == at && was.Value == turn;
                if (!still) { g.transform.SetPositionAndRotation(at + origin, turn); parked[track] = new KeyValuePair<Vector3, Quaternion>(at, turn); if (Rides) Join(track, g, at + origin, turn, p.Vel, at + origin - eye, far); }
                // Flaps and wheels cannot be seen from far away, so those are kept up to date less often.
                if (rig != null && (far < 1.6e7f || (track.Index + frame) % 8 == 0 || track.Pieces.Count > 0)) rig.Pose(track, t, origin);
            }
            if (pilots != null) try { pilots.Show(t, origin, eye); } catch (System.Exception e) { pilots.Destroy(); pilots = null; Plugin.Log.LogWarning("Pilots are off for this replay: " + e); }
            if (freight != null) try { freight.Show(t, origin, eye); } catch (System.Exception e) { freight.Destroy(); freight = null; Plugin.Log.LogWarning("Cargo in holds and parachutes are off for this replay: " + e); }
        }

        // ---- several passes of a video in one frame ----

        /// <summary>Whether units have to go on between the passes of this frame.</summary>
        public bool Rides;
        private sealed class Flame { public ParticleSystem System; public ParticleSystem.Particle[] Still = new ParticleSystem.Particle[0], Moved; public int Count; }
        private struct Rider { public Track Of; public Transform Body; public Vector3 At; public Quaternion Back; public Flame[] Flames; }
        private readonly List<Rider> riders = new List<Rider>(); private int riding; private float shownAt; private Transform sky;
        private readonly Dictionary<Track, Flame[]> flames = new Dictionary<Track, Flame[]>(); private readonly HashSet<Track> limber = new HashSet<Track>(); private readonly List<SkinnedMeshRenderer> skins = new List<SkinnedMeshRenderer>();

        /// <summary>Whether it would be seen that something stands still for half a thousandth of a second. Less than a tenth of a point of the picture is not worth it.</summary>
        /// <param name="looks">How far away it looks, squared, and <paramref name="fast"/> its speed, squared.</param>
        public static bool Matters(Vector3 way, float looks, float fast) => looks < 144f * fast && (looks < 90000f || Vector3.Dot(way, U.Sight) > (U.Edge - 0.1f) * way.magnitude);

        /// <summary>Notes a unit that goes on from pass to pass.</summary>
        private void Join(Track track, GameObject g, Vector3 at, Quaternion turn, Vec3 speed, Vector3 way, float looks)
        {
            float fast = Vec3.Dot(speed, speed); if (fast < 1f || !Matters(way, looks, fast)) return;
            // It will not be where this frame puts it, so the next one has to place it again even if it has stopped by then.
            parked.Remove(track); flames.TryGetValue(track, out var own); if (own != null) foreach (var f in own) f.Count = -1;
            var r = new Rider { Of = track, Body = g.transform, At = at, Back = Quaternion.Inverse(turn), Flames = own }; if (riding < riders.Count) riders[riding] = r; else riders.Add(r); riding++;
            // Unity bends the skin of pilots only once for each frame, unless it is told that they move in between.
            if (limber.Add(track)) foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (!s.forceMatrixRecalculationPerRender) { s.forceMatrixRecalculationPerRender = true; skins.Add(s); }
        }

        /// <summary>Between passes that are drawn in the same frame: moves on every unit that is near enough, stiff as it is, with the flames of its engines.</summary>
        /// <param name="of">Who the camera follows.</param>
        public void Ride(float t, Vector3 origin, Track of)
        {
            for (int i = 0; i < riding; i++)
            {
                var r = riders[i]; if (r.Body == null || !r.Of.ExistsAt(t)) continue; var p = r.Of.At(t); var at = U.V(p.Pos) + origin; var turn = U.Q(p.Rot); r.Body.SetPositionAndRotation(at, turn);
                if (r.Flames != null) foreach (var f in r.Flames) Carry(f, r.At, at, turn * r.Back);
            }
            // Someone who has just been thrown out of an aircraft is still as fast as that. Only one of them can be in the middle of the picture.
            if (sky != null && pilots != null && of != null && pilots.Has(of)) sky.position = origin + (of.ExistsAt(t) ? U.V(of.At(t).Pos - of.At(shownAt).Pos) : Vector3.zero);
        }

        private static void Carry(Flame f, Vector3 from, Vector3 to, Quaternion by)
        {
            if (f.System == null || !f.System.gameObject.activeSelf) return;
            if (f.Count < 0) { int most = f.System.particleCount; if (f.Still.Length < most) { f.Still = new ParticleSystem.Particle[most + 32]; f.Moved = new ParticleSystem.Particle[most + 32]; } f.Count = most > 0 ? f.System.GetParticles(f.Still) : 0; }
            if (f.Count == 0) return; for (int i = 0; i < f.Count; i++) { var q = f.Still[i]; q.position = to + by * (q.position - from); q.velocity = by * q.velocity; f.Moved[i] = q; }
            f.System.SetParticles(f.Moved, f.Count); f.System.Simulate(0f, false, false, false);
        }

        /// <summary>The video is done.</summary>
        public void Rest() { Rides = false; riding = 0; riders.Clear(); foreach (var s in skins) if (s != null) s.forceMatrixRecalculationPerRender = false; skins.Clear(); limber.Clear(); }

        private List<Track> awaited; private float nextMade; private readonly HashSet<string> keys = new HashSet<string>();
        /// <summary>Makes one model that will be needed soon. The first of each kind takes longest, so all of those come first.</summary>
        /// <returns>Whether there was anything to do.</returns>
        /// <param name="busy">While it plays, only what is needed within the next half minute is made, with a pause after each. In a big battle there are a hundred of them, and one per frame was a row of dropped frames.</param>
        public bool Ahead(Recording rec, float t, bool busy)
        {
            if (awaited == null)
            {
                awaited = new List<Track>(); var order = new List<Track>(rec.Tracks); order.Sort((a, b) => a.Start.CompareTo(b.Start));
                foreach (var k in order) if (k.Samples.Count > 0 && k.Kind != UnitKind.Building && !(pilots != null && pilots.Has(k)) && keys.Add(KeyOf(k))) awaited.Add(k);
            }
            if (busy && Pulse.Now < nextMade) return false;
            for (int i = 0; i < awaited.Count; i++)
            {
                var k = awaited[i]; if (templates.ContainsKey(KeyOf(k))) { awaited.RemoveAt(i--); continue; }
                if (busy && k.Start > t + 30f) break;
                if (busy && k.End < t) continue;
                awaited.RemoveAt(i); Build(k); nextMade = Pulse.Now + 0.4f; return true;
            }
            foreach (var k in rec.Tracks)
                if (k.Start > t && k.Start < t + 6f && k.Samples.Count > 0 && k.Kind != UnitKind.Building && !made.ContainsKey(k) && !(pilots != null && pilots.Has(k))) { var g = made[k] = Make(k); if (g != null) g.SetActive(false); nextMade = Pulse.Now + 0.05f; return true; }
            return false;
        }

        // One template per side and loadout, because those look different.
        private static string KeyOf(Track track) => track.ModelKey + (track.IsFlyer ? "|" + track.Side + "|" + track.Loadout : "");

        /// <summary>Where the pilot's eyes are in an aircraft, or nothing when that is not known (yet).</summary>
        public Vector3? EyeOf(Track track) => track != null && moving.TryGetValue(track, out var rig) ? rig.Eye : null;

        /// <summary>Where a camera beside the canopy sits, and where the pilot's eyes are from there. Nothing for what has no cockpit.</summary>
        public (Vector3 At, Vector3 Eye)? PerchOf(Track track) => track != null && moving.TryGetValue(track, out var rig) && rig.Eye is Vector3 eye && rig.Perch is Vector3 at ? (at, eye) : ((Vector3, Vector3)?)null;

        private Rig seat;
        /// <summary>Shows one aircraft from the inside, and whichever was before from the outside again.</summary>
        public void Sit(Track track, (bool Missile, bool Terrain) lights = default)
        {
            var rig = track != null && moving.TryGetValue(track, out var r) ? r : null;
            if (rig != null && rig == cabin) Look(null); if (rig != seat) seat?.Sit(false);
            seat = rig; seat?.Sit(true); seat?.Light(lights.Missile, lights.Terrain);
        }

        public Rig RigOf(Track k) => k != null && moving.TryGetValue(k, out var r) ? r : null;
        private Rig cabin;
        /// <summary>Shows the inside of a cabin in full while a camera stands in it behind the pilots, who stay where they are.</summary>
        /// <returns>Whether that aircraft can be shown.</returns>
        public bool Look(Track track)
        {
            var rig = track != null && moving.TryGetValue(track, out var r) && r != seat ? r : null;
            if (rig != cabin) cabin?.Visit(false);
            cabin = rig; cabin?.Visit(true); return cabin != null;
        }

        private readonly Dictionary<Track, bool> fell = new Dictionary<Track, bool>();
        private bool Fell(Track k) => fell.TryGetValue(k, out bool yes) ? yes : fell[k] = k.FellUnexploded;

        /// <summary>Told about every hangar that is not one of the map's own.</summary>
        public Gates Gates;
        /// <summary>Whether the game's own model of it is known, and with that whether it smokes. A bomb does not.</summary>
        public bool Knows(Track track) => Models.ContainsKey(track.ModelKey);

        private GameObject Make(Track track)
        {
            string key = KeyOf(track); var template = Build(track);
            GameObject g;
            if (template != null)
            {
                g = Object.Instantiate(template, root.transform);
                if (rigs.TryGetValue(key, out var rig) && (track.IsFlyer || track.Kind == UnitKind.Missile || track.Pieces.Count > 0 || rig.HasWheels && track.Samples.Count > 2 || rig.HasTurrets))
                {
                    // Flames and hot air that belong to the aircraft are taken out of it as well. They have to be known when it moves on without them.
                    var fixedTo = System.Array.FindAll(g.GetComponentsInChildren<ParticleSystem>(true), p => p.main.simulationSpace == ParticleSystemSimulationSpace.Local && !p.trails.enabled); moving[track] = rig.For(template.transform, g.transform, air, track);
                    fixedTo = System.Array.FindAll(fixedTo, p => p != null && p.transform.parent == air); if (fixedTo.Length > 0) flames[track] = System.Array.ConvertAll(fixedTo, p => new Flame { System = p });
                }
            }
            else { g = StandIn(track); StandIns++; }
            g.name = "Replay " + track.Label;
            if (Gates != null && template != null && rigs.TryGetValue(key, out var whole) && whole.Hatches.Count > 0) Gates.Add(track, whole.HatchesIn(template.transform, g.transform));
            return g;
        }

        private GameObject Build(Track track)
        {
            string key = KeyOf(track);
            if (!templates.TryGetValue(key, out var template))
            {
                Rig made = null;
                if (models.TryGetValue(track.ModelKey, out var model) && model != null)
                    try { template = Shape(model, track, out made); }
                    catch (System.Exception e) { made = null; Plugin.Log.LogWarning("Full copy of " + track.TypeLabel + " failed, using the simple one: " + e); template = Copy(model); }
                if (template != null) { templates[key] = template; if (made != null) rigs[key] = made; }
                else if (missing.Add(track.ModelKey)) Plugin.Log.LogWarning("No model for '" + track.ModelKey + "' (" + track.TypeLabel + "), using a plain shape.");
            }
            return template;
        }

        /// <summary>Every aircraft of the game.</summary>
        public IEnumerable<string> Aircraft() { foreach (var m in models) if (m.Value != null && GameBridge.Find(m.Value, "Aircraft").GetEnumerator().MoveNext()) yield return m.Key; }
        /// <summary>One of them to look at, apart from any replay, and where its Canopy camera is. The caller has to destroy it.</summary>
        public (GameObject Body, Vector3 At, Vector3 Eye)? Sample(string model, string side)
        {
            var like = new Track { Kind = UnitKind.Aircraft, ModelKey = model, Side = side, Name = model }; string key = KeyOf(like); bool had = templates.ContainsKey(key); var template = Build(like);
            if (template == null || !rigs.TryGetValue(key, out var rig) || !(rig.Perch is Vector3 at) || !(rig.Seat is Vector3 eye)) return null;
            var body = Object.Instantiate(template); if (!had) { Object.Destroy(template); templates.Remove(key); rigs.Remove(key); }
            return (body, at, eye);
        }

        private GameObject StandIn(Track track)
        {
            var g = new GameObject(); g.transform.SetParent(root.transform);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(g.transform, false);
            float s = Mathf.Clamp(track.Size, 1f, 200f);
            body.transform.localScale = new Vector3(s * 0.25f, s * 0.15f, s);
            body.GetComponent<Renderer>().sharedMaterial = new Material(U.FlatShader) { color = Palette.Of(track.Side) };
            return g;
        }

        /// <summary>The game's own object, complete with weapons and paint, and with all of its scripts taken out before any of them starts.</summary>
        private GameObject Shape(GameObject model, Track track, out Rig rig)
        {
            rig = null;
            var g = Object.Instantiate(model, shelf.transform);
            try
            {
                // Live units are hidden while a replay runs, so a copy of one must not copy "hidden" (see Stage).
                Renderer[] theirs = model.GetComponentsInChildren<Renderer>(true), ours = g.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < ours.Length && i < theirs.Length; i++) if (Stage.WasVisible(theirs[i])) ours[i].enabled = true;
                if (track.IsFlyer)
                {
                    // The model holds both an inside and an outside view of the cockpit. The game shows one at a time.
                    foreach (var r in GameBridge.RenderersNamed(g, "cockpitRenderers")) r.enabled = false;
                    foreach (var r in GameBridge.RenderersNamed(g, "exteriorRenderers")) r.enabled = true;
                    foreach (var kv in GameBridge.Paint(g, track.ModelKey, track.Side)) kv.Key.sharedMaterial = kv.Value;
                }
                var hung = new Dictionary<string, Transform>(); var arms = track.IsFlyer ? GameBridge.Arm(g, track.Loadout, hung) : new List<GameObject>(); if (track.IsFlyer) try { GameBridge.PaintMounts(g, track.ModelKey, track.Side); } catch (System.Exception e) { Plugin.Log.LogWarning("The pods of " + track.ModelKey + " keep their plain color: " + e.Message); }
                rig = Rig.Of(g, arms, track.IsFlyer || track.Kind == UnitKind.Missile, track.Kind == UnitKind.Vehicle); if (track.IsFlyer || track.Kind == UnitKind.Missile) rig.Names = Watcher.Index(g.transform, hung, track.Kind == UnitKind.Missile);
                bool deck = decks.Contains(track.ModelKey); Shell.Strip(g, null, c => deck && c is Collider col && !col.isTrigger); Shell.Quiet(g);
                if (deck) { var body = g.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false; body.interpolation = RigidbodyInterpolation.None; }
                g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity;
                g.SetActive(true);
                return g;
            }
            catch { Object.DestroyImmediate(g); throw; }
        }

        /// <summary>The fallback: only the plain shapes, copied one by one.</summary>
        private static float Across(LODGroup g) => g.size * Mathf.Abs(g.transform.lossyScale.x);
        private GameObject Copy(GameObject model)
        {
            var map = new Dictionary<Transform, Transform>();
            var renderers = new Dictionary<Renderer, Renderer>();
            var top = CopyBranch(model.transform, shelf.transform, map, renderers);
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null || !map.TryGetValue(skin.transform, out var at)) continue;
                var c = at.gameObject.AddComponent<SkinnedMeshRenderer>();
                c.sharedMesh = skin.sharedMesh;
                var bones = skin.bones; var mine = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++) mine[i] = bones[i] != null && map.TryGetValue(bones[i], out var b) ? b : at;
                c.bones = mine;
                if (skin.rootBone != null && map.TryGetValue(skin.rootBone, out var rootBone)) c.rootBone = rootBone;
                c.localBounds = skin.localBounds;
                Style(skin, c, renderers);
            }
            if (renderers.Count == 0) { Object.Destroy(top.gameObject); return null; }
            var groups = model.GetComponentsInChildren<LODGroup>(true); float widest = 0f; foreach (var group in groups) widest = Mathf.Max(widest, Across(group));
            foreach (var group in groups)
            {
                if (!map.TryGetValue(group.transform, out var at)) continue;
                var lods = group.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var list = new List<Renderer>();
                    foreach (var r in lods[i].renderers) if (r != null && renderers.TryGetValue(r, out var c)) list.Add(c);
                    lods[i].renderers = list.ToArray();
                }
                // The game leaves out what is tiny in the picture. In the replay a long lens looks at things that far away, and while it zooms, an aircraft would blink
                // away and come back. So its coarsest version stays, however small. Going from one version to the next happens at once, because a slow fade shows neither.
                if (lods.Length > 0 && Across(group) >= widest * 0.4f)
                {
                    int last = lods.Length - 1; while (last > 0 && lods[last].renderers.Length == 0) last--; float before = last > 0 ? lods[last - 1].screenRelativeTransitionHeight : 1f;
                    System.Array.Resize(ref lods, last + 1); lods[last].screenRelativeTransitionHeight = Mathf.Min(before * 0.5f, 0.00001f);
                }
                for (int i = 0; i < lods.Length; i++) lods[i].fadeTransitionWidth = 0f;
                var copy = at.gameObject.AddComponent<LODGroup>();
                copy.SetLODs(lods);
                copy.size = group.size; copy.localReferencePoint = group.localReferencePoint; copy.fadeMode = LODFadeMode.None; copy.animateCrossFading = false;
            }
            top.localPosition = Vector3.zero; top.localRotation = Quaternion.identity;
            top.gameObject.SetActive(true);
            return top.gameObject;
        }

        private static Transform CopyBranch(Transform from, Transform parent, Dictionary<Transform, Transform> map, Dictionary<Renderer, Renderer> renderers)
        {
            var g = new GameObject(from.name) { layer = from.gameObject.layer };
            var t = g.transform;
            t.SetParent(parent, false);
            t.localPosition = from.localPosition; t.localRotation = from.localRotation; t.localScale = from.localScale;
            map[from] = t;
            var filter = from.GetComponent<MeshFilter>(); var look = from.GetComponent<MeshRenderer>();
            if (filter != null && look != null && filter.sharedMesh != null)
            {
                g.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                Style(look, g.AddComponent<MeshRenderer>(), renderers);
            }
            for (int i = 0; i < from.childCount; i++) CopyBranch(from.GetChild(i), t, map, renderers);
            g.SetActive(from.gameObject.activeSelf);
            return t;
        }

        private static void Style(Renderer from, Renderer to, Dictionary<Renderer, Renderer> renderers)
        {
            to.sharedMaterials = from.sharedMaterials;
            to.shadowCastingMode = from.shadowCastingMode; to.receiveShadows = from.receiveShadows;
            // Live units are hidden while a replay runs, so a copy of one must not copy "hidden" (see Stage).
            to.enabled = from.enabled || Stage.WasVisible(from);
            renderers[from] = to;
        }
    }

    internal static class U
    {
        public static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Quaternion Q(Quat q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        /// <summary>A long lens brings things closer: 0.1 means that they look as if they were at a tenth of their distance.</summary>
        public static float Closer = 1f;
        /// <summary>Where the camera looks, and the cosine of how far to the side the picture reaches.</summary>
        public static Vector3 Sight = Vector3.forward; public static float Edge = -1f;
        /// <summary>
        /// How far away something looks, squared. A long lens only brings closer what is in the picture. When it counted for everything, a
        /// TV camera zoomed in on one aircraft had to work out every fire and explosion of a whole battle, most of them behind it.
        /// </summary>
        public static float Looks(Vector3 way)
        {
            float far = way.sqrMagnitude; if (Closer >= 1f || far < 1f) return far;
            return Vector3.Dot(way, Sight) > Edge * Mathf.Sqrt(far) ? far * Closer * Closer : far;
        }
        private static Shader flat;
        /// <summary>Always included in Unity games, needs no lighting and supports see-through colours.</summary>
        public static Shader FlatShader => flat != null ? flat : flat = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("UI/Default");
    }

    internal static class Palette
    {
        private static readonly List<string> sides = new List<string>();
        private static readonly Color[] colors = { new Color(0.35f, 0.7f, 1f), new Color(1f, 0.4f, 0.35f), new Color(0.5f, 0.9f, 0.5f), new Color(1f, 0.8f, 0.3f) };
        /// <summary>The recording player's own side is always blue.</summary>
        public static void Reset(string home) { sides.Clear(); if (!string.IsNullOrEmpty(home)) sides.Add(home); }
        public static Color Of(string side)
        {
            if (string.IsNullOrEmpty(side)) return new Color(0.8f, 0.8f, 0.8f);
            int i = sides.IndexOf(side);
            if (i < 0) { i = sides.Count; sides.Add(side); }
            return colors[i % colors.Length];
        }
    }
}
