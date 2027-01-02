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
        private static Smog smog; private static bool smogFailed;
        /// <summary>Whether smoke is drawn anew, which also takes care of the air that aircraft stir up.</summary>
        public static bool Smokes => On && smog != null && !smogFailed;
        /// <summary>For the test: the folder where the mist is written down.</summary>
        public static string Dumps; public static bool Blank; private static int dumped;
        public static bool Hides(Veil v) => On && (v == Veil.Wing && Settings.RenderVapor.Value || v == Veil.Cone && Settings.RenderCone.Value);

        private static Haar card; private static bool noCard; private static int byCard, byHand; private static double cardTook, handTook;
        /// <summary>What paints the mist on the graphics card, made when it is first needed. Nothing when the processor has to do it.</summary>
        private static Haar Card { get { if (noCard || !Settings.RenderCard.Value) return null; if (card == null) { card = Referee.Of("vapor", Haar.Fault) ? Haar.Create() : null; noCard = card == null; } return card; } }

        private sealed class Cloud
        {
            public readonly Vapor Air = new Vapor(); public readonly Mist Mist = new Mist(); public readonly Mesh Body, Tail; public readonly GameObject BodyShell, TailShell; public readonly Vector3[] TailPoints; public readonly Color[] TailColors; public Track Of; public bool Seen; public readonly List<Renderer> Parts = new List<Renderer>(); public float Made = float.NaN; public int Used;
            private readonly Material skin; private Texture2D cuts; private RenderTexture cast; private ushort[] paint; private float[] solid; private readonly Vector3[] corners = new Vector3[8]; private Vector3 seen;
            /// <summary>Whether the camera sees the mist from another side than when it was painted.</summary>
            public bool Turned(Vector3 eye) => Vector3.Angle(eye, seen) > 0.35f || Mathf.Abs(eye.magnitude / Mathf.Max(0.1f, seen.magnitude) - 1f) > 0.02f;

            public Cloud(Material look)
            {
                TailPoints = new Vector3[Air.Points.Length]; TailColors = new Color[TailPoints.Length]; skin = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3010 };
                Body = Skin("Debrief vapor", new Vector3[0], new List<int>(), skin, out BodyShell); Tail = Skin("Debrief wing tip vapor", TailPoints, Air.Faces, look, out TailShell);
            }
            private static Mesh Skin(string name, Vector3[] points, List<int> faces, Material look, out GameObject shell)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); mesh.vertices = points; mesh.SetTriangles(faces, 0, false); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 80f);
                shell = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave }; shell.AddComponent<MeshFilter>().sharedMesh = mesh; var r = shell.AddComponent<MeshRenderer>(); r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; return mesh;
            }

            public object[] world2;
            /// <summary>For the test: everything the mist is painted from, so that a picture can be made again outside the game.</summary>
            private void Dump(Vector3 eye, Vector3 r, Vector3 u, Vector3 f, Mist.Window w, Mist.Glow g, int tile, float[] solid)
            {
                using (var to = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(Dumps, "mist " + (dumped++ % 40).ToString("000") + ".bin"))))
                {
                    void V(Vec3 v) { to.Write(v.X); to.Write(v.Y); to.Write(v.Z); } void A(float[] a) { to.Write(a?.Length ?? 0); if (a != null) foreach (float x in a) to.Write(x); }
                    var o = (Outline)world2[0]; var d = (Damp)world2[1]; var s = (Slipstream)world2[4]; to.Write((float)world2[2]); to.Write((int)world2[3]); A(o.X); A(o.Front); A(o.Rear); A(o.Y); A(o.Under); to.Write(o.Length); to.Write(o.Nose); to.Write(o.Tail);
                    foreach (float x in new[] { d.Sheet, d.Rope, d.Tip, d.Cone, d.Swift, d.Lift }) to.Write(x); V(s.Ahead); V(s.Side); V(s.Over); V(s.Up); to.Write(s.Way); to.Write(s.Height); to.Write(s.Rough); to.Write(s.Flow);
                    V(U.V(eye)); V(U.V(r)); V(U.V(u)); V(U.V(f)); foreach (float x in new[] { w.L, w.R, w.B, w.T, w.Near, w.Far }) to.Write(x); V(g.ToSun); V(g.Up); V(g.Sun); V(g.High); V(g.Low); to.Write(tile); A(solid);
                }
            }

            /// <summary>Lets the graphics card paint the mist.</summary>
            /// <returns>False when it cannot. Then the processor has to.</returns>
            private bool Cast(Vector3 eye, Vector3 r, Vector3 u, Vector3 f, Mist.Window w, Mist.Glow glow, int tile, Camera camera, List<Renderer> parts)
            {
                // What the test writes down are the distances as the processor has them.
                var by = Dumps != null ? null : Card; if (by == null) return false;
                try
                {
                    if (cast == null || cast.height != tile) { Drop(); cast = Haar.Picture(tile); }
                    bool known = Depth.Of(by, camera, w, tile, parts); by.Paint(Mist, U.V(eye), U.V(r), U.V(u), U.V(f), w, glow, tile, known, cast); skin.mainTexture = cast; return true;
                }
                catch (Exception e) { noCard = true; card = null; by.Dispose(); Plugin.Log.LogWarning("The graphics card cannot paint the vapor, so the processor does: " + e.Message); return false; }
            }
            private void Drop() { if (cast == null) return; cast.Release(); UnityEngine.Object.Destroy(cast); cast = null; }

            /// <summary>The same by the processor.</summary>
            private void Draw(Vector3 eye, Vector3 r, Vector3 u, Vector3 f, Mist.Window w, Mist.Glow glow, int tile, Camera camera, List<Renderer> parts)
            {
                if (cuts == null || cuts.height != tile)
                {
                    if (cuts != null) UnityEngine.Object.Destroy(cuts); cuts = new Texture2D(tile * 2, tile, TextureFormat.RGBAHalf, false, true) { name = "Debrief vapor", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; paint = new ushort[tile * 2 * tile * 4];
                }
                solid = Depth.Of(camera, w, tile, parts, solid); if (Dumps != null && world2 != null) try { Dump(eye, r, u, f, w, glow, tile, solid); } catch (Exception e) { Dumps = null; Plugin.Log.LogWarning("Dump: " + e.Message); } Mist.Shade(glow.ToSun, glow.Up); Mist.March(U.V(eye), U.V(r), U.V(u), U.V(f), w, glow, tile, solid, paint); cuts.SetPixelData(paint, 0); cuts.Apply(false, false); skin.mainTexture = cuts;
            }

            /// <summary>Paints the mist behind the aircraft and the mist in front of it as the camera sees them, and puts the two up behind and in front of it.</summary>
            /// <param name="tall">How many points of the video the aircraft with its mist is high, about.</param>
            /// <param name="world">The aircraft in the world, and the camera there.</param>
            public bool Cut(Vector3 eye, Quaternion view, Mist.Glow glow, float tall, Camera camera, List<Renderer> parts)
            {
                seen = eye; float high = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad); Vector3 r = view * Vector3.right, u = view * Vector3.up, f = view * Vector3.forward; if (!Mist.Frame(U.V(eye), U.V(r), U.V(u), U.V(f), high * camera.aspect, high, out var w)) return false;
                int tile = tall > 900f ? 768 : tall > 420f ? 512 : tall > 200f ? 320 : tall > 90f ? 192 : 96;
                long since = System.Diagnostics.Stopwatch.GetTimestamp(); bool onCard = Cast(eye, r, u, f, w, glow, tile, camera, parts); if (!onCard) Draw(eye, r, u, f, w, glow, tile, camera, parts);
                double took = (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; if (onCard) { byCard++; cardTook += took; } else { byHand++; handTook += took; }
                for (int i = 0; i < 8; i++) { float d = i < 4 ? w.Far : w.Near; corners[i] = eye + d * (f + r * ((i & 1) == 0 ? w.L : w.R) + u * ((i & 2) == 0 ? w.B : w.T)); }
                bool first = Body.vertexCount == 0; Body.vertices = corners; if (first)
                {
                    var places = new Vector2[8]; var white = new Color[8]; for (int i = 0; i < 8; i++) { places[i] = new Vector2(((i & 1) + (i >> 2)) * 0.5f, (i >> 1) & 1); white[i] = Color.white; }
                    Body.uv = places; Body.colors = white; Body.SetTriangles(new List<int> { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 }, 0, false);
                }
                Body.bounds = new Bounds(Vector3.zero, Vector3.one * 160f); return true;
            }
            public void Hide() { if (BodyShell.activeSelf) BodyShell.SetActive(false); if (TailShell.activeSelf) TailShell.SetActive(false); }
            public void Destroy() { UnityEngine.Object.Destroy(Body); UnityEngine.Object.Destroy(Tail); UnityEngine.Object.Destroy(BodyShell); UnityEngine.Object.Destroy(TailShell); UnityEngine.Object.Destroy(skin); if (cuts != null) UnityEngine.Object.Destroy(cuts); Drop(); }
        }

        private static readonly List<Cloud> clouds = new List<Cloud>(); private static readonly Dictionary<string, Outline> outlines = new Dictionary<string, Outline>(); private static Material look; private static Puppets puppets; private static int number; private static bool failed;
        /// <summary>The most aircraft with vapor in one picture. The nearest come first.</summary>
        private const int Most = 6;
        /// <summary>What was shown in the last picture, for the log and the test.</summary>
        public static string Shown { get; private set; } = "";
        public static float Strongest { get; private set; }
        /// <summary>For the test: the densest air so far, in words.</summary>
        public static string Told = "", Smoked = ""; public static int Puffs, Torn, Flames;

        public static void Begin(Recording rec, Puppets of, float from, float to)
        {
            End(); Smoked = ""; Puffs = Torn = Flames = 0; On = true; failed = false; puppets = of; number = 0; Strongest = 0f; Shown = "";
            if (Settings.RenderStir.Value) try { Stirs = new Stir(rec, from - 45f, to + 1f, k => outlines.TryGetValue(Key(k, null), out var o) && o != null ? o.X[o.X.Length - 1] : k.Size > 6f && k.Size < 80f ? k.Size * 0.40f : 6f); Plugin.Log.LogInfo("Stirred smoke: " + Stirs.Count + " stretches of flight."); } catch (Exception e) { Stirs = null; Plugin.Log.LogWarning("Smoke is not stirred in this video: " + e); }
            smogFailed = false; if (Settings.RenderSmoke.Value || Settings.RenderFlames.Value) try { smog = new Smog(); } catch (Exception e) { smog = null; Plugin.Log.LogError("The smoke of videos is off: " + e); }
        }

        public static void End()
        {
            if (smog != null) { if (smog.Times > 0) Plugin.Log.LogInfo("Smoke of this video: " + Smoked + ", " + (smog.Took / smog.Times).ToString("0") + " ms each time, of which reading " + (smog.Reading / smog.Times).ToString("0") + ", wakes " + (smog.Winding / smog.Times).ToString("0") + ", shadows " + (smog.Shading / smog.Times).ToString("0") + ", painting " + (smog.Painting / smog.Times).ToString("0") + ", laying " + (smog.Laying / smog.Times).ToString("0") + "."); Plugin.Log.LogInfo("Smoke in each frame: " + (smog.Total / Math.Max(1, smog.Passes)).ToString("0.0") + " ms, " + smog.Passes + " frames, worked out " + smog.Times + " times."); Told += (Told == "" ? "" : "; ") + "smoke " + (smog.Total / Math.Max(1, smog.Passes)).ToString("0.0") + " ms in each frame, worked out " + smog.Times + " times in " + smog.Passes + " frames"; smog.Destroy(); smog = null; }
            if (byCard + byHand > 0) { string said = "vapor painted " + byCard + " times by the graphics card, for which the game waited " + (cardTook / Math.Max(1, byCard)).ToString("0.0") + " ms each time, and " + byHand + " times by the processor, " + (handTook / Math.Max(1, byHand)).ToString("0.0") + " ms each time"; Plugin.Log.LogInfo("Vapor of this video: " + said + "."); Told += (Told == "" ? "" : "; ") + said; }
            On = false; Stirs = null; foreach (var c in clouds) c.Destroy(); clouds.Clear(); card?.Dispose(); card = null; noCard = false; byCard = byHand = 0; cardTook = handTook = 0; if (look != null) UnityEngine.Object.Destroy(look); look = null; Depth.Destroy(); Cover.Destroy(); puppets = null; outlines.Clear(); tries.Clear();
        }

        private static string Key(Track k, Rig rig) => k.ModelKey + "/" + (rig != null ? Mathf.RoundToInt(rig.SweepAt * 8f) : 0);

        public static void Show(Recording rec, float t, Vector3 origin, Camera camera)
        {
            if (camera != null && Smokes) try { smog.Show(Stirs, t, origin, camera); Smoked = smog.MostPuffs + " puffs of " + smog.MostSystems + " sources, " + smog.MostTorn + " torn by aircraft, " + smog.MostFlames + " flames"; Puffs = smog.MostPuffs; Torn = smog.MostTorn; Flames = smog.MostFlames; } catch (Exception e) { smogFailed = true; smog.Destroy(); smog = null; Plugin.Log.LogError("The smoke of videos is off: " + e); }
            Bench.Was(Bench.Stage.Smoke); if (failed || camera == null) return; number++;
            try
            {
                if (!Settings.RenderVapor.Value && !Settings.RenderCone.Value) return; var eye = camera.transform.position; var near = new List<(float Far, Track Who, Damp Air, Rig Rig, GameObject Body)>();
                foreach (var k in rec.Tracks)
                {
                    if (k.Kind != UnitKind.Aircraft || !k.ExistsAt(t) || t >= k.DestroyedAt) continue; float far = U.Looks(U.V(k.At(t).Pos) + origin - eye); if (far > 2.5e7f) continue; var rig = puppets.RigOf(k); if (rig == null || !rig.HasVapor) continue; var d = At(k, t); if (d.Sheet < 0.01f && d.Rope < 0.01f && d.Tip < 0.01f && d.Cone < 0.01f && !Lingers(k, t)) continue;
                    var body = puppets.BodyOf(k); if (body != null && body.activeInHierarchy) near.Add((far, k, d, rig, body));
                }
                near.Sort((a, b) => a.Far.CompareTo(b.Far)); if (near.Count > Most) near.RemoveRange(Most, near.Count - Most); Shown = ""; float most = Strongest;
                foreach (var (_, k, d, rig, body) in near)
                {
                    var c = clouds.Find(x => x.Of == k) ?? clouds.Find(x => x.Used < number - 1 && near.FindIndex(q => q.Who == x.Of) < 0); if (c == null) { if (look == null) look = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3010 }; clouds.Add(c = new Cloud(look)); } if (c.Of != k) { c.Of = k; c.Made = float.NaN; } c.Used = number; Put(c, k, d, rig, body, t, origin, camera); Strongest = Mathf.Max(Strongest, Mathf.Max(d.Sheet, d.Cone)); Shown += k.Label + ": sheets " + d.Sheet.ToString("0.00") + ", ropes " + d.Rope.ToString("0.00") + ", tips " + d.Tip.ToString("0.00") + ", cone " + d.Cone.ToString("0.00") + ". ";
                }
                if (Strongest > most) Told = "at " + t.ToString("0.00") + " s " + Shown; foreach (var c in clouds) if (c.Used != number) c.Hide();
            }
            catch (Exception e) { failed = true; foreach (var c in clouds) c.Hide(); Plugin.Log.LogError("The vapor of videos is off: " + e); }
            Bench.Was(Bench.Stage.Vapor);
        }

        /// <summary>
        /// Between passes that are drawn in the same frame: what sits on an aircraft goes along with it. Its picture stays. The lines behind the wing tips hang
        /// in the air, so they stay as well.
        /// </summary>
        public static void Ride(float t, Vector3 origin, Vector3 eye)
        {
            if (!On) return; if (!failed) foreach (var c in clouds) if (c.Used == number && c.Of.ExistsAt(t)) { var p = c.Of.At(t); c.BodyShell.transform.SetPositionAndRotation(U.V(p.Pos) + origin, U.Q(p.Rot)); }
            if (Smokes) smog.Ride(origin, eye);
        }

        /// <summary>Whether a line behind the wing tips still hangs in the air, though none is made any more.</summary>
        private static bool Lingers(Track k, float t) { for (float ago = 0.2f; ago < Vapor.Hangs && t - ago > k.Start; ago += 0.2f) if (At(k, t - ago).Tip > 0.03f) return true; return false; }

        /// <summary>How damp the air around an aircraft is now. Vapor needs a moment to come and to go.</summary>
        public static Damp At(Track k, float t)
        {
            var sum = new Damp(); const int n = 5; for (int i = 0; i < n; i++)
            {
                float then = Mathf.Max(k.Start, t - 0.035f * i); var p = k.At(then); float fast = p.Vel.Length; if (fast < 20f) continue; var into = Quaternion.Inverse(U.Q(p.Rot)) * U.V(p.Vel); float angle = Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg; if (Mathf.Abs(angle) > 90f) continue;
                var d = Damp.Of(k.LoadFactor(then), angle, fast / Mathf.Max(290f, 340f - p.Pos.Y * 0.004f), p.Pos.Y); sum.Sheet += d.Sheet / n; sum.Rope += d.Rope / n; sum.Tip += d.Tip / n; sum.Cone += d.Cone / n; sum.Swift += d.Swift / n; sum.Lift += d.Lift / n;
            }
            if (!Settings.RenderVapor.Value) sum.Sheet = sum.Rope = sum.Tip = 0f; if (!Settings.RenderCone.Value) sum.Cone = 0f; return sum;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Track, Course> courses = new System.Runtime.CompilerServices.ConditionalWeakTable<Track, Course>();
        private static Course CourseOf(Track k) => courses.GetValue(k, x => new Course(x));

        /// <summary>All of the aircraft that can hide something.</summary>
        private static List<Renderer> Solids(Cloud c, GameObject body)
        {
            // Of the coarser versions for a distance only the finest one counts, or they would all be drawn into each other.
            c.Parts.Clear(); var coarse = new HashSet<Renderer>(); foreach (var g in body.GetComponentsInChildren<LODGroup>(false)) { var all = g.GetLODs(); for (int i = 1; i < all.Length; i++) foreach (var r in all[i].renderers) if (r != null) coarse.Add(r); if (all.Length > 0) foreach (var r in all[0].renderers) coarse.Remove(r); }
            foreach (var r in body.GetComponentsInChildren<Renderer>(false)) { if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || r.forceRenderingOff || coarse.Contains(r) || r.bounds.extents.magnitude > 60f) continue; var m = r.sharedMaterial; if (m == null || m.renderQueue > 2500) continue; c.Parts.Add(r); }
            return c.Parts;
        }

        private static void Put(Cloud c, Track k, Damp d, Rig rig, GameObject body, float t, Vector3 origin, Camera camera)
        {
            var o = OutlineOf(k, rig, body); var p = k.At(t); var turn = U.Q(p.Rot); var at = U.V(p.Pos);
            var skylight = Skylight.Now(); var light = skylight.ToSun; Cover.Look(t); var shine = skylight.Sun * Cover.Of(at + origin); var sky = skylight.Sky;
            // Shape and light of what sits on the aircraft change slowly. Once for every picture is enough, and it moves with the aircraft in between.
            var eye = camera.transform.position - origin;
            var back = Quaternion.Inverse(turn); var from = back * (eye - at); if (float.IsNaN(c.Made) || t < c.Made || t - c.Made > 0.012f || c.Turned(from))
            {
                c.Made = t; c.Mist.Make(o, d, t, k.Index, CourseOf(k).At(t)); if (Dumps != null) c.world2 = new object[] { o, d, t, k.Index, CourseOf(k).At(t) }; c.Seen = false;
                if (c.Mist.Any)
                {
                    var high = skylight.High; var low = skylight.Low; Vec3 V(Color q) => new Vec3(q.r, q.g, q.b); float room = Mathf.Max(o.Length, 2f * o.X[o.X.Length - 1]);
                    int lines = camera.targetTexture != null ? camera.targetTexture.height : camera.pixelHeight; c.Seen = c.Cut(from, back * camera.transform.rotation, new Mist.Glow { ToSun = U.V(back * light), Up = U.V(back * Vector3.up), Sun = V(shine), High = V(high), Low = V(low) }, room / Mathf.Max(2f, from.magnitude) * lines / (2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad)), camera, Solids(c, body));
                }
            }
            c.BodyShell.transform.SetPositionAndRotation(at + origin, turn); bool there = c.Mist.Any && c.Seen && !Blank; if (c.BodyShell.activeSelf != there) c.BodyShell.SetActive(there);
            int last = o.X.Length - 1; var edge = new Vector3(o.X[last], o.Y[last], Mathf.Lerp(o.Rear[last], o.Front[last], 0.35f));
            c.Air.Trail(ago => t - ago < k.Start ? 0f : ago <= 0f ? d.Tip : At(k, t - ago).Tip, t, k.Index, U.V(eye - at), (side, ago) => { var q = k.At(Mathf.Max(k.Start, t - ago)); return U.V(U.V(q.Pos) + U.Q(q.Rot) * new Vector3(side * edge.x, edge.y, edge.z) - at); });
            Light(c.Air, c.TailPoints, c.TailColors, light, shine, sky); c.Tail.vertices = c.TailPoints; c.Tail.colors = c.TailColors; c.Tail.bounds = new Bounds(Vector3.zero, Vector3.one * 1200f); c.TailShell.transform.SetPositionAndRotation(at + origin, Quaternion.identity); if (!c.TailShell.activeSelf) c.TailShell.SetActive(true);
        }

        /// <summary>Droplets pass much light on, so the side away from the sun is not dark, only greyer and closer to the color of the sky.</summary>
        private static void Light(Vapor air, Vector3[] points, Color[] colors, Vector3 s, Color shine, Color[] sky)
        {
            System.Threading.Tasks.Parallel.For(0, (points.Length + 4095) / 4096, part =>
            {
                for (int i = part * 4096, end = Math.Min(points.Length, i + 4096); i < end; i++)
                {
                    var p = air.Points[i]; points[i] = new Vector3(p.X, p.Y, p.Z); float solid = air.Solid[i]; if (solid < 0.002f) { colors[i] = default; continue; }
                    var n = air.Normals[i]; float sunny = 0.12f + 0.80f * Mathf.Max(0f, 0.30f + 0.70f * (n.X * s.x + n.Y * s.y + n.Z * s.z)); float wx = n.X, wy = n.Y, wz = n.Z;
                    Color a = wx > 0 ? sky[0] : sky[1], b = wy > 0 ? sky[2] : sky[3], c = wz > 0 ? sky[4] : sky[5]; float xx = wx * wx, yy = wy * wy, zz = wz * wz, all = Mathf.Max(0.01f, xx + yy + zz); xx /= all; yy /= all; zz /= all;
                    colors[i] = new Color(0.92f * (shine.r * sunny + a.r * xx + b.r * yy + c.r * zz), 0.92f * (shine.g * sunny + a.g * xx + b.g * yy + c.g * zz), 0.92f * (shine.b * sunny + a.b * xx + b.b * yy + c.b * zz), solid);
                }
            });
        }

        private static readonly Dictionary<string, int> tries = new Dictionary<string, int>(); private static string why = "";
        private static Outline OutlineOf(Track k, Rig rig, GameObject body)
        {
            string key = Key(k, rig); if (outlines.TryGetValue(key, out var o)) return o;
            try { o = Look(body, rig); } catch (Exception e) { Plugin.Log.LogWarning("The wings of " + k.ModelKey + " could not be measured: " + e.Message); }
            if (o == null)
            {
                // Far away some aircraft are not drawn as a whole. Their wings are measured again a little later.
                float size = k.Size > 6f && k.Size < 60f ? k.Size : 16f; tries.TryGetValue(key, out int n); tries[key] = ++n; if (n < 40) return Outline.Usual(size);
                o = Outline.Usual(size); Plugin.Log.LogInfo("Vapor on " + k.ModelKey + " uses the usual wing, " + size.ToString("0") + " m long. Its own one could not be made out: " + why + ".");
            } else Plugin.Log.LogInfo("Wings of " + key + ": length " + o.Length.ToString("0.0") + " m, half span " + o.X[o.X.Length - 1].ToString("0.0") + " m, root " + o.X[0].ToString("0.0") + " m from " + o.Front[0].ToString("0.0") + " to " + o.Rear[0].ToString("0.0") + ", tip from " + o.Front[o.X.Length - 1].ToString("0.0") + " to " + o.Rear[o.X.Length - 1].ToString("0.0") + ".");
            return outlines[key] = o;
        }

        /// <summary>The game does not hand out the shapes of its models. So the graphics card draws the shadow of the aircraft, from above and from the front.</summary>
        private static Outline Look(GameObject body, Rig rig)
        {
            const int n = 256; var parts = new List<Renderer>(); float far = 1f; var t = body.transform; var home = Matrix4x4.TRS(t.position, t.rotation, Vector3.one).inverse;
            foreach (var r in body.GetComponentsInChildren<Renderer>(false)) { if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled || rig.IsStore(r) || rig.IsFlame(r)) continue; var made = r.sharedMaterial; if (made != null && made.renderQueue > 2900 && home.MultiplyPoint3x4(r.bounds.center).z < 0f) continue; var b = r.bounds; if (b.extents.magnitude > 60f) continue; var m = home.MultiplyPoint3x4(b.center); parts.Add(r); far = Mathf.Max(far, Mathf.Max(Mathf.Abs(m.x), Mathf.Max(Mathf.Abs(m.y), Mathf.Abs(m.z))) + b.extents.magnitude * 0.6f); }
            why = parts.Count + " parts"; if (parts.Count == 0) return null; far = Mathf.Min(far, 45f) * 1.08f; float cell = 2f * far / n;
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
    }
}
