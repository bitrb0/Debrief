using System;
using System.Collections.Generic;
using System.Diagnostics;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// Paints vapor inside the graphics card. A haar is mist that drifts in from the sea. Where the droplets are comes from Mist.Make, and how they look from
    /// shaders/Assets/Mist.compute, which does the same as Mist.Shade and Mist.March. The finished picture stays on the card, so nothing has to wait for it.
    /// </summary>
    internal sealed class Haar : IDisposable
    {
        /// <summary>So many rows of a picture are painted in one go. One huge piece of work could take a slow card so long that Windows stops it.</summary>
        private const int Band = 128;
        private readonly ComputeShader shader; private readonly int metres, facing, rows, columns, shade, march; private readonly List<ComputeBuffer> mine = new List<ComputeBuffer>(); private readonly ComputeBuffer skin, lines, word; private readonly float[] row = new float[Mist.Lengths]; private static readonly uint[] blank = new uint[6];
        private ComputeBuffer far, faces, strips, cuts; private readonly Action<AsyncGPUReadbackRequest> heard; private AsyncGPUReadbackRequest asked; private bool asking, gone; private int points;

        /// <summary>Null when the graphics card cannot do it. Then the processor has to.</summary>
        public static Haar Create()
        {
            Haar h = null;
            try
            {
                string no = !SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 50 ? "it is too old for that" : !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(Press.Canvas) ? "it cannot write into such a picture" : null;
                if (no == null) { h = new Haar(); foreach (int k in new[] { h.metres, h.facing, h.rows, h.columns, h.shade, h.march }) if (!h.shader.IsSupported(k)) no = "it does not know how to do a part of it"; } if (no == null) return h; Plugin.Log.LogWarning("The graphics card cannot paint the vapor, so the processor does: " + no + ".");
            }
            catch (Exception e) { Plugin.Log.LogWarning("The graphics card cannot paint the vapor, so the processor does: " + e.Message); }
            h?.Dispose(); return null;
        }

        private Haar()
        {
            shader = UnityEngine.Object.Instantiate(Press.Pattern("Mist")); shader.hideFlags = HideFlags.HideAndDontSave; heard = Heard;
            try
            {
                metres = shader.FindKernel("Metres"); facing = shader.FindKernel("Facing"); rows = shader.FindKernel("Rows"); columns = shader.FindKernel("Columns"); shade = shader.FindKernel("Shade"); march = shader.FindKernel("March");
                var noise = Room(Grain.Table.Length, 4); noise.SetData(Grain.Table); skin = Room(2 * Mist.Spots, 4); lines = Room(Mist.Lengths, 4); word = Room(blank.Length, 4); var light = Room(Mist.Cells, 8);
                foreach (int k in new[] { shade, march }) { shader.SetBuffer(k, "Noise", noise); shader.SetBuffer(k, "Skin", skin); shader.SetBuffer(k, "Lines", lines); } shader.SetBuffer(metres, "Word", word); shader.SetBuffer(shade, "Shadows", light); shader.SetBuffer(march, "Shadowed", light);
            }
            catch { Dispose(); throw; }
        }

        private ComputeBuffer Room(int count, int size) { var b = new ComputeBuffer(count, size); mine.Add(b); if (!b.IsValid()) throw new OutOfMemoryException("there is not enough room on it"); return b; }

        /// <summary>Room for everything in between. All aircraft share it, because the card does one thing after the other. It only ever grows.</summary>
        private void Grow(int tile)
        {
            int all = tile * tile; shader.SetInt("Tile", tile); if (cuts != null && cuts.count >= all) return;
            foreach (var b in new[] { far, faces, strips, cuts }) if (b != null) { mine.Remove(b); b.Release(); } far = faces = strips = cuts = null; far = Room(all, 4); faces = Room(all, 4); strips = Room(all, 20); cuts = Room(all, 16);
            shader.SetBuffer(metres, "Metre", far); shader.SetBuffer(facing, "Far", far); shader.SetBuffer(facing, "Faces", faces); shader.SetBuffer(rows, "Far", far); shader.SetBuffer(rows, "Faced", faces); shader.SetBuffer(rows, "Strips", strips);
            // A kernel may look at everything, also at what this picture does not need. A place without anything in it would stop it.
            shader.SetBuffer(columns, "Far", far); shader.SetBuffer(columns, "Faced", faces); shader.SetBuffer(columns, "Stripped", strips); shader.SetBuffer(columns, "Cuts", cuts); shader.SetBuffer(march, "Far", far); shader.SetBuffer(march, "Parting", cuts);
        }

        private void Do(int kernel, int across, int down) => shader.Dispatch(kernel, (across + 7) / 8, (down + 7) / 8, 1);
        private void Place(string name, Vec3 v) => shader.SetVector(name, new Vector4(v.X, v.Y, v.Z, 0f));

        /// <summary>A picture for the mist of one aircraft: behind the aircraft on the left, in front of it on the right.</summary>
        public static RenderTexture Picture(int tile)
        {
            var p = new RenderTexture(tile * 2, tile, 0, Press.Canvas, RenderTextureReadWrite.Linear) { name = "Debrief vapor", hideFlags = HideFlags.HideAndDontSave, enableRandomWrite = true, useMipMap = false, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (p.Create()) return p; UnityEngine.Object.Destroy(p); throw new OutOfMemoryException("there is no room for a picture on it");
        }

        /// <summary>Works out how far away the aircraft is from what <see cref="Depth"/> has drawn. The next picture is painted with it.</summary>
        /// <param name="one">How far away the mark on the left is, and the one on the right.</param> <param name="end">Farther away than this nothing counts.</param>
        /// <param name="tell">Lets <see cref="Depth"/> know a little later how it went.</param>
        public void Measure(RenderTexture flat, int tile, float one, float two, float end, bool tell)
        {
            Grow(tile); tell &= !asking && SystemInfo.supportsAsyncGPUReadback; if (tell) word.SetData(blank); shader.SetInt("Tell", tell ? 1 : 0); shader.SetFloat("One", one); shader.SetFloat("Two", two); shader.SetFloat("End", end);
            // As long as the graphics card may still draw into the picture, a kernel would only see black.
            var was = RenderTexture.active; if (was != null) RenderTexture.active = null; shader.SetTexture(metres, "Distance", flat); Do(metres, tile, tile); if (was != null) RenderTexture.active = was;
            if (tell) { asking = true; points = tile * tile; asked = AsyncGPUReadback.Request(word, heard); }
        }
        private void Heard(AsyncGPUReadbackRequest q)
        {
            asking = false; if (gone || q.hasError) return; var d = q.GetData<uint>(); var f = q.GetData<float>(); Depth.Heard(d[1] != 0 ? d[0] / (float)points : -1f, f[2], f[3], f[4], f[5]);
        }

        /// <summary>Brings the distances from the processor, for the test.</summary>
        private void Take(float[] solid, int tile) { Grow(tile); far.SetData(solid, 0, 0, tile * tile); }
        /// <summary>Waits for the distances, for the test.</summary>
        internal void Distances(float[] into) => far.GetData(into, 0, 0, into.Length);

        /// <summary>Does what Mist.Shade and Mist.March do. The picture is ready for everything that is drawn from now on.</summary>
        /// <param name="known">Whether the distances of the aircraft were measured right before.</param> <param name="to">From <see cref="Picture"/>.</param>
        public void Paint(Mist mist, Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, Mist.Window w, Mist.Glow g, int tile, bool known, RenderTexture to)
        {
            Grow(tile); var m = mist.State; int rim = Mist.RimOf(tile); bool layered = m.Sheet > 0f || m.Rope > 0f; void Value(string name, float v) => shader.SetFloat(name, v);
            if (m.Sheet > 0f) { skin.SetData(m.Strong, 0, 0, Mist.Spots); skin.SetData(m.Grain, 0, Mist.Spots, Mist.Spots); } if (layered) { mist.Lines(row); lines.SetData(row); }
            Value("X1", m.Half); Value("Za", m.Front); Value("Zb", m.Back); Value("Sheet", m.Sheet); Value("Rope", m.Rope); Value("Cone", m.Cone); Value("RopeFrom", m.RopeFrom); Value("RopeFar", m.RopeFar); Value("RopeSkin", m.RopeSkin); Value("RopeTail", m.RopeTail); Value("Moment", m.Moment); Value("Own", m.Own);
            Value("Size", m.Size); Value("Thickness", m.Thick); Value("Rear", m.Rear); Value("Egg", m.Egg); Value("Tail", m.Tail); Value("TailAt", m.TailAt); Value("TailSize", m.TailSize); Value("Wet", m.Wet); Value("Layer", m.Layer); Value("LayerWay", m.LayerWay); Value("LumpWay", m.LumpWay); Value("WispWay", m.WispWay); Value("Tear", m.Tear); Value("Lift", m.Lift); Value("Most", m.Most); Value("Cold", m.Cold);
            Place("Low", mist.Low); Place("High", mist.High); Place("Ahead", m.Air.Ahead); Place("Side", m.Air.Side); Place("Over", m.Air.Over); Place("Up", m.Air.Up); Place("Eye", eye); Place("ToRight", right); Place("ToTop", over); Place("ToFront", ahead);
            Place("ToSun", g.ToSun); Place("ToSky", g.Up); Place("SunLight", g.Sun); Place("HighLight", g.High); Place("LowLight", g.Low); shader.SetVector("Frame", new Vector4(w.L, w.B, (w.R - w.L) / tile, (w.T - w.B) / tile));
            shader.SetInt("Known", known ? 1 : 0); shader.SetInt("Layered", layered ? 1 : 0); shader.SetInt("Rim", rim);
            shader.Dispatch(shade, 11, 6, 11); if (known) { if (layered) Do(facing, tile, tile); Do(rows, tile, tile); Do(columns, tile, tile); }
            shader.SetTexture(march, "Paint", to); for (int from = 0; from < tile; from += Band) { shader.SetInt("Band", from); Do(march, tile, Math.Min(Band, tile - from)); }
        }

        public void Dispose()
        {
            if (gone) return; gone = true; if (asking) asked.WaitForCompletion(); foreach (var b in mine) b.Release(); mine.Clear(); UnityEngine.Object.Destroy(shader);
        }

        // ---- trying it out ----

        /// <summary>Whether the graphics card paints vapor like the processor, for <see cref="Referee"/>. Null when it does.</summary>
        internal static string Fault()
        {
            var card = Create(); if (card == null) return "it cannot do it"; var to = Picture(192);
            try
            {
                var o = Outline.Usual(16f); var mist = Dampest(o, new Damp { Sheet = 0.6f, Rope = 0.6f, Tip = 0.5f, Cone = 0.8f, Swift = 0.8f, Lift = 0.5f });
                string told = Try(card, mist, o, new Vec3(4f, 26f, -9f), new Vec3(0f, 0f, 0f), new Vec3(0.4f, 0.7f, -0.5f), 192, true, to, out bool fine); if (!fine) return told; told = Try(card, mist, o, new Vec3(34f, 4f, 5f), new Vec3(0f, 0.5f, 0f), new Vec3(-0.8f, 0.3f, 0.2f), 192, false, to, out fine); return fine ? null : told;
            }
            finally { card.Dispose(); to.Release(); UnityEngine.Object.Destroy(to); }
        }

        /// <summary>Gives the same made-up aircraft and mist to the processor and to the graphics card, and tells in words how far apart the pictures are.</summary>
        internal static string Compare()
        {
            if (!SystemInfo.supportsAsyncGPUReadback) return "Vapor: the graphics card cannot hand pictures back, so they were not compared"; var card = Create(); if (card == null) return "Vapor: not possible on the graphics card, see the log"; var pictures = new Dictionary<int, RenderTexture>();
            try
            {
                var told = new List<string> { "Vapor by the processor and by the graphics card:" }; told.Add(Depth.Compare(card)); var o = Outline.Usual(16f); foreach (int tile in new[] { 192, 512 }) pictures[tile] = Picture(tile);
                var kinds = new[] { ("sheets", new Damp { Sheet = 0.8f, Swift = 0.3f, Lift = 0.6f }), ("sheets, ropes and tips", new Damp { Sheet = 0.7f, Rope = 0.8f, Tip = 0.6f, Lift = 1f }), ("ropes alone", new Damp { Rope = 1f, Lift = 1f }), ("cone", new Damp { Cone = 1f, Swift = 1f }), ("all of it", new Damp { Sheet = 0.6f, Rope = 0.6f, Tip = 0.5f, Cone = 0.8f, Swift = 0.8f, Lift = 0.5f }) };
                var eyes = new[] { ("above", new Vec3(4f, 26f, -9f), new Vec3(0f, 0f, 0f), new Vec3(0.4f, 0.7f, -0.5f)), ("below", new Vec3(-5f, -24f, 4f), new Vec3(0f, 0f, 0f), new Vec3(0.3f, -0.6f, 0.5f)), ("the side", new Vec3(34f, 4f, 5f), new Vec3(0f, 0.5f, 0f), new Vec3(-0.8f, 0.3f, 0.2f)), ("close by", new Vec3(4f, 3f, -13f), new Vec3(-0.5f, 0.5f, 0f), new Vec3(0.2f, 0.5f, 0.8f)), ("inside", new Vec3(1.8f, 0.9f, -1.5f), new Vec3(2.6f, 1f, 6f), new Vec3(0.2f, 0.7f, 0.6f)) };
                bool warm = false; foreach (var (name, damp) in kinds)
                {
                    var mist = Dampest(o, damp);
                    foreach (var (from, eye, at, sun) in eyes) foreach (int tile in new[] { 192, 512 })
                    {
                        // The very first one also has to wait until everything is ready to run.
                        if (!warm) { Try(card, mist, o, eye, at, sun, tile, true, pictures[tile], out _); warm = true; }
                        told.Add(name + ", seen from " + from + ", " + tile + ": " + Try(card, mist, o, eye, at, sun, tile, true, pictures[tile], out _));
                    }
                    told.Add(name + ", seen from below, distance not known, 192: " + Try(card, mist, o, eyes[1].Item2, eyes[1].Item3, eyes[1].Item4, 192, false, pictures[192], out _));
                }
                return string.Join("\n", told);
            }
            catch (Exception e) { return "Vapor could not be compared: " + e; }
            finally { card.Dispose(); foreach (var p in pictures.Values) { p.Release(); UnityEngine.Object.Destroy(p); } if (!Filming.On) Depth.Destroy(); }
        }

        /// <summary>The air is not damp everywhere, so this looks for a moment with much mist.</summary>
        private static Mist Dampest(Outline o, Damp d)
        {
            var mist = new Mist(); float best = -1f, when = 0f; void Make(float t) { var air = Slipstream.Level(t); air.Rough = 0.4f; mist.Make(o, d, t, 3, air); }
            for (int i = 0; i < 16; i++) { float t = 100f + i * 3.7f, sum = 0f; Make(t); for (float x = -4f; x <= 4f; x += 1f) for (float y = -3.8f; y <= 4f; y += 0.7f) for (float z = -8f; z <= 5f; z += 1f) sum += mist.Thick(x, y, z, false); if (sum > best) { best = sum; when = t; } }
            Make(when); return mist;
        }

        private static float[] whole;
        private static string Try(Haar card, Mist mist, Outline o, Vec3 eye, Vec3 at, Vec3 sun, int tile, bool known, RenderTexture to, out bool alike)
        {
            alike = false; var ahead = (at - eye).Normalized; var right = Vec3.Cross(Math.Abs(ahead.Y) > 0.9f ? new Vec3(0f, 0f, 1f) : new Vec3(0f, 1f, 0f), ahead).Normalized; var over = Vec3.Cross(ahead, right); if (!mist.Frame(eye, right, over, ahead, 1f, 0.6f, out var w)) return "not in the picture";
            var glow = new Mist.Glow { ToSun = sun.Normalized, Up = new Vec3(0f, 1f, 0f), Sun = new Vec3(3f, 2.8f, 2.5f), High = new Vec3(0.3f, 0.4f, 0.6f), Low = new Vec3(0.12f, 0.11f, 0.1f) }; var solid = known ? Solid(o, eye, right, over, ahead, w, tile) : null; var a = new ushort[tile * tile * 8];
            var watch = Stopwatch.StartNew(); mist.Shade(glow.ToSun, glow.Up); mist.March(eye, right, over, ahead, w, glow, tile, solid, a); double hand = watch.Elapsed.TotalMilliseconds;
            if (known) card.Take(solid, tile); watch.Restart(); card.Paint(mist, eye, right, over, ahead, w, glow, tile, known, to); double asked = watch.Elapsed.TotalMilliseconds; var b = Press.Halves(to); double back = watch.Elapsed.TotalMilliseconds;
            if (b == null) return "THE GRAPHICS CARD DID NOT HAND IT OVER"; if (b.Length != a.Length) return b.Length + " NUMBERS INSTEAD OF " + a.Length;
            if (whole == null) { var all = new float[65536]; for (int i = 0; i < all.Length; i++) all[i] = Mathf.HalfToFloat((ushort)i); whole = all; }
            long count = 0, off = 0, none = 0; double cover = 0, light = 0, turned = 0; float mostCover = 0f, mostLight = 0f; int row = tile * 8;
            for (int y = 0; y < tile; y++) for (int x = 0; x < row; x += 4)
            {
                int i = y * row + x; float p = whole[a[i + 3]], s = whole[b[i + 3]]; turned += Math.Abs(p - whole[b[(tile - 1 - y) * row + x + 3]]); if (p <= 0f && s <= 0f) continue; count++; float d = Math.Abs(p - s); if (!(d <= 2f)) { none++; continue; }
                cover += d; mostCover = Math.Max(mostCover, d); if (d > 0.05f) off++; float l = 0f; for (int c = 0; c < 3; c++) l = Math.Max(l, Math.Abs(whole[a[i + c]] * p - whole[b[i + c]] * s)); if (!(l < 1e6f)) { none++; continue; } light += l; mostLight = Math.Max(mostLight, l);
            }
            string times = "; processor " + hand.ToString("0.0") + " ms, graphics card " + back.ToString("0.0") + " ms with handing it back, of which " + asked.ToString("0.0") + " to ask for it"; if (count == 0) return "no mist in it" + times; alike = none == 0 && cover * 2 <= turned && cover / count < 0.003 && light / count < 0.01 && mostCover < 0.1f && off <= count / 1000;
            return "solidity differs by " + (cover / count).ToString("0.00000") + " on average and " + mostCover.ToString("0.000") + " at most, light by " + (light / count).ToString("0.00000") + " and " + mostLight.ToString("0.000") + ", " + (100.0 * off / count).ToString("0.000") + "% of " + count + " points with mist are off by more than 0.05, " + (cover <= turned ? "the right way up" : "UPSIDE DOWN") + (none > 0 ? ", " + none + " POINTS ARE NOT NUMBERS" : "") + times;
        }

        /// <summary>A simple aircraft: flat wings, a long body and a fin, by how far ahead they are at every point.</summary>
        private static float[] Solid(Outline o, Vec3 eye, Vec3 right, Vec3 over, Vec3 ahead, Mist.Window w, int tile)
        {
            var to = new float[tile * tile]; float dx = (w.R - w.L) / tile, dy = (w.T - w.B) / tile, root = o.X[0], tip = o.X[o.X.Length - 1];
            for (int y = 0; y < tile; y++) for (int x = 0; x < tile; x++)
            {
                var way = ahead + right * (w.L + (x + 0.5f) * dx) + over * (w.B + (y + 0.5f) * dy); float near = 1e9f;
                if (Math.Abs(way.Y) > 1e-5f) { float d = -eye.Y / way.Y; if (d > 0.1f) { float ax = Math.Abs(eye.X + way.X * d), z = eye.Z + way.Z * d; if (ax < tip) { var (_, front, back, _) = o.At((ax - root) / (tip - root)); if (z < front && z > back) near = d; } } }
                void Egg(Vec3 at, Vec3 size) { Vec3 p = new Vec3((eye.X - at.X) / size.X, (eye.Y - at.Y) / size.Y, (eye.Z - at.Z) / size.Z), v = new Vec3(way.X / size.X, way.Y / size.Y, way.Z / size.Z); float a = Vec3.Dot(v, v), b = Vec3.Dot(p, v), c = Vec3.Dot(p, p) - 1f, r = b * b - a * c; if (r <= 0f) return; float d = (-b - (float)Math.Sqrt(r)) / a; if (d > 0.1f && d < near) near = d; }
                Egg(new Vec3(0f, 0f, 0f), new Vec3(0.95f, 0.9f, 8f)); Egg(new Vec3(0f, 1.4f, -6f), new Vec3(0.12f, 1.8f, 1.5f)); to[y * tile + x] = near;
            }
            return to;
        }
    }
}
