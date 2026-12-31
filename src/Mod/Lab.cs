using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Listens to everything the game plays while the sound of a film is recorded. The loudspeakers stay silent meanwhile.</summary>
    internal sealed class Microphone : MonoBehaviour
    {
        /// <summary>Whether a recording is on. Then no sound may take its own way past the listener.</summary>
        public static bool On;
        public volatile SoundTape Tape;
        private void OnAudioFilterRead(float[] data, int channels) { var t = Tape; if (t == null) return; t.Add(data, channels); Array.Clear(data, 0, data.Length); }
    }

    /// <summary>
    /// Makes finished pictures out of the raw ones, on a thread of its own, and hands them to the file. The order in which the raw ones arrive does not
    /// matter: each has a number.
    /// </summary>
    internal sealed class Lab
    {
        private struct Raw { public byte[] Bytes; public int Kind; public long Picture; public int Pass; public float Bright; }   // kind: 0 a pass, 1 the instruments on black, 2 on white, 3 a picture that the graphics card has finished
        private readonly Darkroom room; private readonly Pieces file; private readonly Grade grade; private readonly long pictures;
        private readonly SortedDictionary<long, Raw> early = new SortedDictionary<long, Raw>(); private readonly BlockingCollection<(long No, Raw Of)> inbox = new BlockingCollection<(long, Raw)>(); private readonly ConcurrentBag<byte[]> spare = new ConcurrentBag<byte[]>(); private readonly Thread thread;
        private long next, given; private volatile string error; private volatile bool over; private byte[] black, white; private long done; private int waiting; private volatile bool flipOver;
        public string Error => error ?? file.Error;
        public bool Over => over;
        /// <summary>How many pictures are finished.</summary>
        public long Finished => Interlocked.Read(ref done);
        /// <summary>How many raw pictures wait for their turn.</summary>
        public int Waiting => waiting;
        /// <summary>The instruments arrive upside down.</summary>
        public bool FlipOver { set => flipOver = value; }

        /// <param name="from">How many pictures there are already.</param>
        public Lab(Darkroom room, Pieces file, Grade grade, long pictures, long from) { this.room = room; this.file = file; this.grade = grade; this.pictures = pictures; done = from; over = from >= pictures; if (over) return; thread = new Thread(Run) { IsBackground = true, Name = "Debrief pictures" }; thread.Start(); }

        public byte[] Sheet(int size) => spare.TryTake(out var b) && b.Length == size ? b : new byte[size];
        public long Number() => given++;
        public void Pass(long no, byte[] bytes, long picture, int pass, float bright) => Give(no, new Raw { Bytes = bytes, Picture = picture, Pass = pass, Bright = bright });
        public void Glass(long no, byte[] bytes, bool onWhite) => Give(no, new Raw { Bytes = bytes, Kind = onWhite ? 2 : 1 });
        /// <summary>A picture that came finished from the graphics card. It only has to go into the file, in the order of the numbers.</summary>
        public void Ready(long no, byte[] nv12, long picture) => Give(no, new Raw { Bytes = nv12, Kind = 3, Picture = picture });
        /// <summary>Room for a finished picture. It is used again once the picture is in the file.</summary>
        public byte[] Paper() => file.Sheet();
        private void Give(long no, Raw r) { Interlocked.Increment(ref waiting); try { inbox.Add((no, r)); } catch (InvalidOperationException) { } }
        public void Stop() { if (!inbox.IsAddingCompleted) inbox.CompleteAdding(); }

        private void Run()
        {
            try
            {
                foreach (var (no, raw) in inbox.GetConsumingEnumerable())
                {
                    early[no] = raw; while (early.TryGetValue(next, out var r)) { early.Remove(next); next++; Work(r); Interlocked.Decrement(ref waiting); } if (Interlocked.Read(ref done) >= pictures) break;
                }
            }
            catch (Exception e) { error = e.ToString(); }
            over = true;
        }

        private void Work(Raw r)
        {
            long since = Bench.Now; if (r.Kind == 1) { black = r.Bytes; return; } if (r.Kind == 2) { white = r.Bytes; return; }
            if (r.Kind == 3) { file.Picture(r.Bytes); Bench.Beside(Bench.Stage.Handing, since); Interlocked.Increment(ref done); return; }
            room.Add(r.Bytes, r.Pass); Bench.Beside(Bench.Stage.Adding, since); spare.Add(r.Bytes); if (r.Pass < room.Passes - 1) return;
            byte[] glass = null; if (black != null && white != null) { if (Darkroom.Layer(black, white)) glass = black; if (glass != null && flipOver) Flip(glass, room.InW * 4); }
            var sheet = file.Sheet(); since = Bench.Now; room.Finish(sheet, grade, r.Picture, glass, r.Bright); Bench.Beside(Bench.Stage.Finishing, since); since = Bench.Now; file.Picture(sheet); Bench.Beside(Bench.Stage.Handing, since); if (black != null) spare.Add(black); if (white != null) spare.Add(white); black = white = null; Interlocked.Increment(ref done);
        }

        private static void Flip(byte[] b, int line) { var t = new byte[line]; for (int a = 0, z = b.Length - line; a < z; a += line, z -= line) { Buffer.BlockCopy(b, a, t, 0, line); Buffer.BlockCopy(b, z, b, a, line); Buffer.BlockCopy(t, 0, b, z, line); } }
    }
}
