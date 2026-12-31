using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// Bookmarks of a recording, set with a key while flying or while watching. They lie in a small text file beside the recording, so that the recording
    /// itself stays as it is, and older versions can still open it.
    /// </summary>
    public static class Bookmarks
    {
        public const string Extension = ".marks"; public const float Apart = 1f;
        public static string Of(string recording) => Path.ChangeExtension(recording, Extension);
        private static string Text(float t) => t.ToString("0.00", CultureInfo.InvariantCulture);
        /// <summary>Written at once, so that a crash of the game does not lose it.</summary>
        public static void Add(string recording, float t) => File.AppendAllText(Of(recording), Text(t) + Environment.NewLine);
        public static List<float> Load(string recording)
        {
            var all = new List<float>(); string path = Of(recording); if (!File.Exists(path)) return all;
            foreach (var line in File.ReadAllLines(path)) if (float.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float t) && t >= 0f && !float.IsInfinity(t)) all.Add(t);
            all.Sort(); for (int i = all.Count - 1; i > 0; i--) if (all[i] - all[i - 1] < Apart * 0.5f) all.RemoveAt(i); return all;
        }
        public static void Save(string recording, IEnumerable<float> marks)
        {
            string path = Of(recording); var all = marks.OrderBy(t => t).Select(Text).ToArray(); if (all.Length == 0) { if (File.Exists(path)) File.Delete(path); return; } File.WriteAllLines(path, all);
        }
        /// <summary>After the recording was renamed or moved.</summary>
        public static void Follow(string from, string to) { string a = Of(from), b = Of(to); if (!File.Exists(a) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return; if (File.Exists(b)) File.Delete(b); File.Move(a, b); }
        public static void Forget(string recording) { string path = Of(recording); if (File.Exists(path)) File.Delete(path); }
    }
}
