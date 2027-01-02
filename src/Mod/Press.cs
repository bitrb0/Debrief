using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Debrief.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Debrief
{
    /// <summary>
    /// The darkroom inside the graphics card. It adds up the passes and finishes pictures where they were drawn, so only finished pictures have to travel
    /// back. The look comes from shaders/Assets/Darkroom.compute, which does the same as Darkroom.
    /// </summary>
    internal sealed class Press : IDisposable
    {
        /// <summary>One finished picture on its way back.</summary>
        private sealed class Sheet { public ComputeBuffer Of; public long Number; public bool Out, Early, Failed; public AsyncGPUReadbackRequest Asked; public Action<NativeArray<byte>, bool> Done; public NativeArray<byte> Kept; }
        private const int Sheets = 5;
        private static readonly int picture = Shader.PropertyToID("Picture"), turn = Shader.PropertyToID("Turn"), flipped = Shader.PropertyToID("Flipped"), glazed = Shader.PropertyToID("Glazed"), brightness = Shader.PropertyToID("Bright"), chance = Shader.PropertyToID("Seed"), sheet = Shader.PropertyToID("Sheet"), soft = Shader.PropertyToID("Soft"), softer = Shader.PropertyToID("Softer"), reach = Shader.PropertyToID("Reach"), upward = Shader.PropertyToID("Upward");

        private readonly Darkroom room; private readonly ComputeShader shader; private readonly List<ComputeBuffer> mine = new List<ComputeBuffer>(); private readonly Sheet[] ring = new Sheet[Sheets]; private int first, taken; private long given; private bool gone;
        private readonly int clear, add, black, white, shrink, smear, join, finish; private int softW, softH; private bool shines, onBlack, onWhite; private ComputeBuffer glowA, glowB, glowC;

        /// <summary>Null when the graphics card cannot do it. Then the processor has to.</summary>
        public static Press Create(Darkroom room, Grade grade)
        {
            Press p = null;
            try
            {
                string no = !SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 50 ? "it is too old for that" : !SystemInfo.supportsAsyncGPUReadback ? "it cannot hand anything back in time" : QualitySettings.activeColorSpace != ColorSpace.Linear ? "the game counts light differently" : room.W % 4 != 0 ? "the video is " + room.W + " wide" : null;
                if (no == null) { p = new Press(room, Pattern("Darkroom")); no = p.Trouble(); } if (no == null) { p.Load(grade); return p; } Plugin.Log.LogWarning("The graphics card cannot finish the pictures, so the processor does: " + no + ".");
            }
            catch (Exception e) { Plugin.Log.LogWarning("The graphics card cannot finish the pictures, so the processor does: " + e.Message); }
            p?.Dispose(); return null;
        }

        private static readonly Dictionary<string, ComputeShader> patterns = new Dictionary<string, ComputeShader>();
        /// <summary>Pictures that a shader writes into. On Vulkan they have to be exactly what the packed shaders name, which is whole numbers instead of half ones.</summary>
        internal static RenderTextureFormat Canvas => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf;

        /// <summary>Hands back such a picture as halves, for comparing.</summary>
        internal static ushort[] Halves(RenderTexture of)
        {
            bool fine = of.format == RenderTextureFormat.ARGBFloat; var q = AsyncGPUReadback.Request(of, 0, fine ? TextureFormat.RGBAFloat : TextureFormat.RGBAHalf); q.WaitForCompletion(); if (q.hasError) return null; if (!fine) return q.GetData<ushort>().ToArray();
            var data = q.GetData<float>(); var to = new ushort[data.Length]; for (int i = 0; i < to.Length; i++) to[i] = Mathf.FloatToHalf(data[i]); return to;
        }

        /// <summary>One of the shaders that come with Debrief, by the name of its file. Never null: when it is not there, that is an error with the reason in it.</summary>
        internal static ComputeShader Pattern(string name)
        {
            if (patterns.Count == 0) using (var packed = typeof(Press).Assembly.GetManifestResourceStream("Shaders.debrief"))
            {
                if (packed == null) throw new FileNotFoundException("this build of Debrief comes without the shaders for it"); var bytes = new MemoryStream(); packed.CopyTo(bytes); var bundle = AssetBundle.LoadFromMemory(bytes.ToArray()); if (bundle == null) throw new InvalidDataException("the game does not take the shaders");
                try { foreach (var s in bundle.LoadAllAssets<ComputeShader>()) { s.hideFlags = HideFlags.HideAndDontSave; patterns[s.name] = s; } } finally { bundle.Unload(false); }
            }
            return patterns.TryGetValue(name, out var found) && found != null ? found : throw new InvalidDataException("the shader " + name + " is missing");
        }

        private Press(Darkroom room, ComputeShader of)
        {
            this.room = room; shader = UnityEngine.Object.Instantiate(of); shader.hideFlags = HideFlags.HideAndDontSave;
            clear = shader.FindKernel("Clear"); add = shader.FindKernel("Add"); black = shader.FindKernel("InkOnBlack"); white = shader.FindKernel("InkOnWhite"); shrink = shader.FindKernel("Shrink"); smear = shader.FindKernel("Smear"); join = shader.FindKernel("Join"); finish = shader.FindKernel("Finish");
        }
        private string Trouble() { foreach (int k in new[] { clear, add, black, white, shrink, smear, join, finish }) if (!shader.IsSupported(k)) return "it does not know how to do a part of it"; return null; }

        private ComputeBuffer Room(int count, int size) { var b = new ComputeBuffer(count, size); mine.Add(b); if (!b.IsValid()) throw new OutOfMemoryException("there is not enough room on it"); return b; }

        /// <summary>Everything that stays the same for the whole film.</summary>
        private void Load(Grade grade)
        {
            int w = room.W, h = room.H, all = w + h; softW = (w + 7) / 8; softH = (h + 7) / 8; var mix = room.Of(grade); var (left, bottom, pitch) = room.Window; var tones = room.Curve(grade); shines = mix.Shine > 0f;
            var at = Room(all * room.Passes, 4); var weight = Room(all * room.Passes, 4); for (int p = 0; p < room.Passes; p++) { var (cols, across) = room.Across(p); var (rows, down) = room.Down(p); at.SetData(cols, 0, p * all, w); at.SetData(rows, 0, p * all + w, h); weight.SetData(across, 0, p * all, w); weight.SetData(down, 0, p * all + w, h); }
            var curve = Room(tones.Length, 4); curve.SetData(tones); var sums = Room(w * h, 16); var ink = Room(room.InW * room.InH, 4); glowA = Room(softW * softH, 16); glowB = Room(softW * softH, 16); glowC = Room(softW * softH, 16); for (int i = 0; i < Sheets; i++) ring[i] = new Sheet { Of = Room(w * h * 3 / 8, 4) };

            void Count(string name, int v) => shader.SetInt(name, v); void Value(string name, float v) => shader.SetFloat(name, v);
            Count("W", w); Count("H", h); Count("InW", room.InW); Count("InH", room.InH); Count("SoftW", softW); Count("SoftH", softH); Count("Fine", tones.Length - 2); Count("Bar", mix.Bar); Count("Cinema", mix.Cinema ? 1 : 0);
            Value("Left", left); Value("Bottom", bottom); Value("Pitch", pitch); Value("Shine", mix.Shine); Value("Tinge", mix.Tinge); Value("Corners", mix.Corners); Value("Grain", mix.Grain); shader.SetVector("Gain", new Vector4(mix.Red, mix.Green, mix.Blue, 0f));
            shader.SetBuffer(clear, "Sums", sums); shader.SetBuffer(add, "Sums", sums); shader.SetBuffer(add, "At", at); shader.SetBuffer(add, "Weight", weight); shader.SetBuffer(black, "Ink", ink); shader.SetBuffer(white, "Ink", ink);
            shader.SetBuffer(shrink, "Added", sums); shader.SetBuffer(shrink, "Softer", glowA); shader.SetBuffer(join, "Core", glowA); shader.SetBuffer(join, "Soft", glowC); shader.SetBuffer(join, "Softer", glowB);
            // The finish looks at everything, also at what this film does not use. A place without anything in it would stop it.
            shader.SetBuffer(finish, "Sums", sums); shader.SetBuffer(finish, "Curve", curve); shader.SetBuffer(finish, "Glass", ink); shader.SetBuffer(finish, "Soft", glowB); Do(clear, w, h);
        }

        private void Do(int kernel, int across, int down) => shader.Dispatch(kernel, (across + 7) / 8, (down + 7) / 8, 1);

        /// <summary>Lets a kernel read a picture. As long as the graphics card may still draw into the picture, it would only see black.</summary>
        private void Look(int kernel, RenderTexture at, int across, int down)
        {
            var was = RenderTexture.active; if (was != null) RenderTexture.active = null; shader.SetTexture(kernel, picture, at); Do(kernel, across, down); if (was != null) RenderTexture.active = was;
        }

        /// <summary>Adds one pass. The picture can be drawn over right afterwards.</summary>
        public void Add(RenderTexture raw, int pass) { shader.SetInt(turn, pass); Look(add, raw, room.W, room.H); }

        /// <summary>The instruments for the picture that is being added up, first drawn on black, then on white.</summary>
        /// <param name="flip">They arrive upside down.</param>
        public void Glass(RenderTexture pane, bool white, bool flip)
        {
            shader.SetInt(flipped, flip ? 1 : 0); Look(white ? this.white : black, pane, room.InW, room.InH); onWhite = white && onBlack; onBlack |= !white;
        }

        /// <summary>Makes the finished picture and starts afresh. The bytes are only there while done runs. Pictures arrive in the order they were asked for.</summary>
        /// <param name="bright">0 for black, 1 as it is.</param>
        public void Finish(long picture, float bright, Action<NativeArray<byte>, bool> done)
        {
            while (taken == Sheets) Await(); if (shines) Glow();
            var s = ring[(first + taken) % Sheets]; taken++; long number = s.Number = ++given; s.Done = done; s.Out = true; s.Early = s.Failed = false;
            // Whole numbers all the way, or the grain would stand still late in a long film.
            shader.SetInt(chance, unchecked((int)(uint)(picture * 2654435761L))); shader.SetInt(glazed, onBlack && onWhite ? 1 : 0); shader.SetFloat(brightness, Mathf.Min(1f, bright)); shader.SetBuffer(finish, sheet, s.Of); Do(finish, room.W / 4, room.H / 2); onBlack = onWhite = false;
            s.Asked = AsyncGPUReadback.Request(s.Of, q => Arrived(s, number, q));
        }

        /// <summary>The light of very bright spots, spread out softly. Three times a plain average is as good as a soft lens.</summary>
        private void Glow()
        {
            Do(shrink, softW, softH); int near = Math.Max(1, softW / 160), wide = Math.Max(2, softW / 28); for (int k = 0; k < 2; k++) { Smear(glowA, glowB, near, false); Smear(glowB, glowA, near, true); }
            Smear(glowA, glowB, wide, false); Smear(glowB, glowC, wide, true); for (int k = 0; k < 2; k++) { Smear(glowC, glowB, wide, false); Smear(glowB, glowC, wide, true); } Do(join, softW, softH);
        }
        private void Smear(ComputeBuffer from, ComputeBuffer to, int r, bool up) { shader.SetBuffer(smear, soft, from); shader.SetBuffer(smear, softer, to); shader.SetInt(reach, r); shader.SetInt(upward, up ? 1 : 0); Do(smear, softW, softH); }

        /// <summary>Stands still until the oldest picture is there.</summary>
        private void Await() { var s = ring[first]; long number = s.Number; s.Asked.WaitForCompletion(); Arrived(s, number, s.Asked); }

        /// <summary>A picture is there. It may be told twice, once by Unity and once by Await, and only the first time counts.</summary>
        private void Arrived(Sheet s, long number, AsyncGPUReadbackRequest q)
        {
            if (gone || !s.Out || s.Number != number) return; s.Out = false; s.Failed = q.hasError; var data = s.Failed ? default : q.GetData<byte>();
            // Should one overtake another, it waits here, because Unity takes the bytes away again.
            if (s != ring[first]) { if (!s.Failed) s.Kept = new NativeArray<byte>(data, Allocator.Persistent); s.Early = true; return; }
            Hand(s, data);
            while (!gone && taken > 0 && ring[first].Early) { var next = ring[first]; next.Early = false; var kept = next.Kept; next.Kept = default; Hand(next, kept); if (kept.IsCreated) kept.Dispose(); }
        }
        private void Hand(Sheet s, NativeArray<byte> data)
        {
            first = (first + 1) % Sheets; taken--; var done = s.Done; s.Done = null; bool failed = s.Failed; try { done(data, failed); } catch (Exception e) { Plugin.Log.LogError("A finished picture was not taken: " + e); }
        }

        public void Dispose()
        {
            if (gone) return; gone = true; foreach (var s in ring) { if (s == null) continue; if (s.Out) s.Asked.WaitForCompletion(); s.Out = false; s.Done = null; if (s.Kept.IsCreated) s.Kept.Dispose(); s.Kept = default; }
            foreach (var b in mine) b.Release(); mine.Clear(); UnityEngine.Object.Destroy(shader);
        }

        // ---- trying it out ----

        /// <summary>Whether the graphics card finishes pictures like the processor, for <see cref="Referee"/>. Null when it does.</summary>
        internal static string Fault()
        {
            string told = Try("plain", 490, 220, 320, 180, 3, new Grade(), false, out bool fine); if (!fine) return told;
            told = Try("everything", 490, 220, 320, 180, 2, new Grade { Look = FilmLook.Golden, Glow = 0.6f, Corners = 0.5f, Warmth = 0.3f, Exposure = 0.1f, Contrast = 0.2f, Saturation = 0.15f, Bars = 2.39f }, true, out fine); return fine ? null : told;
        }

        /// <summary>Gives the same made-up pictures to the processor and to the graphics card, and tells in words how far apart the results are.</summary>
        internal static string Compare(int w, int h)
        {
            w = Math.Max(64, w & ~3); h = Math.Max(36, h & ~1); int inW = w * 3 / 2, inH = h * 5 / 4; var told = new List<string> { "Processor and graphics card, " + w + "x" + h + ", in steps of 256:", Try("plain", inW, inH, w, h, 6, new Grade(), false, out _) };
            foreach (FilmLook look in Enum.GetValues(typeof(FilmLook))) told.Add(Try(look + " with everything", inW, inH, w, h, 4, new Grade { Look = look, Glow = 0.6f, Corners = 0.5f, Warmth = 0.3f, Exposure = 0.1f, Contrast = 0.2f, Saturation = 0.15f, Bars = 2.39f }, (int)look % 2 == 1, out _));
            told.Add(Try("one pass", w, h, w, h, 1, new Grade(), false, out _)); told.Add(Try("small screen", w / 2 + 6, h / 2, w, h, 6, new Grade { Glow = 0.3f }, true, out _)); return string.Join("\n", told);
        }

        /// <summary>Three pictures in a row: one with instruments, one without them and darker, and one that has to be black.</summary>
        private static string Try(string name, int inW, int inH, int w, int h, int passes, Grade grade, bool flip, out bool alike)
        {
            alike = false;
            var room = new Darkroom(inW, inH, w, h, passes); var press = Create(room, grade); if (press == null) return name + ": not possible, see the log"; RenderTexture raw = null, pane = null; Texture2D rawOf = null, paneOf = null;
            try
            {
                raw = new RenderTexture(inW, inH, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear); raw.Create(); pane = new RenderTexture(inW, inH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); pane.Create(); rawOf = new Texture2D(inW, inH, TextureFormat.RGBAHalf, false, true); paneOf = new Texture2D(inW, inH, TextureFormat.RGBA32, false, false);
                var half = new ushort[256]; for (int i = 0; i < 256; i++) half[i] = Mathf.FloatToHalf(Mathf.GammaToLinearSpace(i / 255f)); var bytes = new byte[inW * inH * 4]; var light = new ushort[bytes.Length]; var (onBlack, onWhite) = Instruments(inW, inH);
                foreach (bool white in new[] { false, true }) { paneOf.SetPixelData(flip ? Turned(white ? onWhite : onBlack, inW * 4) : white ? onWhite : onBlack, 0); paneOf.Apply(false); Graphics.CopyTexture(paneOf, pane); press.Glass(pane, white, flip); }
                bool any = Darkroom.Layer(onBlack, onWhite); var a = new byte[w * h * 3 / 2]; var b = new byte[a.Length]; var brights = new[] { 1f, 0.6f, 0f }; var numbers = new[] { 7L, 20000001L, 5000000000L }; string failed = null, words = ""; var luma = new Apart(); var chroma = new Apart(); bool dark = true;
                for (int n = 0; n < 3; n++)
                {
                    for (int p = 0; p < passes; p++) { Paint(bytes, inW, inH, n * 100 + p); for (int i = 0; i < bytes.Length; i++) light[i] = half[bytes[i]]; rawOf.SetPixelData(light, 0); rawOf.Apply(false); Graphics.CopyTexture(rawOf, raw); press.Add(raw, p); room.Add(bytes, p); }
                    room.Finish(a, grade, numbers[n], n == 0 && any ? onBlack : null, brights[n]); press.Finish(numbers[n], brights[n], (data, bad) => { if (bad) failed = "the graphics card did not hand it over"; else if (data.Length != b.Length) failed = data.Length + " bytes instead of " + b.Length; else data.CopyTo(b); });
                    while (press.taken > 0) press.Await(); if (failed != null) return name + ": " + failed;
                    if (n < 2) { luma.Take(a, b, 0, w, h, 1); chroma.Take(a, b, w * h, w / 2, h / 2, 2); } else for (int i = 0; i < b.Length; i++) dark &= b[i] == (i < w * h ? 16 : 128);
                }
                alike = dark && luma.Near && chroma.Near; words = name + ": brightness " + luma.Tell() + "; color " + chroma.Tell() + "; faded out it is " + (dark ? "black" : "NOT BLACK"); return room.Of(grade).Grain > 0f ? words + " (this look has grain, which differs)" : words;
            }
            finally { press.Dispose(); foreach (var t in new Texture[] { raw, pane, rawOf, paneOf }) if (t != null) { (t as RenderTexture)?.Release(); UnityEngine.Object.Destroy(t); } }
        }

        /// <summary>How far two pictures are apart. Averaged over blocks, because noise is different each time and cancels out there.</summary>
        private sealed class Apart
        {
            private double sum, shift; private long count; private int most; private double block;
            /// <param name="colors">How many numbers in turn there are for each place.</param>
            public void Take(byte[] a, byte[] b, int from, int w, int h, int colors)
            {
                for (int c = 0; c < colors; c++) for (int by = 0; by < h; by += 16) for (int bx = 0; bx < w; bx += 16)
                        {
                            int here = 0, n = 0; for (int y = by; y < Math.Min(h, by + 16); y++) for (int x = bx; x < Math.Min(w, bx + 16); x++) { int i = from + (y * w + x) * colors + c, d = b[i] - a[i]; here += d; n++; sum += Math.Abs(d); most = Math.Max(most, Math.Abs(d)); }
                            shift += here; count += n; if (n >= 64) block = Math.Max(block, Math.Abs(here / (double)n));
                        }
            }
            /// <summary>Whether nobody could tell them apart. Only for looks without grain.</summary>
            public bool Near => count > 0 && most <= 3 && block <= 0.5 && Math.Abs(shift / count) <= 0.1;
            public string Tell() => "differs by " + (sum / count).ToString("0.000") + " on average and " + most + " at most, blocks of 16 by " + block.ToString("0.000") + " at most, all of it by " + (shift / count).ToString("+0.000;-0.000;0.000");
        }

        /// <summary>Slopes of color, noise, and a few very bright spots that move. Nothing in it is the same upside down.</summary>
        private static void Paint(byte[] to, int w, int h, int moment)
        {
            uint r = (uint)moment * 747796405u + 1u; float big = h * 0.06f; var spots = new[] { (w * 0.3f + moment % 100 * 2f, h * 0.25f), (w * 0.7f, h * 0.8f - moment % 100), (w * 0.99f, h * 0.55f) };
            for (int y = 0, i = 0; y < h; y++) for (int x = 0; x < w; x++, i += 4)
                {
                    r ^= r << 13; r ^= r >> 17; r ^= r << 5; int n = (int)(r & 31); to[i] = (byte)(x * 200 / w + n); to[i + 1] = (byte)(y * 200 / h + n); to[i + 2] = (byte)((w - x) * 90 / w + y * 90 / h + n); to[i + 3] = 255;
                    foreach (var (sx, sy) in spots) if ((x - sx) * (x - sx) + (y - sy) * (y - sy) < big * big) { to[i] = 255; to[i + 1] = 250; to[i + 2] = 235; }
                }
        }

        /// <summary>A solid plate, a bar that lets half of the picture through, and a line that only adds light.</summary>
        private static (byte[], byte[]) Instruments(int w, int h)
        {
            var black = new byte[w * h * 4]; var white = new byte[black.Length];
            for (int y = 0, i = 0; y < h; y++) for (int x = 0; x < w; x++, i += 4)
                {
                    int kind = x > w / 8 && x < w / 3 && y > h / 8 && y < h / 3 ? 1 : x > w / 2 && y > h / 2 && y < h * 5 / 8 ? 2 : Math.Abs(x - y) < 3 ? 3 : 0;
                    for (int c = 0; c < 3; c++) { black[i + c] = (byte)(kind == 1 ? 40 + c * 60 : kind == 2 ? 90 - c * 20 : kind == 3 && c == 1 ? 120 : 0); white[i + c] = (byte)(kind == 1 ? 40 + c * 60 : kind == 2 ? 200 - c * 5 : 255); }
                }
            return (black, white);
        }
        private static byte[] Turned(byte[] b, int row) { var t = new byte[b.Length]; for (int at = 0; at < b.Length; at += row) Buffer.BlockCopy(b, at, t, b.Length - row - at, row); return t; }
    }
}
