using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Debrief.Core
{
    // File layout:
    //   "DBRF", format version (int32), header block, then any number of data blocks.
    //   Block = compressed length (int32), checksum of the compressed bytes (uint32), compressed bytes.
    // Each block stands alone, so a crash can only lose the last couple of seconds.
    internal enum Op : byte { Track = 1, Sample = 2, Destroyed = 3, Removed = 4, Links = 5, Clock = 6, End = 7, Identity = 8, LocalPlayer = 9, Controls = 10, Loadout = 11, Spent = 12, Tracer = 13 }

    public static class ReplayFile
    {
        public const string Extension = ".debrief";
        public const int FormatVersion = 2;
        internal static readonly byte[] Magic = { (byte)'D', (byte)'B', (byte)'R', (byte)'F' };
        private const int MaxBlock = 64 * 1024 * 1024;

        internal static uint Checksum(byte[] data, int length)
        {
            uint h = 2166136261;
            for (int i = 0; i < length; i++) h = (h ^ data[i]) * 16777619;
            return h;
        }

        internal static void WriteBlock(Stream to, byte[] raw, int length)
        {
            using (var packed = new MemoryStream())
            {
                using (var z = new DeflateStream(packed, CompressionLevel.Fastest, true)) z.Write(raw, 0, length);
                byte[] bytes = packed.ToArray();
                var w = new BinaryWriter(to);
                w.Write(bytes.Length); w.Write(Checksum(bytes, bytes.Length)); w.Write(bytes);
                w.Flush();
            }
        }

        // Null when the file ends here or the rest is damaged.
        private static BinaryReader ReadBlock(BinaryReader r)
        {
            try
            {
                int n = r.ReadInt32();
                uint sum = r.ReadUInt32();
                if (n <= 0 || n > MaxBlock) return null;
                byte[] bytes = r.ReadBytes(n);
                if (bytes.Length != n || Checksum(bytes, n) != sum) return null;
                var raw = new MemoryStream();
                using (var z = new DeflateStream(new MemoryStream(bytes), CompressionMode.Decompress)) z.CopyTo(raw);
                raw.Position = 0;
                return new BinaryReader(raw, Encoding.UTF8);
            }
            catch (EndOfStreamException) { return null; }
        }

        private static Recording ReadHeader(BinaryReader r)
        {
            byte[] magic = r.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != Magic[0] || magic[1] != Magic[1] || magic[2] != Magic[2] || magic[3] != Magic[3])
                throw new InvalidDataException("This is not a Debrief recording.");
            int version = r.ReadInt32();
            if (version < 1 || version > FormatVersion) throw new InvalidDataException("This recording was made by a different version of Debrief (format " + version + ").");
            var h = ReadBlock(r);
            if (h == null) throw new InvalidDataException("The start of this recording is damaged.");
            return new Recording
            {
                StartedUtc = new DateTime(h.ReadInt64(), DateTimeKind.Utc), Map = h.ReadString(), Mission = h.ReadString(),
                LocalPlayer = h.ReadString(), ModVersion = h.ReadString()
            };
        }

        /// <summary>Just the header, for listing files quickly.</summary>
        public static Recording LoadHeader(string path)
        {
            using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) return ReadHeader(r);
        }

        public static Recording Load(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return Load(f);
        }

        public static Recording Load(Stream stream)
        {
            var file = new BinaryReader(stream);
            var rec = ReadHeader(file);
            BinaryReader b;
            while (!rec.Complete && (b = ReadBlock(file)) != null) ReadOps(b, rec);
            foreach (var t in rec.Tracks) if (t.Samples.Count > 0) rec.Duration = Math.Max(rec.Duration, t.LastSample);
            rec.Tracers.Sort((x, y) => x.Start.CompareTo(y.Start));
            return rec;
        }

        private static Track Get(Recording rec, int i)
        {
            if (i < 0 || i >= rec.Tracks.Count) throw new InvalidDataException("The recording refers to a unit it never described.");
            return rec.Tracks[i];
        }

        private static void ReadOps(BinaryReader r, Recording rec)
        {
            float clock = 0;
            while (r.BaseStream.Position < r.BaseStream.Length)
            {
                var op = (Op)r.ReadByte();
                switch (op)
                {
                    case Op.Clock: clock = r.ReadSingle(); rec.Duration = Math.Max(rec.Duration, clock); break;
                    case Op.Track:
                        var t = new Track { Index = rec.Tracks.Count, GameId = r.ReadUInt32(), Kind = (UnitKind)r.ReadByte(), Size = r.ReadSingle(),
                            Name = r.ReadString(), TypeName = r.ReadString(), Code = r.ReadString(), ModelKey = r.ReadString(), Side = r.ReadString(), Player = r.ReadString() };
                        rec.Tracks.Add(t);
                        break;
                    case Op.Identity: { var k = Get(rec, r.ReadInt32()); k.Side = r.ReadString(); k.Player = r.ReadString(); break; }
                    case Op.LocalPlayer: rec.LocalPlayer = r.ReadString(); break;
                    case Op.Links: { var k = Get(rec, r.ReadInt32()); k.Owner = r.ReadInt32(); k.Target = r.ReadInt32(); break; }
                    case Op.Destroyed: Get(rec, r.ReadInt32()).DestroyedAt = clock; break;
                    case Op.Removed: Get(rec, r.ReadInt32()).RemovedAt = clock; break;
                    case Op.Sample: ReadSample(r, rec, clock); break;
                    case Op.Controls:
                        Get(rec, r.ReadInt32()).Inputs.Add(new Controls { T = clock, Pitch = r.ReadSByte() / 100f, Roll = r.ReadSByte() / 100f, Yaw = r.ReadSByte() / 100f,
                            Throttle = r.ReadSByte() / 100f, Brake = r.ReadSByte() / 100f, Axis = r.ReadSByte() / 100f });
                        break;
                    case Op.Loadout: Get(rec, r.ReadInt32()).Loadout = r.ReadString(); break;
                    case Op.Spent: { var k = Get(rec, r.ReadInt32()); k.Spent.Add(new KeyValuePair<float, byte[]>(clock, r.ReadBytes(r.ReadByte()))); break; }
                    case Op.Tracer:
                        rec.Tracers.Add(new Tracer { Shooter = r.ReadInt32(), Start = r.ReadSingle(), Seconds = r.ReadSingle(), Size = r.ReadSingle(), R = r.ReadSingle(), G = r.ReadSingle(), B = r.ReadSingle(),
                            From = ReadVec(r), Velocity = ReadVec(r), To = ReadVec(r) });
                        break;
                    case Op.End: rec.Complete = true; return;
                    default: throw new InvalidDataException("Unknown entry in the recording (" + (byte)op + ").");
                }
            }
        }

        private static Vec3 ReadVec(BinaryReader r) => new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void ReadSample(BinaryReader r, Recording rec, float clock)
        {
            var track = Get(rec, r.ReadUInt16() | r.ReadByte() << 16);
            byte bits = r.ReadByte();
            if ((bits & 0x80) != 0)
            {
                // It sat still until this moment: repeat the last sample so playback does not drift across the pause.
                float until = r.ReadSingle();
                if (track.Samples.Count > 0) { var held = track.Samples[track.Samples.Count - 1]; held.T = until; track.Samples.Add(held); }
            }
            var s = new Sample { T = clock, Flags = (SampleFlags)(bits & 0x7F) };
            s.Pos = new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Rot = UnpackRotation(r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
            track.Samples.Add(s);
        }

        // "Smallest three": drop the largest component, it follows from the others. 7 bytes instead of 16.
        internal static void PackRotation(Quat q, out byte which, out short a, out short b, out short c)
        {
            q = q.Normalized;
            float[] v = { q.X, q.Y, q.Z, q.W };
            int m = 0;
            for (int i = 1; i < 4; i++) if (Math.Abs(v[i]) > Math.Abs(v[m])) m = i;
            float sign = v[m] < 0 ? -1 : 1;
            var o = new short[3];
            for (int i = 0, k = 0; i < 4; i++) if (i != m) o[k++] = (short)Math.Round(Math.Max(-1, Math.Min(1, v[i] * sign * 1.41421356f)) * 32767);
            which = (byte)m; a = o[0]; b = o[1]; c = o[2];
        }

        internal static Quat UnpackRotation(byte which, short a, short b, short c)
        {
            float x = a / 32767f / 1.41421356f, y = b / 32767f / 1.41421356f, z = c / 32767f / 1.41421356f;
            float w = (float)Math.Sqrt(Math.Max(0, 1 - x * x - y * y - z * z));
            switch (which)
            {
                case 0: return new Quat(w, x, y, z);
                case 1: return new Quat(x, w, y, z);
                case 2: return new Quat(x, y, w, z);
                case 3: return new Quat(x, y, z, w);
                default: throw new InvalidDataException("Bad rotation in the recording.");
            }
        }
    }

    /// <summary>Writes a recording as it happens. Not thread safe: call it from one thread.</summary>
    public sealed class ReplayWriter : IDisposable
    {
        private sealed class State { public Sample Last; public float LastSeen; public bool Any, Destroyed, Removed; public int Owner = -1, Target = -1; public sbyte[] Controls; public string Loadout = ""; public byte[] Spent; }

        private readonly Stream file;
        private readonly MemoryStream block = new MemoryStream();
        private readonly BinaryWriter w;
        private readonly List<State> states = new List<State>();
        private float clock = -1, blockStart;
        private bool closed;

        public int TrackCount => states.Count;
        public float Clock => Math.Max(0, clock);
        public long BytesWritten { get; private set; }

        public ReplayWriter(Stream file, string map, string mission, string localPlayer, string modVersion, DateTime startedUtc)
        {
            this.file = file;
            w = new BinaryWriter(block, Encoding.UTF8);
            file.Write(ReplayFile.Magic, 0, 4);
            file.Write(BitConverter.GetBytes(ReplayFile.FormatVersion), 0, 4);
            w.Write(startedUtc.Ticks); w.Write(map ?? ""); w.Write(mission ?? ""); w.Write(localPlayer ?? ""); w.Write(modVersion ?? "");
            Flush();
        }

        public int AddTrack(uint gameId, UnitKind kind, float size, string name, string typeName, string code, string modelKey, string side, string player)
        {
            if (states.Count >= 1 << 24) throw new InvalidOperationException("Too many units in one recording.");
            w.Write((byte)Op.Track); w.Write(gameId); w.Write((byte)kind); w.Write(size);
            w.Write(name ?? ""); w.Write(typeName ?? ""); w.Write(code ?? ""); w.Write(modelKey ?? ""); w.Write(side ?? ""); w.Write(player ?? "");
            states.Add(new State());
            return states.Count - 1;
        }

        public void SetIdentity(int track, string side, string player)
        { w.Write((byte)Op.Identity); w.Write(track); w.Write(side ?? ""); w.Write(player ?? ""); }

        /// <summary>For when the player's name only becomes known after recording has started.</summary>
        public void SetLocalPlayer(string name) { w.Write((byte)Op.LocalPlayer); w.Write(name ?? ""); }

        public void SetLinks(int track, int owner, int target)
        {
            var s = states[track];
            // Keep the last real target: a missile that loses its lock was still fired at someone.
            if (owner < 0) owner = s.Owner;
            if (target < 0) target = s.Target;
            if (owner == s.Owner && target == s.Target) return;
            s.Owner = owner; s.Target = target;
            w.Write((byte)Op.Links); w.Write(track); w.Write(owner); w.Write(target);
        }

        /// <summary>Moves the recording clock on. Everything written after this happened at this time.</summary>
        public void SetClock(float t)
        {
            if (t <= clock) return;
            if (t - blockStart >= 2f && block.Length > 0) { Flush(); blockStart = t; }
            clock = t;
            w.Write((byte)Op.Clock); w.Write(t);
        }

        /// <summary>Adds a position. Returns false when nothing changed and it was left out.</summary>
        public bool AddSample(int track, Vec3 pos, Quat rot, SampleFlags flags)
        {
            var s = states[track];
            if (s.Removed || !pos.IsFinite) return false;
            rot = rot.Normalized;
            bool still = s.Any && flags == s.Last.Flags && Vec3.Distance(pos, s.Last.Pos) < 0.03f && Quat.AngleDegrees(rot, s.Last.Rot) < 0.3f;
            if (still) { s.LastSeen = clock; return false; }
            bool held = s.Any && s.LastSeen > s.Last.T;
            w.Write((byte)Op.Sample);
            w.Write((ushort)(track & 0xFFFF)); w.Write((byte)(track >> 16));
            w.Write((byte)((byte)flags & 0x7F | (held ? 0x80 : 0)));
            if (held) w.Write(s.LastSeen);
            w.Write(pos.X); w.Write(pos.Y); w.Write(pos.Z);
            ReplayFile.PackRotation(rot, out byte which, out short a, out short b, out short c);
            w.Write(which); w.Write(a); w.Write(b); w.Write(c);
            s.Last = new Sample { T = clock, Pos = pos, Rot = rot, Flags = flags };
            s.LastSeen = clock; s.Any = true;
            return true;
        }

        public void SetControls(int track, float pitch, float roll, float yaw, float throttle, float brake, float axis)
        {
            var now = new[] { Small(pitch), Small(roll), Small(yaw), Small(throttle), Small(brake), Small(axis) };
            var s = states[track];
            if (s.Controls != null) { bool same = true; for (int i = 0; i < 6; i++) same &= Math.Abs(s.Controls[i] - now[i]) < 2; if (same) return; }
            s.Controls = now;
            w.Write((byte)Op.Controls); w.Write(track); foreach (var v in now) w.Write(v);
        }
        private static sbyte Small(float v) => float.IsNaN(v) ? (sbyte)0 : (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, v)) * 100);

        /// <summary>The first loadout counts; an aircraft that takes on different weapons later keeps showing the first.</summary>
        public void SetLoadout(int track, string mounts)
        { var s = states[track]; if (s.Loadout != "" || string.IsNullOrEmpty(mounts)) return; s.Loadout = mounts; w.Write((byte)Op.Loadout); w.Write(track); w.Write(mounts); }

        public void SetSpent(int track, byte[] bits)
        {
            var s = states[track];
            if (bits.Length > 255) return;
            if (s.Spent != null && s.Spent.Length == bits.Length) { bool same = true; for (int i = 0; i < bits.Length; i++) same &= bits[i] == s.Spent[i]; if (same) return; }
            s.Spent = bits;
            w.Write((byte)Op.Spent); w.Write(track); w.Write((byte)bits.Length); w.Write(bits);
        }

        public void AddTracer(Tracer t)
        {
            if (!t.From.IsFinite || !t.Velocity.IsFinite || !t.To.IsFinite) return;
            w.Write((byte)Op.Tracer); w.Write(t.Shooter); w.Write(t.Start); w.Write(t.Seconds); w.Write(t.Size); w.Write(t.R); w.Write(t.G); w.Write(t.B);
            foreach (var v in new[] { t.From, t.Velocity, t.To }) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        }

        public void MarkDestroyed(int track)
        { var s = states[track]; if (s.Destroyed) return; s.Destroyed = true; w.Write((byte)Op.Destroyed); w.Write(track); }

        public void MarkRemoved(int track)
        { var s = states[track]; if (s.Removed) return; s.Removed = true; w.Write((byte)Op.Removed); w.Write(track); }

        private void Flush()
        {
            if (block.Length == 0) return;
            w.Flush();
            ReplayFile.WriteBlock(file, block.GetBuffer(), (int)block.Length);
            file.Flush();
            BytesWritten = file.CanSeek ? file.Length : BytesWritten + block.Length;
            block.SetLength(0);
            // Each block starts with the clock, so it can be read on its own.
            if (clock >= 0) { w.Write((byte)Op.Clock); w.Write(clock); }
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            w.Write((byte)Op.End);
            Flush();
            file.Dispose();
        }
    }
}
