using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Debrief.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Debrief
{
    /// <summary>
    /// The ground of the map. It is measured from the loaded landscape and painted in squares, finer ones the further one
    /// zooms in, so it stays sharp where the game's own picture would turn into a blur. Measuring takes a little of every
    /// frame and painting happens beside the game. Until a square is ready, a coarser one stands in.
    /// </summary>
    internal sealed class Chart
    {
        private const int Cells = 64, Pixels = 256, Most = 360;
        private sealed class Square { public float[] Ground; public int Done; public Task<byte[]> Paint; public Texture2D Picture; public float Used; }
        private readonly Dictionary<(int, int, int), Square> squares = new Dictionary<(int, int, int), Square>();
        private readonly List<(int Level, int X, int Y)> wanted = new List<(int, int, int)>();
        private readonly Dictionary<int, bool> small = new Dictionary<int, bool>();
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private readonly float whole; private readonly int deepest, mask = GameBridge.GroundLayers;
        private Vector3 synced = new Vector3(float.NaN, 0, 0);

        /// <summary>False when the landscape cannot be measured here. The game's own picture is used then.</summary>
        public bool Works { get; private set; } = true;
        public static readonly Color Sea = new Color32(16, 26, 38, 255);

        /// <param name="size">Metres from one side of the map to the other.</param>
        public Chart(float size)
        {
            whole = size;
            while (deepest < 10 && whole / (1 << deepest + 1) / Cells >= 3f) deepest++;
            for (int level = 0; level < 3; level++) for (int x = 0; x < 1 << level; x++) for (int y = 0; y < 1 << level; y++) wanted.Add((level, x, y));
        }

        public void Destroy() { foreach (var q in squares.Values) if (q.Picture != null) Object.Destroy(q.Picture); squares.Clear(); Works = false; }

        /// <summary>Measures for so many milliseconds. Called every frame, also before the map is opened for the first time.</summary>
        public void Work(float budget, Vector3 origin)
        {
            if (!Works) return;
            watch.Restart();
            int painting = 0;
            foreach (var pair in squares)
            {
                var q = pair.Value;
                if (q.Paint == null) continue;
                if (!q.Paint.IsCompleted) { painting++; continue; }
                q.Picture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                q.Picture.LoadRawTextureData(q.Paint.Result); q.Picture.Apply(false, true); q.Paint = null;
                if (watch.Elapsed.TotalMilliseconds > budget) return;
            }
            if (painting > 3) return;
            // The world is moved around the camera now and then. With time standing still, nothing else tells the physics.
            if (synced != origin) { synced = origin; Physics.SyncTransforms(); }
            foreach (var key in wanted)
            {
                if (!squares.TryGetValue(key, out var q)) { MakeRoom(); squares[key] = q = new Square { Ground = new float[Relief.Side(Cells) * Relief.Side(Cells)], Used = Time.unscaledTime }; }
                if (q.Ground == null) continue;
                float size = whole / (1 << key.Level), cell = size / Cells, west = key.X * size - whole / 2, south = key.Y * size - whole / 2; int side = Relief.Side(Cells);
                while (q.Done < q.Ground.Length)
                {
                    q.Ground[q.Done] = Height(west + (q.Done % side - Relief.Apron) * cell, south + (q.Done / side - Relief.Apron) * cell, origin); q.Done++;
                    if (q.Done % 32 == 0 && watch.Elapsed.TotalMilliseconds > budget) return;
                }
                var ground = q.Ground; q.Ground = null;
                if (key.Level == 0 && Array.TrueForAll(ground, h => h == Relief.NoGround)) throw new InvalidOperationException("no ground was found");
                q.Paint = Task.Run(() => Relief.Paint(ground, Cells, cell, Pixels));
                if (++painting > 3) return;
            }
        }

        private void MakeRoom()
        {
            if (squares.Count < Most) return;
            var oldest = default((int, int, int)); float used = float.MaxValue;
            foreach (var pair in squares) if (pair.Key.Item1 > 1 && pair.Value.Paint == null && pair.Value.Used < used) { used = pair.Value.Used; oldest = pair.Key; }
            if (used == float.MaxValue) return;
            if (squares[oldest].Picture != null) Object.Destroy(squares[oldest].Picture);
            squares.Remove(oldest);
        }

        private float Height(float x, float z, Vector3 origin)
        {
            var from = new Vector3(x + origin.x, origin.y + 9000f, z + origin.z); float found = Relief.NoGround;
            for (int i = 0; i < 4 && Physics.Raycast(from, Vector3.down, out var hit, 12000f, mask, QueryTriggerInteraction.Ignore); i++)
            {
                found = hit.point.y - origin.y;
                // Houses and bridges are not part of the landscape, so look below them.
                int id = hit.collider.GetInstanceID();
                if (!small.TryGetValue(id, out bool thing)) { var b = hit.collider.bounds.size; small[id] = thing = Mathf.Max(b.x, b.z) < 600f; }
                if (!thing) break;
                from.y = hit.point.y - 0.05f;
            }
            return found;
        }

        /// <param name="scale">Screen units per metre.</param>
        /// <param name="dense">Pixels per screen unit.</param>
        public void Draw(Rect area, Vector2 middle, float scale, float dense)
        {
            float pixel = 1f / (scale * dense);
            int level = Mathf.Clamp(Mathf.CeilToInt(Mathf.Log(whole / (Pixels * pixel * 1.15f), 2f)), 0, deepest), n = 1 << level;
            float size = whole / n, halfX = area.width / 2 / scale, halfY = area.height / 2 / scale;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((middle.x - halfX + whole / 2) / size)), x1 = Mathf.Min(n - 1, Mathf.FloorToInt((middle.x + halfX + whole / 2) / size));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((middle.y - halfY + whole / 2) / size)), y1 = Mathf.Min(n - 1, Mathf.FloorToInt((middle.y + halfY + whole / 2) / size));
            wanted.Clear(); wanted.Add((0, 0, 0));
            int coarse = Mathf.Max(0, level - 2), by = level - coarse;
            for (int x = x0 >> by; x <= x1 >> by; x++) for (int y = y0 >> by; y <= y1 >> by; y++) wanted.Add((coarse, x, y));
            int head = wanted.Count;
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { wanted.Add((level, x, y)); Draw(level, x, y, size, area, middle, scale, dense); }
            var centre = new Vector2((middle.x + whole / 2) / size - 0.5f, (middle.y + whole / 2) / size - 0.5f);
            wanted.Sort(head, wanted.Count - head, Comparer<(int Level, int X, int Y)>.Create((a, b) => (new Vector2(a.X, a.Y) - centre).sqrMagnitude.CompareTo((new Vector2(b.X, b.Y) - centre).sqrMagnitude)));
        }

        private void Draw(int level, int x, int y, float size, Rect area, Vector2 middle, float scale, float dense)
        {
            for (int up = 0; up <= level; up++)
            {
                if (!squares.TryGetValue((level - up, x >> up, y >> up), out var q)) continue;
                q.Used = Time.unscaledTime;
                if (q.Picture == null) continue;
                // Edges on whole pixels, the same for both neighbours, so that no gap shows.
                float Snap(float v) => Mathf.Round(v * dense) / dense;
                float left = Snap(area.center.x + (x * size - whole / 2 - middle.x) * scale), right = Snap(area.center.x + ((x + 1) * size - whole / 2 - middle.x) * scale);
                float bottom = Snap(area.center.y - (y * size - whole / 2 - middle.y) * scale), top = Snap(area.center.y - ((y + 1) * size - whole / 2 - middle.y) * scale);
                float a = Mathf.Max(left, area.x), b = Mathf.Min(right, area.xMax), c = Mathf.Max(top, area.y), d = Mathf.Min(bottom, area.yMax);
                if (b <= a || d <= c) return;
                float part = 1f / (1 << up), u = (x & (1 << up) - 1) * part, v = (y & (1 << up) - 1) * part, wide = part / (right - left), high = part / (bottom - top);
                GUI.DrawTextureWithTexCoords(new Rect(a, c, b - a, d - c), q.Picture, new Rect(u + (a - left) * wide, v + (bottom - d) * high, (b - a) * wide, (d - c) * high), false);
                return;
            }
        }
    }
}
