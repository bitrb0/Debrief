using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>Finds a free place for a button on a screen that others have put buttons on.</summary>
    public static class Berth
    {
        private const float Edge = 18f, Room = 12f;
        /// <summary>The corner that is asked for, or else the first free place straight above it or below it, or else the same in the next corner.</summary>
        public static (float X, float Y) Free(bool left, bool top, float width, float height, float w, float h, List<(float X0, float Y0, float X1, float Y1)> taken)
        {
            foreach (var (l, t) in new[] { (left, top), (!left, top), (left, !top), (!left, !top) })
                for (float off = 0f; off < height * 0.4f; off += 6f)
                {
                    float x = l ? Edge : width - Edge - w, y = t ? Edge + off : height - Edge - h - off; bool hit = false;
                    foreach (var b in taken) if (x < b.X1 + Room && x + w > b.X0 - Room && y < b.Y1 + Room && y + h > b.Y0 - Room) { hit = true; break; } if (!hit) return (x, y);
                }
            return (left ? Edge : width - Edge - w, top ? Edge : height - Edge - h);
        }
    }
}
