using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Debrief
{
    /// <summary>
    /// The graphics card may only help with a video when its pictures are the same as those of the processor. Before it is used for the first time, both make
    /// the same small pictures. If they are not alike, for whatever reason, the processor goes on alone, and the video looks as it always did.
    /// </summary>
    internal static class Referee
    {
        private static readonly Dictionary<string, bool> passed = new Dictionary<string, bool>();
        /// <param name="what">For the log.</param> <param name="fault">Tries it out, and tells what is wrong, or null.</param>
        public static bool Of(string what, Func<string> fault)
        {
            if (passed.TryGetValue(what, out bool fine)) return fine; var watch = Stopwatch.StartNew(); string wrong; try { wrong = fault(); } catch (Exception e) { wrong = e.Message; }
            passed[what] = fine = wrong == null; string took = " (" + watch.ElapsedMilliseconds + " ms)."; if (fine) Plugin.Log.LogInfo("The graphics card makes the same " + what + " as the processor" + took); else Plugin.Log.LogWarning("The graphics card does not make the same " + what + " as the processor, so the processor does it alone: " + wrong + took); return fine;
        }
    }
}
