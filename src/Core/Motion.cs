using System;
using System.IO;

namespace Debrief.Core
{
    /// <summary>
    /// Packs the movement of one thing. Most things keep doing what they were doing, so only the difference from that is
    /// written, in as few bytes as it needs. Positions are exact to 1/256 metre, the precision the game itself has a few
    /// dozen kilometres out, and rotations to about 0.02 degrees. Each block of a file starts afresh.
    /// </summary>
    internal sealed class Motion
    {
        private const float Grid = 256f;
        private const byte Held = 0x80, Fresh = 0x40, Turned = 0x20;
        private readonly int[] at = new int[6], pace = new int[6], next = new int[6];
        private byte largest; private bool any; private int block = -1;

        /// <summary>From format 11 on each kind of number has a stream of its own.</summary>
        public void Write(Columns c, int inBlock, Vec3 pos, Quat rot, SampleFlags flags, float heldUntil)
        {
            next[0] = Snap(pos.X); next[1] = Snap(pos.Y); next[2] = Snap(pos.Z);
            ReplayFile.PackRotation(rot, out byte which, out short x, out short y, out short z); next[3] = Coarse(x); next[4] = Coarse(y); next[5] = Coarse(z);
            bool held = !float.IsNaN(heldUntil), fresh = !any || inBlock != block, turned = fresh || which != largest; var w = c.To[Columns.Kind];
            w.Write((byte)((byte)flags | (held ? Held : 0) | (fresh ? Fresh : 0) | (turned ? Turned : 0))); if (held) w.Write(heldUntil); Begin(held, fresh, turned); if (turned) w.Write(which);
            for (int i = 0; i < 6; i++) { Put(c.To[Columns.First + i], next[i] - at[i] - pace[i]); Move(i, next[i], fresh || turned && i > 2); }
            largest = which; any = true; block = inBlock;
        }

        /// <param name="c">The columns to read from, or nothing for a recording from before format 11, which has it all in one row.</param>
        public Sample Read(BinaryReader r, Columns c, out float heldUntil)
        {
            if (c != null) r = c.From[Columns.Kind]; byte bits = r.ReadByte(); bool held = (bits & Held) != 0, fresh = (bits & Fresh) != 0, turned = (bits & Turned) != 0;
            if (!fresh && !any) throw new InvalidDataException("A movement in the recording has no beginning.");
            heldUntil = held ? r.ReadSingle() : float.NaN;
            Begin(held, fresh, turned);
            if (turned) largest = r.ReadByte();
            for (int i = 0; i < 6; i++) Move(i, unchecked(at[i] + pace[i] + Get(c != null ? c.From[Columns.First + i] : r)), fresh || turned && i > 2);
            any = true;
            return new Sample { Flags = (SampleFlags)(bits & 0x1F), Pos = new Vec3(at[0] / Grid, at[1] / Grid, at[2] / Grid), Rot = ReplayFile.UnpackRotation(largest, Fine(at[3]), Fine(at[4]), Fine(at[5])) };
        }

        private void Begin(bool held, bool fresh, bool turned)
        {
            for (int i = 0; i < 6; i++) { bool anew = fresh || turned && i > 2; if (anew) at[i] = 0; if (anew || held) pace[i] = 0; }
        }
        private void Move(int i, int to, bool anew) { pace[i] = anew ? 0 : unchecked(to - at[i]); at[i] = to; }

        private static int Snap(float v) => (int)Math.Round(Math.Max(-8e6, Math.Min(8e6, v)) * Grid);
        private static int Coarse(short v) => (int)Math.Round(v / 8.0);
        private static short Fine(int v) => (short)Math.Max(-32767, Math.Min(32767, v * 8));

        internal static void Put(BinaryWriter w, int v)
        {
            uint u = (uint)(v << 1 ^ v >> 31);
            while (u >= 0x80) { w.Write((byte)(u | 0x80)); u >>= 7; }
            w.Write((byte)u);
        }

        internal static int Get(BinaryReader r)
        {
            uint u = 0;
            for (int shift = 0; shift < 35; shift += 7) { byte b = r.ReadByte(); u |= (uint)(b & 0x7F) << shift; if (b < 0x80) return (int)(u >> 1) ^ -(int)(u & 1); }
            throw new InvalidDataException("A number in the recording is damaged.");
        }
    }
}
