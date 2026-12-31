using System;
using System.Collections.Generic;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// The editor on the screen: one bar above the main timeline, with the tools in its upper half and the shots as a strip of film below them.
    /// A switch at its left says what is being watched, the whole recording or the film that is made out of it.
    /// </summary>
    internal sealed partial class Theater
    {
        private enum Sheet { None, Camera, Angle, Move, Speed, Moments, Film }
        private const float DockHigh = 158f, FilmHigh = 82f, NextWide = 170f;
        private Sheet sheet; private float sheetHigh, stripScroll; private string hint = ""; private bool editHelp;
        /// <summary>Where the buttons of the editor are, by their names, for the self-test.</summary>
        internal readonly Dictionary<string, Rect> Spots = new Dictionary<string, Rect>();

        private bool InFilm => rolling || seeking > 0;
        private EditShot Chosen => edit != null && picked >= 0 && picked < edit.Shots.Count ? edit.Shots[picked] : null;

        // ---- building blocks ----

        /// <summary>What a button does, shown above the bar while the mouse is over it.</summary>
        private Rect Say(Rect r, string what) { if (r.Contains(Event.current.mousePosition)) hint = what; return r; }
        /// <summary>A button with a sign, a name, and what is chosen now.</summary>
        private bool Tool(ref float x, float y, string sign, string name, string value, string what, GUIStyle style = null, bool lit = false, bool off = false)
        {
            style = style ?? (lit ? Skin.Lit : Skin.Button); float a = name == "" ? 0f : text.CalcSize(new GUIContent(Loud(name))).x, b = value == null ? 0f : text.CalcSize(new GUIContent(value)).x + 24f;
            var r = Say(new Rect(x, y, 10f + (sign == "" ? 0f : 22f) + (a > 0f ? a + (b > 24f ? 12f : 8f) : 0f) + b + 6f, 36f), what); x = r.xMax + 7f; Spots[name == "" ? sign : name] = r; if (name == "") Spots[sign == "cut" ? "Split" : sign == "copy" ? "Copy" : sign == "bin" ? "Delete" : sign] = r;
            bool hit = Press(r, "", style); var ink = off ? Skin.Muted : style == Skin.Button ? Skin.Ink : style.normal.textColor; float at = r.x + 10f;
            if (sign != "") { Sign(new Rect(at - 2f, r.y, 20f, 36f), sign, 17, ink); at += 22f; } if (a > 0f) { var words = new Rect(at, r.y + 7f, a + 8f, 24f); if (style == Skin.Button) Write(words, Loud(name), text, off ? Skin.Muted : Color.white); else Paint(words, Loud(name), text, off ? Skin.Muted : ink); at += a + 12f; }
            if (value != null) { if (lit) Paint(new Rect(at, r.y + 7f, b, 24f), value, text, ink); else Write(new Rect(at, r.y + 7f, b, 24f), value, text, Skin.Muted); Sign(new Rect(r.xMax - 24f, r.y, 20f, 36f), "open", 12, Skin.Muted); }
            return hit && !off;
        }
        private static void Rule(ref float x, float y) { Fill(new Rect(x + 3f, y + 5f, 1f, 26f), Skin.Edge); x += 14f; }

        // ---- the bar ----

        private void DrawDock()
        {
            sheetHigh = 0f; if (!editing || edit == null) { sheet = Sheet.None; return; }
            hint = ""; var r = new Rect(16f, viewH - 16f - barHigh - 8f - DockHigh, W - 32f, DockHigh); Panel(r, true); if (sheet != Sheet.None) DrawSheet(r);
            float x = r.x + 12f, y = r.y + 9f; int lane = InFilm ? 1 : 0, to = Tabs(Say(new Rect(x, y, 206f, 36f), lane == 0 ? "You are watching the whole recording. Cinematic shows your film." : "You are watching your film. Recording shows everything that happened."), lane, "Recording", "Cinematic");
            Spots["Recording"] = new Rect(x, y, 103f, 36f); Spots["Cinematic"] = new Rect(x + 103f, y, 103f, 36f);
            if (to != lane) { if (to == 0) ToRecording(); else ToFilm(); return; }
            // Placed from the right end, so it is measured first.
            string name = Short(edit.Name, 21), length = Exact(edit.Length); float Wide(string s) => text.CalcSize(new GUIContent(s)).x; float all = 38f + 7f + 38f + 7f + 14f + 10f + Wide(name) + 6f + 24f + 6f + 7f + 66f + 10f + Wide(Loud("Render")) + 12f + 7f + 36f;
            x += 212f; Rule(ref x, y); var shot = InFilm ? Chosen : null;
            if (taking != null)
            {
                if (Tool(ref x, y, "stop", "Stop", null, "Ends the shot here. Also the key R.", Skin.Danger)) { StopTaking(); return; }
                Write(new Rect(x + 6f, y + 7f, 420f, 24f), "Recording shot " + (takingAt + 1) + "   " + Exact(Mathf.Max(0f, time - taking.From)), text, Skin.Red);
            }
            else if (shot == null)
            {
                if (Tool(ref x, y, "record", "Record", null, "Plays the recording and takes what you see, until you press it again. Another camera begins another shot. Also the key R.", Skin.Danger)) { StartTaking(); return; }
                if (Tool(ref x, y, "plus", "Add this moment", null, director ? "Adds the whole shot of the director that you see now." : "Adds the next 8 seconds, from the camera that you see now.", Skin.Primary)) { AddShot(); return; }
                if (!director && (rig.Kind == CameraKind.Flyby || rig.Kind == CameraKind.TV)) { bool ride = rig.Kind == CameraKind.TV && Settings.RideMissiles.Value; if (Tool(ref x, y, "clock", "Angle", ride ? "Rides missiles" : Settings.HoldAngle.Value ? "Hold" : rig.Kind == CameraKind.TV ? "Crew moves" : "Every " + Settings.ShotLength.Value.ToString("0") + " s", ride ? "The TV camera follows what is fired, so it changes its place by itself. Turn off \"Ride missiles\" (B) to hold one place." : "Hold: the camera stays at this place for as long as you record. Press to change it.", null, false, ride)) { Settings.HoldAngle.Value = !Settings.HoldAngle.Value; return; } }
                if (Tool(ref x, y, "star", "Moments", "", "Kills, crashes and ejections of this recording.", null, sheet == Sheet.Moments)) { Open(Sheet.Moments); return; }
            }
            else
            {
                string head = "Shot " + (picked + 1); Write(new Rect(x, y + 7f, 70f, 24f), head, title, Color.white); x += title.CalcSize(new GUIContent(head)).x + 12f;
                if (Tool(ref x, y, "camera", "Camera", CameraName(draft ?? shot), "Shows this shot from another camera.", null, sheet == Sheet.Camera)) { Open(Sheet.Camera); return; }
                if (Tool(ref x, y, "clock", "Angle", AngleName(shot), "How long the camera stays at one place, and whether it does what it did while you recorded.", null, sheet == Sheet.Angle)) { Open(Sheet.Angle); return; }
                if (Tool(ref x, y, "move", "Movement", MoveName(draft ?? shot, draft != null), "Lets the camera move from one place to another during the shot. This is Track Following.", null, sheet == Sheet.Move || shot.Goal != null)) { Open(Sheet.Move); return; }
                if (Tool(ref x, y, "gauge", "Speed", PaceName(shot), "Slow motion, and faster than it was.", null, sheet == Sheet.Speed)) { Open(Sheet.Speed); return; }
                // Not enough room for all the words: these three have signs that say it as well.
                Rule(ref x, y); float Word(string w0) => text.CalcSize(new GUIContent(Loud(w0))).x + 53f; bool tight = x + Word("Split") + Word("Copy") + Word("Delete") > r.xMax - 20f - all;
                if (Tool(ref x, y, "cut", tight ? "" : "Split", null, "Cuts this shot in two at the white line.")) { Settle(); Split(edit.Shots[picked]); return; }
                if (Tool(ref x, y, "copy", tight ? "" : "Copy", null, "Puts the same shot after this one, for example to show it from another camera.")) { Settle(); Before(); edit.Shots.Insert(picked + 1, edit.Shots[picked].Copy()); Changed(); Pick(picked + 1); return; }
                if (Tool(ref x, y, "bin", tight ? "" : "Delete", null, "Takes this shot out. Undo brings it back.")) { DeleteShot(); return; }
            }
            // Right: the film as a whole.
            x = r.xMax - 12f - all;
            if (Tool(ref x, y, "undo", "", null, "Takes back the last change. Also Ctrl+Z.", null, false, !CanUndo)) { Undo(); return; } x = Spots["undo"].x + 45f;
            if (Tool(ref x, y, "redo", "", null, "Does it again after all. Also Ctrl+Y.", null, false, redo.Count == 0)) { Redo(); return; } x = Spots["redo"].x + 45f; Rule(ref x, y);
            if (Tool(ref x, y, "", name, "", "New, open, rename, and help.", null, sheet == Sheet.Film)) { Open(Sheet.Film); return; } Spots["Film"] = Spots[name];
            Write(new Rect(x, y + 7f, 62f, 24f), length, text, Skin.Muted); x += 66f;
            if (Tool(ref x, y, "", "Render", null, "Makes a video file (MP4) out of this cinematic.", edit.Shots.Count > 0 ? Skin.Primary : null, false, edit.Shots.Count == 0)) { Settle(); StopTaking(); ChooseRender(null); return; }
            if (SignButton(Say(new Rect(r.xMax - 48f, y, 36f, 36f), "Closes the editor. Everything is saved by itself."), "cross")) { ToggleEditor(); return; }
            if (edit.Shots.Count == 0 && taking == null) DrawBeginnings(new Rect(r.x + 12f, r.y + 60f, r.width - 24f, 86f)); else DrawFilm(new Rect(r.x + 12f, r.y + 52f, r.width - 24f, DockHigh - 58f));
            DrawChip(r);
        }

        private static string Short(string s, int most) => s.Length <= most ? s : s.Substring(0, most - 1).TrimEnd() + "\u2026";
        private static string MoveName(EditShot s, bool open = false) => s.Goal == null && !open ? "None" : s.Camera == CameraKind.Mount ? "On the aircraft" : s.Stops.Length > 0 ? "Path, " + (s.Stops.Length + 2) : trackNames[Array.IndexOf(trackModes, s.Follow)];
        private static bool Stands(EditShot s) => s.Camera == CameraKind.Flyby || s.Camera == CameraKind.TV;
        private string AngleName(EditShot s) => !Stands(s) ? "Hold" : !s.Live ? "Planned" : s.Camera == CameraKind.TV ? s.Angle.Ride ? "Rides missiles" : s.Angle.Stays ? "Hold" : "Crew moves" : s.Angle.Stays ? "Hold" : "Every " + s.Angle.Every.ToString("0") + " s";
        private static string PaceName(EditShot s) => s.Points.Length > 0 ? s.Points.Length == 4 ? "Slow at the hit" : "Changes" : s.PaceTo != s.Pace ? s.PaceTo > s.Pace ? "Speeds up" : "Slows down" : s.Pace == 1f ? "Normal" : s.Pace.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";

        /// <summary>One line above the bar: what the button under the mouse does, or what is going on.</summary>
        private void DrawChip(Rect r)
        {
            if (seeking == 1) { DrawByHand(r); return; } if (sheet != Sheet.None || message != "") return;
            string s = hint != "" ? hint : taking != null ? "Press another camera and the shot is cut there. Press R to stop." : ends != 0 ? "The picture shows its new " + (ends == 1 ? "first" : "last") + " moment." : hauled >= 0 && hauling ? "Let go where the shot should be." : edit.Shots.Count == 0 ? "Start in any of these three ways. You can mix them later." : InFilm && edit.Shots.Count < 3 ? "Drag a shot to move it, drag its colored ends to make it longer or shorter." : "";
            if (s == "") return; float w = text.CalcSize(new GUIContent(s)).x + 36f; var box = new Rect(W / 2f - w / 2f, r.y - 42f, w, 34f); Shape(box, Skin.Panel); Write(new Rect(box.x, box.y, w, 33f), s, Skin.Middle, Color.white);
        }

        /// <summary>While the player holds the camera of a shot. There is nothing to confirm: whatever comes next keeps it.</summary>
        private void DrawByHand(Rect r)
        {
            var box = new Rect(W / 2f - 380f, r.y - 58f, 760f, 50f); Panel(box, true); bool fly = rig.Kind == CameraKind.Free || rig.Kind == CameraKind.Mount;
            Write(new Rect(box.x + 16f, box.y + 14f, 460f, 24f), fly ? "Fly the camera of shot " + (picked + 1) + " to its place. It is kept by itself." : "You are turning the camera of shot " + (picked + 1) + ".", text, Color.white);
            if (Press(Spot("Done", new Rect(box.xMax - 250f, box.y + 8f, 100f, 34f)), "Done", Skin.Primary)) { KeepView(); return; } if (Button(Spot("Put it back", new Rect(box.xMax - 144f, box.y + 8f, 130f, 34f)), "Put it back")) Back();
        }
        private Rect Spot(string name, Rect r) { Spots[name] = r; return r; }

        /// <summary>An empty film: three ways to begin.</summary>
        private void DrawBeginnings(Rect r)
        {
            float w = (r.width - 20f) / 3f; string found = Found();
            bool Card(int i, string sign, Color c, string name, string what, bool off = false)
            {
                var b = Spot(name, new Rect(r.x + i * (w + 10f), r.y, w, r.height)); bool hit = Press(b, "", Skin.Button) && !off; Sign(new Rect(b.x + 16f, b.y + 14f, 26f, 26f), sign, 22, off ? Skin.Muted : c);
                Write(new Rect(b.x + 52f, b.y + 13f, w - 60f, 28f), name, title, off ? Skin.Muted : Color.white); Write(new Rect(b.x + 52f, b.y + 46f, w - 60f, 22f), what, small, Skin.Muted); return hit;
            }
            if (Card(0, "record", Skin.Red, "Record a shot", "Press it, watch, and press it again. Change cameras while it runs.")) StartTaking();
            else if (Card(1, "star", accent, "Pick a moment", found == "" ? "Nobody is hit in this recording." : found + ".", found == "")) Open(Sheet.Moments);
            else if (Card(2, "film", accent, "Make a first draft for me", "The best moments of your aircraft, cut together. You change what you like.")) Draft();
        }

        // ---- the strip of film ----

        private int hauled = -1, ends; private bool hauling, filming; private Vector2 grabbedAt; private float heldScale, heldShift, endWas; private EditShot endsOf;
        /// <summary>How wide one second of film is. While something is dragged it stays as it was, or the strip would run away under the mouse.</summary>
        private float ScaleOf(float room) { if (ends != 0 || hauled >= 0) return heldScale; float whole = Mathf.Max(0.5f, edit.Length); return Mathf.Clamp((room - NextWide - 8f) / whole, 16f, 46f); }
        private const float Narrowest = 58f, Pad = 9f;
        private float WideOf(EditShot s, float scale) => Mathf.Max(Narrowest, s.Length * scale);

        private void DrawFilm(Rect r)
        {
            // A little wider than the bar inside, so that the handle at the very first picture is whole.
            r = new Rect(r.x - Pad, r.y, r.width + 2f * Pad, r.height); var ev = Event.current; var strip = new Rect(r.x, r.y + 14f, r.width, FilmHigh); float scale = ScaleOf(r.width - 2f * Pad); int n = edit.Shots.Count; float whole = 0f; foreach (var s in edit.Shots) whole += WideOf(s, scale); float extra = taking != null ? Mathf.Max(Narrowest, (time - taking.From) * scale) : NextWide;
            float most = Mathf.Max(0f, whole + extra + 2f * Pad - 6f - r.width); if (r.Contains(ev.mousePosition) && ev.type == EventType.ScrollWheel) { stripScroll += Mathf.Sign(ev.delta.y) * 90f; ev.Use(); }
            if (revealed != picked && ends == 0 && hauled < 0) { revealed = picked; float a = 0f; for (int i = 0; i < picked && i < n; i++) a += WideOf(edit.Shots[i], scale); if (picked >= 0 && picked < n) { float b = a + WideOf(edit.Shots[picked], scale); if (b + 60f > stripScroll + r.width) stripScroll = b + 60f - r.width; if (a - 60f < stripScroll) stripScroll = a - 60f; } }
            if (taking != null) { float a = extra; for (int i = 0; i < takingAt && i < n; i++) a += WideOf(edit.Shots[i], scale); stripScroll = a + 40f - r.width; } if (ends == 0) stripScroll = Mathf.Clamp(stripScroll, 0f, most);
            // The strip may be longer than the bar is wide. What sticks out is cut off.
            GUI.BeginGroup(r); var mouse = ev.mousePosition; float x = Pad - stripScroll + (ends == 1 ? heldShift : 0f), top = 14f; int over = n; float overX = 0f; bool found = false; float needleAt = float.NaN;
            bool inside = mouse.x >= 0f && mouse.x <= r.width && mouse.y >= 0f && mouse.y <= r.height;
            for (int i = 0; i <= n; i++)
            {
                if (taking != null && i == takingAt) { var b = new Rect(x, top, extra - 6f, FilmHigh); Shape(b, Skin.Tile, Skin.Red); Fill(new Rect(b.x + 2f, b.y + 2f, b.width - 4f, b.height - 4f), Skin.Well); Tag(new Rect(b.x + 6f, b.y + 6f, 24f, 20f), (i + 1).ToString(), Skin.Red); Write(new Rect(b.x + 8f, b.yMax - 26f, b.width - 12f, 20f), CameraName(taking), small, Color.white); x += extra; }
                if (i == n) break; var s = edit.Shots[i]; float w = WideOf(s, scale); var box = new Rect(x, top, w - 6f, FilmHigh); bool lit = i == picked && InFilm; x += w;
                if (!found && mouse.x < box.center.x) { found = true; over = i; overX = box.x - 3f; } if (!found) overX = box.xMax + 3f;
                if (box.xMax < -20f || box.x > r.width + 20f) continue; if (Painting) Spots["Shot " + (i + 1)] = new Rect(r.x + box.x, r.y + box.y, box.width, box.height);
                Shape(new Rect(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Skin.Tile, lit ? Skin.Accent : Skin.Edge); Fill(box, Skin.Well); Frames(s, box, hauling && hauled == i ? 0.35f : 1f);
                Tag(new Rect(box.x + 5f, box.y + 5f, i > 8 ? 30f : 24f, 20f), (i + 1 + (taking != null && i >= takingAt ? 1 : 0)).ToString(), Shade); string last = s.Length.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s", cam = CameraName(s) + (s.Goal != null ? "  \u2197" : "");
                float lw = small.CalcSize(new GUIContent(last)).x + 10f, cw = small.CalcSize(new GUIContent(cam)).x + 12f; Tag(new Rect(box.xMax - lw - 5f, box.yMax - 24f, lw, 19f), last, Shade); if (cw + lw + 16f < box.width) Tag(new Rect(box.x + 5f, box.yMax - 24f, cw, 19f), cam, Shade);
                if (rolling && i == rolled) { float at = box.x + box.width * Mathf.Clamp01((roll - edit.Start(i)) / Mathf.Max(0.01f, s.Length)); needleAt = at; }
                if (!lit || playing || taking != null) continue;
                // The two ends of the chosen shot.
                var left = new Rect(box.x - 7f, box.y - 4f, 13f, box.height + 8f); var right = new Rect(box.xMax - 6f, box.y - 4f, 13f, box.height + 8f); foreach (var h in new[] { left, right }) { Shape(h, Skin.Tile, Skin.Accent); Fill(new Rect(h.x + 5f, h.center.y - 11f, 3f, 22f), Skin.OnAccent); }
                Spots["Left end"] = new Rect(r.x + left.x, r.y + left.y, 13f, left.height); Spots["Right end"] = new Rect(r.x + right.x, r.y + right.y, 13f, right.height); var wideL = new Rect(left.x - 4f, left.y, 20f, left.height); var wideR = new Rect(right.x - 3f, right.y, 20f, right.height);
                if (inside && (wideL.Contains(mouse) || wideR.Contains(mouse)) && hint == "") hint = "Drag this end to make the shot longer or shorter.";
                if (ev.type == EventType.MouseDown && ev.button == 0 && inside && (wideL.Contains(mouse) || wideR.Contains(mouse))) { int which = wideR.Contains(mouse) && mouse.x > box.center.x ? 2 : 1; Settle(); if (picked != i || i >= edit.Shots.Count) { GUI.EndGroup(); ev.Use(); return; } heldScale = scale; heldShift = 0f; ends = which; endsOf = edit.Shots[i]; endWas = ends == 1 ? endsOf.From : endsOf.To; grabbedAt = Mouse; Before(); ev.Use(); }
            }
            if (taking == null)
            {
                var next = new Rect(x, top, NextWide - 10f, FilmHigh); Spots["Next shot"] = new Rect(r.x + next.x, r.y + next.y, next.width, next.height);
                if (GUI.Button(next, "", Skin.Button)) { GUIUtility.keyboardControl = 0; GUI.EndGroup(); ToRecording(); if (rolling) return; picked = n - 1; if (n > 0) Jump(edit.Shots[n - 1].To); playing = false; Tip("This is where your last shot ends. Go on from here or find another moment, then press Record or Add this moment."); return; }
                Sign(new Rect(next.x + 22f, next.y, 24f, next.height), "plus", 18, accent); Write(new Rect(next.x + 52f, next.y + FilmHigh / 2f - 12f, 100f, 24f), "Next shot", text, Color.white);
            }
            if (!float.IsNaN(needleAt)) { Fill(new Rect(needleAt - 1f, 6f, 3f, FilmHigh + 14f), Needle); Shape(new Rect(needleAt - 8f, 0f, 16f, 16f), Skin.Knob); Spots["Needle"] = new Rect(r.x + needleAt - 8f, r.y - 1f, 16f, 16f); }
            if (hauling && Painting) Fill(new Rect(overX - 2f, 4f, 4f, FilmHigh + 14f), Skin.Accent);
            // A press on a shot chooses it. Moving the mouse with the button down takes it along. The narrow line above the pictures moves through the film.
            if (ev.type == EventType.MouseDown && ev.button == 0 && inside && mouse.x < x && taking == null && n > 0)
            {
                Settle(); int hit = 0; float into = 0f, a = Pad - stripScroll; for (int i = 0; i < edit.Shots.Count; i++) { float w = WideOf(edit.Shots[i], scale); if (mouse.x < a + w || i == edit.Shots.Count - 1) { hit = i; into = Mathf.Clamp01((mouse.x - a) / (w - 6f)); break; } a += w; }
                if (sheet == Sheet.Moments) sheet = Sheet.None; Pick(hit, into); if (mouse.y >= top - 3f) { hauled = hit; hauling = false; heldScale = scale; } else filming = true; grabbedAt = Mouse; ev.Use();
            }
            GUI.EndGroup();
            if (ends != 0) { Haul(); return; }
            if (filming) { if (!Input.GetMouseButton(0)) { filming = false; return; } float a = Pad - stripScroll, m = Mouse.x - r.x; for (int i = 0; i < edit.Shots.Count; i++) { float w = WideOf(edit.Shots[i], scale); if (m < a + w || i == edit.Shots.Count - 1) { Pick(i, Mathf.Clamp01((m - a) / (w - 6f))); break; } a += w; } return; }
            if (hauled < 0) return; if (Mathf.Abs(Mouse.x - grabbedAt.x) > 10f) hauling = true;
            if (hauling && Painting && hauled < n) { var s = edit.Shots[hauled]; var fly = new Rect(Mouse.x - 70f, Mouse.y - 40f, 140f, 78f); Fill(new Rect(fly.x - 2f, fly.y - 2f, fly.width + 4f, fly.height + 4f), Skin.Accent); Photograph(s, fly, 1f); }
            if (Input.GetMouseButton(0)) return; int from = hauled, too = over > from ? over - 1 : over; hauled = -1; if (!hauling) return; hauling = false; if (from == too || from >= n || !strip.Contains(new Vector2(Mathf.Clamp(Mouse.x, strip.x, strip.xMax), Mathf.Clamp(Mouse.y, strip.y - 60f, strip.yMax + 20f)))) return;
            { Before(); var s = edit.Shots[from]; edit.Shots.RemoveAt(from); edit.Shots.Insert(too, s); Changed(); Pick(too); Tip("Shot " + (from + 1) + " is now shot " + (too + 1) + "."); }
        }
        private int revealed = -2;
        private static readonly Color Shade = new Color(0.03f, 0.04f, 0.06f, 0.95f);
        private static void Tag(Rect r, string s, Color c) { Fill(r, c); Paint(new Rect(r.x, r.y + 1f, r.width, r.height - 2f), s, Skin.SmallMiddle, Color.white); }

        /// <summary>One end of the chosen shot follows the mouse.</summary>
        private void Haul()
        {
            var s = endsOf; if (!Input.GetMouseButton(0) || !edit.Shots.Contains(s)) { ends = 0; heldShift = 0f; endsOf = null; if (edit.Shots.Contains(s)) Pick(edit.Shots.IndexOf(s), endStart ? 0f : 1f); return; }
            float pace = Mathf.Max(EditShot.Slowest, ends == 1 ? s.Pace : s.PaceTo), was = s.Length, to = endWas + (Mouse.x - grabbedAt.x) / heldScale * pace; endStart = ends == 1;
            if (Mathf.Abs(to - (ends == 1 ? s.From : s.To)) < 0.02f) return;
            if (ends == 1) SetEnds(s, Mathf.Min(to, s.To - EditShot.Shortest), s.To); else SetEnds(s, s.From, to);
            // The other end stays where it is under the eyes of the player.
            if (ends == 1) heldShift += WideOf2(was) - WideOf2(s.Length); Ended(ends == 1);
        }
        private bool endStart; private float WideOf2(float length) => Mathf.Max(Narrowest, length * heldScale);

        /// <summary>On the main timeline: which pieces of the recording are in the film.</summary>
        private void DrawSpans(Rect line)
        {
            if (!editing || edit == null) return; float X(float t) => line.x + line.width * Mathf.Clamp01(t / rec.Duration);
            void Block(float from, float to, string s, Color c, bool lit) { float a = X(from), w = Mathf.Max(20f, X(to) - a); var b = new Rect(a, line.center.y - (lit ? 11f : 9f), w, lit ? 22f : 18f); Shape(b, Skin.Tile, c); Paint(new Rect(b.x, b.center.y - 9f, w, 18f), s, Skin.SmallMiddle, lit ? Skin.OnAccent : Color.white); }
            for (int i = 0; i < edit.Shots.Count; i++) if (i != picked || !InFilm) Block(edit.Shots[i].From, edit.Shots[i].To, (i + 1 + (taking != null && i >= takingAt ? 1 : 0)).ToString(), Skin.ChosenEdge, false);
            if (InFilm && Chosen is EditShot s) Block(s.From, s.To, (picked + 1).ToString(), Skin.Accent, true); if (taking != null) Block(taking.From, time, (takingAt + 1).ToString(), Skin.Red, false);
        }
        /// <summary>A press on the main timeline: a numbered piece chooses its shot, anywhere else is the whole recording.</summary>
        private void PressLine(float at)
        {
            if (!editing || edit == null || taking != null || !InFilm) return;
            for (int k = -1; k < edit.Shots.Count; k++) { int i = k < 0 ? picked : k; if (i < 0 || i >= edit.Shots.Count) continue; var s = edit.Shots[i]; if (at < s.From || at > s.To) continue; if (i != picked || seeking > 0) Pick(i); roll = edit.Start(i) + s.Film(at); return; }
            ToRecording();
        }
    }
}
