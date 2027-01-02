using System;
using System.Collections.Generic;
using System.Diagnostics;
using Debrief.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// The pictures of the puffs, painted inside the graphics card, where they are needed. The look comes from shaders/Assets/Billow.compute, which does the
    /// same as Billow. Only how bright the pictures are has to be known out here, and Billow finds that out from very small ones.
    /// </summary>
    internal sealed class Kiln : IDisposable
    {
        private const int Puffs = Billow.Shapes * Billow.Stages, Fires = Billow.Shapes * Billow.Burns;
        private static readonly int tileId = Shader.PropertyToID("Tile"), fineId = Shader.PropertyToID("Fine"), bigId = Shader.PropertyToID("Big"), cellId = Shader.PropertyToID("Cell"), levelId = Shader.PropertyToID("Level"), toSunId = Shader.PropertyToID("ToSun"), aheadId = Shader.PropertyToID("Ahead"), rightId = Shader.PropertyToID("Right"), upId = Shader.PropertyToID("Up"), sunLightId = Shader.PropertyToID("SunLight"), highId = Shader.PropertyToID("High"), lowId = Shader.PropertyToID("Low");

        private readonly Billow of; private readonly ComputeShader shader; private readonly int clear, lighten, march, cells, kindle, blast, taste;
        private ComputeBuffer noise, solid, lights, sums, rays; private int tile, big; private Vec3 sun; private bool gone;
        /// <summary>All puffs and flames in one picture, laid out like Billow.Paint.</summary>
        public RenderTexture Picture { get; private set; }
        /// <summary>The graphics card has forgotten the picture, which happens when it starts anew. It has to be painted again.</summary>
        public bool Lost => Picture != null && !Picture.IsCreated();

        /// <summary>Null when the graphics card cannot do it. Then the processor has to.</summary>
        public static Kiln Create(Billow of)
        {
            Kiln k = null;
            try
            {
                string no = !SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 50 ? "it is too old for that" : !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(Press.Canvas) ? "it cannot paint such pictures" : null;
                if (no == null) { k = new Kiln(of, Press.Pattern("Billow")); no = k.Trouble(); } if (no == null) { k.Load(); return k; } Plugin.Log.LogWarning("The graphics card cannot paint the smoke, so the processor does: " + no + ".");
            }
            catch (Exception e) { Plugin.Log.LogWarning("The graphics card cannot paint the smoke, so the processor does: " + e.Message); }
            k?.Dispose(); return null;
        }

        private Kiln(Billow of, ComputeShader pattern)
        {
            this.of = of; shader = UnityEngine.Object.Instantiate(pattern); shader.hideFlags = HideFlags.HideAndDontSave;
            clear = shader.FindKernel("Clear"); lighten = shader.FindKernel("Lighten"); march = shader.FindKernel("March"); cells = shader.FindKernel("Cells"); kindle = shader.FindKernel("Kindle"); blast = shader.FindKernel("Blast"); taste = shader.FindKernel("Taste");
        }
        private string Trouble() { foreach (int k in new[] { clear, lighten, march, cells, kindle, blast, taste }) if (!shader.IsSupported(k)) return "it does not know how to do a part of it"; return null; }

        private static ComputeBuffer Room(int count, int size) { var b = new ComputeBuffer(count, size); if (b.IsValid()) return b; b.Release(); throw new OutOfMemoryException("there is not enough room on it"); }

        /// <summary>What stays the same for the whole film: how dense the puffs are, and the noise that flames are made of.</summary>
        private void Load()
        {
            Unload(); var dense = of.Solid; int each = dense[0].Length; var table = Core.Grain.Table;
            noise = Room(table.Length, 4); noise.SetData(table); solid = Room(Puffs * each, 4); for (int k = 0; k < Puffs; k++) solid.SetData(dense[k], 0, k * each, each); lights = Room(Puffs * each, 8); sums = Room(Puffs * 3, 4);
            shader.SetBuffer(kindle, "Noise", noise); shader.SetBuffer(blast, "Noise", noise); shader.SetBuffer(lighten, "Solid", solid); shader.SetBuffer(march, "Solid", solid); shader.SetBuffer(lighten, "Lights", lights); shader.SetBuffer(march, "Lighted", lights);
            shader.SetBuffer(clear, "Sums", sums); shader.SetBuffer(march, "Sums", sums); shader.SetBuffer(cells, "Added", sums);
        }
        /// <summary>Forgets everything on the graphics card.</summary>
        private void Unload()
        {
            noise?.Release(); solid?.Release(); lights?.Release(); sums?.Release(); rays?.Release(); noise = solid = lights = sums = rays = null; tile = 0; sun = new Vec3(0, 0, 0); Drop();
        }
        private void Drop() { big = 0; if (Picture == null) return; Picture.Release(); UnityEngine.Object.Destroy(Picture); Picture = null; }

        private void Do(int kernel, int across, int deep) => shader.Dispatch(kernel, (across + 7) / 8, (across + 7) / 8, deep);
        private static Vector4 Four(Vec3 v, float w = 0f) => new Vector4(v.X, v.Y, v.Z, w);

        /// <summary>Makes everything the right size. A new picture gets its flames at once, and they stay in it: smoke is only painted over smoke.</summary>
        private void Ready(int size, int fine)
        {
            if (Lost) Load();
            if (tile != size) { rays?.Release(); rays = null; tile = 0; rays = Room(Puffs * size * size, 16); shader.SetBuffer(march, "Rays", rays); shader.SetBuffer(cells, "Seen", rays); tile = size; }
            shader.SetInt(tileId, size); shader.SetInt(fineId, fine); if (big == size * fine) return; Drop(); int now = size * fine;
            Picture = new RenderTexture(now * Billow.Across, now * Billow.Down, 0, Press.Canvas, RenderTextureReadWrite.Linear) { name = "Debrief smoke", hideFlags = HideFlags.HideAndDontSave, enableRandomWrite = true, useMipMap = true, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 1 };
            if (!Picture.Create()) throw new OutOfMemoryException("there is not enough room on it"); foreach (int k in new[] { cells, kindle, blast }) shader.SetTexture(k, "Canvas", Picture);
            // One at a time: Windows takes the graphics card away from whoever keeps it busy for too long at a stretch.
            shader.SetInt(bigId, now); for (int k = 0; k < Fires; k++) { shader.SetInt(cellId, k); Do(kindle, now, 1); Do(blast, now, 1); }
            big = now;
        }

        /// <summary>Does the same as Billow.Draw, into Picture. How bright it is comes from Billow.Mean as always.</summary>
        public void Paint(Vec3 ahead, Vec3 toSun, Vec3 shine, Vec3 high, Vec3 low, int size, int fine)
        {
            Ready(size, fine); var s = new Billow.Sight(ahead, toSun, shine, high, low);
            if (!(Vec3.Dot(toSun, sun) > 0.9998f)) { sun = toSun; shader.SetVector(toSunId, Four(toSun)); Do(lighten, 40, Puffs * 40 / 8); }
            shader.SetVector(aheadId, Four(s.Ahead)); shader.SetVector(rightId, Four(s.Right)); shader.SetVector(upId, Four(s.Up)); shader.SetVector(sunLightId, Four(s.Shine, s.Glow)); shader.SetVector(highId, Four(s.High)); shader.SetVector(lowId, Four(s.Low));
            shader.Dispatch(clear, 1, 1, 1); Do(march, size, Puffs); Do(cells, size, Billow.Lit); Picture.GenerateMips(); of.Gauge(ahead, toSun, shine, high, low);
        }

        public void Dispose() { if (gone) return; gone = true; Unload(); UnityEngine.Object.Destroy(shader); }

        // ---- trying it out ----

        /// <summary>Stands still until the graphics card has done all it was told to.</summary>
        private void Await() => AsyncGPUReadback.Request(sums).WaitForCompletion();

        /// <summary>Whether the graphics card paints puffs like the processor, for <see cref="Referee"/>. Null when it does.</summary>
        internal static string Fault()
        {
            var of = new Billow(); var kiln = Create(of); if (kiln == null) return "it cannot do it"; try { string told = Try(kiln, of, 64, 1, out bool fine); return fine ? null : told; } finally { kiln.Dispose(); }
        }

        /// <summary>Lets the processor and the graphics card paint the same puffs, and tells in words how far apart the results are, and how long both took.</summary>
        internal static string Compare()
        {
            Kiln kiln = null; var told = new List<string> { "Smoke from processor and graphics card:" };
            try
            {
                var watch = Stopwatch.StartNew(); var of = new Billow(); double shapes = watch.Elapsed.TotalMilliseconds; watch.Restart(); kiln = Create(of); if (kiln == null) return told[0] + " not possible, see the log"; told.Add("shaping the puffs " + shapes.ToString("0") + " ms, handing them over " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms");
                foreach (int fine in new[] { 1, 2 }) told.Add(Try(kiln, of, 128, fine, out _)); return string.Join("\n", told);
            }
            catch (Exception e) { told.Add("failed: " + e); return string.Join("\n", told); }
            finally { kiln?.Dispose(); }
        }

        private static string Try(Kiln kiln, Billow of, int size, int fine, out bool alike)
        {
            alike = false; Vec3 ahead = new Vec3(0.55f, -0.25f, 0.80f).Normalized, other = new Vec3(0.60f, -0.20f, 0.75f).Normalized, toSun = new Vec3(0.40f, 0.60f, 0.69f).Normalized, shine = new Vec3(1.30f, 1.20f, 1.05f), high = new Vec3(0.40f, 0.50f, 0.70f), low = new Vec3(0.20f, 0.19f, 0.17f); Texture2D sheet = null; int times = size < 100 ? 2 : 8;
            try
            {
                var watch = Stopwatch.StartNew(); double Lap() { double ms = watch.Elapsed.TotalMilliseconds; watch.Restart(); return ms; }
                of.Draw(other, toSun, shine, high, low, size, fine); double first = Lap(); of.Draw(ahead, toSun, shine, high, low, size, fine); double paints = Lap(); var full = (float[])of.Mean.Clone();
                int w = of.Tile * Billow.Across, h = of.Tile * Billow.Down; sheet = new Texture2D(w, h, TextureFormat.RGBAHalf, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; Lap(); sheet.SetPixelData(of.Paint, 0); sheet.Apply(true, false); double hands = Lap();
                kiln.Await(); Lap(); kiln.Paint(other, toSun, shine, high, low, size, fine); double told = Lap(); kiln.Await(); double firstCard = told + Lap(), busy = 0; for (int i = 0; i < times; i++) { var was = watch.Elapsed.TotalMilliseconds; kiln.Paint(i % 2 == 0 ? other : ahead, toSun, shine, high, low, size, fine); busy += watch.Elapsed.TotalMilliseconds - was; } kiln.Await(); double all = Lap();
                float mean = 0f; for (int l = 0; l < full.Length; l++) mean = Mathf.Max(mean, Mathf.Abs(of.Mean[l] / full[l] - 1f));

                var card = Press.Halves(kiln.Picture); if (card == null) return size + "x" + fine + ": the graphics card did not hand it over"; if (card.Length != of.Paint.Length) return size + "x" + fine + ": " + card.Length + " numbers instead of " + of.Paint.Length;
                int smoke = w * of.Tile * (Billow.Lit / Billow.Across) * 4; var real = new float[65536]; for (int i = 0; i < real.Length; i++) real[i] = Mathf.HalfToFloat((ushort)i);
                string smokes = Apart(of.Paint, card, 0, smoke, real, out bool a), fires = Apart(of.Paint, card, smoke, card.Length, real, out bool b), stands = kiln.Stands(sheet, out bool c); alike = a && b && c && mean < 0.01f;
                return size + " points, " + fine + " each: smoke " + smokes + "; flames " + fires + "; " + stands + "; brightness for the processor differs by " + (mean * 100f).ToString("0.00") + "% at most; the processor takes " + first.ToString("0") + " ms the first time, then " + paints.ToString("0.0") + " ms and " + hands.ToString("0.0") + " ms to hand it over; the graphics card " + firstCard.ToString("0") + " ms the first time, then " + (all / times).ToString("0.0") + " ms, of which the game waits " + (busy / times).ToString("0.0") + " ms";
            }
            finally { if (sheet != null) UnityEngine.Object.Destroy(sheet); }
        }

        /// <summary>How far the numbers from one place to another are apart, for red, green, blue and cover. Color counts as it is seen, too: where hardly anything is, it does not matter.</summary>
        private static string Apart(ushort[] a, ushort[] b, int from, int to, float[] real, out bool alike)
        {
            var sum = new double[4]; var level = new double[4]; var most = new float[4]; float seen = 0f; bool sane = true;
            for (int i = from; i < to; i += 4)
            {
                float cover = real[a[i + 3]]; for (int c = 0; c < 4; c++) { float p = real[a[i + c]], q = real[b[i + c]], d = Mathf.Abs(p - q); if (!(d < 1e6f)) { sane = false; continue; } sum[c] += d; level[c] += p; if (d > most[c]) most[c] = d; if (c < 3 && d * cover > seen) seen = d * cover; }
            }
            string words = ""; int n = Math.Max(1, (to - from) / 4); for (int c = 0; c < 4; c++) words += (c == 0 ? "" : ", ") + "rgba"[c] + " differs by " + (sum[c] / n).ToString("0.00000") + " on average (of " + (level[c] / n).ToString("0.000") + ") and " + most[c].ToString("0.0000") + " at most";
            alike = sane && seen < 0.02f && most[3] < 0.04f; for (int c = 0; c < 4; c++) alike &= sum[c] / n < 0.003;
            return words + ", color times cover by " + seen.ToString("0.0000") + " at most" + (sane ? "" : ", AND SOME ARE NO NUMBERS");
        }

        /// <summary>Whether the painted picture stands the same way up as the one from the processor, for a shader that draws with them. Also looks at a smaller copy.</summary>
        private string Stands(Texture2D sheet, out bool alike)
        {
            alike = true;
            const int across = 160, down = 208; var into = Room(across * down, 16); string words = "";
            try
            {
                foreach (int level in new[] { 0, 3 })
                {
                    var a = new Vector4[across * down]; var b = new Vector4[a.Length]; shader.SetInt(levelId, level); shader.SetBuffer(taste, "Tasted", into);
                    shader.SetTexture(taste, "Picture", sheet); shader.Dispatch(taste, across / 8, down / 8, 1); into.GetData(a); shader.SetTexture(taste, "Picture", Picture); shader.Dispatch(taste, across / 8, down / 8, 1); into.GetData(b);
                    double same = 0, turned = 0; for (int y = 0; y < down; y++) for (int x = 0; x < across; x++) { float d = a[y * across + x].w; same += Mathf.Abs(d - b[y * across + x].w); turned += Mathf.Abs(d - b[(down - 1 - y) * across + x].w); }
                    alike &= same * 4 < turned; words += (words == "" ? "" : ", ") + (level == 0 ? "" : "smaller copy ") + (same * 4 < turned ? "the right way up" : turned < same ? "UPSIDE DOWN" : "NOT THE SAME PICTURE") + " (" + (same / a.Length).ToString("0.00000") + " against " + (turned / a.Length).ToString("0.00000") + " turned over)";
                }
                return words;
            }
            finally { into.Release(); }
        }
    }
}
