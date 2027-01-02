using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// The water of a map: the sea at height 0, and the lakes and pools above it, as the game describes them. Asking the game for every moment of a huge
    /// battle took so long that Windows thought it had stopped, and only the game's own thread may ask. This can be asked from anywhere.
    /// </summary>
    public sealed class Lakes
    {
        /// <summary>One box of water. Its three rows turn a place on the map into one inside the box, where each side goes from -0.5 to 0.5.</summary>
        private struct Box { public Vec3 X, Y, Z; public double OffX, OffY, OffZ, High; }
        private const float Cell = 400f; private const int Many = 4096;
        private readonly List<Box> boxes = new List<Box>(); private readonly Dictionary<(int, int), List<int>> cells = new Dictionary<(int, int), List<int>>(); private readonly List<int> huge = new List<int>();
        public int Count => boxes.Count;
        /// <summary>No water is higher than this.</summary>
        public float Top { get; private set; }

        /// <param name="middle">On the map.</param> <param name="right">Where its sides point, each one metre long.</param> <param name="size">How long the sides are.</param>
        public void Add(Vec3 middle, Vec3 right, Vec3 up, Vec3 forward, Vec3 size)
        {
            if (!(Math.Abs(size.X) > 1e-4f && Math.Abs(size.Y) > 1e-4f && Math.Abs(size.Z) > 1e-4f)) return;
            Box b; b.X = right * (1f / size.X); b.Y = up * (1f / size.Y); b.Z = forward * (1f / size.Z); b.OffX = Dot(b.X, middle); b.OffY = Dot(b.Y, middle); b.OffZ = Dot(b.Z, middle); b.High = size.Y; int n = boxes.Count; boxes.Add(b);
            float Half(Func<Vec3, float> of) => 0.5f * (Math.Abs(of(right) * size.X) + Math.Abs(of(up) * size.Y) + Math.Abs(of(forward) * size.Z)); float wide = Half(v => v.X) + 1f, deep = Half(v => v.Z) + 1f; Top = Math.Max(Top, middle.Y + Half(v => v.Y));
            int x0 = In(middle.X - wide), x1 = In(middle.X + wide), z0 = In(middle.Z - deep), z1 = In(middle.Z + deep); if ((x1 - x0 + 1L) * (z1 - z0 + 1L) > Many) { huge.Add(n); return; }
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) { if (!cells.TryGetValue((x, z), out var here)) cells[(x, z)] = here = new List<int>(); here.Add(n); }
        }
        private static int In(float v) => (int)Math.Floor(Math.Max(-1e6f, Math.Min(1e6f, v)) / Cell);
        private static double Dot(Vec3 a, Vec3 b) => (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;

        /// <summary>How high the water is at a place, by the same rule as WaterManager in the game: what is inside a lake is as deep as the lake says, and everything else goes by the sea.</summary>
        public float Surface(Vec3 at)
        {
            double deep = -at.Y; if (at.Y < Top) { if (cells.TryGetValue((In(at.X), In(at.Z)), out var here)) foreach (int i in here) Look(i, at, ref deep); foreach (int i in huge) Look(i, at, ref deep); } return (float)(at.Y + deep);
        }
        private void Look(int i, Vec3 at, ref double deep)
        {
            var b = boxes[i]; double y = Dot(b.Y, at) - b.OffY; if (Math.Abs(y) >= 0.5 || Math.Abs(Dot(b.X, at) - b.OffX) >= 0.5 || Math.Abs(Dot(b.Z, at) - b.OffZ) >= 0.5) return; double d = (0.5 - y) * b.High; if (d > deep) deep = d;
        }
    }
}
