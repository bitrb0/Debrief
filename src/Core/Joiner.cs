using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// Puts pieces of one film together to one MP4 file, and its sound with them. The pictures are copied exactly as they are and not made anew, so nothing
    /// is lost and it takes only as long as copying. All pieces have to come from the same encoder with the same settings.
    /// </summary>
    public static class Joiner
    {
        private sealed class Strip
        {
            public string File, Kind; public uint Scale; public byte[] Head, Media, Handler, Extra, Info; public readonly List<byte[]> Looks = new List<byte[]>(); public bool Early;
            public uint[] Lasts, Sizes; public int[] Shift; public long[] At; public bool[] Whole; public int[] Look;
        }

        private static uint U32(byte[] b, int at) => (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
        private static void U32(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
        private static string Name(byte[] b, int at) => new string(new[] { (char)b[at], (char)b[at + 1], (char)b[at + 2], (char)b[at + 3] });

        private static IEnumerable<(string Name, int From, int To)> Boxes(byte[] b, int from, int to)
        {
            while (from + 8 <= to) { long n = U32(b, from); int head = 8; if (n == 1) { n = (long)U32(b, from + 8) << 32 | U32(b, from + 12); head = 16; } if (n == 0) n = to - from; if (n < head || from + n > to) throw new InvalidDataException("A box in the file is damaged."); yield return (Name(b, from + 4), from + head, (int)(from + n)); from += (int)n; }
        }
        private static byte[] Part(byte[] b, int from, int to) { var o = new byte[to - from]; Buffer.BlockCopy(b, from, o, 0, o.Length); return o; }
        private static byte[] Need(byte[] of, string what) { foreach (var x in Boxes(of, 0, of.Length)) if (x.Name == what) return Part(of, x.From, x.To); throw new InvalidDataException("The file has no " + what + "."); }
        private static byte[] May(byte[] of, string what) { foreach (var x in Boxes(of, 0, of.Length)) if (x.Name == what) return Part(of, x.From, x.To); return null; }

        /// <summary>The two boxes at the top of a file that are not the pictures themselves.</summary>
        private static (byte[] Kind, byte[] Index) Open(string path)
        {
            byte[] kind = null, index = null; using (var f = File.OpenRead(path))
            {
                var h = new byte[16]; long at = 0; while (at + 8 <= f.Length)
                {
                    f.Position = at; Full(f, h, 8); long n = U32(h, 0); int head = 8; if (n == 1) { Full(f, h, 8); n = (long)U32(h, 0) << 32 | U32(h, 4); head = 16; f.Position = at + 4; Full(f, h, 4); U32(h, 4, U32(h, 0)); } if (n == 0) n = f.Length - at; if (n < head || at + n > f.Length) throw new InvalidDataException("\"" + Path.GetFileName(path) + "\" is not complete.");
                    string name = Name(h, 4); if (name == "ftyp" || name == "moov") { if (n > 1 << 29) throw new InvalidDataException("The index is too large."); f.Position = at + head; var b = new byte[n - head]; Full(f, b, b.Length); if (name == "ftyp") kind = b; else index = b; } at += n;
                }
            }
            if (index == null) throw new InvalidDataException("\"" + Path.GetFileName(path) + "\" was never finished."); return (kind, index);
        }
        private static void Full(Stream f, byte[] b, int n) { int have = 0; while (have < n) { int k = f.Read(b, have, n - have); if (k <= 0) throw new EndOfStreamException("The file ends too early."); have += k; } }

        private static Strip Read(string path, string kind)
        {
            var index = Open(path).Index; foreach (var box in Boxes(index, 0, index.Length))
            {
                if (box.Name != "trak") continue; var trak = Part(index, box.From, box.To); var media = Need(trak, "mdia"); var handler = Need(media, "hdlr"); if (Name(handler, 8) != kind) continue;
                var s = new Strip { File = path, Kind = kind, Head = Need(trak, "tkhd"), Media = Need(media, "mdhd"), Handler = handler }; if (s.Head[0] != 0 || s.Media[0] != 0) throw new InvalidDataException("The file is of an unknown kind."); s.Scale = U32(s.Media, 12);
                var info = Need(media, "minf"); s.Extra = Need(info, kind == "vide" ? "vmhd" : "smhd"); s.Info = Need(info, "dinf"); var table = Need(info, "stbl"); var looks = Need(table, "stsd"); for (int a = 8; a + 8 <= looks.Length;) { int n = (int)U32(looks, a); if (n < 8 || a + n > looks.Length) throw new InvalidDataException("A description is damaged."); s.Looks.Add(Part(looks, a, a + n)); a += n; }
                var sizes = Need(table, "stsz"); int all = (int)U32(sizes, 8); uint same = U32(sizes, 4); s.Sizes = new uint[all]; for (int i = 0; i < all; i++) s.Sizes[i] = same != 0 ? same : U32(sizes, 12 + i * 4);
                s.Lasts = new uint[all]; { var b = Need(table, "stts"); int i = 0; for (int e = 0, n = (int)U32(b, 4); e < n; e++) for (uint k = U32(b, 8 + e * 8); k > 0 && i < all; k--) s.Lasts[i++] = U32(b, 12 + e * 8); if (i < all) throw new InvalidDataException("The times are not complete."); }
                { var b = May(table, "ctts"); if (b != null) { s.Early = b[0] == 1; s.Shift = new int[all]; int i = 0; for (int e = 0, n = (int)U32(b, 4); e < n; e++) for (uint k = U32(b, 8 + e * 8); k > 0 && i < all; k--) s.Shift[i++] = (int)U32(b, 12 + e * 8); } }
                { var b = May(table, "stss"); s.Whole = new bool[all]; if (b == null) for (int i = 0; i < all; i++) s.Whole[i] = true; else for (int e = 0, n = (int)U32(b, 4); e < n; e++) { int i = (int)U32(b, 8 + e * 4) - 1; if (i >= 0 && i < all) s.Whole[i] = true; } }
                var near = May(table, "stco"); var far = near == null ? Need(table, "co64") : null; int chunks = (int)U32(near ?? far, 4); var runs = Need(table, "stsc"); int count = (int)U32(runs, 4), run = 0, no = 0; s.At = new long[all]; s.Look = new int[all];
                for (int c = 0; c < chunks && no < all; c++) { while (run + 1 < count && U32(runs, 8 + (run + 1) * 12) <= c + 1) run++; long at = near != null ? U32(near, 8 + c * 4) : (long)U32(far, 8 + c * 8) << 32 | U32(far, 12 + c * 8); for (uint k = U32(runs, 12 + run * 12); k > 0 && no < all; k--) { s.At[no] = at; s.Look[no] = (int)U32(runs, 16 + run * 12) - 1; at += s.Sizes[no]; no++; } }
                if (no < all) throw new InvalidDataException("The places are not complete."); return s;
            }
            return null;
        }

        /// <summary>How many pictures a finished piece has, or 0 when it cannot be read.</summary>
        public static int Pictures(string path) { try { var s = Read(path, "vide"); return s == null ? 0 : s.Sizes.Length; } catch (Exception) { return 0; } }

        /// <param name="sound">A file with the whole sound, or null.</param>
        /// <returns>How many pictures the film has.</returns>
        public static int Join(IReadOnlyList<string> pieces, string sound, string to, Action<float> along = null)
        {
            var films = pieces.Select(p => Read(p, "vide") ?? throw new InvalidDataException("\"" + Path.GetFileName(p) + "\" has no pictures.")).ToList(); if (films.Count == 0) throw new InvalidDataException("There are no pieces."); var first = films[0]; var heard = sound != null ? Read(sound, "soun") ?? throw new InvalidDataException("The sound is missing.") : null;
            foreach (var f in films) if (f.Scale != first.Scale || f.Head.Length != first.Head.Length || !Part(f.Head, 76, 84).SequenceEqual(Part(first.Head, 76, 84))) throw new InvalidDataException("The pieces do not fit together.");
            var (kind, index) = Open(first.File); var tracks = new List<(Strip Of, List<(Strip From, int No)> All, List<long> Chunks, List<(int Many, int Look)> Runs, List<byte[]> Looks)>();
            void Track(Strip head, IEnumerable<Strip> of) { var all = new List<(Strip, int)>(); foreach (var s in of) for (int i = 0; i < s.Sizes.Length; i++) all.Add((s, i)); tracks.Add((head, all, new List<long>(), new List<(int, int)>(), new List<byte[]>())); }
            Track(first, films); if (heard != null) Track(heard, new[] { heard }); var open = new Dictionary<string, FileStream>(); var room = new byte[1 << 20];
            using (var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20)) try
            {
                Box(o, "ftyp", kind ?? new byte[] { 0x6d, 0x70, 0x34, 0x32, 0, 0, 0, 0, 0x6d, 0x70, 0x34, 0x31, 0x69, 0x73, 0x6f, 0x6d }); long start = o.Position; o.Write(new byte[] { 0, 0, 0, 1, (byte)'m', (byte)'d', (byte)'a', (byte)'t', 0, 0, 0, 0, 0, 0, 0, 0 }, 0, 16);
                // Half a second of pictures, then half a second of sound, so that a player finds both close together.
                var next = new int[tracks.Count]; var time = new double[tracks.Count]; for (double until = 0.5; ; until += 0.5)
                {
                    bool more = false; for (int t = 0; t < tracks.Count; t++)
                    {
                        var k = tracks[t]; int many = 0, look = -1; void Shut() { if (many > 0) k.Runs.Add((many, look)); many = 0; } string file = null; FileStream f = null;
                        while (next[t] < k.All.Count && time[t] < until)
                        {
                            var (s, i) = k.All[next[t]++]; time[t] += s.Lasts[i] / (double)s.Scale; var how = s.Looks[Math.Min(s.Look[i], s.Looks.Count - 1)]; int l = k.Looks.FindIndex(q => q.SequenceEqual(how)); if (l < 0) { l = k.Looks.Count; k.Looks.Add(how); }
                            if (l != look) { Shut(); look = l; } if (many++ == 0) k.Chunks.Add(o.Position); if (file != s.File) { file = s.File; if (!open.TryGetValue(file, out f)) { foreach (var old in open.Values) if (open.Count > 6) old.Dispose(); if (open.Count > 6) open.Clear(); open[file] = f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18); } }
                            f.Position = s.At[i]; for (int left = (int)s.Sizes[i]; left > 0;) { int n = Math.Min(left, room.Length); Full(f, room, n); o.Write(room, 0, n); left -= n; }
                        }
                        Shut(); more |= next[t] < k.All.Count;
                    }
                    along?.Invoke(next[0] / (float)Math.Max(1, tracks[0].All.Count)); if (!more) break;
                }
                long end = o.Position; o.Position = start + 8; var size = new byte[8]; U32(size, 0, (uint)((end - start) >> 32)); U32(size, 4, (uint)(end - start)); o.Write(size, 0, 8); o.Position = end;
                var top = new MemoryStream(); var film = (byte[])Need(index, "mvhd").Clone(); if (film[0] != 0) throw new InvalidDataException("The file is of an unknown kind."); uint clock = U32(film, 12), longest = 0; var traks = new List<byte[]>();
                for (int t = 0; t < tracks.Count; t++) { var bytes = Table(tracks[t], (uint)t + 1, clock, out uint lasts); longest = Math.Max(longest, lasts); traks.Add(bytes); }
                U32(film, 16, longest); U32(film, film.Length - 4, (uint)tracks.Count + 1); Box(top, "mvhd", film); foreach (var x in traks) Box(top, "trak", x); Box(o, "moov", top.ToArray()); o.Flush(true);
            }
            finally { foreach (var f in open.Values) f.Dispose(); }
            return tracks[0].All.Count;
        }

        private static byte[] Table((Strip Of, List<(Strip From, int No)> All, List<long> Chunks, List<(int Many, int Look)> Runs, List<byte[]> Looks) k, uint id, uint clock, out uint lasts)
        {
            double total = 0; foreach (var (s, i) in k.All) total += s.Lasts[i]; lasts = (uint)Math.Round(total / k.Of.Scale * clock); var head = (byte[])k.Of.Head.Clone(); U32(head, 12, id); U32(head, 20, lasts); var media = (byte[])k.Of.Media.Clone(); U32(media, 16, (uint)total);
            var t = new MemoryStream(); var b = new Bag(); b.Put(0); b.Put((uint)k.Looks.Count); foreach (var l in k.Looks) b.Put(l); Box(t, "stsd", b.Done());
            void Runs(string name, uint flags, Func<int, uint> of) { var runs = new List<(uint Many, uint Of)>(); for (int i = 0; i < k.All.Count; i++) { uint v = of(i); if (runs.Count > 0 && runs[runs.Count - 1].Of == v) runs[runs.Count - 1] = (runs[runs.Count - 1].Many + 1, v); else runs.Add((1, v)); } var c = new Bag(); c.Put(flags); c.Put((uint)runs.Count); foreach (var r in runs) { c.Put(r.Many); c.Put(r.Of); } Box(t, name, c.Done()); }
            Runs("stts", 0, i => k.All[i].From.Lasts[k.All[i].No]); if (k.All.Any(x => x.From.Shift != null)) Runs("ctts", k.All.Any(x => x.From.Early) ? 1u << 24 : 0, i => (uint)(k.All[i].From.Shift?[k.All[i].No] ?? 0));
            var spans = new List<(uint First, uint Many, uint Look)>(); for (int c = 0; c < k.Runs.Count; c++) { var (many, look) = k.Runs[c]; if (spans.Count == 0 || spans[spans.Count - 1].Many != many || spans[spans.Count - 1].Look != look + 1) spans.Add(((uint)c + 1, (uint)many, (uint)look + 1)); } b = new Bag(); b.Put(0); b.Put((uint)spans.Count); foreach (var s in spans) { b.Put(s.First); b.Put(s.Many); b.Put(s.Look); } Box(t, "stsc", b.Done());
            b = new Bag(); b.Put(0); b.Put(0); b.Put((uint)k.All.Count); foreach (var (s, i) in k.All) b.Put(s.Sizes[i]); Box(t, "stsz", b.Done());
            bool far = k.Chunks.Count > 0 && k.Chunks[k.Chunks.Count - 1] > uint.MaxValue; b = new Bag(); b.Put(0); b.Put((uint)k.Chunks.Count); foreach (long c in k.Chunks) { if (far) b.Put((uint)(c >> 32)); b.Put((uint)c); } Box(t, far ? "co64" : "stco", b.Done());
            if (k.All.Any(x => !x.From.Whole[x.No])) { var keys = new List<uint>(); for (int i = 0; i < k.All.Count; i++) if (k.All[i].From.Whole[k.All[i].No]) keys.Add((uint)i + 1); b = new Bag(); b.Put(0); b.Put((uint)keys.Count); foreach (uint q in keys) b.Put(q); Box(t, "stss", b.Done()); }
            var info = new MemoryStream(); Box(info, k.Of.Kind == "vide" ? "vmhd" : "smhd", k.Of.Extra); Box(info, "dinf", k.Of.Info); Box(info, "stbl", t.ToArray()); var mdia = new MemoryStream(); Box(mdia, "mdhd", media); Box(mdia, "hdlr", k.Of.Handler); Box(mdia, "minf", info.ToArray()); var o = new MemoryStream(); Box(o, "tkhd", head); Box(o, "mdia", mdia.ToArray()); return o.ToArray();
        }

        private sealed class Bag { private readonly MemoryStream s = new MemoryStream(); public void Put(uint v) { var b = new byte[4]; U32(b, 0, v); s.Write(b, 0, 4); } public void Put(byte[] b) => s.Write(b, 0, b.Length); public byte[] Done() => s.ToArray(); }
        private static void Box(Stream to, string name, byte[] inside) { var h = new byte[8]; U32(h, 0, (uint)inside.Length + 8); for (int i = 0; i < 4; i++) h[4 + i] = (byte)name[i]; to.Write(h, 0, 8); to.Write(inside, 0, inside.Length); }
    }
}
