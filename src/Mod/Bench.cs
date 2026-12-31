using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace Debrief
{
    /// <summary>
    /// Where the time of a render goes. The frame is cut into stages that follow one another, so together they are the whole time. What other threads do is
    /// counted apart, because it runs beside the game. A few looks at the clock for each pass cost next to nothing.
    /// </summary>
    internal static class Bench
    {
        public enum Stage { Game, Waiting, Setup, Models, Effects, Smoke, Vapor, Rest, Others, Drawing, Screen, Fetch, Adding, Finishing, Encoding, Handing }
        private const int First = (int)Stage.Adding;   // from here on: other threads
        private static readonly int count = Enum.GetValues(typeof(Stage)).Length;
        private static readonly long[] ticks = new long[count]; private static long last; private static readonly FrameTiming[] timing = new FrameTiming[1]; private static double card; private static int cards;
        public static bool On { get; private set; } public static int Passes, Idle, Frames;

        public static void Begin() { Array.Clear(ticks, 0, count); card = 0; cards = Passes = Idle = Frames = 0; last = Stopwatch.GetTimestamp(); On = true; }
        public static void End() => On = false;
        /// <summary>Whatever the game's own thread did since the last call was this.</summary>
        public static void Was(Stage s) { if (!On) return; long now = Stopwatch.GetTimestamp(); ticks[(int)s] += now - last; last = now; }
        /// <summary>For the other threads: when something begins, and what it was.</summary>
        public static long Now => Stopwatch.GetTimestamp();
        public static void Beside(Stage s, long since) { if (On) Interlocked.Add(ref ticks[(int)s], Stopwatch.GetTimestamp() - since); }
        /// <summary>What the graphics card needed for a frame, if the game can tell.</summary>
        public static void Card() { if (!On) return; FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0 && timing[0].gpuFrameTime < 5000 /* now and then it is a number without any sense */) { card += timing[0].gpuFrameTime; cards++; } }
        /// <summary>Seconds that the graphics card needed for each frame, or 0 when the game cannot tell.</summary>
        public static double CardFrame => cards > 0 ? card / cards / 1000.0 : 0;
        public static double Seconds(Stage s) => Interlocked.Read(ref ticks[(int)s]) / (double)Stopwatch.Frequency;

        /// <summary>All of it in milliseconds for each pass, and for each picture what happens once a picture.</summary>
        public static string Tell(long pictures)
        {
            double per = 1000.0 / Math.Max(1, Passes); string Part(int i) => (Stage)i + " " + (Seconds((Stage)i) * per).ToString("0.00");
            return "ms for each pass: " + string.Join(", ", Enumerable.Range(0, First).Select(Part)) + "; beside it: " + string.Join(", ", Enumerable.Range(First, count - First).Select(Part)) + "; graphics card " + (cards > 0 ? (card / cards).ToString("0.00") : "unknown") + "; " + Passes + " passes in " + Frames + " frames, " + Idle + " frames only waited, " + pictures + " pictures.";
        }
    }
}
