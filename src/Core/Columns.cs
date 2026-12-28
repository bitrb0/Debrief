using System;
using System.IO;
using System.Text;

namespace Debrief.Core
{
    /// <summary>
    /// The movements of one block of a recording, sorted by what the numbers mean: all heights together, all flags together, and so on. Numbers of the
    /// same kind resemble each other, so the file gets much smaller than with everything mixed, and nothing is lost. In use since format 11.
    /// </summary>
    internal sealed class Columns
    {
        /// <summary>Who, what kind of step, and the six numbers of a place and a rotation.</summary>
        public const int Count = 8, Who = 0, Kind = 1, First = 2;
        private readonly MemoryStream[] streams = new MemoryStream[Count];
        public readonly BinaryWriter[] To = new BinaryWriter[Count]; public BinaryReader[] From = new BinaryReader[Count];
        /// <summary>The last one that moved. The next is mostly the one after it.</summary>
        public int Last;

        public Columns() { for (int i = 0; i < Count; i++) To[i] = new BinaryWriter(streams[i] = new MemoryStream()); }

        /// <summary>Everything of a block in one piece: how long the main part and each column are, and then those.</summary>
        public byte[] Pack(MemoryStream main, out int length)
        {
            var all = new MemoryStream(); var w = new BinaryWriter(all); w.Write((int)main.Length); foreach (var s in streams) w.Write((int)s.Length);
            w.Write(main.GetBuffer(), 0, (int)main.Length); foreach (var s in streams) { w.Write(s.GetBuffer(), 0, (int)s.Length); s.SetLength(0); }
            w.Flush(); Last = 0; length = (int)all.Length; return all.GetBuffer();
        }

        /// <returns>The main part. The columns are in From.</returns>
        public static BinaryReader Unpack(MemoryStream raw, out Columns columns)
        {
            var bytes = raw.ToArray(); var r = new BinaryReader(new MemoryStream(bytes)); columns = new Columns(); var sizes = new int[Count + 1]; for (int i = 0; i <= Count; i++) sizes[i] = r.ReadInt32();
            int at = 4 * (Count + 1); BinaryReader Next(int size) { if (size < 0 || size > bytes.Length - at) throw new InvalidDataException("A part of the recording is damaged."); var s = new BinaryReader(new MemoryStream(bytes, at, size), Encoding.UTF8); at += size; return s; }
            var main = Next(sizes[0]); for (int i = 0; i < Count; i++) columns.From[i] = Next(sizes[i + 1]); return main;
        }
    }
}
