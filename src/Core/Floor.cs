using System;

namespace Debrief.Core
{
    /// <summary>Finds a number by a seed. Any number of processor cores may look at once, as long as nothing is put in.</summary>
    internal sealed class Seeds
    {
        private uint[] keys = new uint[1024]; private int[] values = new int[1024], rounds = new int[1024]; private int round = 1, shift = 22; public int Count { get; private set; }
        public void Clear() { round++; Count = 0; }
        private static uint Place(uint key, int shift) => key * 2654435769u >> shift;
        /// <returns>-1 when it is not there.</returns>
        public int Find(uint key) { for (uint at = Place(key, shift), mask = (uint)keys.Length - 1; rounds[at] == round; at = at + 1 & mask) if (keys[at] == key) return values[at]; return -1; }
        public void Set(uint key, int value)
        {
            if (Count * 2 >= keys.Length) Grow(); uint at = Place(key, shift), mask = (uint)keys.Length - 1; for (; rounds[at] == round; at = at + 1 & mask) if (keys[at] == key) { values[at] = value; return; }
            keys[at] = key; values[at] = value; rounds[at] = round; Count++;
        }
        private void Grow()
        {
            var k = keys; var v = values; var r = rounds; int was = round; keys = new uint[k.Length * 2]; values = new int[k.Length * 2]; rounds = new int[k.Length * 2]; shift--; round = 1; Count = 0; for (int i = 0; i < k.Length; i++) if (r[i] == was) Set(k[i], v[i]);
        }
    }

    /// <summary>How high the ground is, without steps from one place to the next. The game is asked once for every few metres.</summary>
    public sealed class Floor
    {
        /// <summary>How far the places are apart at which the game is asked, in metres.</summary>
        public const float Cell = 6f;
        /// <summary>What stands for "no ground here".</summary>
        public const float None = -10000f;
        private readonly Func<int, int, float> ask; private int[] xs = new int[1024], zs = new int[1024]; private float[] highs = new float[1024]; private bool[] used = new bool[1024]; private int count, shift = 22;

        /// <param name="ask">Asks the game for the ground at the middle of a square of this size. NaN when it does not want to be asked any more for now.</param>
        public Floor(Func<int, int, float> ask) { this.ask = ask; }

        /// <summary>Only from where the game may be asked.</summary>
        public float At(float x, float z)
        {
            x = x / Cell - 0.5f; z = z / Cell - 0.5f; int i = (int)Math.Floor(x), j = (int)Math.Floor(z); return Between(Post(i, j), Post(i + 1, j), Post(i, j + 1), Post(i + 1, j + 1), x - i, z - j);
        }

        /// <summary>From anywhere, as long as At is not used meanwhile.</summary>
        /// <returns>False when the game has to be asked first.</returns>
        public bool Try(float x, float z, out float high)
        {
            x = x / Cell - 0.5f; z = z / Cell - 0.5f; int i = (int)Math.Floor(x), j = (int)Math.Floor(z); high = None; if (!Known(i, j, out float a) || !Known(i + 1, j, out float b) || !Known(i, j + 1, out float c) || !Known(i + 1, j + 1, out float d)) return false; high = Between(a, b, c, d, x - i, z - j); return true;
        }

        private static float Between(float a, float b, float c, float d, float u, float v)
        {
            if (a < -9000f || b < -9000f || c < -9000f || d < -9000f) return a; u = Math.Max(0f, Math.Min(1f, u)); v = Math.Max(0f, Math.Min(1f, v)); a += (b - a) * u; c += (d - c) * u; return a + (c - a) * v;
        }

        private static uint Place(int i, int j, int shift) => ((uint)i * 73856093u ^ (uint)j * 19349663u) * 2654435769u >> shift;
        private bool Known(int i, int j, out float high) { for (uint at = Place(i, j, shift), mask = (uint)xs.Length - 1; used[at]; at = at + 1 & mask) if (xs[at] == i && zs[at] == j) { high = highs[at]; return true; } high = 0f; return false; }
        private float Post(int i, int j) { if (Known(i, j, out float high)) return high; high = ask(i, j); if (float.IsNaN(high)) return None; if (count > 150000) { Array.Clear(used, 0, used.Length); count = 0; } Put(i, j, high); return high; }
        private void Put(int i, int j, float high)
        {
            if (count * 2 >= xs.Length) { int[] x = xs, z = zs; float[] h = highs; bool[] u = used; xs = new int[x.Length * 2]; zs = new int[x.Length * 2]; highs = new float[x.Length * 2]; used = new bool[x.Length * 2]; shift--; count = 0; for (int k = 0; k < x.Length; k++) if (u[k]) Put(x[k], z[k], h[k]); }
            uint at = Place(i, j, shift), mask = (uint)xs.Length - 1; while (used[at]) at = at + 1 & mask; xs[at] = i; zs[at] = j; highs[at] = high; used[at] = true; count++;
        }
    }
}
