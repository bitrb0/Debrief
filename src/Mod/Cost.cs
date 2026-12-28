using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Debrief
{
    /// <summary>What took long within one frame, for the log. A few looks at the clock cost next to nothing.</summary>
    internal static class Cost
    {
        private static readonly Stopwatch clock = Stopwatch.StartNew(); private static readonly Dictionary<string, double> all = new Dictionary<string, double>(); private static double last, worst; private static string slowest;
        public static double Now => clock.Elapsed.TotalMilliseconds;
        /// <summary>From here on the time counts.</summary>
        public static void Begin() => last = Now;
        /// <summary>Whatever happened since the last call was this.</summary>
        public static void Was(string what) { double now = Now; all.TryGetValue(what, out double sum); all[what] = sum + now - last; last = now; }
        /// <summary>One single thing, which is only kept if nothing else took longer.</summary>
        public static void One(double since, string what) { double ms = Now - since; if (ms > worst) { worst = ms; slowest = what; } }
        /// <summary>What there is to say about this frame. Then it starts anew.</summary>
        public static string Tell(bool wanted)
        {
            string s = ""; if (wanted) { s = string.Join(", ", all.Where(x => x.Value > 3).OrderByDescending(x => x.Value).Select(x => x.Key + " " + x.Value.ToString("0"))); if (worst > 3) s += (s == "" ? "" : "; ") + "longest: " + slowest + " " + worst.ToString("0"); if (s != "") s = " (" + s + ")"; }
            all.Clear(); worst = 0; slowest = null; return s;
        }
    }
}
