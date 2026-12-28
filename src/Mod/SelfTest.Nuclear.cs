using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    internal sealed partial class Theater
    {
        internal sealed partial class SelfTest
        {
            /// <summary>What the land looks like, in numbers that can be compared.</summary>
            private struct Land
            {
                public long Burnt; public double Trees; public int Walls, Ruins, Marks, Holes, Ours; public string Text => "burnt " + Burnt + ", trees " + Trees.ToString("0.0") + ", walls " + Walls + ", ruins " + Ruins + ", marks " + Marks + ", holes " + Holes;
                public bool Same(Land o) => Burnt == o.Burnt && Math.Abs(Trees - o.Trees) < 0.5 && Walls == o.Walls && Ruins == o.Ruins && Marks == o.Marks && Holes == o.Holes;
            }

            /// <summary>The land itself, and not the roof of a house on it.</summary>
            private static float Bare(Vector3 at, Vector3 origin)
            {
                var from = at + origin; from.y = origin.y + 3000f; float low = float.MaxValue;
                foreach (var hit in Physics.RaycastAll(from, Vector3.down, 3100f, GameBridge.GroundLayers, QueryTriggerInteraction.Ignore)) if (hit.point.y > origin.y) low = Mathf.Min(low, hit.point.y - origin.y);
                return low < float.MaxValue ? low : 0f;
            }

            private static Quat Turned(Vector3 way) { var q = Quaternion.LookRotation(way); return new Quat(q.x, q.y, q.z, q.w); }

            private static Land Survey()
            {
                var l = new Land { Holes = GameBridge.Holes().Count };
                if (GameBridge.HasGround)
                {
                    var kept = GameBridge.KeepGround(); foreach (var (_, trees) in kept.Trees) foreach (var v in trees) l.Trees += v.y * 0.001;
                    var small = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGB32); var before = RenderTexture.active; Graphics.Blit(kept.Burnt, small); RenderTexture.active = small;
                    var read = new Texture2D(256, 256, TextureFormat.RGBA32, false); read.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); read.Apply(); foreach (var c in read.GetPixels32()) l.Burnt += c.r + c.g + c.b + c.a; RenderTexture.active = before; RenderTexture.ReleaseTemporary(small); Destroy(read);
                    kept.Burnt.Release(); Destroy(kept.Burnt);
                }
                foreach (var h in GameBridge.Houses()) foreach (var r in h.GetComponentsInChildren<Renderer>()) if (r.enabled) l.Walls++;
                foreach (var g in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()) if (g.name.StartsWith("Debrief ruin") || g.name.StartsWith("Debrief explosions")) l.Ours++;
                foreach (var c in FindObjectsOfType<MonoBehaviour>()) if (GameBridge.IsDecal(c) && c.enabled) l.Marks++;
                return l;
            }

            /// <summary>A made-up recording: a bomber drops a nuclear weapon next to the biggest group of houses on the map. Everything is looked at going forward, in reverse, after a jump back, and after closing.</summary>
            private IEnumerator Nuclear(FileRow row)
            {
                step = "Nuclear explosion"; Say("  -- " + step); var origin = GameBridge.Origin; var houses = GameBridge.Houses().Select(h => (House: h, At: h.transform.position - origin)).ToList();
                var bomb = t.puppets.Models.Where(m => m.Value != null && GameBridge.Yield(m.Value) >= 1e7f && GameBridge.Yield(m.Value) < 5e7f).Select(m => m.Key).FirstOrDefault(); var plane = t.rec.Tracks.Where(k => k.IsFlyer && k.Samples.Count > 1 && t.puppets.Knows(k)).OrderByDescending(k => k.Size).FirstOrDefault();
                Check(bomb != null && plane != null && houses.Count > 0, "There is a weapon, an aircraft and a town", bomb + ", " + houses.Count + " houses"); if (bomb == null || plane == null || houses.Count == 0) yield break;
                float yield_ = GameBridge.Yield(t.puppets.Models[bomb]), power = Mathf.Pow(yield_, 0.3333f);
                Vector3 town = houses[0].At; int most = 0; for (int i = 0; i < houses.Count; i += Mathf.Max(1, houses.Count / 300)) { int n = houses.Count(h => (h.At - houses[i].At).sqrMagnitude < 640000f); if (n > most) { most = n; town = houses[i].At; } }
                // On land, a little beside the town.
                Vector3 zero = town; for (int i = 0; i < 12; i++) { var p = town + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * 650f; p.y = Bare(p, origin); if (p.y > 3f) { zero = p; break; } }
                var gone = houses.Select(h => (h.At, Far: (h.At - zero).magnitude, h.House)).Where(h => GameBridge.Shaken(h.House, h.Far, power) >= 100f).OrderBy(h => h.Far).ToList();
                var post = t.rec.Tracks.Where(k => k.Kind == UnitKind.Building && k.Samples.Count > 0 && t.puppets.Models.TryGetValue(k.ModelKey, out var m) && GameBridge.Find(m, "Building").Any(b => GameBridge.RuinOf(b) != null)).OrderByDescending(k => k.Size).FirstOrDefault();
                string file = Path.Combine(folder, "nuclear.debrief"); const float when = 14f; float fallsAt = when;
                using (var w = new ReplayWriter(File.Create(file), t.rec.Map, t.rec.Mission, "", Plugin.Version, DateTime.UtcNow))
                {
                    w.SetClock(0f); int a = w.AddTrack(1, plane.Kind, plane.Size, plane.Name, plane.TypeName, plane.Code, plane.ModelKey, plane.Side, "Test"), b = -1, house = -1; int next = 0; var depotAt = zero + new Vector3(500f, 0f, 300f); depotAt.y = Bare(depotAt, origin); bool down = false;
                    if (post != null) house = w.AddTrack(2, UnitKind.Building, post.Size, post.Name, post.TypeName, post.Code, post.ModelKey, post.Side, "");
                    for (int i = 0; i <= 1800; i++)
                    {
                        float s = i * 0.05f; w.SetClock(s); var at = zero + new Vector3(-9000f + s * 220f, 3500f, -2500f); w.AddSample(a, U.V(at), Turned(Vector3.right), 0);
                        if (house >= 0) { fallsAt = when + ((depotAt - zero).magnitude - power * 0.5f) / Shock.Speed; w.AddSample(house, U.V(depotAt), Quat.Identity, s >= fallsAt ? SampleFlags.Disabled : 0); if (s >= fallsAt && !down) { down = true; w.MarkDestroyed(house); } }
                        if (i == 40) { b = w.AddTrack(3, UnitKind.Missile, 4f, "", "ALND-4", "ALND-4", bomb, plane.Side, ""); w.SetLinks(b, a, -1); }
                        if (i >= 40 && s < when) { float u = (s - 2f) / (when - 2f); var from = zero + new Vector3(-8560f, 3480f, -2500f); w.AddSample(b, U.V(Vector3.Lerp(from, zero, u)), Turned(zero - from), 0); }
                        if (i == Mathf.RoundToInt(when / 0.05f)) { w.AddDetonation(new Detonation { Missile = b, Place = U.V(zero + Vector3.up * 2f), Normal = new Vec3(0, 1, 0), Armed = true, HitGround = true }); w.MarkRemoved(b); }
                        while (next < gone.Count && s >= when + Mathf.Max(0f, gone[next].Far - power * 0.5f) / Shock.Speed) w.AddRazed(U.V(gone[next++].At));
                    }
                }
                Note(yield_ / 1e6f + " kt, " + gone.Count + " houses come down, a building " + (post != null ? post.TypeLabel : "is missing")); t.Close(); yield return Wait(1f); var before = Survey(); Note("before: " + before.Text);
                t.Watch(new FileRow { Path = file, Title = "Nuclear", Map = row.Map, Mission = row.Mission }); yield return Until(() => t.Active || t.loading == null, 60f); Check(t.Active, "The nuclear recording opens", t.message); if (!t.Active) yield break;
                Settings.Cinematic.Value = true; Reset(); t.begun = true; t.mouseMovedAt = -99f; yield return Wait(4f); Errors("while opening the nuclear recording");
                Check(t.analysis.Shots.Any(s => s.Nuclear), "It is known as nuclear"); Check(t.effects.Ruins != null && t.effects.Ruins.Count >= gone.Count, "Every house that falls is found", (t.effects.Ruins?.Count ?? 0) + " of " + gone.Count); var fresh = Survey(); Note("open, before the explosion: " + fresh.Text);

                t.director = true; t.Jump(when - 4f); yield return Wait(1f); t.playing = true; float slow = 0f; var shots = new[] { 0.35f, 1.5f, 4f, 9.5f, 17f };
                foreach (float s in shots) { while (t.playing && t.time < when + s) { yield return null; slow = Mathf.Max(slow, Time.unscaledDeltaTime); } t.playing = false; yield return null; yield return Picture("Nuke, director, " + s.ToString("0.0") + " s after"); t.playing = true; }
                Note("camera " + t.rig.Kind + ", slowest frame " + (slow * 1000f).ToString("0") + " ms"); Errors("while it goes off"); Pause(); t.director = false;

                IEnumerator From(string name, Vector3 place, Vector3 look, float at) { t.rig.Kind = CameraKind.Free; t.rig.Stand(place, look); t.Jump(at); yield return Wait(1.2f); t.rig.Stand(place, look); yield return Wait(0.5f); yield return Picture(name); }
                Vector3 side = Vector3.Cross(Vector3.up, (town - zero).normalized), low = town + (town - zero).normalized * 500f + side * 250f; low.y = CameraRig.Ground(low, GameBridge.Origin) + 45f; var high = zero + side * 1500f - (town - zero).normalized * 300f + Vector3.up * 900f; var ages = new[] { 1.5f, 4f, 10f, 20f, 30f }; Vector3 wide = zero + side * 2600f; wide.y = Mathf.Max(CameraRig.Ground(wide, GameBridge.Origin), 0f) + 250f; var cap = zero + Vector3.up * 900f;
                yield return From("Town before", low, town, when - 1f); yield return From("Town as the wave arrives", low, town, when + 3f); yield return From("Town in ruins", low, town, when + 50f); var after = Survey(); Note("50 s after: " + after.Text);
                Check(t.effects.Ruins.Fallen >= gone.Count, "The houses lie in ruins", t.effects.Ruins.Fallen + " of " + gone.Count); Check(t.effects.Scars.Now.Marks > 0, "There is a burn mark", t.effects.Scars.Now.ToString()); Check(after.Burnt != fresh.Burnt || !GameBridge.HasGround, "The land is burnt");
                if (post != null) { var d = zero + new Vector3(500f, 0f, 300f); d.y = CameraRig.Ground(d, GameBridge.Origin); yield return From("Building before", d + new Vector3(90f, 45f, 90f), d + Vector3.up * 8f, fallsAt - 0.5f); yield return From("Building coming down", d + new Vector3(90f, 45f, 90f), d + Vector3.up * 8f, fallsAt + 1.2f); yield return From("Building in ruins", d + new Vector3(90f, 45f, 90f), d + Vector3.up * 8f, fallsAt + 14f); }
                yield return From("Crater from above", high, zero, when + 60f); foreach (float s in ages) { yield return From("Ours " + s.ToString("0.0") + " s", wide, cap, when + s); Note("ours at " + s + " s: " + t.effects.Smoke()); }

                t.reverse = t.playing = true; t.speed = 5; yield return Until(() => t.time <= when + 9f || !t.playing, 60f); t.speed = Normal; yield return Until(() => t.time <= when + 6f || !t.playing, 20f); t.playing = false; yield return From("Going back, 6 s after", wide, cap, t.time);
                t.speed = Normal; t.reverse = t.playing = true; yield return Until(() => t.time < when - 1f || !t.playing, 40f); Pause(); yield return Wait(1f); var again = Survey(); Note("gone back past it: " + again.Text);
                Check(again.Same(fresh), "Going back leaves nothing behind"); Check(t.effects.Ruins.Fallen == 0 && t.effects.Ruins.AllStand, "Every building stands again", t.effects.Ruins.Fallen + " still down"); Check(t.effects.Scars.Now.Marks == 0 && t.effects.Scars.Now.Burnt == 0, "No burn marks are left", t.effects.Scars.Now.ToString());
                yield return From("Town after going back", low, town, when - 1f); yield return From("After going back, from afar", wide, cap, when - 1f); Errors("while going back");
                Settings.Cinematic.Value = false; yield return From("Tactical, 20 s after", wide, cap, when + 20f); Settings.Cinematic.Value = true;
                // Closed in the middle of it, which is the hardest moment to tidy up after.
                t.Jump(when + 12f); yield return Wait(1.5f); t.Close(); yield return Wait(1f); var closed = Survey(); Note("closed: " + closed.Text); Check(closed.Same(before), "Closing leaves the map as it was"); Check(closed.Ours == 0, "Nothing of the replay is left in the world", closed.Ours.ToString()); yield return Picture("The mission after closing"); Errors("while closing the nuclear recording");

                // The game's own, set off for real in the mission behind the replay, from the same place.
                t.Watch(new FileRow { Path = file, Title = "Nuclear", Map = row.Map, Mission = row.Mission }); yield return Until(() => t.Active || t.loading == null, 60f); if (!t.Active) yield break; Reset(); t.begun = true; Settings.Cinematic.Value = true; t.mouseMovedAt = -99f; t.Jump(when - 2f); yield return Wait(2f);
                t.rig.Kind = CameraKind.Free; t.rig.Stand(wide, cap); var real = Instantiate(GameBridge.Blast(t.puppets.Models[bomb], "terrainEffect"), GameBridge.MapRoot); real.transform.position = zero + Vector3.up * 2f + GameBridge.Origin; real.transform.rotation = Quaternion.LookRotation(Vector3.up);
                var smoke = real.GetComponentsInChildren<ParticleSystem>(true).Where(p => new[] { "MushroomCloud", "stemParticles", "BaseCloud" }.Contains(p.name)).ToList(); float clock = 0f; Stage.Flows = true;
                foreach (float s in ages) { while (clock < s) { yield return null; clock += Time.deltaTime; } Stage.Flows = false; yield return null; yield return Picture("Game " + s.ToString("0.0") + " s"); Note("the game at " + clock.ToString("0.0") + " s: " + Mushroom.Smoke(smoke, zero + GameBridge.Origin)); Stage.Flows = true; }
                Stage.Flows = false; t.rig.Stand(low, town); yield return Wait(0.5f); yield return Picture("Game, town in ruins"); if (real != null) Destroy(real); Errors("while comparing");
            }
        }
    }
}
