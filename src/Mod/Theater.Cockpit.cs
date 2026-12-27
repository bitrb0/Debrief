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
        private Mirror mirror; private string noMirror; private float hudMost; private Track hudMostOf; private float hudMostAt;

        /// <summary>Whether the game's own head-up display is on the screen now, so that the drawn one is not needed.</summary>
        private bool Mirrored => mirror != null && mirror.HasHud && mirror.Belongs(rig.Subject);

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
            if (!InCockpit) { mirror?.Rest(); return; }
            Fit(); if (mirror == null) return;
            var k = rig.Subject; var p = k.At(time); var rot = U.Q(p.Rot); float s = Screen.width / W;
            Vector2? Dot(Vector3 way) => Seen(way, out var at) ? new Vector2(at.x * s, Screen.height - at.y * s) : (Vector2?)null;
            try { mirror.Show(Read(k, p, rot), time, Settings.Hud.Value, Dot(rot * Vector3.forward), Dot(U.V(p.Vel)), rig.Rotation.eulerAngles.z, rig.Lens); }
            catch (Exception e) { noMirror = k.ModelKey; mirror.Destroy(); mirror = null; Plugin.Log.LogWarning("The game's instruments stopped working, so the drawn ones are used: " + e); }
        }
        private void NoInstruments() { mirror?.Destroy(); mirror = null; noMirror = null; carried.Clear(); hudMostOf = null; }

        private Reading Read(Track k, Core.Pose p, Quaternion rot)
        {
            var turn = rot.eulerAngles; var into = Quaternion.Inverse(rot) * U.V(p.Vel); float speed = p.Vel.Length, load = k.LoadFactor(time);
            if (hudMostOf != k || time < hudMostAt) { hudMostOf = k; hudMost = 1f; for (float t = k.Start + 1f; t < time; t += 0.5f) hudMost = Mathf.Max(hudMost, k.LoadFactor(t)); }
            hudMost = Mathf.Max(hudMost, load); hudMostAt = time;
            k.ControlsAt(time, out var c); bool gear = k.GearDown(time, out float since); var now = k.StatusAt(time); var (weapon, rounds) = now is Status w && w.Weapon != "" ? (w.Weapon, w.Rounds) : Guessed(k);
            return new Reading
            {
                Speed = speed, Height = p.Pos.Y, OverGround = AboveGround(p), Climb = p.Vel.Y, Heading = turn.y, Pitch = -Mathf.DeltaAngle(0f, turn.x), Roll = turn.z, Angle = speed > 1f ? Mathf.Atan2(-into.y, into.z) * Mathf.Rad2Deg : 0f,
                Load = load, MostLoad = hudMost, Mach = Mach(speed, p.Pos.Y), Throttle = c.Throttle, Brake = c.Brake, Axis = c.Axis, Fuel = now?.Fuel ?? -1f, Flares = now?.Flares ?? -1, Hour = rec.Skies.Count > 0 ? rec.SkyAt(time).Hour : float.NaN, Clock = time,
                GearDown = gear, SinceGear = since, Drift = into, Weapon = weapon, Rounds = rounds, Sets = Sets(k), Contacts = Contacts(k, p, turn.y)
            };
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
                bool threat = u.Kind == UnitKind.Missile && u.Target == k.Index; if (!threat && (u.Kind == UnitKind.Missile || u.Kind == UnitKind.Building || !Against(u, k))) continue;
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
            since = time - end; return since > 0f;
        }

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
