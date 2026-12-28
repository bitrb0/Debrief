using System.Collections.Generic;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>The map: the game's own top-down picture and icons, with zoom, panning and trails.</summary>
    internal sealed partial class Theater
    {
        private Vector2 mapMiddle; private float mapSpan = 80000f, mapWhole = 80000f;   // metres
        private bool mapFollows, mapHeld, mapMoved; private Vector2 mapGrabbed;
        private Dictionary<string, GameBridge.Icon> icons = new Dictionary<string, GameBridge.Icon>();
        private Sprite mapPicture; private Vector2 mapSize; private Rect mapCut;
        private Material ink; private Chart chart; private List<Vector2[]> roads = new List<Vector2[]>();
        private Rect mapArea; private float mapScale;

        private void PrepareMap()
        {
            icons = GameBridge.Icons(); mapFollows = false; mapHeld = false;
            mapPicture = GameBridge.MapPicture(out mapSize);
            chart = new Chart((mapPicture != null ? Mathf.Max(mapSize.x, mapSize.y) : 90000f) * 1.1f);
            try { roads = GameBridge.Roads(); } catch (System.Exception e) { roads = new List<Vector2[]>(); Plugin.Log.LogWarning("The map has no roads: " + e.Message); }
            if (mapPicture == null) return;
            try { mapCut = mapPicture.textureRect; } catch (UnityException) { mapCut = new Rect(0, 0, mapPicture.texture.width, mapPicture.texture.height); }
        }

        private void FitMap()
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var k in rec.Tracks)
                if (k.IsFlyer || k.Kind == UnitKind.Ship)
                    for (int i = 0; i < k.Samples.Count; i += 20) { var p = k.Samples[i].Pos; x0 = Mathf.Min(x0, p.X); x1 = Mathf.Max(x1, p.X); z0 = Mathf.Min(z0, p.Z); z1 = Mathf.Max(z1, p.Z); }
            if (x1 < x0) { x0 = z0 = -5000; x1 = z1 = 5000; }
            mapSpan = Mathf.Max(x1 - x0, z1 - z0, 4000f) * 1.1f;
            mapWhole = Mathf.Max(mapSpan, mapSize.x, mapSize.y) * 1.05f;
            mapMiddle = new Vector2((x0 + x1) / 2, (z0 + z1) / 2); mapFollows = false;
        }

        private Vector2 OnMap(Vec3 p) => new Vector2(mapArea.center.x + (p.X - mapMiddle.x) * mapScale, mapArea.center.y - (p.Z - mapMiddle.y) * mapScale);

        private void DrawMap()
        {
            var ev = Event.current; bool paint = ev.type == EventType.Repaint;
            float high = viewH - 76 - 140, wide = Film ? W - 452 : W - 376 - 432 - 16;
            if (Film && !following) wide = W - 40;
            mapArea = new Rect(Film && !following ? 20 : 436, 80, wide - (Film && !following ? 0 : 4), high);
            var frame = new Rect(mapArea.x - 4, mapArea.y - 4, mapArea.width + 8, mapArea.height + 8);
            coveredNext.Add(frame);
            if (mapFollows && rig.Subject != null && rig.Subject.Samples.Count > 0) { var p = rig.Subject.At(time).Pos; mapMiddle = new Vector2(p.X, p.Z); }
            mapScale = mapArea.height / mapSpan;

            // Buttons come first, so that a click on them does not reach the map.
            float bx = mapArea.xMax - 330, by = mapArea.y + 8;
            Rect fit = new Rect(bx, by, 90, 30), follow = new Rect(bx + 96, by, 130, 30), less = new Rect(bx + 232, by, 42, 30), more = new Rect(bx + 280, by, 42, 30);
            if (!paint) MapButtons(fit, follow, less, more);
            // The settings panel lies on top of the map.
            if (!((setup && setupArea.Contains(ev.mousePosition) || lookOpen && lookArea.Contains(ev.mousePosition)) && !mapHeld)) MapMouse(ev);
            if (!paint && ev.type != EventType.MouseUp) return;

            float grid = 0f;
            if (paint)
            {
                Shape(frame, Skin.Panel);
                Fill(mapArea, new Color(Mathf.LinearToGammaSpace(Chart.Sea.r), Mathf.LinearToGammaSpace(Chart.Sea.g), Mathf.LinearToGammaSpace(Chart.Sea.b), Chart.Sea.a));   // the same as the sea in the drawn map
                if (chart != null && chart.Works) chart.Draw(mapArea, mapMiddle, mapScale, Screen.width / W); else DrawPicture();
                Grid(out grid);
                Trails(); names.Clear();
            }

            Track nearest = null; float reach = 16f;
            // Ground first, aircraft and missiles on top.
            for (int layer = 0; layer < 3; layer++)
                foreach (var k in rec.Tracks)
                {
                    if (k.Kind == UnitKind.Other || LayerOf(k) != layer || !k.AliveAt(time)) continue;
                    var pose = k.At(time); var at = OnMap(pose.Pos);
                    if (!mapArea.Contains(at)) continue;
                    if (paint) DrawIcon(k, pose, at);
                    float d = Vector2.Distance(at, ev.mousePosition) - (layer == 2 ? 4f : 0f);
                    if (d < reach && (layer > 0 || mapSpan < 60000f)) { reach = d; nearest = k; }
                }
            if (paint)
            {
                Plates(mapArea, 70);
                if (nearest != null && !mapMoved && mapArea.Contains(ev.mousePosition)) Tip(nearest, ev.mousePosition);
                // The scale, one square long.
                float unit = grid * mapScale; var bar = new Rect(mapArea.x + 20, mapArea.yMax - 22, unit, 2);
                Shape(new Rect(mapArea.x + 6, mapArea.yMax - 54, Mathf.Max(unit + 32, 420), 48), Skin.Panel);
                Fill(bar, Color.white); Fill(new Rect(bar.x, bar.y - 5, 2, 7), Color.white); Fill(new Rect(bar.xMax - 2, bar.y - 5, 2, 7), Color.white);
                GUI.Label(new Rect(bar.x, bar.y - 24, 90, 18), (grid / Measure.Long).ToString("0.##") + " " + Measure.LongName, small);
                Write(new Rect(bar.x + 90, bar.y - 24, 340, 18), "Wheel: zoom    Drag: move    Click: follow", small, Skin.Muted);
                MapButtons(fit, follow, less, more);
            }
            else if (ev.type == EventType.MouseUp && ev.button == 0 && mapHeld)
            {
                mapHeld = false;
                if (!mapMoved && nearest != null && mapArea.Contains(ev.mousePosition)) Follow(nearest);
                mapMoved = false; ev.Use();
            }
        }

        private static int LayerOf(Track k) => k.Kind == UnitKind.Building ? 0 : k.IsFlyer || k.Kind == UnitKind.Missile ? 2 : 1;

        private void MapButtons(Rect fit, Rect follow, Rect less, Rect more)
        {
            if (Button(fit, "Show all")) FitMap();
            if (Button(follow, "Keep centred", mapFollows)) mapFollows = !mapFollows;
            if (SignButton(less, "minus")) Zoom(1.5f, mapArea.center);
            if (SignButton(more, "plus")) Zoom(1f / 1.5f, mapArea.center);
        }

        private void Zoom(float by, Vector2 around)
        {
            float before = mapSpan;
            mapSpan = Mathf.Clamp(mapSpan * by, 400f, Mathf.Max(mapWhole, 5000f));
            // The place under the mouse stays under the mouse.
            var off = new Vector2(around.x - mapArea.center.x, mapArea.center.y - around.y) / mapArea.height;
            if (!mapFollows) mapMiddle += off * (before - mapSpan);
            mapScale = mapArea.height / mapSpan;
        }

        private void MapMouse(Event ev)
        {
            if (ev.type == EventType.ScrollWheel && mapArea.Contains(ev.mousePosition)) { Zoom(Mathf.Pow(1.12f, Mathf.Clamp(ev.delta.y, -6f, 6f)), ev.mousePosition); ev.Use(); return; }
            if (ev.type == EventType.MouseDown && ev.button <= 1 && mapArea.Contains(ev.mousePosition)) { mapHeld = true; mapMoved = false; mapGrabbed = ev.mousePosition; ev.Use(); return; }
            // Letting go outside the map or over a button still ends the drag.
            if (mapHeld && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && ev.type == EventType.Repaint) { mapHeld = false; mapMoved = false; return; }
            if (!mapHeld || ev.type != EventType.Repaint && ev.type != EventType.MouseDrag) return;
            var move = ev.mousePosition - mapGrabbed;
            if (!mapMoved && move.magnitude < 5f) return;
            mapMoved = true; mapFollows = false; mapGrabbed = ev.mousePosition;
            mapMiddle += new Vector2(-move.x, move.y) / mapScale;
            float edge = mapWhole * 0.6f; mapMiddle = new Vector2(Mathf.Clamp(mapMiddle.x, -edge, edge), Mathf.Clamp(mapMiddle.y, -edge, edge));
        }

        private void DrawPicture()
        {
            if (mapPicture == null) return;
            // Only the part inside the frame, because nothing else would cut it off.
            Vector2 a = OnMap(new Vec3(-mapSize.x / 2, 0, mapSize.y / 2)), b = OnMap(new Vec3(mapSize.x / 2, 0, -mapSize.y / 2));
            float x0 = Mathf.Max(a.x, mapArea.x), x1 = Mathf.Min(b.x, mapArea.xMax), y0 = Mathf.Max(a.y, mapArea.y), y1 = Mathf.Min(b.y, mapArea.yMax);
            if (x1 <= x0 || y1 <= y0) return;
            float u0 = (x0 - a.x) / (b.x - a.x), u1 = (x1 - a.x) / (b.x - a.x), v0 = 1f - (y1 - a.y) / (b.y - a.y), v1 = 1f - (y0 - a.y) / (b.y - a.y);
            var tex = mapPicture.texture; float w = tex.width, h = tex.height;
            var old = GUI.color; GUI.color = new Color(0.72f, 0.76f, 0.8f, 1f);
            GUI.DrawTextureWithTexCoords(new Rect(x0, y0, x1 - x0, y1 - y0), tex, new Rect((mapCut.x + u0 * mapCut.width) / w, (mapCut.y + v0 * mapCut.height) / h, (u1 - u0) * mapCut.width / w, (v1 - v0) * mapCut.height / h));
            GUI.color = old;
        }

        private void Grid(out float grid)
        {
            grid = 0.05f * Measure.Long; foreach (var g in new[] { 0.1f, 0.2f, 0.5f, 1f, 2f, 5f, 10f, 20f, 50f }) if (mapSpan / grid > 9f) grid = g * Measure.Long;
            var c = new Color(0.6f, 0.8f, 0.95f, 0.1f); float halfX = mapArea.width / 2 / mapScale, halfZ = mapSpan / 2;
            for (float g = Mathf.Ceil((mapMiddle.x - halfX) / grid) * grid; g < mapMiddle.x + halfX; g += grid) Fill(new Rect(OnMap(new Vec3(g, 0, 0)).x, mapArea.y, 1, mapArea.height), c);
            for (float g = Mathf.Ceil((mapMiddle.y - halfZ) / grid) * grid; g < mapMiddle.y + halfZ; g += grid) Fill(new Rect(mapArea.x, OnMap(new Vec3(0, 0, g)).y, mapArea.width, 1), c);
        }

        // ---- trails ----

        private readonly Vector2[] way = new Vector2[61];
        private void Trails()
        {
            if (ink == null) ink = new Material(U.FlatShader) { hideFlags = HideFlags.HideAndDontSave };
            if (!ink.SetPass(0)) return;
            GL.PushMatrix(); GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0); GL.Begin(GL.QUADS);
            Roads();
            foreach (var k in rec.Tracks)
            {
                bool missile = k.Kind == UnitKind.Missile;
                if (!missile && !k.IsFlyer || k.Samples.Count < 2 || time <= k.Start) continue;
                float newest = Mathf.Min(time, Mathf.Min(k.LastSample, k.End)), old = time - newest;
                // A missile keeps its whole path on the map, and that fades after it is gone.
                if (old > (missile ? 12f : 0.5f)) continue;
                float oldest = missile ? Mathf.Max(k.Start, newest - 180f) : Mathf.Max(k.Start, newest - 90f), fresh = missile ? 1f - old / 12f : 1f;
                var c = missile ? Color.Lerp(Palette.Of(k.Side), Color.white, 0.45f) : Palette.Of(k.Side);
                int n = Mathf.Clamp((int)((newest - oldest) * 1.5f), 2, 60); for (int i = 0; i <= n; i++) way[i] = OnMap(k.At(Mathf.Lerp(newest, oldest, i / (float)n)).Pos);
                // A dark edge below, so that the line stands out on snow and sea alike, and then the line itself, which stays readable to its old end.
                bool own = k == rig.Subject; float thick = missile ? 1.9f : own ? 3.4f : 2.7f;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 1; i <= n; i++)
                    {
                        float u = i / (float)n, solid = fresh * (missile ? 1f - 0.4f * u : 1f - 0.75f * u); var paint = pass == 0 ? new Color(0.01f, 0.02f, 0.03f, 0.65f * solid) : c; if (pass == 1) paint.a = solid;
                        Line(way[i - 1], way[i], pass == 0 ? thick + 2.4f : thick, paint);
                    }
                // Where it is headed: as far as it gets in the next twenty seconds.
                if (k.IsFlyer && old <= 0f && k.At(newest).Vel is Vec3 v && v.Length > 20f)
                {
                    var from = way[0]; var ahead = new Vector2(v.X, -v.Z) * (20f * mapScale); float far = ahead.magnitude; if (far < 1f) continue; ahead *= Mathf.Clamp(far, 26f, 160f) / far; from += ahead.normalized * 14f; c.a = 0.95f;
                    Line(from, way[0] + ahead, 3.6f, new Color(0.01f, 0.02f, 0.03f, 0.6f)); Line(from, way[0] + ahead, 1.6f, c);
                }
            }
            GL.End(); GL.PopMatrix();
        }

        private void Roads()
        {
            float clear = Mathf.Clamp01((70000f - mapSpan) / 40000f); if (clear <= 0f) return;
            var c = new Color(0.9f, 0.86f, 0.74f, 0.4f * clear); float thick = Mathf.Clamp(9f * mapScale, 1f, 6f);
            foreach (var road in roads)
            {
                var last = OnMap(new Vec3(road[0].x, 0, road[0].y));
                for (int i = 1; i < road.Length; i++)
                {
                    var next = OnMap(new Vec3(road[i].x, 0, road[i].y));
                    if (i < road.Length - 1 && (next - last).sqrMagnitude < 9f) continue;
                    Line(last, next, thick, c); last = next;
                }
            }
        }

        private void Line(Vector2 a, Vector2 b, float thick, Color c)
        {
            // Cut off at the frame.
            Vector2 run = b - a; float from = 0f, to = 1f;
            bool Cut(float way, float room)
            {
                if (Mathf.Abs(way) < 1e-6f) return room >= 0f;
                float at = room / way; if (way < 0f) from = Mathf.Max(from, at); else to = Mathf.Min(to, at);
                return from < to;
            }
            if (!Cut(-run.x, a.x - mapArea.x) || !Cut(run.x, mapArea.xMax - a.x) || !Cut(-run.y, a.y - mapArea.y) || !Cut(run.y, mapArea.yMax - a.y)) return;
            b = a + run * to; a += run * from;
            float s = Screen.width / W; a *= s; b *= s;
            var side = b - a; if (side.sqrMagnitude < 0.01f) return;
            side = new Vector2(-side.y, side.x).normalized * (thick * s * 0.5f);
            GL.Color(c); GL.Vertex3(a.x + side.x, a.y + side.y, 0); GL.Vertex3(b.x + side.x, b.y + side.y, 0); GL.Vertex3(b.x - side.x, b.y - side.y, 0); GL.Vertex3(a.x - side.x, a.y - side.y, 0);
        }

        // ---- icons ----

        private void DrawIcon(Track k, Core.Pose pose, Vector2 at)
        {
            var c = Palette.Of(k.Side); bool chosen = k == rig.Subject;
            bool flyer = k.IsFlyer, missile = k.Kind == UnitKind.Missile, house = k.Kind == UnitKind.Building;
            bool known = icons.TryGetValue(k.ModelKey, out var icon);
            // From far away hundreds of small icons would only make a blot.
            if (!known || (house || k.Kind == UnitKind.Vehicle) && mapSpan > 45000f)
            {
                if (house) { c.a = 0.85f; Fill(new Rect(at.x - 2.5f, at.y - 2.5f, 5f, 5f), new Color(0.02f, 0.03f, 0.05f, 0.7f)); Fill(new Rect(at.x - 1.5f, at.y - 1.5f, 3f, 3f), c); } else Mark(at, k, k.IsFlyer ? 15f : missile ? 9f : k.Kind == UnitKind.Vehicle ? 8f : 11f);
            }
            else
            {
                float near = Mathf.Clamp(Mathf.Pow(30000f / mapSpan, 0.25f), 0.8f, 1.7f);
                var size = Vector2.one * ((flyer ? 30f : missile ? 18f : 22f) * (icon.Size > 0.05f ? Mathf.Clamp(icon.Size, 0.5f, 2f) : 1f) * near);
                // Buildings have their true size on the ground, but never too small to see.
                if (house) { size = new Vector2(icon.Width, icon.Length) * mapScale; float grow = Mathf.Max(1f, 7f / Mathf.Max(0.1f, Mathf.Max(size.x, size.y))); size *= grow; c.a = 0.95f; }
                pose.Rot.ToAttitude(out _, out _, out float heading);
                // A dark rim keeps icons apart from the ground and from each other.
                if (!house) DrawSprite(icon.Picture, at, size * 1.3f, icon.Turns ? heading : 0f, new Color(0.02f, 0.04f, 0.06f, 0.9f));
                DrawSprite(icon.Picture, at, size, icon.Turns || house ? heading : 0f, c);
            }
            // Four corners in the color of the UI around the one that is followed.
            if (chosen) { float r = 21f, arm = 8f; foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) for (int pass = 0; pass < 2; pass++) { var ink = pass == 0 ? new Color(0.02f, 0.03f, 0.05f, 0.8f) : Skin.Accent; float t = pass == 0 ? 4f : 2f; Vector2 q = at + new Vector2(x * r, y * r); Fill(new Rect(x > 0 ? q.x - arm : q.x, q.y - t / 2, arm, t), ink); Fill(new Rect(q.x - t / 2, y > 0 ? q.y - arm : q.y, t, arm), ink); } }
            c.a = 1f;
            string name = flyer ? k.Player != "" ? k.Player : k.TypeLabel : missile ? mapSpan < 50000f ? k.TypeLabel : "" : k.Kind == UnitKind.Ship ? mapSpan < 60000f ? k.TypeLabel : "" : mapSpan < (house ? 5000f : 12000f) ? k.TypeLabel : "";
            if (name == "") return;
            names.Add(new Name { At = at, Of = k, Strong = chosen, Far = Vector2.Distance(at, mapArea.center), More = flyer && mapSpan < 90000f ? Height(pose.Pos.Y) : "" });
        }

        private readonly Dictionary<Sprite, Texture2D> cleaned = new Dictionary<Sprite, Texture2D>();

        /// <summary>
        /// A few of the game's icons are drawn on black instead of on nothing, and would be a black square on the map. Of those this makes a
        /// copy in which dark means see-through. Nothing for icons that are fine.
        /// </summary>
        private Texture2D Cleaned(Sprite s, Texture tex, Rect cut)
        {
            if (cleaned.TryGetValue(s, out var done)) return done;
            cleaned[s] = null; int w = Mathf.Clamp((int)cut.width, 1, 256), h = Mathf.Clamp((int)cut.height, 1, 256); var old = RenderTexture.active;
            var copy = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32); var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            try
            {
                Graphics.Blit(tex, copy, new Vector2(cut.width / tex.width, cut.height / tex.height), new Vector2(cut.x / tex.width, cut.y / tex.height));
                RenderTexture.active = copy; t.ReadPixels(new Rect(0, 0, w, h), 0, 0); var p = t.GetPixels32();
                if (OnBlack(p, w, h)) { t.SetPixels32(p); t.Apply(false); cleaned[s] = t; }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("An icon stays as it is: " + e.Message); }
            finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(copy); if (cleaned[s] == null) UnityEngine.Object.Destroy(t); }
            return cleaned[s];
        }

        /// <summary>Whether most of the edge of a picture is solid black. If so, its brightness becomes how solid it is.</summary>
        internal static bool OnBlack(Color32[] p, int w, int h)
        {
            int edge = 0, black = 0;
            for (int i = 0; i < p.Length; i++) { int x = i % w, y = i / w; if (x > 0 && y > 0 && x < w - 1 && y < h - 1) continue; edge++; var c = p[i]; if (c.a > 200 && c.r < 40 && c.g < 40 && c.b < 40) black++; }
            if (black < edge * 0.6f) return false;
            for (int i = 0; i < p.Length; i++) { var c = p[i]; int light = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); p[i] = new Color32(255, 255, 255, (byte)Mathf.Clamp((light - 24) * 255 / 160, 0, c.a)); }
            return true;
        }

        private void DrawSprite(Sprite s, Vector2 at, Vector2 size, float angle, Color c)
        {
            Texture tex = s.texture; if (tex == null) return;
            Rect cut; try { cut = s.textureRect; } catch (UnityException) { cut = new Rect(0, 0, tex.width, tex.height); }
            if (Cleaned(s, tex, cut) is Texture2D own && own != null) { tex = own; cut = new Rect(0, 0, own.width, own.height); }
            var before = GUI.matrix; var old = GUI.color; GUI.color = Skin.True(c);
            if (angle != 0f) GUI.matrix = before * Matrix4x4.Translate(at) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, angle)) * Matrix4x4.Translate(-at);
            GUI.DrawTextureWithTexCoords(new Rect(at.x - size.x / 2, at.y - size.y / 2, size.x, size.y), tex, new Rect(cut.x / tex.width, cut.y / tex.height, cut.width / tex.width, cut.height / tex.height));
            GUI.matrix = before; GUI.color = old;
        }

        private void Tip(Track k, Vector2 mouse)
        {
            var p = k.At(time); string line = k.Kind == UnitKind.Building ? k.Side : Speed(p.Vel.Length) + ", " + Height(p.Pos.Y);
            float w = Mathf.Max(text.CalcSize(new GUIContent(k.Label)).x, small.CalcSize(new GUIContent(line)).x) + 20;
            var r = new Rect(Mathf.Min(mouse.x + 16, mapArea.xMax - w), Mathf.Min(mouse.y + 16, mapArea.yMax - 50), w, 48);
            Shape(r, Skin.Panel); Write(new Rect(r.x + 10, r.y + 4, w, 22), k.Label, text, Palette.Of(k.Side)); Write(new Rect(r.x + 10, r.y + 26, w, 20), line, small, Skin.Muted);
        }
    }
}
