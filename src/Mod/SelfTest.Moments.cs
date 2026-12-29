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
        /// <summary>The part of the self-test for things that only show while something happens: slow motion, sounds at a stop, ejections, the end of a shot.</summary>
        internal sealed partial class SelfTest
        {
            private IEnumerator Moments() { yield return SlowMotion(); yield return Quiet(); yield return Ejections(); yield return EndOfShot(); yield return FocusRing(); }

            private IEnumerator SlowMotion()
            {
                step = "Slow motion on hits"; Say("  -- " + step); int done = 0; bool had = Settings.SlowHits.Value; Settings.SlowHits.Value = true;
                foreach (var h in Blow.All(t.analysis).Where(b => b.Of.IsFlyer && b.T > b.Of.Start + 6f && b.T < t.rec.Duration - 4f).Take(3))
                {
                    Reset(); Settings.Cinematic.Value = true; t.Follow(h.Of); t.Use(CameraKind.Chase); t.Jump(h.T - 3f); yield return Wait(1f); t.playing = true;
                    // The clock of the replay against the clock on the wall, long before the hit and around it.
                    float a = t.time, b = Time.realtimeSinceStartup, end = b + 25f; while (t.time < h.T - 1f && Time.realtimeSinceStartup < end) yield return null; float before = (t.time - a) / Mathf.Max(0.01f, Time.realtimeSinceStartup - b);
                    while (t.time < h.T - 0.4f && Time.realtimeSinceStartup < end) yield return null; a = t.time; b = Time.realtimeSinceStartup; while (t.time < h.T + 0.6f && Time.realtimeSinceStartup < end) yield return null; float during = (t.time - a) / Mathf.Max(0.01f, Time.realtimeSinceStartup - b);
                    while (t.time < h.T + 1.1f && Time.realtimeSinceStartup < end) yield return null; a = t.time; b = Time.realtimeSinceStartup; yield return Wait(1f); float after = (t.time - a) / Mathf.Max(0.01f, Time.realtimeSinceStartup - b); Pause(); done++;
                    Check(during < before * 0.5f && after > during * 1.8f, "It gets slow at the hit and normal again", h.Of.TypeLabel + " at " + h.T.ToString("0.0") + " s: " + before.ToString("0.00") + " before, " + during.ToString("0.00") + " at the hit, " + after.ToString("0.00") + " after");
                }
                Settings.SlowHits.Value = had; if (done == 0) Note("no aircraft is hit in this recording"); Errors("in slow motion");
            }

            private IEnumerator Quiet()
            {
                step = "Sounds at a stop"; Say("  -- " + step); if (t.sounds == null) { Check(false, "There is sound"); yield break; }
                var hit = Blow.All(t.analysis).FirstOrDefault(b => b.T > 6f && b.T < t.rec.Duration - 4f); if (hit == null) { Note("nothing is hit in this recording"); yield break; }
                Reset(); Settings.Cinematic.Value = true; t.Follow(hit.Of); t.Use(CameraKind.Chase); t.Jump(hit.T - 2f); yield return Wait(1f); t.playing = true;
                float end = Time.realtimeSinceStartup + 25f; while ((t.time < hit.T + 0.3f || t.sounds.Going == 0) && t.time < hit.T + 2.5f && Time.realtimeSinceStartup < end) yield return null; int loud = t.sounds.Going; Note(loud + " separate sounds at the hit");
                t.playing = false; yield return Wait(0.4f); Check(loud > 0 && t.sounds.Going == 0, "They are held when it is paused", t.sounds.Going + " go on");
                t.playing = true; yield return Wait(0.3f); int again = t.sounds.Going; Note(again + " after going on"); int worst = 0; t.playing = false; for (int i = 0; i < 12; i++) { t.Jump(hit.T + 1f - i * 0.25f); yield return null; yield return null; worst = Mathf.Max(worst, t.sounds.Going); } Check(worst == 0, "They are quiet while the line is dragged", worst + " at most"); Errors("in the sounds");
            }

            private IEnumerator Ejections()
            {
                step = "Ejections"; Say("  -- " + step); var all = Encore.Find(t).Take(2).ToList(); if (all.Count == 0) { Note("nobody ejects in this recording"); yield break; }
                foreach (var (pilot, from, at) in all) { Reset(); Settings.Cinematic.Value = true; t.Follow(from); t.Use(CameraKind.Chase); t.Jump(Mathf.Max(0f, at - 1.5f)); yield return Wait(0.8f); foreach (float s in new[] { 0.6f, 2f, 4f }) { t.playing = true; float end = Time.realtimeSinceStartup + 20f; while (t.time < at + s && Time.realtimeSinceStartup < end) yield return null; t.playing = false; yield return Picture("Ejection from " + from.TypeLabel + " at " + at.ToString("0") + ", " + s.ToString("0.0") + " s later"); } t.Follow(pilot); t.Use(CameraKind.Chase); yield return Wait(0.6f); yield return Picture("Ejection from " + from.TypeLabel + " at " + at.ToString("0") + ", the pilot"); }
                Errors("in the ejections");
            }
            private static class Encore
            {
                public static IEnumerable<(Track Pilot, Track From, float At)> Find(Theater t)
                {
                    foreach (var p in t.rec.Tracks)
                    {
                        if (p.Samples.Count < 2 || p.Start < 3f || p.Start > t.rec.Duration - 6f || (p.TypeLabel + p.Name + p.ModelKey).IndexOf("pilot", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var from = t.rec.Tracks.Where(k => k.IsFlyer && k.ExistsAt(p.Start)).OrderBy(k => Vec3.Distance(k.At(p.Start).Pos, p.At(p.Start).Pos)).FirstOrDefault();
                        if (from != null && Vec3.Distance(from.At(p.Start).Pos, p.At(p.Start).Pos) < 60f && from.At(p.Start).Vel.Length > 25f) yield return (p, from, p.Start);
                    }
                }
            }

            private IEnumerator EndOfShot()
            {
                step = "End the shot here"; Say("  -- " + step); Reset(); Settings.Cinematic.Value = true; string was = Plugin.Folder; Plugin.Folder = folder; Directory.CreateDirectory(EditsFolder);
                var k = t.rec.Tracks.Where(x => x.IsFlyer && x.Player != "").OrderByDescending(x => x.Samples.Count).FirstOrDefault() ?? t.rig.Subject; if (k == null) { Plugin.Folder = was; yield break; } float at = Flying(k);
                foreach (var kind in new[] { CameraKind.Chase, CameraKind.Free, CameraKind.Wing })
                {
                    t.edit = null; t.NewEdit(); t.editing = true; t.Follow(k); t.Use(CameraKind.Chase); t.Jump(at); yield return Wait(0.5f); t.AddShot(); yield return Wait(0.3f); t.Track(); yield return Wait(0.5f); if (t.draft == null) { Check(false, "Track Following opens"); break; }
                    if (kind == CameraKind.Free) t.rig.Stand(t.rig.Position + Vector3.up * 12f, t.rig.Position + t.rig.Rotation * Vector3.forward * 100f); else t.Use(kind); yield return Wait(0.8f); var seen = t.rig.Position - U.V(k.At(t.time).Pos); if (kind == CameraKind.Chase) yield return Picture("UI Track Following, end of the shot");
                    t.EndHere(false); yield return Wait(0.3f); var s = t.edit.Shots[0]; Check(s.Goal != null, "The end is taken with " + kind, t.message); Check(t.playing || kind == CameraKind.Chase, "It plays by itself with " + kind); if (s.Goal == null) continue;
                    t.playing = false; var goal = s.Seen(s.Length, t.UnitOf); var ends = U.V(goal.At) - U.V(k.At(s.To).Pos); Check((ends - seen).magnitude < 3f, "It ends where the player was with " + kind, (ends - seen).magnitude.ToString("0.0") + " m apart"); if (kind != CameraKind.Wing) continue;
                    foreach (float u in new[] { 0f, 0.5f, 0.99f }) { t.Roll(s.Length * u, 0); t.playing = false; yield return Wait(0.5f); yield return Picture("Shot with an end, " + (u * 100f).ToString("0") + " percent"); }
                }
                t.draft = null; t.seeking = 0; t.editing = t.rolling = false; t.edit = null; Plugin.Folder = was; yield return Wait(0.3f); Errors("in Track Following");
            }

            private IEnumerator FocusRing()
            {
                step = "The TV operator finds the focus"; Say("  -- " + step); Reset(); Settings.Cinematic.Value = true; string was = Plugin.Folder; Plugin.Folder = folder; var k = t.rec.Tracks.Where(x => x.IsFlyer && x.Player != "").OrderByDescending(x => x.Samples.Count).FirstOrDefault(); if (k == null) { Plugin.Folder = was; yield break; } float at = Flying(k); int soft = 0, tries = 0; bool shown = false;
                t.edit = null; t.NewEdit(); t.Follow(k);
                for (; tries < 12; tries++)
                {
                    t.rolling = false; t.edit.Shots.Clear(); t.picked = -1; t.Follow(k); t.Use(CameraKind.TV); t.Jump(at + tries * 1.7f); yield return Wait(0.3f); t.AddShot(); float most = 0f; for (float f = 0f; f < 1.2f; f += 0.15f) { t.Roll(f, 0); t.playing = false; yield return null; yield return null; most = Mathf.Max(most, t.rig.Soft); if (!shown && t.rig.Soft > 0.5f) { shown = true; yield return Picture("TV out of focus"); t.Roll(4f, 0); t.playing = false; yield return Wait(0.3f); yield return Picture("TV in focus, " + t.rig.Soft.ToString("0.00")); t.Roll(f, 0); yield return null; } } if (most > 0.2f) soft++;
                }
                Check(soft > 0 && soft < tries, "Some shots begin out of focus", soft + " of " + tries); t.editing = t.rolling = false; t.edit = null; Plugin.Folder = was; yield return Wait(0.3f); Errors("in the focus");
            }
        }
    }
}
