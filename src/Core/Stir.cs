using System;
using System.Collections.Generic;

namespace Debrief.Core
{
    /// <summary>
    /// What aircraft do to smoke. A wing that carries an aircraft leaves two whirls behind its tips, which turn against each other and press each other
    /// down. Smoke near them is wound up into spirals. This follows any piece of smoke through that, from the time alone, so it also works backwards.
    /// </summary>
    public sealed class Stir
    {
        /// <summary>One aircraft passing one place.</summary>
        public struct Pass { public float When, Along, Half, Spin, Sink; public Vec3 Middle, Ahead, Right, Up; public bool Own; /// <summary>For smoke on a runway: how high the ground is, seen from the middle. Air cannot go through it, so it runs along it to the sides and curls up there.</summary>
            public bool Low; public float Floor; }
        private struct Leg { public Track Who; public float From, To, Half, Along; public Vec3 A, B; }
        /// <summary>How long a wake is followed, in seconds.</summary>
        public const float Lasts = 12f;
        private const float Cell = 160f, Step = 0.4f, Fades = 7f, Apart = 0.785f;
        private readonly Dictionary<(int, int), List<Leg>> legs = new Dictionary<(int, int), List<Leg>>();
        private static int In(float x) => (int)Math.Floor(x / Cell);
        public int Count { get; private set; }

        /// <param name="half">Half the span of an aircraft in metres.</param>
        public Stir(Recording rec, float from, float to, Func<Track, float> half)
        {
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Aircraft) continue; float end = Math.Min(to, Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? float.MaxValue : k.DestroyedAt)), t = Math.Max(from, k.Start); if (end <= t) continue; float h = Math.Max(3f, Math.Min(25f, half(k))), gone = 0f; var a = k.At(t).Pos;
                for (; t < end; t += Step)
                {
                    float next = Math.Min(end, t + Step); var b = k.At(next).Pos; float far = Vec3.Distance(a, b); if (next - t < 0.05f) break;
                    // Parked and taxiing aircraft leave the air as it is.
                    if (far > 30f * (next - t) && far < 900f * (next - t))
                    {
                        var leg = new Leg { Who = k, From = t, To = next, A = a, B = b, Half = h, Along = gone }; float r = 3.6f * h + 45f; Count++;
                        for (int x = In(Math.Min(a.X, b.X) - r); x <= In(Math.Max(a.X, b.X) + r); x++) for (int z = In(Math.Min(a.Z, b.Z) - r); z <= In(Math.Max(a.Z, b.Z) + r); z++) { if (!legs.TryGetValue((x, z), out var l)) legs[(x, z)] = l = new List<Leg>(); l.Add(leg); }
                    }
                    gone += far; a = b;
                }
            }
            foreach (var l in legs.Values) l.Sort((a, b) => a.From.CompareTo(b.From));
        }

        /// <summary>How strongly the air turns behind a wing, in square metres per second: the lift, spread over the span and the speed.</summary>
        public static float Turning(float half, float speed, float load)
        {
            float mass = 2200f * (float)Math.Pow(half, 1.1), g = Math.Max(-9f, Math.Min(9f, load)); if (Math.Abs(g) < 0.3f) g = g < 0f ? -0.3f : 0.3f;
            // A little more than life, because a video only has a few seconds to show it.
            float turning = 2.2f * mass * 9.81f * g / (1.1f * Math.Max(60f, speed) * 2f * Apart * half); return Math.Max(-1500f, Math.Min(1500f, turning));
        }

        /// <summary>The aircraft that disturbed the air here, the ones that matter most.</summary>
        /// <param name="wide">How far the smoke reaches around this place.</param>
        /// <param name="left">When the smoke came to be. The air may have been turning before.</param>
        public int Passes(Vec3 pos, float wide, float left, float t, Pass[] into)
        {
            if (!legs.TryGetValue((In(pos.X), In(pos.Z)), out var all)) return 0; int n = 0; float old = Math.Max(left, t - 60f) - Lasts;
            int low = 0, high = all.Count; while (low < high) { int mid = (low + high) / 2; if (all[mid].From + Step < old) low = mid + 1; else high = mid; }
            for (int i = low; i < all.Count && all[i].From < t; i++)
            {
                var l = all[i]; var way = l.B - l.A; float far = way.Length; if (far < 0.01f) continue; var ahead = way * (1f / far); float along = Vec3.Dot(pos - l.A, ahead); if (along < 0f || along >= far) continue;
                float when = l.From + (l.To - l.From) * along / far; if (when >= t) continue; var middle = l.A + ahead * along; var off = pos - middle; float near = 3f * l.Half + wide; if (off.Length > near + 45f) continue;
                var up = l.Who.At(when).Rot.Rotate(new Vec3(0, 1, 0)); up = (up - ahead * Vec3.Dot(up, ahead)).Normalized; var right = Vec3.Cross(up, ahead); float side = Vec3.Dot(off, right), over = Vec3.Dot(off, up); if (Math.Abs(side) > near) continue;
                float spin = Turning(l.Half, far / (l.To - l.From), l.Who.LoadFactor(when)), sink = spin / (6.2832f * 2f * Apart * l.Half), deep = Sunk(sink, Math.Max(0f, t - when)); if (over > near + Math.Max(0f, -deep) || over < -near - Math.Max(0f, deep)) continue;
                var p = new Pass { When = when, Along = l.Along + along, Half = l.Half, Spin = spin, Sink = sink, Middle = middle, Ahead = ahead, Right = right, Up = up, Own = left >= when - 0.05f && left < when + 0.4f && off.Length < 1.5f * l.Half };
                if (n < into.Length) into[n++] = p; else { int worst = 0; for (int k = 1; k < n; k++) if (Math.Abs(into[k].Spin) < Math.Abs(into[worst].Spin)) worst = k; if (Math.Abs(p.Spin) > Math.Abs(into[worst].Spin)) into[worst] = p; }
            }
            return n;
        }

        private static float Sunk(float sink, float since) => sink * Fades * (1f - (float)Math.Exp(-since / Fades));

        /// <summary>Carries one point of smoke along until now.</summary>
        /// <param name="mixed">0 to 1: how much of it has been torn apart.</param>
        public static Vec3 Carry(Vec3 pos, float left, float t, Pass[] passes, int count, out float mixed)
        {
            mixed = 0f; if (count == 0) return pos; float now = float.MaxValue; for (int i = 0; i < count; i++) now = Math.Min(now, passes[i].When); return Onward(pos, pos, Math.Max(now, left), t, passes, count, ref mixed);
        }

        /// <summary>The same from a moment at which the place is known already, which saves nearly all of the work when one picture follows another.</summary>
        /// <param name="home">Where the smoke would be without any wake.</param>
        public static Vec3 Onward(Vec3 pos, Vec3 home, float now, float t, Pass[] passes, int count, ref float mixed)
        {
            int guard = 0;
            while (now < t && guard++ < 260)
            {
                float young = float.MaxValue; for (int i = 0; i < count; i++) if (passes[i].When <= now + 1e-4f) young = Math.Min(young, now - passes[i].When); if (young == float.MaxValue) young = 0f;
                float step = Math.Min(t - now, 0.035f + 0.034f * Math.Min(young, 4f)); for (int i = 0; i < count; i++) if (passes[i].When > now + 1e-4f) step = Math.Min(step, passes[i].When - now);
                float mid = now + step * 0.5f;
                for (int i = 0; i < count; i++)
                {
                    ref var p = ref passes[i]; float since = mid - p.When; if (since < 0f || since > Lasts) continue; var off = pos - p.Middle; float side = Vec3.Dot(off, p.Right), over = Vec3.Dot(off, p.Up), side0 = side, over0 = over;
                    float left0 = Vec3.Dot(home - p.Middle, p.Right), high0 = Vec3.Dot(home - p.Middle, p.Up), h = p.Half, fade = (float)Math.Exp(-since / Fades), core = 0.0036f * h * h + 0.10f * since, sway = 0.5f * h * Damp.Rise(0.3f, 7f, since), at = p.Along / (5f * h), sunk = p.Low ? 0f : Sunk(p.Sink, since);
                    // First one whirl, then the other. Turning around each by an angle keeps smoke on its circle, however fast it goes round.
                    for (int w = -1; w <= 1; w += 2)
                    {
                        float cx = w * Apart * h + (Grain.At(at, 3.3f + w, 0.7f) - 0.5f) * 1.6f * sway, cy = -sunk + (Grain.At(at, 8.1f + w, 5.2f) - 0.5f) * 2.4f * sway, x = side - cx, y = over - cy, rr = x * x + y * y;
                        double angle = w * p.Spin * fade / 6.2832f / (rr + core) * step; float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle); side = cx + x * c - y * s; over = cy + x * s + y * c;
                        // The ground acts like a mirror: a whirl below it that turns the other way keeps the air from going through.
                        if (!p.Low) continue; cy = 2f * p.Floor - Math.Max(cy, p.Floor + 0.12f * h); x = side - cx; y = over - cy; angle = -w * p.Spin * fade / 6.2832f / (x * x + y * y + core) * step; c = (float)Math.Cos(angle); s = (float)Math.Sin(angle); side = cx + x * c - y * s; over = cy + x * s + y * c;
                    }
                    if (p.Low) over = Math.Max(over, p.Floor + 0.05f);
                    var move = p.Right * (side - side0) + p.Up * (over - over0); float mine = (float)Math.Exp(-(left0 * left0 + high0 * high0) / (0.5f * h * h));
                    if (!p.Own && since < 2.5f)
                    {
                        // The body pushes the air aside, and the engines blow it back.
                        move += p.Ahead * (-62f * mine * (float)Math.Exp(-since / 0.45f) * step); float push = 0.70f * mine * (float)Math.Exp(-since / 0.07f) / 0.07f * step; move += p.Right * (left0 * push) + p.Up * (high0 * push);
                    }
                    // What is left of the wake is rough.
                    float r2 = left0 * left0 + (high0 + sunk * 0.5f) * (high0 + sunk * 0.5f), close = (float)Math.Exp(-r2 / (2.2f * h * h)), rough = 0.62f * close * (float)Math.Sqrt(Math.Min(6f, Math.Abs(p.Sink))) * Math.Min(1f, since * 1.2f) * (float)Math.Exp(-since / 5f) * step; mixed = Math.Max(mixed, close);
                    if (rough > 1e-4f) { float f = 1.9f / h, u = since * 0.35f; float gx = side * f, gy = over * f, gz = p.Along * f; move += p.Right * ((Grain.At(gx + u, gy, gz) - 0.5f) * rough * 5f) + p.Up * ((Grain.At(gx + 19.7f, gy + u, gz) - 0.5f) * rough * 5f) + p.Ahead * ((Grain.At(gx, gy + 41.3f, gz + u) - 0.5f) * rough * 5f); }
                    pos += move;
                }
                now += step;
            }
            return pos;
        }

        [ThreadStatic] private static Pass[] mine;
        /// <summary>How far a puff has been carried since it left.</summary>
        public Vec3 Moved(Vec3 pos, float left, float t, out float mixed)
        {
            mixed = 0f; if (mine == null) mine = new Pass[3]; int n = Passes(pos, 0f, left, t, mine); return n == 0 ? new Vec3(0, 0, 0) : Carry(pos, left, t, mine, n, out mixed) - pos;
        }
    }
}
