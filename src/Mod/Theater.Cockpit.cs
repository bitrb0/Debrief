using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The pilot's seat with the game's own instruments, and the screen of a camera that is gone.</summary>
    internal sealed partial class Theater
    {
        private Mirror mirror; private string noMirror; private float hudMost; private Track hudMostOf; private float hudMostAt, levelNow;

        /// <summary>Whether the game's own head-up display is on the screen now, so that the drawn one is not needed.</summary>
        private bool Mirrored => !Pulse.Rendering && mirror != null && mirror.HasHud && mirror.Belongs(rig.Subject);

        /// <summary>Puts up the instruments of the followed aircraft before anyone sits down in it.</summary>
        /// <returns>Whether there was anything to do.</returns>
        private bool Fit()
        {
            var k = rig.Subject; if (k == null || !k.IsFlyer || k.ModelKey == noMirror || mirror != null && mirror.Belongs(k)) return false;
            mirror?.Destroy(); mirror = null;
            try { mirror = new Mirror(k, puppets.Models.TryGetValue(k.ModelKey, out var m) ? m : null); } catch (Exception e) { noMirror = k.ModelKey; Plugin.Log.LogWarning("The drawn instruments are used: " + e); }
            return true;
        }

        private void Instruments(Vector3 origin)
        {
            Cabin(origin);
            if (!InCockpit)
            {
                if (cabinOf == null) mirror?.Rest();
                else { Fit(); if (mirror != null) { var own = rig.Subject; var at = own.At(time); try { mirror.Show(Read(own, at, U.Q(at.Rot)), time, false, null, null, 0f, 0f, rig.Lens); } catch (Exception e) { noMirror = own.ModelKey; mirror.Destroy(); mirror = null; Plugin.Log.LogWarning("The screens in the cabin stay dark: " + e.Message); } } }
                Seek(origin); return;
            }
            Fit(); Seek(origin); if (mirror == null) return;
            var k = rig.Subject; var p = k.At(time); var rot = U.Q(p.Rot); float s = Screen.width / W;
            Vector2? Dot(Vector3 way) => Seen(way, out var at) ? new Vector2(at.x * s, Screen.height - at.y * s) : (Vector2?)null;
            // How much something leans follows from where its top is in the picture. Angles read from a rotation jump by half a turn when the nose
            // goes through straight up or down, and with them the whole display.
            var nose = rot * Vector3.forward; var middle = Dot(nose);
            float Leans(Vector3 up, float otherwise) => middle is Vector2 a && Dot(nose + up * 0.02f) is Vector2 b && (b - a).sqrMagnitude > 1e-4f ? Mathf.Atan2(a.x - b.x, b.y - a.y) * Mathf.Rad2Deg : otherwise;
            float lean = Leans(rot * Vector3.up, 0f); if (Mathf.Abs(nose.y) < 0.998f) levelNow = Leans(Vector3.up, levelNow);
            try { mirror.Show(Read(k, p, rot), time, Settings.Hud.Value, middle, Dot(U.V(p.Vel)), lean, levelNow, rig.Lens); }
            catch (Exception e) { noMirror = k.ModelKey; mirror.Destroy(); mirror = null; Plugin.Log.LogWarning("The game's instruments stopped working, so the drawn ones are used: " + e); }
        }
        private Track cabinOf; private Light lamp, shine;
        /// <summary>
        /// The Canopy camera stands inside the cabin of a large aircraft, behind the pilots. No light of the game gets in there, so a lamp hangs under the
        /// roof and the screens light up what is in front of them. All of it is there only while the camera is.
        /// </summary>
        private void Cabin(Vector3 origin)
        {
            var k = rig.Subject; var perch = rig.Kind == CameraKind.Canopy && rig.Strike == null && k != null && k.AliveAt(time) ? rig.Perch : null; bool inside = perch != null && perch.Value.At.x == 0f;
            // A camera on the outside looks in through the glass, and from there the game only draws a black shell with dead screens. So it gets the real cockpit as well.
            bool beside = rig.Kind == CameraKind.Mount && rig.Strike == null && k != null && k.IsFlyer && k.AliveAt(time) && rig.Fixed.At.magnitude < k.Size + 4f;
            bool there = puppets.Look(perch != null || beside ? k : null); cabinOf = there ? k : null; there &= inside;
            if (lamp == null && there) { Light Lamp(string name, Color c, float range) { var l = new GameObject("Debrief " + name).AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.shadows = LightShadows.None; return l; } lamp = Lamp("cabin lamp", new Color(1f, 0.1f, 0.05f), 3.5f); shine = Lamp("cabin screens", new Color(0.55f, 0.9f, 1f), 2.2f); }
            if (lamp == null) return; if (lamp.gameObject.activeSelf != there) { lamp.gameObject.SetActive(there); shine.gameObject.SetActive(there); } if (!there) return;
            var p = k.At(time); var rot = U.Q(p.Rot); var (at, eye) = perch.Value; float hour = rec.Skies.Count > 0 ? rec.SkyAt(time).Hour : 12f, day = Mathf.Clamp01(Mathf.Min(hour - 5f, 19f - hour) / 2f);
            // Red, as on a real night flight, and dim: enough to make out the pilots. It hangs free between the seats, because right under the roof it would burn a white spot into it.
            lamp.transform.position = U.V(p.Pos) + origin + rot * new Vector3(0f, Mathf.Min(eye.y - 0.15f, at.y - 0.4f), eye.z - 0.6f); lamp.intensity = Mathf.Lerp(0.07f, 0.3f, day) * Settings.CabinLight.Value;
            shine.transform.position = U.V(p.Pos) + origin + rot * new Vector3(0f, eye.y - 0.12f, eye.z + 0.45f); shine.intensity = Mathf.Lerp(0.1f, 0.3f, day) * Settings.CabinLight.Value;
        }
        private void NoCabin() { if (puppets != null) puppets.Look(null); cabinOf = null; if (lamp != null) UnityEngine.Object.Destroy(lamp.gameObject); if (shine != null) UnityEngine.Object.Destroy(shine.gameObject); lamp = shine = null; }

        private void NoInstruments() { bores.Clear(); arms.Clear(); rangeOf = null; NoCabin(); mirror?.Destroy(); mirror = null; noMirror = null; carried.Clear(); machines.Clear(); NoSeeker(); hudMostOf = null; }

        private Reading Read(Track k, Core.Pose p, Quaternion rot)
        {
            var turn = rot.eulerAngles; var into = Quaternion.Inverse(rot) * U.V(p.Vel); float speed = p.Vel.Length, load = 0f; for (int i = -2; i <= 2; i++) load += k.LoadFactor(time + i * 0.05f) * 0.2f;
            if (hudMostOf != k || time < hudMostAt) { hudMostOf = k; hudMost = 1f; for (float t = k.Start + 1f; t < time; t += 0.5f) hudMost = Mathf.Max(hudMost, k.LoadFactor(t)); }
            hudMost = Mathf.Max(hudMost, load); hudMostAt = time;
            k.ControlsAt(time, out var c); bool gear = k.GearDown(time, out float since); var now = k.StatusAt(time); var (weapon, rounds) = Selected(k); Sight sight = default;
            if (InCockpit) try
                {
                    sight = SightOf(k, p, weapon, rounds); float s = Screen.width / W; Vector2? Dot(bool there, Vector3 way) => there && Seen(way, out var at) ? new Vector2(at.x * s, Screen.height - at.y * s) : (Vector2?)null;
                    sight.BoreAt = Dot(sight.Arm != null, sight.Bore); sight.LeadAt = Dot(sight.HasLead, sight.Lead); sight.FoeAt = Dot(sight.Aimed, sight.Foe); sight.ImpactAt = Dot(sight.HasImpact, sight.Impact);
                }
                catch (Exception e) { sight = default; if (sightTrouble++ < 3) Plugin.Log.LogWarning("The sight: " + e); }
            // The engine answers late to the throttle, and its heat with it.
            var m = MachineOf(k); float open = 0f; for (int i = 0; i < 12; i++) open += (k.ControlsAt(time - i * 0.12f, out var had) ? had.Throttle : c.Throttle) / 12f;
            float mass = m.Empty > 0f ? m.Empty + m.Fuel * (now != null && now.Value.Fuel >= 0f ? now.Value.Fuel : 1f) : 0f; if (mass > 0f) for (int i = 0; i < m.Weapons.Count; i++) if (!k.IsSpent(i, time)) mass += m.Weapons[i];
            float heat = Mathf.Lerp(m.Cool, m.Hot, open) + (m.BurnerTo > m.BurnerFrom ? m.Burner * Mathf.InverseLerp(m.BurnerFrom, m.BurnerTo, open) : 0f);
            return new Reading
            {
                Heat = heat, Mass = mass, Shaft = m.Power > 0f, Push = mass <= 0f ? 0f : m.Power > 0f ? m.Power * 0.001f / mass : m.Thrust / (mass * 9.81f),
                Speed = speed, Height = p.Pos.Y, OverGround = AboveGround(p), Climb = p.Vel.Y, Heading = turn.y, Pitch = -Mathf.DeltaAngle(0f, turn.x), Roll = turn.z, Angle = speed > 1f ? Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg : 0f,
                Load = load, MostLoad = hudMost, Mach = Mach(speed, p.Pos.Y), Throttle = c.Throttle, Brake = c.Brake, Axis = c.Axis, Fuel = now?.Fuel ?? -1f, Flares = now?.Flares ?? -1, Hour = rec.Skies.Count > 0 ? rec.SkyAt(time).Hour : float.NaN, Clock = time,
                GearDown = gear, SinceGear = since, Drift = into, Weapon = weapon, Rounds = rounds, Sight = sight, Sets = Sets(k), Contacts = Contacts(k, p, turn.y)
            };
        }

        private readonly Dictionary<Track, GameBridge.Machine> machines = new Dictionary<Track, GameBridge.Machine>();
        private GameBridge.Machine MachineOf(Track k)
        {
            if (machines.TryGetValue(k, out var m)) return m;
            try { m = GameBridge.MachineOf(puppets.Models.TryGetValue(k.ModelKey, out var g) ? g : null, k.Loadout); } catch (Exception e) { m = new GameBridge.Machine { Weapons = new List<float>() }; Plugin.Log.LogWarning("The weight of " + k.TypeLabel + " is not known: " + e.Message); }
            return machines[k] = m;
        }

        // ---- weapons ----

        private sealed class Stock { public List<string> Names = new List<string>(); public List<int> Sets = new List<int>(); public List<(float T, string Name)> Fired = new List<(float, string)>(); public readonly Dictionary<int, int> Now = new Dictionary<int, int>(); }
        private readonly Dictionary<Track, Stock> carried = new Dictionary<Track, Stock>();
        private Stock StockOf(Track k)
        {
            if (carried.TryGetValue(k, out var s)) return s;
            carried[k] = s = new Stock();
            try
            {
                foreach (var line in k.Loadout.Split('\n')) { int.TryParse(line.Split('\t')[0], out int set); foreach (var n in GameBridge.WeaponNames(line)) { s.Names.Add(n); s.Sets.Add(set); } }
                foreach (var shot in analysis.Shots) if (shot.Shooter == k && puppets.Models.TryGetValue(shot.Weapon.ModelKey, out var m)) { string n = GameBridge.WeaponNameOf(m); if (n != "") s.Fired.Add((shot.Launch, n)); }
                // A gun has no missiles to go by, only its rounds. The gun is what is left when the names of all missiles are taken away.
                string gun = s.Names.FirstOrDefault(n => n != "" && !s.Fired.Any(f => f.Name == n) && GameBridge.IsGun(n)); float last = -9f;
                if (gun != null) foreach (var r in rec.Tracers) if (r.Shooter == k.Index && Mathf.Abs(r.Start - last) > 1f) { last = r.Start; s.Fired.Add((r.Start, gun)); }
                s.Fired.Sort((a, b) => a.T.CompareTo(b.T));
            }
            catch (Exception e) { Plugin.Log.LogWarning("The weapons of " + k.TypeLabel + " are not known: " + e.Message); }
            return s;
        }

        /// <summary>
        /// Recordings from before 0.7.9 do not say which weapon was selected. A pilot selects one before firing it, so it is the next one
        /// to be fired soon, or else the last one that was.
        /// </summary>
        private (string, int) Guessed(Track k)
        {
            var s = StockOf(k); string name = "";
            foreach (var f in s.Fired) { if (f.T <= time) name = f.Name; else { if (name == "" || f.T < time + 12f) name = f.Name; break; } }
            if (name == "") name = s.Names.FirstOrDefault(n => n != "") ?? "";
            int left = 0; for (int i = 0; i < s.Names.Count; i++) if (s.Names[i] == name && !k.IsSpent(i, time)) left++;
            return (name, name == "" || GameBridge.IsGun(name) ? -1 : left);
        }

        private Dictionary<int, int> Sets(Track k)
        {
            var s = StockOf(k); s.Now.Clear();
            for (int i = 0; i < s.Sets.Count; i++) { s.Now.TryGetValue(s.Sets[i], out int was); s.Now[s.Sets[i]] = Mathf.Max(was, k.IsSpent(i, time) ? 1 : 2); }
            return s.Now;
        }

        private readonly List<(Vector2, bool)> contacts = new List<(Vector2, bool)>();
        private List<(Vector2, bool)> Contacts(Track k, Core.Pose p, float heading)
        {
            contacts.Clear(); looks = 0; float a = heading * Mathf.Deg2Rad, sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            foreach (var u in rec.Tracks)
            {
                if (u == k || !u.AliveAt(time)) continue;
                bool threat = u.Kind == UnitKind.Missile && Warnings.Hunts(u, k, time); if (!threat && (u.Kind == UnitKind.Missile || u.Kind == UnitKind.Building || !Against(u, k))) continue;
                var way = u.At(time).Pos - p.Pos; if (way.X * way.X + way.Z * way.Z > 1.6e9f || !threat && !Tracked(k, u)) continue;
                contacts.Add((new Vector2(way.X * cos - way.Z * sin, way.X * sin + way.Z * cos), threat));
            }
            return contacts;
        }

        // ---- a camera that is gone ----

        /// <summary>The nose camera was on something that is destroyed or gone by now.</summary>
        private bool Lost(out float since)
        {
            since = 0f; var k = rig.Subject; if (rig.Kind != CameraKind.Nose || rig.Strike != null || k == null || k.Samples.Count == 0) return false;
            float end = Mathf.Min(k.End, k.LastSample); if (!float.IsNaN(k.DestroyedAt)) end = Mathf.Min(end, k.DestroyedAt); else if (end >= rec.Duration - 0.5f) return false;
            since = time + sooner - end; return since > 0f;
        }

        /// <summary>The camera is bolted to the aircraft, or its pilot looks out of it.</summary>
        private bool Attached => rig.Strike == null && (rig.Kind == CameraKind.Cockpit || rig.Kind == CameraKind.Nose);

        private Texture2D snow; private GUIStyle large, middling;
        private void NoSignal(float since)
        {
            if (snow == null)
            {
                snow = new Texture2D(256, 144, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                var all = new Color[256 * 144]; var chance = new System.Random(8); for (int i = 0; i < all.Length; i++) { float v = (float)chance.NextDouble(); v *= v; all[i] = new Color(v, v, v, 1f); }
                snow.SetPixels(all); snow.Apply();
                large = new GUIStyle(Skin.HudMiddle) { fontSize = 54, clipping = TextClipping.Overflow }; middling = new GUIStyle(Skin.HudMiddle) { fontSize = 24, clipping = TextClipping.Overflow };
            }
            var was = GUI.color; var whole = new Rect(0, 0, W, viewH);
            Fill(whole, new Color(0.015f, 0.018f, 0.022f, 1f));
            // A burst of bright static at the moment itself, then a quiet flicker. It goes by the time of the film, so a paused picture stands still.
            int f = (int)(time * 24f); float loud = Mathf.Lerp(0.85f, 0.2f, Mathf.Clamp01(since / 0.7f)) + 0.05f * Mathf.Sin(time * 9f);
            GUI.color = new Color(0.85f, 0.95f, 1f, loud); GUI.DrawTextureWithTexCoords(whole, snow, new Rect(f * 73 % 256 / 256f, f * 41 % 144 / 144f, 2.5f, 2.5f));
            // A brighter band that rolls down, and short torn lines.
            float band = Mathf.Repeat(time * 0.23f, 1.3f) - 0.15f; Fill(new Rect(0, band * viewH, W, 90), new Color(0.8f, 0.9f, 1f, 0.07f));
            for (int i = 0; i < 5; i++) { float a = Mathf.Repeat(Mathf.Sin(f * 12.9898f + i * 78.233f) * 43758.5453f, 1f), b = Mathf.Repeat(a * 7.77f, 1f); if (b > 0.45f) Fill(new Rect(Mathf.Repeat(b * 5.3f, 0.8f) * W, a * viewH, W * (0.15f + b * 0.5f), 1f + b * 2f), new Color(0.8f, 0.9f, 1f, 0.05f)); }
            if (since > 0.45f)
            {
                bool lit = Mathf.Repeat(since, 1.2f) < 0.75f; float y = viewH / 2; var red = new Color(1f, 0.25f, 0.2f, 1f); var box = new Rect(W / 2 - 330, y - 88, 660, 150);
                Fill(box, new Color(0.02f, 0.02f, 0.025f, 0.86f));
                if (lit) { Fill(new Rect(box.x, box.y, box.width, 3), red); Fill(new Rect(box.x, box.yMax - 3, box.width, 3), red); Fill(new Rect(box.x, box.y, 3, box.height), red); Fill(new Rect(box.xMax - 3, box.y, 3, box.height), red); }
                GUI.color = was; if (lit) Write(new Rect(box.x, y - 72, box.width, 64), "DISCONNECTED", large, red);
                Write(new Rect(box.x, y + 6, box.width, 36), "NO SIGNAL FROM " + rig.Subject.TypeLabel.ToUpperInvariant(), middling, new Color(0.85f, 0.9f, 0.92f, 0.9f));
                Write(new Rect(box.x, box.yMax + 14, box.width, 34), "LAST PICTURE AT " + Clock(time - since), middling, new Color(0.7f, 0.75f, 0.78f, 0.7f));
            }
            GUI.color = was;
        }
    }
}
