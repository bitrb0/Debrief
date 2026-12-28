using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>Puts marks that would touch each other on the screen into one group.</summary>
    public static class Cluster
    {
        /// <param name="wide">Closer together than this from side to side, and than tall from top to bottom, two marks touch.</param>
        /// <returns>For each group the numbers of its marks. The order stays: the group of the first mark comes first.</returns>
        public static List<List<int>> Of(IList<(float X, float Y)> marks, float wide, float tall)
        {
            var groups = new List<List<int>>(); var taken = new bool[marks.Count];
            for (int i = 0; i < marks.Count; i++)
            {
                if (taken[i]) continue; taken[i] = true; var g = new List<int> { i };
                // Whoever touches anybody in the group belongs to it.
                for (int n = 0; n < g.Count; n++)
                    for (int j = 0; j < marks.Count; j++)
                        if (!taken[j] && Math.Abs(marks[j].X - marks[g[n]].X) < wide && Math.Abs(marks[j].Y - marks[g[n]].Y) < tall) { taken[j] = true; g.Add(j); }
                g.Sort(); groups.Add(g);
            }
            return groups;
        }

        /// <summary>How big the box around one mark may be, so that it stays apart from the box of its neighbour as long as there is room at all.</summary>
        public static float Room(IList<(float X, float Y)> marks, int which, float most, float least)
        {
            float room = most;
            for (int i = 0; i < marks.Count; i++) if (i != which) room = Math.Min(room, Math.Max(Math.Abs(marks[i].X - marks[which].X), Math.Abs(marks[i].Y - marks[which].Y)) * 0.45f);
            return Math.Max(least, room);
        }
    }
}
