using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using BepInEx.Configuration;
using Debrief.Core;

namespace Debrief
{
    /// <summary>
    /// The file of a film while it is being made. Every few minutes the pictures so far are closed into a piece that is complete in itself. When the game
    /// closes halfway, for whatever reason, only the last few minutes are lost, and the film can go on from there. In the end the pieces become one file.
    /// </summary>
    internal sealed class Pieces
    {
        private const string Sheet0 = "cinematic.edit", Notes = "render.txt", SoundName = "sound.mp4";
        private readonly string file, folder; private readonly int width, height, fps; private readonly long bits, pictures; private volatile Mp4[] all = new Mp4[0]; private volatile string[] names = new string[0]; private readonly object door = new object();
        private Mp4 now, sound; private int count; private long done; private readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew(); private volatile string error; private volatile bool finished, joining, dropped;
        public string Folder => folder; public string Error => error ?? all.Select(m => m.Error).FirstOrDefault(e => e != null);
        public bool Done => finished; public float Joined { get; private set; } public bool Silenced { get; private set; } public bool Hardware => all.Length > 0 && all[0].Hardware; public string Story => all.Length > 0 ? all[0].Story : "";
        /// <summary>How many pieces there are that a crash cannot harm any more.</summary>
        public int Safe => names.Count(File.Exists);

        public static string FolderOf(string file) => Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + ".unfinished");

        /// <param name="from">The first picture that is still missing.</param>
        public Pieces(string file, int width, int height, int fps, long bits, long pictures, long from, Edit edit, double start, double length)
        {
            this.file = file; folder = FolderOf(file); this.width = width; this.height = height; this.fps = fps; this.bits = bits; this.pictures = pictures; done = from; Directory.CreateDirectory(folder); if (from > 0) { names = Finished(folder).ToArray(); return; }
            // Whatever lies there from before has no complete piece, or this would go on from it.
            edit.Save(Path.Combine(folder, Sheet0)); File.WriteAllLines(Path.Combine(folder, Notes), new[] { "This folder belongs to a video that Debrief has not finished. In the game, press Render for the same cinematic to continue it.", "file\t" + file, "pictures\t" + pictures.ToString(CultureInfo.InvariantCulture), "part\t" + start.ToString("R", CultureInfo.InvariantCulture) + "\t" + length.ToString("R", CultureInfo.InvariantCulture) }.Concat(Look.Select(s => "set\t" + s.Definition.Key + "\t" + s.GetSerializedValue())));
        }

        public static bool HasSound(string file) => File.Exists(Path.Combine(FolderOf(file), SoundName));
        /// <summary>The whole sound goes into a file of its own first.</summary>
        public void Sound(SoundTape tape)
        {
            sound = new Mp4(Path.Combine(folder, SoundName), 0, 0, fps, 0, true); var to = sound; long end = (long)((double)pictures / fps * Mp4.Rate);
            new Thread(() => { try { for (long at = 0; at < end && !to.Done;) { int n = (int)Math.Min(Mp4.Rate / 5, end - at); to.Sound(tape.Cut(at, n, Mp4.Rate, 0.03f), n * 2); at += n; } } catch (Exception e) { Plugin.Log.LogError("The sound of the video: " + e); } to.Finish(); }) { IsBackground = true, Name = "Debrief sound file" }.Start();
        }

        public byte[] Sheet() { lock (door) return dropped ? new byte[width * height * 3 / 2] : (now ?? Next()).Sheet(); }
        private Mp4 Next() { string name; int n = names.Length + 1; do name = Path.Combine(folder, "piece " + n++.ToString("000", CultureInfo.InvariantCulture) + ".mp4"); while (File.Exists(name)); count = 0; watch.Restart(); now = new Mp4(name, width, height, fps, bits, false); names = names.Append(name).ToArray(); all = all.Append(now).ToArray(); return now; }
        public void Picture(byte[] nv12)
        {
            Mp4 to; lock (door) { if (dropped) return; to = now ?? Next(); } to.Picture(nv12); count++; done++;
            if (done < pictures && count >= 30 && watch.Elapsed.TotalMinutes >= Settings.RenderPiece.Value) { to.Finish(); lock (door) now = null; Plugin.Log.LogInfo("Saved the video up to picture " + done + " of " + pictures + "."); }
        }

        /// <summary>No more pictures are coming. The pieces become one file, on a thread of its own.</summary>
        public void Finish()
        {
            if (joining) return; joining = true; now?.Finish(); new Thread(() =>
            {
                try
                {
                    foreach (var m in all) while (!m.Done) Thread.Sleep(20); if (Error != null) return; if (sound != null) while (!sound.Done) Thread.Sleep(20);
                    string heard = Path.Combine(folder, SoundName), whole = Path.Combine(folder, "whole.mp4"); if (!File.Exists(heard)) { if (sound != null) { Silenced = true; Plugin.Log.LogWarning("Windows did not take the sound: " + sound.Error); } heard = null; }
                    int n = Joiner.Join(names, heard, whole, p => Joined = p); if (n != pictures) throw new InvalidDataException("There are " + n + " pictures instead of " + pictures + "."); if (File.Exists(file)) File.Delete(file); File.Move(whole, file); Clear(folder);
                }
                catch (Exception e) { error = "The segments of the video could not be put together: " + e.Message + " They are still in \"" + folder + "\"."; }
                finally { finished = true; }
            }) { IsBackground = true, Name = "Debrief joining" }.Start();
        }

        /// <summary>Stops. Finished pieces stay where they are, to go on from later.</summary>
        public void Drop()
        {
            if (joining) return; lock (door) { dropped = true; now?.Drop(); } sound?.Finish(); foreach (var m in all) m.Wait(8000); sound?.Wait(8000); if (Safe == 0) Clear(folder);
        }

        private static IEnumerable<string> Finished(string folder) => Directory.GetFiles(folder, "piece *.mp4").Where(f => Path.GetFileName(f).IndexOf(".unfinished", StringComparison.OrdinalIgnoreCase) < 0).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
        /// <summary>Removes only what Debrief itself put there.</summary>
        public static void Clear(string folder)
        {
            try { foreach (var f in Directory.GetFiles(folder)) { string n = Path.GetFileName(f); if (n.StartsWith("piece ", StringComparison.Ordinal) && n.EndsWith(".mp4", StringComparison.Ordinal) || n.StartsWith("sound", StringComparison.Ordinal) && n.EndsWith(".mp4", StringComparison.Ordinal) || n == "whole.mp4" || n == Sheet0 || n == Notes) File.Delete(f); } if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder); }
            catch (Exception e) { Plugin.Log.LogWarning("Something is left in " + folder + ": " + e.Message); }
        }

        /// <summary>Everything about a video that can be set.</summary>
        private static ConfigEntryBase[] Look => new ConfigEntryBase[] { Settings.RenderHeight, Settings.RenderFps, Settings.RenderQuality, Settings.RenderLook, Settings.RenderVapor, Settings.RenderCone, Settings.RenderSmoke, Settings.RenderStir, Settings.RenderFlames, Settings.RenderSharp, Settings.RenderBars, Settings.RenderFades, Settings.RenderSound, Settings.RenderGlass, Settings.RenderShutter, Settings.RenderFocus, Settings.RenderGlow, Settings.RenderGrain, Settings.RenderCorners, Settings.RenderExposure, Settings.RenderContrast, Settings.RenderColor, Settings.RenderWarmth };

        /// <summary>A video that was not finished, and can be.</summary>
        internal sealed class Rest
        {
            public string Folder, File; public Edit Edit; public long Done, Pictures; public double Start, Length; public DateTime When; public readonly List<(string Key, string Value)> Set = new List<(string, string)>(); public string Sheet => Path.Combine(Folder, Sheet0);
            public void Apply() { foreach (var (key, value) in Set) { var s = Look.FirstOrDefault(x => x.Definition.Key == key); if (s != null) s.SetSerializedValue(value); } }
            public bool Is(Edit e) { string[] Plain(Edit x) => x.Write().Where(l => !l.StartsWith("made with\t", StringComparison.Ordinal) && !l.StartsWith("name\t", StringComparison.Ordinal)).ToArray(); return Plain(e).SequenceEqual(Plain(Edit)); }
        }

        /// <summary>The newest unfinished video of a cinematic in a folder, or null.</summary>
        public static Rest Find(string where, Edit of)
        {
            Rest best = null; if (of == null || !Directory.Exists(where)) return null; string[] folders; try { folders = Directory.GetDirectories(where, "*.unfinished"); } catch (Exception) { return null; }
            foreach (var f in folders) try
            {
                string sheet = Path.Combine(f, Sheet0), notes = Path.Combine(f, Notes); if (!File.Exists(sheet) || !File.Exists(notes)) continue; var r = new Rest { Folder = f, Edit = Edit.Load(sheet), When = Directory.GetLastWriteTime(f) }; if (!r.Is(of) && !(r.Edit.Name == of.Name && r.Edit.Print == of.Print)) continue;
                foreach (var line in File.ReadAllLines(notes)) { var p = line.Split('\t'); if (p.Length > 1 && p[0] == "pictures") long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out r.Pictures); else if (p.Length > 2 && p[0] == "part") { double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out r.Start); double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out r.Length); } else if (p.Length > 2 && p[0] == "set") r.Set.Add((p[1], p[2])); }
                // The folder may have been moved or renamed since.
                string name = Path.GetFileName(f); r.File = Path.Combine(where, name.Substring(0, name.Length - ".unfinished".Length) + ".mp4"); foreach (var piece in Finished(f)) { int n = Joiner.Pictures(piece); if (n == 0) throw new InvalidDataException(Path.GetFileName(piece) + " cannot be read."); r.Done += n; } if (r.Done > 0 && r.Pictures >= r.Done && (best == null || r.When > best.When)) best = r;
            }
            catch (Exception e) { Plugin.Log.LogWarning("An unfinished video in " + f + " cannot go on: " + e.Message); }
            return best;
        }
    }
}
