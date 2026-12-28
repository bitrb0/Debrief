using System;
using System.IO;
using System.Text;

namespace Debrief.Core
{
    /// <summary>Reads a plain WAV file, so that a player can put in a recording of their own.</summary>
    public static class WaveFile
    {
        public static float[] Load(string path, out int rate)
        {
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (Word(r) != "RIFF") throw new InvalidDataException("not a WAV file"); r.ReadInt32(); if (Word(r) != "WAVE") throw new InvalidDataException("not a WAV file");
                int kind = 0, channels = 0, bits = 0; rate = 0;
                while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
                {
                    string what = Word(r); long size = r.ReadUInt32(), next = r.BaseStream.Position + size + (size & 1);
                    if (what == "fmt ") { kind = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadUInt16(); bits = r.ReadUInt16(); if (kind == 0xFFFE && size >= 26) { r.ReadBytes(8); kind = r.ReadUInt16(); } }
                    else if (what == "data")
                    {
                        if (channels < 1 || rate < 4000 || rate > 200000 || !(kind == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32) || kind == 3 && bits == 32)) throw new InvalidDataException("this kind of WAV is not supported");
                        int each = bits / 8 * channels; long left = Math.Min(size, r.BaseStream.Length - r.BaseStream.Position); int n = (int)Math.Min(left / each, rate * 30L); var made = new float[n];
                        for (int i = 0; i < n; i++)
                        {
                            float sum = 0f;
                            for (int c = 0; c < channels; c++) sum += kind == 3 ? r.ReadSingle() : bits == 8 ? (r.ReadByte() - 128) / 128f : bits == 16 ? r.ReadInt16() / 32768f : bits == 24 ? ((r.ReadByte() << 8 | r.ReadByte() << 16 | r.ReadByte() << 24) >> 8) / 8388608f : r.ReadInt32() / 2147483648f;
                            made[i] = sum / channels;
                        }
                        return made;
                    }
                    r.BaseStream.Position = Math.Min(next, r.BaseStream.Length);
                }
                throw new InvalidDataException("there is no sound in it");
            }
        }
        private static string Word(BinaryReader r) => Encoding.ASCII.GetString(r.ReadBytes(4));
    }
}
