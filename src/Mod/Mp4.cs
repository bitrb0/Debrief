using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Debrief
{
    /// <summary>
    /// Writes an MP4 file with the encoder that is part of Windows (Media Foundation), so nothing has to be installed. Pictures come in as NV12, sound as
    /// 16 bit stereo. All of it happens on a thread of its own. If Windows refuses something, Error says what, and the half-finished file is removed.
    /// </summary>
    internal sealed class Mp4 : IDisposable
    {
        public const int Rate = 48000;
        private readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>(4);
        private readonly Thread thread; private readonly string path; private string part; private readonly System.Collections.Generic.List<string> parts = new System.Collections.Generic.List<string>(); private readonly int width, height, fps; private readonly long bits;
        private volatile string error; private volatile bool done; private IntPtr writer; private uint video, audio; private bool hasSound, started; private long frames, heard;
        private readonly ConcurrentBag<byte[]> spare = new ConcurrentBag<byte[]>();

        public string Error => error;
        /// <summary>Whether the file is complete, or never will be.</summary>
        public bool Done => done;
        /// <summary>Whether the graphics card did the encoding.</summary>
        public bool Hardware { get; private set; }

        /// <summary>What was tried before it worked, for the log.</summary>
        public string Story { get; private set; } = "";
        /// <summary>Whether Windows would not take the sound.</summary>
        public bool Silenced { get; private set; }

        /// <param name="width">0 for a file with nothing but sound.</param> <param name="bits">Bits per second of the picture.</param>
        public Mp4(string path, int width, int height, int fps, long bits, bool sound)
        {
            // Windows tells the kind of file by its ending, so that stays at the end while it is being written.
            this.path = path; this.width = width; this.height = height; this.fps = fps; this.bits = bits; hasSound = sound;
            thread = new Thread(Run) { IsBackground = true, Name = "Debrief MP4" }; thread.Start();
        }

        /// <summary>Room for one picture. Used again after it was written.</summary>
        public byte[] Sheet() => spare.TryTake(out var b) ? b : new byte[width * height * 3 / 2];

        /// <summary>The next picture. Waits when the encoder is behind.</summary>
        public void Picture(byte[] nv12) { if (error == null) Give(() => { long since = Bench.Now; Write(video, nv12, nv12.Length, frames * 10000000L / fps, (frames + 1) * 10000000L / fps); Bench.Beside(Bench.Stage.Encoding, since); frames++; spare.Add(nv12); }); }

        /// <summary>The next piece of sound, both sides in turn.</summary>
        public void Sound(short[] both, int count)
        {
            if (error != null || count <= 0) return; var raw = new byte[count * 2]; Buffer.BlockCopy(both, 0, raw, 0, raw.Length);
            Give(() => { if (!hasSound) return; long n = count / 2; Write(audio, raw, raw.Length, heard * 10000000L / Rate, (heard + n) * 10000000L / Rate); heard += n; });
        }

        /// <summary>No more is coming. Done tells when the file is ready.</summary>
        public void Finish() { if (!jobs.IsAddingCompleted) jobs.CompleteAdding(); }
        private volatile bool dropped;
        /// <summary>Stops and removes what there is.</summary>
        public void Drop() { dropped = true; Finish(); }
        public void Dispose() => Drop();
        public bool Wait(int milliseconds) => thread.Join(milliseconds);

        private void Give(Action job) { try { while (!jobs.TryAdd(job, 200)) if (done || error != null) return; } catch (InvalidOperationException) { } }

        private void Run()
        {
            bool com = false, up = false;
            try
            {
                com = CoInitializeEx(IntPtr.Zero, 0) >= 0; Try(MFStartup(0x00020070, 0), "starting Windows' video encoder"); up = true;
                // Windows' own encoder first, because its pictures are the ones everybody knows, and next to drawing it costs hardly any time. The one of the graphics card is there for what that refuses.
                Exception first = null;
                bool wanted = hasSound;
                for (int i = 0; i < 8 && !started; i++)
                {
                    // A film without sound is better than none. It says so in the end.
                    if (i == 4) { if (!wanted || width == 0) break; hasSound = false; }
                    try { bool card = i % 2 == 1; Open(card, i % 4 >= 2); Hardware = card; Silenced = wanted && !hasSound; } catch (Exception e) when (!(e is DllNotFoundException)) { first = first ?? e; Story += "[" + i + "] " + e.Message + " "; Shut(); }
                }
                if (!started) throw first;
                foreach (var job in jobs.GetConsumingEnumerable()) { if (dropped) break; job(); }
                if (!dropped) Try(Call<Plain>(writer, 11)(writer), "finishing the file");
                Shut();
                if (!dropped) { if (File.Exists(path)) File.Delete(path); File.Move(part, path); }
            }
            catch (DllNotFoundException) { error = "This Windows has no video encoder. On an \"N\" edition of Windows it comes with the free Media Feature Pack, under Optional features in Windows Settings."; }
            catch (Exception e) { error = e.Message; }
            finally
            {
                Shut(); try { if (up) MFShutdown(); if (com) CoUninitialize(); } catch (Exception) { }
                foreach (var p in parts) for (int i = 0; i < 10; i++) try { if (File.Exists(p)) File.Delete(p); break; } catch (Exception) { Thread.Sleep(50); }
                done = true; try { jobs.CompleteAdding(); while (jobs.TryTake(out _)) { } } catch (ObjectDisposedException) { }
            }
        }

        /// <param name="bare">Leaves out everything that an encoder may be picky about.</param>
        private void Open(bool hardware, bool bare)
        {
            // Windows lets go of a file only some time after a failed attempt, so each attempt has its own.
            part = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + ".unfinished" + (parts.Count > 0 ? parts.Count.ToString() : "") + ".mp4"); parts.Add(part); if (File.Exists(part)) File.Delete(part); IntPtr how = IntPtr.Zero, to = IntPtr.Zero, from = IntPtr.Zero;
            try
            {
                Try(MFCreateAttributes(out how, 2), "the settings"); Number(how, Hard, hardware ? 1u : 0u); Number(how, Unhurried, 1u);
                Try(MFCreateSinkWriterFromURL(part, IntPtr.Zero, how, out writer), "making the file");
                if (width > 0)
                {
                Try(MFCreateMediaType(out to), "the video format"); Id(to, Major, VideoKind); Id(to, Sub, H264); Number(to, BitRate, (uint)Math.Min(bits, 400000000L)); if (!bare) Number(to, Profile, 100u); Shape(to, bare);
                Try(Call<Add>(writer, 3)(writer, to, out video), "a picture of " + width + " x " + height);
                Try(MFCreateMediaType(out from), "the picture format"); Id(from, Major, VideoKind); Id(from, Sub, Nv12); if (!bare) Number(from, Stride, (uint)width); Shape(from, bare);
                Try(Call<Take>(writer, 4)(writer, video, from, IntPtr.Zero), "a picture of " + width + " x " + height + " at " + fps + " frames a second");
                }
                Free(ref to); Free(ref from);
                if (hasSound)
                {
                    Try(MFCreateMediaType(out to), "the sound format"); Id(to, Major, AudioKind); Id(to, Sub, Aac); Number(to, Width, 16); Number(to, Samples, Rate); Number(to, Channels, 2); Number(to, PerSecond, 24000);
                    Try(Call<Add>(writer, 3)(writer, to, out audio), "the sound");
                    Try(MFCreateMediaType(out from), "the sound format"); Id(from, Major, AudioKind); Id(from, Sub, Pcm); Number(from, Width, 16); Number(from, Samples, Rate); Number(from, Channels, 2); Number(from, Block, 4); Number(from, PerSecond, Rate * 4);
                    Try(Call<Take>(writer, 4)(writer, audio, from, IntPtr.Zero), "the sound");
                }
                Try(Call<Plain>(writer, 5)(writer), "beginning to write");
                started = true;
            }
            finally { Free(ref how); Free(ref to); Free(ref from); }
        }

        /// <summary>The colors of today's screens. Without this a player has to guess, and some guess wrong.</summary>
        private void Shape(IntPtr type, bool bare)
        {
            Pair(type, Size, width, height); Pair(type, Frames, fps, 1); Pair(type, Pixel, 1, 1); Number(type, Lines, 2); if (bare) return; Number(type, Matrix, 1); Number(type, Primaries, 2); Number(type, Curve, 5); Number(type, Range, 2);
        }

        private void Write(uint stream, byte[] raw, int count, long from, long to)
        {
            if (!started || error != null) return; IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
            try
            {
                Try(MFCreateMemoryBuffer((uint)count, out buffer), "memory"); Try(Call<LockIt>(buffer, 3)(buffer, out var at, out _, out _), "memory"); Marshal.Copy(raw, 0, at, count); Try(Call<Plain>(buffer, 4)(buffer), "memory"); Try(Call<Int>(buffer, 6)(buffer, (uint)count), "memory");
                Try(MFCreateSample(out sample), "memory"); Try(Call<Put>(sample, 42)(sample, buffer), "memory"); Try(Call<Long>(sample, 36)(sample, from), "the time"); Try(Call<Long>(sample, 38)(sample, to - from), "the time");
                Try(Call<Hand>(writer, 6)(writer, stream, sample), width > 0 && stream == video ? "a picture" : "a piece of sound");
            }
            finally { Free(ref sample); Free(ref buffer); }
        }

        private void Shut() { started = false; Free(ref writer); }
        private static void Free(ref IntPtr o) { if (o == IntPtr.Zero) return; Marshal.Release(o); o = IntPtr.Zero; }
        private static void Try(int result, string what)
        {
            if (result >= 0) return; uint code = unchecked((uint)result);
            throw new IOException(code == 0x80070070 ? "The disk is full." : code == 0x80070005 || code == 0x80070003 ? "Windows does not allow a file in that folder." : "Windows' video encoder stopped at " + what + " (code " + code.ToString("X8") + ").");
        }

        // The objects of Windows are lists of functions. Calling them by their place in the list works in every kind of .NET, which cannot be said of the comfortable way.
        private static T Call<T>(IntPtr o, int place) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), place * IntPtr.Size));
        private static void Number(IntPtr o, Guid key, uint value) => Try(Call<SetInt>(o, 21)(o, ref key, value), "a setting");
        private static void Pair(IntPtr o, Guid key, int a, int b) => Try(Call<SetLong>(o, 22)(o, ref key, (ulong)(uint)a << 32 | (uint)b), "a setting");
        private static void Id(IntPtr o, Guid key, Guid value) => Try(Call<SetId>(o, 24)(o, ref key, ref value), "a setting");

        private const CallingConvention Std = CallingConvention.StdCall;
        [UnmanagedFunctionPointer(Std)] private delegate int Plain(IntPtr me);
        [UnmanagedFunctionPointer(Std)] private delegate int Int(IntPtr me, uint value);
        [UnmanagedFunctionPointer(Std)] private delegate int Long(IntPtr me, long value);
        [UnmanagedFunctionPointer(Std)] private delegate int Put(IntPtr me, IntPtr what);
        [UnmanagedFunctionPointer(Std)] private delegate int Add(IntPtr me, IntPtr type, out uint index);
        [UnmanagedFunctionPointer(Std)] private delegate int Take(IntPtr me, uint index, IntPtr type, IntPtr settings);
        [UnmanagedFunctionPointer(Std)] private delegate int Hand(IntPtr me, uint index, IntPtr sample);
        [UnmanagedFunctionPointer(Std)] private delegate int LockIt(IntPtr me, out IntPtr at, out uint most, out uint now);
        [UnmanagedFunctionPointer(Std)] private delegate int SetInt(IntPtr me, ref Guid key, uint value);
        [UnmanagedFunctionPointer(Std)] private delegate int SetLong(IntPtr me, ref Guid key, ulong value);
        [UnmanagedFunctionPointer(Std)] private delegate int SetId(IntPtr me, ref Guid key, ref Guid value);

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr nothing, uint how);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint how);
        [DllImport("mfplat.dll")] private static extern int MFShutdown();
        [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(out IntPtr made, uint room);
        [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr made);
        [DllImport("mfplat.dll")] private static extern int MFCreateSample(out IntPtr made);
        [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(uint size, out IntPtr made);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr stream, IntPtr settings, out IntPtr made);

        private static Guid Media(uint kind) => new Guid(kind, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);
        private static readonly Guid VideoKind = Media(0x73646976), AudioKind = Media(0x73647561), H264 = Media(0x34363248), Nv12 = Media(0x3231564E), Pcm = Media(1), Aac = Media(0x1610),
            Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), BitRate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Lines = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            Size = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), Frames = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), Pixel = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"),
            Matrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"), Primaries = new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935"), Curve = new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93"), Range = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"),
            Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Samples = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Width = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            Block = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), PerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Hard = new Guid("a634a91c-822b-41b9-a494-4de4643612b0"), Unhurried = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
    }
}
