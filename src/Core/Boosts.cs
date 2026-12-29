using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// The rockets that help a heavy aircraft off the ground or bring it to a stop. They stay where they hang and nothing leaves the aircraft, so
    /// the file holds them as a fire on it, with the number of the weapon in its name. Older recordings only say how many are left.
    /// </summary>
    public static class Boosts
    {
        public const string Name = "Rocket ";
        public static string Of(int weapon) => Name + weapon.ToString(CultureInfo.InvariantCulture);
        public static bool Is(string effect) => effect != null && effect.StartsWith(Name, StringComparison.Ordinal) && int.TryParse(effect.Substring(Name.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

        /// <param name="rockets">Which of the weapons of this aircraft are such rockets.</param>
        /// <returns>For each of them the moments at which it was fired.</returns>
        public static Dictionary<int, List<float>> All(Recording rec, Track k, IReadOnlyList<int> rockets)
        {
            var all = rockets.ToDictionary(w => w, _ => new List<float>()); if (rockets.Count == 0) return all; bool told = false;
            foreach (var f in rec.Rockets) if (f.Unit == k.Index) { told = true; if (all.TryGetValue(int.Parse(f.Effect.Substring(Name.Length), CultureInfo.InvariantCulture), out var times)) times.Add(f.T); }
            if (told) return all;
            // Those at the front blow forward and stop the aircraft, those at the rear push it. The older files do not say which were lit, but the speed does.
            var kinds = (k.Loadout ?? "").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length == 3 && f[2].IndexOf("JATO", StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(f => int.TryParse(f[0], out int set) ? set : 99).Select(f => f[2].EndsWith("_F", StringComparison.OrdinalIgnoreCase)).ToList();
            bool Front(int i) => kinds.Count > 0 && kinds[Math.Min(kinds.Count - 1, i * kinds.Count / rockets.Count)]; List<int> Group(bool front) { var some = rockets.Where((_, i) => Front(i) == front).ToList(); return some.Count > 0 ? some : rockets.ToList(); }
            // The rockets of one kind share a counter. When it goes from four to none, all of them were fired within the last second.
            int left = -1, full = 0; float before = 0f; string what = ""; var used = new Dictionary<bool, int> { [false] = 0, [true] = 0 };
            foreach (var s in k.States)
            {
                bool these = s.Weapon != null && (s.Weapon.IndexOf("JATO", StringComparison.OrdinalIgnoreCase) >= 0 || s.Weapon.IndexOf("RATO", StringComparison.OrdinalIgnoreCase) >= 0); if (!these) continue;
                if (s.Weapon != what || s.Rounds > left) { what = s.Weapon; full = Math.Max(full, s.Rounds); }
                else if (s.Rounds < left && full > 0)
                {
                    float t = Math.Max(before, s.T - 0.5f); bool stops = k.At(t + 2.5f).Vel.Length < k.At(t).Vel.Length - 1f; var group = Group(stops); int next = used[stops], per = Math.Max(1, group.Count / full), gone = Math.Min(group.Count - next, s.Rounds <= 0 ? full * per : (left - s.Rounds) * per);
                    for (int i = 0; i < gone; i++) all[group[next++]].Add(t); used[stops] = next >= group.Count ? 0 : next;
                }
                left = s.Rounds; before = s.T;
            }
            return all;
        }
    }
}
