using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// What a missile sees while the camera rides in its nose. Each kind of guidance has a picture of its own: a television camera with a gate
    /// around its target, a heat seeker that only cares for what is hot, a radar that sees echoes and no land, a receiver that hears the radars
    /// of others, and a computer that only knows a place on the map. What the real seeker had in sight is not in the recording, so this is worked
    /// out from where everything was.
    /// </summary>
    internal sealed partial class Theater
    {
        private enum Guide { None, Television, Cruise, Heat, Radar, Beam, Listener, Map }
        private static readonly (string Script, Guide Kind)[] guides =
        {
            ("ARHSeeker", Guide.Radar), ("SARHSeeker", Guide.Beam), ("ARMSeeker", Guide.Listener), ("IRSeeker", Guide.Heat), ("OpticalSeekerCruiseMissile", Guide.Cruise), ("OpticalSeeker", Guide.Television), ("LaserSeeker", Guide.Television),
            ("OpticalSeekerBomb", Guide.Television), ("OpticalSeekerHighDrag", Guide.Television), ("OpticalSeekerShell", Guide.Television), ("InertialSeekerShell", Guide.Map)
        };
        private readonly Dictionary<string, Guide> guideOf = new Dictionary<string, Guide>(); private readonly Dictionary<string, bool> sends = new Dictionary<string, bool>();
        private Texture2D spot;

        private GameObject ModelOf(Track k) => puppets != null && puppets.Models.TryGetValue(k.ModelKey, out var m) ? m : null;

        private Guide GuideOf(Track k)
        {
            if (guideOf.TryGetValue(k.ModelKey, out var g)) return g; g = Guide.Map;
            if (ModelOf(k) is GameObject m && m != null) foreach (var (script, kind) in guides) if (GameBridge.Find(m, script).Any()) { g = kind; break; }
            return guideOf[k.ModelKey] = g;
        }

        /// <summary>Whether a unit has a radar that others can hear.</summary>
        private bool Sends(Track k)
        {
            if (!sends.TryGetValue(k.ModelKey, out bool has)) sends[k.ModelKey] = has = ModelOf(k) is GameObject m && m != null && GameBridge.Find(m, "Radar").Any();
            return has;
        }

        /// <summary>What kind of picture the camera makes that is looked through now.</summary>
        private Picture Through
        {
            get
            {
                if (!GunCamera || Lost(out _)) return GunCamera ? Picture.Film : Picture.Eye; if (rig.Subject.Kind != UnitKind.Missile) return Picture.Film;
                switch (GuideOf(rig.Subject)) { case Guide.Television: case Guide.Cruise: return Picture.Television; case Guide.Heat: return Picture.Heat; case Guide.Radar: case Guide.Beam: case Guide.Listener: return Picture.Dark; default: return Picture.Film; }
            }
        }

        private static readonly Color Pale = new Color(0.93f, 0.95f, 0.93f, 0.95f), Phosphor = new Color(0.42f, 1f, 0.55f, 0.95f), Amber = new Color(1f, 0.74f, 0.3f, 0.95f);

        /// <summary>How big something looks from here, in dots.</summary>
        private float Wide(float metres, float far) => metres / Mathf.Max(1f, far) * viewH * 0.5f / Mathf.Tan(rig.Lens * 0.5f * Mathf.Deg2Rad);

        /// <summary>The same scatter for the same moment of the film.</summary>
        private static float Scatter(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f) * 43758.5453f, 1f);

        private void Glow(Vector2 at, float r, Color c)
        {
            if (spot == null)
            {
                spot = new Texture2D(64, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; var all = new Color[64 * 64];
                for (int i = 0; i < all.Length; i++) { float x = (i % 64 - 31.5f) / 31.5f, y = (i / 64 - 31.5f) / 31.5f, a = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)); all[i] = new Color(1, 1, 1, Mathf.Min(1f, a * a * 2.4f)); }
                spot.SetPixels(all); spot.Apply();
            }
            var was = GUI.color; GUI.color = Skin.True(c); GUI.DrawTexture(new Rect(at.x - r, at.y - r, r * 2, r * 2), spot); GUI.color = was;
        }

        /// <summary>Four corners around something, as an operator's screen draws them.</summary>
        private void Gate(Vector2 at, float r, float thick = 2.4f)
        {
            float arm = Mathf.Max(7f, r * 0.38f);
            foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) { var c = at + new Vector2(x * r, y * r); Stroked(c, c - new Vector2(x * arm, 0), thick); Stroked(c, c - new Vector2(0, y * arm), thick); }
        }

        private void Guidance(Track k, Core.Pose p, float speed, float up)
        {
            var kind = GuideOf(k); var rot = U.Q(p.Rot); bool ahead = Seen(rot * Vector3.forward, out var nose); if (!ahead) nose = new Vector2(W / 2, viewH / 2);
            var foe = k.Target >= 0 && k.Target < rec.Tracks.Count ? rec.Tracks[k.Target] : null; if (foe != null && !foe.ExistsAt(time)) foe = null;
            float far = 0f, off = 180f, closing = 0f; Vector2 at = default; bool shown = false;
            if (foe != null)
            {
                var q = foe.At(time); var way = q.Pos - p.Pos; far = way.Length; off = Vector3.Angle(rot * Vector3.forward, U.V(way)); closing = -Vec3.Dot(q.Vel - p.Vel, way.Normalized);
                shown = Seen(U.V(q.Pos) - rig.Position, out at) && at.x > 30 && at.x < W - 30 && at.y > 30 && at.y < viewH - 30;
            }
            float reach = kind == Guide.Television ? 9000f : kind == Guide.Cruise ? 2500f : kind == Guide.Heat ? 14000f : kind == Guide.Radar ? 12000f : float.PositiveInfinity, cone = kind == Guide.Listener ? 60f : 45f;
            bool guided = foe != null && off < cone, lit = Mathf.Repeat(time, 0.5f) < 0.32f, holds = guided && far < reach && kind != Guide.Map;
            if (kind == Guide.Beam) holds &= k.Owner >= 0 && k.Owner < rec.Tracks.Count && rec.Tracks[k.Owner].AliveAt(time);
            hudColor = kind == Guide.Television || kind == Guide.Cruise || kind == Guide.Heat ? Pale : kind == Guide.Listener ? Amber : kind == Guide.Map ? hudColor : Phosphor; string state, name;
            switch (kind)
            {
                case Guide.Television: name = "TV CAMERA"; state = holds ? "TRACK" : guided ? "SEARCH" : "NO TARGET"; Television(nose, at, shown && holds, foe, far, lit); break;
                case Guide.Cruise: name = holds ? "TV CAMERA" : "NAVIGATION"; state = holds ? "TERMINAL" : guided ? "EN ROUTE" : "NO TARGET"; Television(nose, at, shown && holds, foe, far, lit); if (!holds && shown) Waypoint(nose, at); break;
                case Guide.Heat: name = "INFRARED"; state = holds ? "LOCK" : guided ? "SEARCH" : "NO TARGET"; Heat(k, p, nose, at, shown && holds, foe, far, lit); break;
                case Guide.Radar: name = holds ? "RADAR ACTIVE" : "DATA LINK"; state = holds ? "LOCK" : guided ? "INERTIAL" : "NO TARGET"; Echoes(k, p, nose, holds, true, foe, lit); break;
                case Guide.Beam: name = "SEMI-ACTIVE RADAR"; state = holds ? "TRACK" : guided ? "BEAM LOST" : "NO TARGET"; Echoes(k, p, nose, holds, false, foe, lit); break;
                case Guide.Listener: name = "RADAR RECEIVER"; state = holds ? "HOMING" : "NO SIGNAL"; Emitters(k, p, nose, holds, foe); break;
                default: name = "NAVIGATION"; state = guided ? "STEERING" : "NO TARGET"; if (shown) Waypoint(nose, at); break;
            }
            // The numbers of its own computer: what it is and how it flies on the left, what it is after on the right.
            float apart = panels && !Film ? 380f : 530f, x0 = W / 2 - apart, x1 = W / 2 + apart, y = 96f;
            Say(x0, y, k.TypeLabel.ToUpperInvariant()); Say(x0, y + 26, name); if (state != "NO TARGET" && state != "BEAM LOST" && state != "NO SIGNAL" || lit) Say(x0, y + 52, state);
            y = viewH - 330; Say(x0, y, "SPD  " + Measure.Speed(speed).ToUpperInvariant()); Say(x0, y + 26, "MACH " + Mach2(p)); Say(x0, y + 52, "ALT  " + Shown(p.Pos.Y).ToString("#,0") + Tall); Say(x0, y + 78, "AGL  " + Shown(up).ToString("#,0") + Tall);
            Say(x1, 96, "REC " + Clock(time) + "." + (int)(time * 10f) % 10, 2); if (foe == null) return;
            Say(x1, y, "RNG " + Measure.Range(far).ToUpperInvariant(), 2); Say(x1, y + 26, "CLOSING " + Measure.Speed(closing).ToUpperInvariant(), 2); Say(x1, y + 52, closing > 5f && far / closing < 600f ? "IMPACT " + (far / closing).ToString("0.0") + " S" : "IMPACT --", 2); Say(x1, y + 78, "OFF " + off.ToString("0") + "\u00b0", 2);
            if (kind != Guide.Radar && kind != Guide.Beam || holds) Say(x1, 122, foe.TypeLabel.ToUpperInvariant(), 2);
        }

        private static string Tall => " " + Measure.HighName;

        /// <summary>A television camera: two long lines that cross at its target, and a gate that holds on to it.</summary>
        private void Television(Vector2 nose, Vector2 at, bool holds, Track foe, float far, bool lit)
        {
            var on = holds ? at : nose; float r = holds ? Mathf.Clamp(Wide(foe.Size, far) * 0.75f, 16f, viewH * 0.36f) : 60f, gap = r + 14f;
            Stroked(new Vector2(on.x, 60), new Vector2(on.x, on.y - gap), 1.6f, 0.75f); Stroked(new Vector2(on.x, on.y + gap), new Vector2(on.x, viewH - 60), 1.6f, 0.75f); Stroked(new Vector2(60, on.y), new Vector2(on.x - gap, on.y), 1.6f, 0.75f); Stroked(new Vector2(on.x + gap, on.y), new Vector2(W - 60, on.y), 1.6f, 0.75f);
            if (holds || lit) Gate(on, r);
            // Where the body points, while the camera in it looks at the target.
            if (holds) { Stroked(nose + new Vector2(-12, 0), nose + new Vector2(12, 0), 1.6f, 0.7f); Stroked(nose + new Vector2(0, -12), nose + new Vector2(0, 12), 1.6f, 0.7f); }
        }

        /// <summary>A heat seeker: engines and flares shine, and a small ring sits on the brightest of them that it still believes in.</summary>
        private void Heat(Track k, Core.Pose p, Vector2 nose, Vector2 at, bool holds, Track foe, float far, bool lit)
        {
            void Hot(Vec3 place, float size, float strength)
            {
                var way = U.V(place) - rig.Position; float d = way.magnitude; if (d < 8f || d > 20000f || !Seen(way, out var spotAt)) return;
                float r = Mathf.Clamp(Wide(size, d), 5f, viewH * 0.3f); float seen = Mathf.Clamp01(strength * Mathf.Lerp(1f, 0.35f, d / 14000f)); Glow(spotAt, r * 2.2f, new Color(1, 1, 1, seen * 0.45f)); Glow(spotAt, r, new Color(1, 1, 1, seen));
            }
            foreach (var u in rec.Tracks)
            {
                if (u == k || !u.ExistsAt(time) || !u.IsFlyer && u.Kind != UnitKind.Missile) continue; var q = u.At(time);
                // Hottest from behind, where one looks into the engines.
                var tail = q.Rot.Rotate(new Vec3(0, 0, -1)); float behind = 0.5f + 0.5f * Vec3.Dot(tail, (p.Pos - q.Pos).Normalized), power = u.IsFlyer && u.ControlsAt(time, out var c) ? c.Throttle : 0.8f;
                if (u.IsFlyer) Hot(q.Pos + tail * (u.Size * 0.35f), u.Size * 0.4f, time >= u.DestroyedAt ? 1f : (0.35f + 0.65f * behind) * (0.45f + 0.55f * power)); else if (time - u.Start < 6f) Hot(q.Pos + tail * u.Size, 3f, behind);
            }
            int flares = 0; foreach (var f in rec.Flares) if (time >= f.T && time < f.OutAt && Vec3.Distance(f.At(time).Pos, p.Pos) < 9000f && flares++ < 60) Hot(f.At(time).Pos, 5f, 1f);
            Ring(nose, viewH * 0.36f, 56); foreach (int a in new[] { 0, 90, 180, 270 }) { var d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)); Stroked(nose + d * viewH * 0.36f, nose + d * viewH * 0.33f); }
            if (holds) { Ring(at, 26f, 26); Ring(at, Mathf.Max(34f, Wide(foe.Size, far) * 0.7f), 34); Stroked(at + new Vector2(0, -26), at + new Vector2(0, -44)); Stroked(at + new Vector2(0, 26), at + new Vector2(0, 44)); Stroked(at + new Vector2(-26, 0), at + new Vector2(-44, 0)); Stroked(at + new Vector2(26, 0), at + new Vector2(44, 0)); }
            else
            {
                // Without a lock the ring wanders around over what it can see.
                var search = nose + new Vector2(Mathf.Sin(time * 2.1f), Mathf.Sin(time * 3.3f + 1f)) * viewH * 0.17f; Ring(search, 26f, 26);
            }
            if (flares > 0 && lit) Say(nose.x, nose.y - viewH * 0.36f - 18, "FLARES " + flares, 1);
        }

        /// <summary>A radar sees no land and no sky, only echoes: how far to the side, how high, and in the small screen how far away.</summary>
        private void Echoes(Track k, Core.Pose p, Vector2 nose, bool holds, bool own, Track foe, bool lit)
        {
            float half = viewH * 0.335f; var field = new Rect(nose.x - half, nose.y - half, half * 2, half * 2); Box(field, 1.6f);
            for (int i = 1; i < 6; i++) { float a = field.x + field.width * i / 6f, b = field.y + field.height * i / 6f; Stroked(new Vector2(a, field.y), new Vector2(a, field.yMax), 1f, i == 3 ? 0.4f : 0.16f); Stroked(new Vector2(field.x, b), new Vector2(field.xMax, b), 1f, i == 3 ? 0.4f : 0.16f); }
            // The beam goes over the field line by line while it searches, and stands on the target once it has one.
            if (!holds) { float over = Mathf.PingPong(time * 1.6f, 1f), down = Mathf.Repeat(Mathf.Floor(time * 1.6f) / 6f, 1f); float x = field.x + over * field.width, y = field.y + (down + 0.08f) * field.height; Stroked(new Vector2(x, y - 26), new Vector2(x, y + 26), 5f, 0.55f); Stroked(new Vector2(field.x, y), new Vector2(field.xMax, y), 1f, 0.3f); }
            // Specks that are nothing.
            int n = (int)(time * 12f); for (int i = 0; i < 34; i++) { var q = new Vector2(field.x + Scatter(n * 3 + i * 17) * field.width, field.y + Scatter(n * 5 + i * 29) * field.height); Stroked(q, q + new Vector2(3, 0), 2f, 0.12f + 0.25f * Scatter(i + n)); }
            const float deep = 20000f; var small = new Rect(field.xMax + 34, field.y + 44, 170, 230); Box(small, 1.4f); for (int i = 1; i < 4; i++) { float y = small.yMax - small.height * i / 4f; Stroked(new Vector2(small.x, y), new Vector2(small.xMax, y), 1f, 0.2f); } Say(small.center.x, small.y - 14, (deep / Measure.Long).ToString("0") + " " + Measure.LongName.ToUpperInvariant(), 1, 0.8f);
            foreach (var u in rec.Tracks)
            {
                if (u == k || !u.ExistsAt(time) || !u.IsFlyer && !(u == foe) && u.Kind != UnitKind.Ship) continue; var way = u.At(time).Pos - p.Pos; float d = way.Length; if (d < 5f || d > deep) continue;
                if (!Seen(U.V(way), out var at) || !field.Contains(at)) continue;
                float back = Mathf.Clamp01(1.25f - d / deep) * (u == foe ? 1f : 0.65f), flicker = 0.75f + 0.25f * Scatter(n + u.Index * 7), wide = Mathf.Clamp(Wide(u.Size, d) * 0.8f, 9f, 70f);
                // While it stands on one, the radar hardly sees the others.
                if (holds && u != foe) back *= 0.35f;
                for (int i = -2; i <= 2; i++) { float w = wide * (1f - 0.16f * Mathf.Abs(i)) * (0.8f + 0.4f * Scatter(n + i + u.Index)); Stroked(at + new Vector2(-w, i * 4f), at + new Vector2(w, i * 4f), 4f, back * flicker); }
                float side = Mathf.InverseLerp(field.x, field.xMax, at.x), high = small.yMax - d / deep * small.height; var there = new Vector2(small.x + side * small.width, high); Stroked(there + new Vector2(-7, 0), there + new Vector2(7, 0), 5f, back * flicker);
                if (u != foe) continue;
                if (holds) { Gate(at, wide + 18f); Stroked(new Vector2(at.x, field.y), new Vector2(at.x, at.y - wide - 18f), 1.4f, 0.5f); Stroked(new Vector2(at.x, at.y + wide + 18f), new Vector2(at.x, field.yMax), 1.4f, 0.5f); Box(new Rect(there.x - 11, there.y - 8, 22, 16), 1.6f); }
                if (holds) Expected(p, u, at, field);
                // On the way it only knows from whoever fired it where the target should be.
                else if (own && lit) { Stroked(at + new Vector2(0, -20), at + new Vector2(20, 0)); Stroked(at + new Vector2(20, 0), at + new Vector2(0, 20)); Stroked(at + new Vector2(0, 20), at + new Vector2(-20, 0)); Stroked(at + new Vector2(-20, 0), at + new Vector2(0, -20)); }
            }
        }

        /// <summary>
        /// Once the radar has the target, its computer works out where that will be: a dotted line along the way it is flying, turn included, with a
        /// mark for every second, and a cross in a diamond where both meet. That place is what the missile steers for.
        /// </summary>
        private void Expected(Core.Pose p, Track u, Vector2 echo, Rect field)
        {
            var q = u.At(time); var push = Push(u, time); float meets = Aim.Meets(p.Pos, p.Vel.Length, q.Pos, q.Vel, push); if (meets < 0.15f || q.Vel.Length < 3f) return;
            bool At(float s, out Vector2 at) => Seen(U.V(Aim.Ahead(q.Pos, q.Vel, push, s) - p.Pos), out at) && field.Contains(at);
            // The far half fades, because the further ahead, the less anyone can know.
            var last = echo; const int parts = 36; float ends = meets * 1.35f;
            for (int i = 1; i <= parts; i++) { float s = ends * i / parts; if (!At(s, out var next)) break; if (i % 3 != 0) Stroked(last, next, 2.4f, s <= meets ? 0.95f : 0.4f); last = next; }
            int step = meets > 24f ? 5 : meets > 8f ? 2 : 1; for (int s = step; s < meets; s += step) if (At(s, out var tick) && At(s + 0.05f, out var on) && (on - tick).sqrMagnitude > 1e-4f) { var d = (on - tick).normalized; var side = new Vector2(-d.y, d.x) * 6f; Stroked(tick - side, tick + side, 2f, 0.9f); }
            if (!At(meets, out var there)) return; const float r = 15f;
            Stroked(there + new Vector2(0, -r), there + new Vector2(r, 0), 2.6f); Stroked(there + new Vector2(r, 0), there + new Vector2(0, r), 2.6f); Stroked(there + new Vector2(0, r), there + new Vector2(-r, 0), 2.6f); Stroked(there + new Vector2(-r, 0), there + new Vector2(0, -r), 2.6f); Stroked(there + new Vector2(-6, 0), there + new Vector2(6, 0), 2f); Stroked(there + new Vector2(0, -6), there + new Vector2(0, 6), 2f);
            if ((there - echo).magnitude > 46f) Say(there.x + r + 10f, there.y, "INTERCEPT " + meets.ToString("0.0") + " S", 0, 0.9f);
        }

        /// <summary>It hears the radars of others and nothing else: from where, how strong, and which one it goes for.</summary>
        private void Emitters(Track k, Core.Pose p, Vector2 nose, bool holds, Track foe)
        {
            float r = viewH * 0.36f; Ring(nose, r, 56); Ring(nose, r * 0.66f, 44); Ring(nose, r * 0.33f, 32); Stroked(nose + new Vector2(-r, 0), nose + new Vector2(r, 0), 1f, 0.35f); Stroked(nose + new Vector2(0, -r), nose + new Vector2(0, r), 1f, 0.35f);
            int row = 0, n = (int)(time * 15f);
            foreach (var u in rec.Tracks.Where(u => u != k && u.AliveAt(time) && u.Kind != UnitKind.Missile && (u == foe || Against(u, k) && Sends(u))).OrderBy(u => u == foe ? 0f : Vec3.Distance(u.At(time).Pos, p.Pos)))
            {
                var way = u.At(time).Pos - p.Pos; float d = way.Length; if (d < 5f || d > 60000f || !Seen(U.V(way), out var at) || (at - nose).magnitude > r || row > 6) continue;
                // A radar that turns is heard each time it looks this way.
                float heard = Mathf.Clamp01(1.15f - d / 60000f), pulse = 1f - Mathf.Repeat(time * 1.25f + u.Index * 0.37f, 1f); bool goal = u == foe;
                Ring(at, 8f + (1f - pulse) * 46f * heard, 24); for (int i = 0; i < 6; i++) { float a = i * 1.047f + 0.5f, l = 10f + 22f * heard * pulse * Scatter(n + i + u.Index); var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); Stroked(at + v * 7f, at + v * l, 2.4f, 0.5f + 0.5f * pulse); }
                if (goal && holds) { Gate(at, 34f); Stroked(nose, at + (nose - at).normalized * 40f, 1.4f, 0.55f); }
                // The strength of each as a bar, like the list of a warning receiver.
                float x = nose.x + r + 34, y = nose.y - 60 + row++ * 34; Say(x, y, (goal ? "> " : "  ") + u.TypeLabel.ToUpperInvariant(), 0, goal ? 1f : 0.7f); Stroked(new Vector2(x + 18, y + 15), new Vector2(x + 18 + 130f * heard * (0.75f + 0.25f * pulse), y + 15), 4f, goal ? 1f : 0.6f);
            }
        }

        /// <summary>It sees nothing and steers to a place on the map.</summary>
        private void Waypoint(Vector2 nose, Vector2 at)
        {
            Stroked(at + new Vector2(0, -18), at + new Vector2(18, 0)); Stroked(at + new Vector2(18, 0), at + new Vector2(0, 18)); Stroked(at + new Vector2(0, 18), at + new Vector2(-18, 0)); Stroked(at + new Vector2(-18, 0), at + new Vector2(0, -18));
            var way = at - nose; float far = way.magnitude; if (far < 50f) return; var d = way / far; for (float s = 26f; s < far - 24f; s += 22f) Stroked(nose + d * s, nose + d * Mathf.Min(s + 11f, far - 24f), 1.8f, 0.7f);
        }
    }

    /// <summary>What a camera makes of the world: an eye, the film of a gun camera, a television seeker, a heat seeker, or a seeker that sees no light at all.</summary>
    internal enum Picture { Eye, Film, Television, Heat, Dark }
}
