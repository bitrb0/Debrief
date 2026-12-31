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
    internal enum Op : byte { Track = 1, Sample = 2, Destroyed = 3, Removed = 4, Links = 5, Clock = 6, End = 7, Identity = 8, LocalPlayer = 9, Controls = 10, Loadout = 11, Spent = 12, Tracer = 13, Piece = 14, PieceState = 15, PieceSample = 16, Burning = 17, Aim = 18, Step = 19, PieceStep = 20, Sky = 21, Flare = 22, Turret = 23, Status = 24, Detonation = 25, Razed = 26, Lock = 27, Beam = 28, Picks = 29, Doors = 30, Part = 31, PartPose = 32 }
    // From format 11 on, Step and PieceStep only stand in the main part of a block. Who moved and how is in its columns.

    public static class ReplayFile
    {
        public const string Extension = ".debrief";
        public const int FormatVersion = 13;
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
                using (var z = new DeflateStream(packed, CompressionLevel.Optimal, true)) z.Write(raw, 0, length);
                byte[] bytes = packed.ToArray();
                var w = new BinaryWriter(to);
                w.Write(bytes.Length); w.Write(Checksum(bytes, bytes.Length)); w.Write(bytes);
                w.Flush();
            }
        }

        // Null when the file ends here or the rest is damaged.
        private static BinaryReader ReadBlock(BinaryReader r) { var raw = ReadRaw(r); return raw == null ? null : new BinaryReader(raw, Encoding.UTF8); }
        private static MemoryStream ReadRaw(BinaryReader r)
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
                return raw;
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
                Format = version, StartedUtc = new DateTime(h.ReadInt64(), DateTimeKind.Utc), Map = h.ReadString(), Mission = h.ReadString(),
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
            MemoryStream b;
            while (!rec.Complete && (b = ReadRaw(file)) != null) { Columns c = null; var main = rec.Format >= 11 ? Columns.Unpack(b, out c) : new BinaryReader(b, Encoding.UTF8); ReadOps(main, c, rec); }
            foreach (var t in rec.Tracks) if (t.Samples.Count > 0) rec.Duration = Math.Max(rec.Duration, t.LastSample);
            rec.Tracers.Sort((x, y) => x.Start.CompareTo(y.Start));
            Arrival.Fit(rec);
            return rec;
        }

        private static Track Get(Recording rec, int i)
        {
            if (i < 0 || i >= rec.Tracks.Count) throw new InvalidDataException("The recording refers to a unit it never described.");
            return rec.Tracks[i];
        }

        private static Piece GetPiece(Recording rec, BinaryReader r)
        {
            var list = Get(rec, r.ReadInt32()).Pieces; int i = r.ReadUInt16();
            if (i >= list.Count) throw new InvalidDataException("The recording refers to a part it never described.");
            return list[i];
        }

        private static void ReadOps(BinaryReader r, Columns c, Recording rec)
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
                    case Op.Sample: ReadSample(r, Get(rec, r.ReadUInt16() | r.ReadByte() << 16), clock); break;
                    case Op.Step: ReadStep(r, c, Get(rec, c != null ? c.Last += Motion.Get(c.From[Columns.Who]) : Motion.Get(r)), clock); break;
                    case Op.PieceStep: { var pieces = Get(rec, c != null ? c.Last += Motion.Get(c.From[Columns.Who]) : Motion.Get(r)).Pieces; int i = Motion.Get(c != null ? c.From[Columns.Who] : r); if (i < 0 || i >= pieces.Count) throw new InvalidDataException("The recording refers to a part it never described."); ReadStep(r, c, pieces[i].Path, clock); break; }
                    case Op.Piece: Get(rec, r.ReadInt32()).Pieces.Add(new Piece { Name = r.ReadString() }); break;
                    case Op.PieceState:
                    {
                        var p = GetPiece(rec, r); byte bits = r.ReadByte();
                        p.States.Add(new Piece.State { T = clock, Health = r.ReadSByte(), Loose = (bits & 1) != 0, Burst = (bits & 2) != 0, Gone = (bits & 4) != 0 });
                        break;
                    }
                    case Op.PieceSample: ReadSample(r, GetPiece(rec, r).Path, clock); break;
                    case Op.Burning:
                    {
                        var fire = new Burning { T = clock, Unit = r.ReadInt32(), Piece = r.ReadInt32(), Effect = r.ReadString(), Offset = ReadVec(r) };
                        fire.Turn = UnpackRotation(r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16()); fire.Place = ReadVec(r);
                        (Boosts.Is(fire.Effect) ? rec.Rockets : rec.Fires).Add(fire);
                        break;
                    }
                    case Op.Controls:
                        Get(rec, r.ReadInt32()).Inputs.Add(new Controls { T = clock, Pitch = r.ReadSByte() / 100f, Roll = r.ReadSByte() / 100f, Yaw = r.ReadSByte() / 100f,
                            Throttle = r.ReadSByte() / 100f, Brake = r.ReadSByte() / 100f, Axis = r.ReadSByte() / 100f });
                        break;
                    case Op.Aim: { var k = Get(rec, r.ReadInt32()); k.Aims.Add(new KeyValuePair<float, int>(clock, r.ReadInt32())); break; }
                    case Op.Loadout: Get(rec, r.ReadInt32()).Loadout = r.ReadString(); break;
                    case Op.Spent: { var k = Get(rec, r.ReadInt32()); k.Spent.Add(new KeyValuePair<float, byte[]>(clock, r.ReadBytes(r.ReadByte()))); break; }
                    case Op.Doors: { var k = Get(rec, r.ReadInt32()); k.Doors.Add(new KeyValuePair<float, byte[]>(clock, r.ReadBytes(r.ReadByte()))); break; }
                    case Op.Part: { var k = Get(rec, r.ReadInt32()); k.Parts.Add(new PartTrack { Name = r.ReadString() }); break; }
                    case Op.PartPose:
                    {
                        var k = Get(rec, r.ReadInt32()); int n = r.ReadByte(); if (n >= k.Parts.Count) throw new InvalidDataException("A moving part that was never named."); var pose = new PartPose { T = clock, Shown = r.ReadByte() != 0 };
                        pose.Rot = UnpackRotation(r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16()); pose.Pos = ReadVec(r); k.Parts[n].Poses.Add(pose); break;
                    }
                    case Op.Tracer:
                        rec.Tracers.Add(new Tracer { Shooter = r.ReadInt32(), Start = r.ReadSingle(), Seconds = r.ReadSingle(), Size = r.ReadSingle(), R = r.ReadSingle(), G = r.ReadSingle(), B = r.ReadSingle(),
                            From = ReadVec(r), Velocity = ReadVec(r), To = ReadVec(r) });
                        break;
                    case Op.Sky:
                        rec.Skies.Add(new Sky { T = clock, Hour = r.ReadSingle(), Clouds = r.ReadSingle(), CloudHeight = r.ReadSingle(), CloudX = r.ReadSingle(), CloudZ = r.ReadSingle(), Turbulence = r.ReadSingle(), Moon = r.ReadSingle(), Wind = ReadVec(r) });
                        break;
                    case Op.Flare: rec.Flares.Add(new Flare { T = clock, Unit = r.ReadInt32(), From = ReadVec(r), Velocity = ReadVec(r) }); break;
                    case Op.Turret:
                    {
                        var k = Get(rec, Motion.Get(r)); int n = r.ReadByte(); if (!k.Turrets.TryGetValue(n, out var list)) k.Turrets[n] = list = new List<Turned>();
                        list.Add(new Turned { T = clock, Side = r.ReadInt16() / 100f, Up = r.ReadInt16() / 100f }); break;
                    }
                    case Op.Status: { var k = Get(rec, Motion.Get(r)); k.States.Add(new Status { T = clock, Weapon = r.ReadString(), Rounds = r.ReadInt32(), Fuel = r.ReadSByte() / 100f, Flares = r.ReadInt16() }); break; }
                    case Op.Detonation:
                    {
                        var d = new Detonation { T = clock, Missile = r.ReadInt32(), Place = ReadVec(r), Normal = ReadVec(r) }; byte bits = r.ReadByte();
                        d.Armed = (bits & 1) != 0; d.HitArmor = (bits & 2) != 0; d.HitGround = (bits & 4) != 0; rec.Detonations.Add(d); break;
                    }
                    case Op.Lock: { var k = Get(rec, Motion.Get(r)); k.Locks.Add(new KeyValuePair<float, int>(clock, r.ReadInt32())); break; }
                    case Op.Picks: { var k = Get(rec, Motion.Get(r)); var all = new int[r.ReadByte()]; for (int i = 0; i < all.Length; i++) all[i] = Motion.Get(r); k.Picks.Add(new KeyValuePair<float, int[]>(clock, all)); break; }
                    case Op.Beam: rec.Beams.Add(new Beam { T = clock, Unit = Motion.Get(r), Number = r.ReadByte(), Power = r.ReadByte() / 100f, Target = r.ReadInt32(), Hits = r.ReadBoolean(), End = ReadVec(r) }); break;
                    case Op.Razed: rec.Razed.Add(new Razed { T = clock, Place = ReadVec(r) }); break;
                    case Op.End: rec.Complete = true; return;
                    default: throw new InvalidDataException("Unknown entry in the recording (" + (byte)op + ").");
                }
            }
        }

        private static Vec3 ReadVec(BinaryReader r) => new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void ReadStep(BinaryReader r, Columns c, Track track, float clock)
        {
            var s = (track.Motion ?? (track.Motion = new Motion())).Read(r, c, out float until); s.T = clock;
            // It sat still until this moment: repeat the last sample so playback does not drift across the pause.
            if (!float.IsNaN(until) && track.Samples.Count > 0) Held(track, s, until);
            track.Samples.Add(s);
        }

        // Up to format 4.
        private static void ReadSample(BinaryReader r, Track track, float clock)
        {
            byte bits = r.ReadByte(); float until = (bits & 0x80) != 0 ? r.ReadSingle() : float.NaN;
            var s = new Sample { T = clock, Flags = (SampleFlags)(bits & 0x7F) };
            s.Pos = new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Rot = UnpackRotation(r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
            if (!float.IsNaN(until) && track.Samples.Count > 0) Held(track, s, until);
            track.Samples.Add(s);
        }

        /// <summary>
        /// It sat still until this moment: repeat the last sample so playback does not drift across the pause. An aircraft that
        /// leans on its brakes only creeps, though. Recordings from before 0.7.8 hold that as small steps with short pauses, and
        /// without the pauses it is one smooth movement again.
        /// </summary>
        private static void Held(Track track, Sample next, float until)
        {
            var held = track.Samples[track.Samples.Count - 1];
            if (track.IsFlyer && next.T - held.T < 1.9f && Vec3.Distance(next.Pos, held.Pos) < 0.12f && Quat.AngleDegrees(next.Rot, held.Rot) < 1.2f) return;
            held.T = until; track.Samples.Add(held);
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
        private sealed class State { public readonly Motion Motion = new Motion(); public Sample Last, Before; public float LastSeen; public bool Any, Destroyed, Removed, Fine; public int Owner = -1, Target = -1, Aim = -1, Lock = -2; public sbyte[] Controls; public string Loadout = ""; public byte[] Spent, Doors; public int[] Picks = new int[0]; public string Status = ""; public readonly Dictionary<int, (float, float)> Turrets = new Dictionary<int, (float, float)>(); public readonly List<State> Pieces = new List<State>(); }

        private readonly Stream file;
        private readonly MemoryStream block = new MemoryStream();
        private readonly BinaryWriter w;
        private readonly List<State> states = new List<State>();
        private float clock = -1, blockStart; private int blocks;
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
            // An aircraft on its brakes creeps and dips, and the camera may be right beside it.
            states.Add(new State { Fine = kind == UnitKind.Aircraft || kind == UnitKind.Helicopter });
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
            return Put(states[track], pos, rot, flags, () => { w.Write((byte)Op.Step); Who(track); });
        }

        private bool Put(State s, Vec3 pos, Quat rot, SampleFlags flags, Action head)
        {
            if (s.Removed || !pos.IsFinite) return false;
            rot = rot.Normalized;
            bool still = s.Any && flags == s.Last.Flags && Vec3.Distance(pos, s.Last.Pos) < (s.Fine ? 0.006f : 0.03f) && Quat.AngleDegrees(rot, s.Last.Rot) < (s.Fine ? 0.05f : 0.3f);
            if (still) { s.LastSeen = clock; return false; }
            bool held = s.Any && s.LastSeen > s.Last.T;
            head();
            s.Motion.Write(columns, blocks, pos, rot, flags, held ? s.LastSeen : float.NaN);
            s.Last = new Sample { T = clock, Pos = pos, Rot = rot, Flags = flags };
            s.LastSeen = clock; s.Any = true;
            return true;
        }

        /// <summary>Names a part of a unit, once it has something to tell. Returns its number within that unit.</summary>
        public int AddPiece(int track, string name)
        {
            var list = states[track].Pieces;
            if (list.Count >= ushort.MaxValue) throw new InvalidOperationException("Too many parts on one unit.");
            w.Write((byte)Op.Piece); w.Write(track); w.Write(name ?? "");
            list.Add(new State());
            return list.Count - 1;
        }

        public void SetPiece(int track, int piece, float health, bool loose, bool burst, bool gone)
        {
            w.Write((byte)Op.PieceState); w.Write(track); w.Write((ushort)piece); w.Write((byte)((loose ? 1 : 0) | (burst ? 2 : 0) | (gone ? 4 : 0)));
            w.Write((sbyte)Math.Round(float.IsNaN(health) ? 0 : Math.Max(-100f, Math.Min(100f, health))));
        }

        /// <summary>
        /// Debris falls the same way for a while. A place that follows from the two before it to within a few centimetres is left out, because
        /// playing it back puts it there anyway. In a large battle there are hundreds of pieces in the air.
        /// </summary>
        public bool AddPieceSample(int track, int piece, Vec3 pos, Quat rot)
        {
            var s = states[track].Pieces[piece];
            if (s.Any && s.Before.T > 0f && pos.IsFinite && clock - s.Last.T < 0.34f && s.LastSeen <= s.Last.T && s.Last.T - s.Before.T < 0.5f)
            {
                float step = s.Last.T - s.Before.T, on = clock - s.Last.T;
                if (step > 0.01f && Vec3.Distance(s.Last.Pos + (s.Last.Pos - s.Before.Pos) * (on / step), pos) < 0.12f && Quat.AngleDegrees(rot.Normalized, s.Last.Rot) < 6f && Math.Abs(Quat.AngleDegrees(s.Last.Rot, s.Before.Rot) / step - Quat.AngleDegrees(rot.Normalized, s.Last.Rot) / on) < 12f) return false;
            }
            var was = s.Last; if (!Put(s, pos, rot, 0, () => { w.Write((byte)Op.PieceStep); Who(track); Motion.Put(columns.To[Columns.Who], piece); })) return false;
            s.Before = was; return true;
        }
        private readonly Columns columns = new Columns();
        private void Who(int track) { Motion.Put(columns.To[Columns.Who], track - columns.Last); columns.Last = track; }

        public void AddBurning(int track, int piece, string effect, Vec3 offset, Quat turn, Vec3 place)
        {
            if (!offset.IsFinite || !place.IsFinite) return;
            w.Write((byte)Op.Burning); w.Write(track); w.Write(piece); w.Write(effect ?? ""); w.Write(offset.X); w.Write(offset.Y); w.Write(offset.Z);
            ReplayFile.PackRotation(turn, out byte which, out short a, out short b, out short c);
            w.Write(which); w.Write(a); w.Write(b); w.Write(c); w.Write(place.X); w.Write(place.Y); w.Write(place.Z);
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

        /// <summary>Which bay doors are held open. Nothing is written for an aircraft that never opens one.</summary>
        public void SetDoors(int track, byte[] bits)
        {
            var s = states[track]; if (bits.Length > 255 || s.Doors == null && Array.TrueForAll(bits, b => b == 0)) return;
            if (s.Doors != null && s.Doors.Length == bits.Length) { bool same = true; for (int i = 0; i < bits.Length; i++) same &= bits[i] == s.Doors[i]; if (same) return; }
            s.Doors = bits; w.Write((byte)Op.Doors); w.Write(track); w.Write((byte)bits.Length); w.Write(bits);
        }

        /// <summary>Names a moving part that comes from a mod. They are numbered in the order in which they are named, up to 255 for a unit.</summary>
        public void AddPart(int track, string name) { w.Write((byte)Op.Part); w.Write(track); w.Write(name); }
        public void SetPart(int track, int number, Vec3 pos, Quat turn, bool shown)
        {
            ReplayFile.PackRotation(turn, out byte which, out short a, out short b, out short c); w.Write((byte)Op.PartPose); w.Write(track); w.Write((byte)number); w.Write((byte)(shown ? 1 : 0)); w.Write(which); w.Write(a); w.Write(b); w.Write(c); w.Write(pos.X); w.Write(pos.Y); w.Write(pos.Z);
        }

        /// <summary>The angles of one of its turrets, in degrees. Small movements are left out.</summary>
        public void SetTurret(int track, int number, float side, float up)
        {
            var s = states[track]; if (number > 255 || float.IsNaN(side + up)) return;
            side -= 360f * (float)Math.Round(side / 360f); up = Math.Max(-180f, Math.Min(180f, up));
            if (s.Turrets.TryGetValue(number, out var was) && Math.Abs(was.Item1 - side) < 0.7f && Math.Abs(was.Item2 - up) < 0.7f) return;
            // The first angle is always written, also when it is zero: that tells a turret that stands still from one that nobody recorded.
            s.Turrets[number] = (side, up); w.Write((byte)Op.Turret); Motion.Put(w, track); w.Write((byte)number); w.Write((short)Math.Round(side * 100)); w.Write((short)Math.Round(up * 100));
        }

        /// <param name="fuel">0 to 1, or below zero when it is not known, like the numbers.</param>
        public void SetStatus(int track, string weapon, int rounds, float fuel, int flares)
        {
            int full = fuel < 0f || float.IsNaN(fuel) ? -1 : (int)Math.Round(Math.Min(1f, fuel) * 100); string now = weapon + "|" + rounds + "|" + full + "|" + flares;
            var s = states[track]; if (s.Status == now) return; s.Status = now;
            w.Write((byte)Op.Status); Motion.Put(w, track); w.Write(weapon ?? ""); w.Write(rounds); w.Write((sbyte)full); w.Write((short)Math.Max(-1, Math.Min(30000, flares)));
        }

        public void AddTracer(Tracer t)
        {
            if (!t.From.IsFinite || !t.Velocity.IsFinite || !t.To.IsFinite) return;
            w.Write((byte)Op.Tracer); w.Write(t.Shooter); w.Write(t.Start); w.Write(t.Seconds); w.Write(t.Size); w.Write(t.R); w.Write(t.G); w.Write(t.B);
            foreach (var v in new[] { t.From, t.Velocity, t.To }) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        }

        public void AddSky(Sky s)
        {
            w.Write((byte)Op.Sky); w.Write(s.Hour); w.Write(s.Clouds); w.Write(s.CloudHeight); w.Write(s.CloudX); w.Write(s.CloudZ); w.Write(s.Turbulence); w.Write(s.Moon); w.Write(s.Wind.X); w.Write(s.Wind.Y); w.Write(s.Wind.Z);
        }

        /// <param name="track">The aircraft it came from, or -1.</param>
        public void AddFlare(int track, Vec3 from, Vec3 velocity)
        {
            if (!from.IsFinite || !velocity.IsFinite) return;
            w.Write((byte)Op.Flare); w.Write(track); w.Write(from.X); w.Write(from.Y); w.Write(from.Z); w.Write(velocity.X); w.Write(velocity.Y); w.Write(velocity.Z);
        }

        /// <summary>A warhead went off, or a missile broke up without its warhead being armed.</summary>
        public void AddDetonation(Detonation d)
        {
            if (!d.Place.IsFinite) return; if (!d.Normal.IsFinite) d.Normal = new Vec3(0, 1, 0);
            w.Write((byte)Op.Detonation); w.Write(d.Missile); foreach (var v in new[] { d.Place, d.Normal }) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
            w.Write((byte)((d.Armed ? 1 : 0) | (d.HitArmor ? 2 : 0) | (d.HitGround ? 4 : 0)));
        }

        /// <summary>Whom a missile steers at right now, -1 for nobody. Unlike its target, this is forgotten when it loses its lock.</summary>
        public void SetLock(int track, int target)
        { var s = states[track]; if (s.Lock == target) return; s.Lock = target; w.Write((byte)Op.Lock); Motion.Put(w, track); w.Write(target); }

        /// <summary>One moment of a laser weapon. A power of 0 says that it went off.</summary>
        public void AddBeam(Beam b)
        {
            if (!b.End.IsFinite || b.Number > 255) return;
            w.Write((byte)Op.Beam); Motion.Put(w, b.Unit); w.Write((byte)b.Number); w.Write((byte)Math.Round(Math.Max(0f, Math.Min(1f, b.Power)) * 100)); w.Write(b.Target); w.Write(b.Hits); w.Write(b.End.X); w.Write(b.End.Y); w.Write(b.End.Z);
        }

        /// <summary>A house of the map itself came down.</summary>
        public void AddRazed(Vec3 place) { if (!place.IsFinite) return; w.Write((byte)Op.Razed); w.Write(place.X); w.Write(place.Y); w.Write(place.Z); }

        /// <summary>Whom the pilot has selected, -1 for nobody.</summary>
        public void SetAim(int track, int target)
        { var s = states[track]; if (s.Aim == target) return; s.Aim = target; w.Write((byte)Op.Aim); w.Write(track); w.Write(target); }

        /// <summary>Everybody the pilot has selected, first to last.</summary>
        public void SetPicks(int track, List<int> targets)
        {
            var s = states[track]; int n = Math.Min(targets.Count, 255); bool same = s.Picks.Length == n; for (int i = 0; i < n && same; i++) same = s.Picks[i] == targets[i]; if (same) return;
            s.Picks = targets.GetRange(0, n).ToArray(); w.Write((byte)Op.Picks); Motion.Put(w, track); w.Write((byte)n); foreach (int i in s.Picks) Motion.Put(w, i);
        }

        public void MarkDestroyed(int track)
        { var s = states[track]; if (s.Destroyed) return; s.Destroyed = true; w.Write((byte)Op.Destroyed); w.Write(track); }

        public void MarkRemoved(int track)
        { var s = states[track]; if (s.Removed) return; s.Removed = true; w.Write((byte)Op.Removed); w.Write(track); }

        /// <summary>Puts everything so far in the file, so that it can be opened while recording goes on later.</summary>
        public void Sync() { Flush(); blockStart = Math.Max(0, clock); }

        private void Flush()
        {
            if (block.Length == 0) return;
            w.Flush();
            // The header is a plain block, so that every version can tell what it is.
            if (blocks == 0) ReplayFile.WriteBlock(file, block.GetBuffer(), (int)block.Length); else { var all = columns.Pack(block, out int length); ReplayFile.WriteBlock(file, all, length); }
            file.Flush();
            BytesWritten = file.CanSeek ? file.Length : BytesWritten + block.Length;
            block.SetLength(0); blocks++;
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
