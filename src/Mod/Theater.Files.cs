using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Looking after the recordings: locking, renaming, deleting, and clearing out old ones.</summary>
    internal sealed partial class Theater
    {
        /// <summary>Locked recordings live in a folder of their own, so they are just as easy to find outside the game.</summary>
        private static string SavedFolder => Path.Combine(Plugin.Folder, "Saved Recordings");
        private const string Stamp = "yyyy-MM-dd HH-mm-ss";
        private static readonly int[] keepChoices = { 7, 30, 60, 90, 0 };
        private FileRow renaming; private string newName = ""; private bool focusName;

        private static bool Dated(string title, out DateTime when)
        {
            when = default;
            return title.Length >= Stamp.Length && DateTime.TryParseExact(title.Substring(0, Stamp.Length), Stamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out when);
        }

        /// <summary>What a recording is called, without the date in front.</summary>
        private static string NameOf(FileRow f)
        {
            string s = Dated(f.Title, out _) ? f.Title.Substring(Stamp.Length).Trim() : f.Title;
            return s != "" ? s : f.Mission != "" ? f.Mission : "Recording";
        }

        private static string Free(string folder, string title)
        {
            string path = Path.Combine(folder, title + ReplayFile.Extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, title + " (" + n + ")" + ReplayFile.Extension);
            return path;
        }

        private void Lock(FileRow f)
        {
            try
            {
                string folder = f.Saved ? Plugin.Folder : SavedFolder;
                Directory.CreateDirectory(folder);
                string to = Free(folder, f.Title);
                File.Move(f.Path, to); Bookmarks.Follow(f.Path, to); Renamed(f.Title, Path.GetFileNameWithoutExtension(to));
                // An old recording that is unlocked gets its full time again, and does not vanish at the next start.
                if (f.Saved) File.SetCreationTime(to, DateTime.Now);
                message = f.Saved ? NameOf(f) + " is unlocked." : NameOf(f) + " is locked. It is under Saved Recordings now.";
            }
            catch (Exception e) { message = "Could not " + (f.Saved ? "unlock" : "lock") + " it: " + e.Message; }
            ListFiles();
        }

        private void Rename(FileRow f, string name)
        {
            renaming = null;
            name = Recorder.Safe(name).Trim().TrimEnd('.').Trim();
            if (name == "" || name == NameOf(f)) return;
            try { string to = Free(Path.GetDirectoryName(f.Path), f.From.ToString(Stamp, System.Globalization.CultureInfo.InvariantCulture) + " " + name); File.Move(f.Path, to); Bookmarks.Follow(f.Path, to); Renamed(f.Title, Path.GetFileNameWithoutExtension(to)); message = "Renamed to " + name + "."; }
            catch (Exception e) { message = "Could not rename it: " + e.Message; }
            ListFiles();
        }

        private static DateTime AgeFrom(FileInfo f) => f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime;

        /// <summary>
        /// Deletes unlocked recordings that are older than the player wants to keep. It only runs when the game starts, so that
        /// clicking through the choices in the window never deletes anything.
        /// </summary>
        private void ClearOld()
        {
            int days = Settings.KeepDays.Value;
            if (days <= 0 || !Directory.Exists(Plugin.Folder)) return;
            // An edit is nothing without its recording. One that cannot be read may need any of them, so then nothing is deleted.
            var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); if (Directory.Exists(EditsFolder)) foreach (var f in Directory.GetFiles(EditsFolder, "*" + Edit.Extension)) try { needed.Add(Edit.Load(f).Recording); } catch (Exception e) { Plugin.Log.LogWarning("No old recordings were deleted, because an edit could not be read: " + e.Message); return; }
            foreach (var f in new DirectoryInfo(Plugin.Folder).GetFiles("*" + ReplayFile.Extension, SearchOption.TopDirectoryOnly))
                try
                {
                    if (needed.Contains(Path.GetFileNameWithoutExtension(f.Name))) continue; if ((DateTime.Now - AgeFrom(f)).TotalDays <= days) continue;
                    ReplayFile.LoadHeader(f.FullName);   // nothing but our own recordings
                    f.Delete(); Bookmarks.Forget(f.FullName); Plugin.Log.LogInfo("Deleted " + f.Name + ", which was older than " + days + " days and not locked.");
                }
                catch (Exception e) { Plugin.Log.LogWarning("Left " + f.Name + " alone: " + e.Message); }
        }
    }
}
