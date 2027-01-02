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
        private struct Leg { public Track Who; public float From, To, Half, Along, Far; public Vec3 A, B, Ahead; }
        /// <summary>How long a wake is followed, in seconds.</summary>
        public const float Lasts = 12f;
        private const float Cell = 160f, Step = 0.4f, Fades = 7f, Apart = 0.785f;
        private readonly Dictionary<(int, int), Leg[]> legs = new Dictionary<(int, int), Leg[]>();
        private static int In(float x) => (int)Math.Floor(x / Cell);
        public int Count { get; private set; }

        /// <param name="half">Half the span of an aircraft in metres.</param>
        public Stir(Recording rec, float from, float to, Func<Track, float> half)
        {
            var found = new Dictionary<(int, int), List<Leg>>();
            foreach (var k in rec.Tracks)
            {
                if (k.Kind != UnitKind.Aircraft) continue; float end = Math.Min(to, Math.Min(k.LastSample, float.IsNaN(k.DestroyedAt) ? float.MaxValue : k.DestroyedAt)), t = Math.Max(from, k.Start); if (end <= t) continue; float h = Math.Max(3f, Math.Min(25f, half(k))), gone = 0f; var a = k.At(t).Pos;
                for (; t < end; t += Step)
                {
                    float next = Math.Min(end, t + Step); var b = k.At(next).Pos; float far = Vec3.Distance(a, b); if (next - t < 0.05f) break;
                    // Parked and taxiing aircraft leave the air as it is.
                    if (far > 30f * (next - t) && far < 900f * (next - t))
                    {
                        var way = b - a; float length = way.Length; var leg = new Leg { Who = k, From = t, To = next, A = a, B = b, Half = h, Along = gone, Far = length, Ahead = length < 0.01f ? way : way * (1f / length) }; float r = 3.6f * h + 45f; Count++;
                        for (int x = In(Math.Min(a.X, b.X) - r); x <= In(Math.Max(a.X, b.X) + r); x++) for (int z = In(Math.Min(a.Z, b.Z) - r); z <= In(Math.Max(a.Z, b.Z) + r); z++) { if (!found.TryGetValue((x, z), out var l)) found[(x, z)] = l = new List<Leg>(); l.Add(leg); }
                    }
                    gone += far; a = b;
                }
            }
            foreach (var l in found) { l.Value.Sort((a, b) => a.From.CompareTo(b.From)); legs[l.Key] = l.Value.ToArray(); }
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
            int low = 0, high = all.Length; while (low < high) { int mid = (low + high) / 2; if (all[mid].From + Step < old) low = mid + 1; else high = mid; }
            for (int i = low; i < all.Length && all[i].From < t; i++)
            {
                ref readonly var l = ref all[i]; float far = l.Far; if (far < 0.01f) continue; var ahead = l.Ahead; float along = Vec3.Dot(pos - l.A, ahead); if (along < 0f || along >= far) continue;
                float when = l.From + (l.To - l.From) * along / far; if (when >= t) continue; var middle = l.A + ahead * along; var off = pos - middle; float near = 3f * l.Half + wide; if (off.Length > near + 45f) continue;
                var up = l.Who.At(when).Rot.Rotate(new Vec3(0, 1, 0)); up = (up - ahead * Vec3.Dot(up, ahead)).Normalized; var right = Vec3.Cross(up, ahead); float side = Vec3.Dot(off, right), over = Vec3.Dot(off, up); if (Math.Abs(side) > near) continue;
                float spin = Turning(l.Half, far / (l.To - l.From), l.Who.LoadFactor(when)), sink = spin / (6.2832f * 2f * Apart * l.Half), deep = Sunk(sink, Math.Max(0f, t - when)); if (over > near + Math.Max(0f, -deep) || over < -near - Math.Max(0f, deep)) continue;
                var p = new Pass { When = when, Along = l.Along + along, Half = l.Half, Spin = spin, Sink = sink, Middle = middle, Ahead = ahead, Right = right, Up = up, Own = left >= when - 0.05f && left < when + 0.4f && off.Length < 1.5f * l.Half };
                if (n < into.Length) into[n++] = p; else { int worst = 0; for (int k = 1; k < n; k++) if (Math.Abs(into[k].Spin) < Math.Abs(into[worst].Spin)) worst = k; if (Math.Abs(p.Spin) > Math.Abs(into[worst].Spin)) into[worst] = p; }
            }
            return n;
        }

        private static float Sunk(float sink, float since) => sink * Fades * (1f - (float)Math.Exp(-since / Fades));

        /// <summary>
        /// The same wakes over the same stretch of time, for many points. How the air turns at each moment is the same for all of them, so it is worked out once,
        /// and only what depends on the point is left to do for each.
        /// </summary>
        public sealed class Flow
        {
            private struct Beat { public float Step; public int From, To; }
            private struct Whirl
            {
                public Vec3 Middle, Ahead, Right, Up; public float Core, X0, Y0, X1, Y1, Turn0, Turn1, Low, Wide, Broad, Blow, Shove, Force, Young, Calm, Fine, Drift, Gone, Under0, Under1, Flat; public bool Pushes, Ground;
            }
            private Beat[] beats = new Beat[8]; private Whirl[] whirls = new Whirl[16]; private int count, all;
            /// <summary>Whether it has been worked out.</summary>
            public bool Ready { get; private set; }
            public void Forget() => Ready = false;

            /// <param name="now">From when on.</param>
            public void Set(float now, float t, Pass[] passes, int many)
            {
                Ready = true; count = all = 0; int guard = 0;
                while (now < t && guard++ < 260)
                {
                    float young = float.MaxValue; for (int i = 0; i < many; i++) if (passes[i].When <= now + 1e-4f) young = Math.Min(young, now - passes[i].When); if (young == float.MaxValue) young = 0f;
                    float step = Math.Min(t - now, 0.035f + 0.034f * Math.Min(young, 4f)); for (int i = 0; i < many; i++) if (passes[i].When > now + 1e-4f) step = Math.Min(step, passes[i].When - now);
                    float mid = now + step * 0.5f; if (count == beats.Length) Array.Resize(ref beats, count * 2); if (all + many > whirls.Length) Array.Resize(ref whirls, whirls.Length * 2); int from = all;
                    for (int i = 0; i < many; i++)
                    {
                        ref var p = ref passes[i]; float since = mid - p.When; if (since < 0f || since > Lasts) continue; float h = p.Half, fade = (float)Math.Exp(-since / Fades), sway = 0.5f * h * Damp.Rise(0.3f, 7f, since), at = p.Along / (5f * h), sunk = p.Low ? 0f : Sunk(p.Sink, since), f = 1.9f / h;
                        ref var w = ref whirls[all++]; w.Middle = p.Middle; w.Ahead = p.Ahead; w.Right = p.Right; w.Up = p.Up; w.Core = 0.0036f * h * h + 0.10f * since;
                        w.X0 = -1 * Apart * h + (Grain.At(at, 3.3f + -1, 0.7f) - 0.5f) * 1.6f * sway; w.Y0 = -sunk + (Grain.At(at, 8.1f + -1, 5.2f) - 0.5f) * 2.4f * sway; w.Turn0 = -1 * p.Spin * fade / 6.2832f;
                        w.X1 = 1 * Apart * h + (Grain.At(at, 3.3f + 1, 0.7f) - 0.5f) * 1.6f * sway; w.Y1 = -sunk + (Grain.At(at, 8.1f + 1, 5.2f) - 0.5f) * 2.4f * sway; w.Turn1 = 1 * p.Spin * fade / 6.2832f;
                        // The ground acts like a mirror: a whirl below it that turns the other way keeps the air from going through.
                        w.Ground = p.Low; if (p.Low) { w.Flat = p.Floor; w.Under0 = 2f * p.Floor - Math.Max(w.Y0, p.Floor + 0.12f * h); w.Under1 = 2f * p.Floor - Math.Max(w.Y1, p.Floor + 0.12f * h); }
                        w.Low = sunk * 0.5f; w.Wide = 0.5f * h * h; w.Broad = 2.2f * h * h; w.Pushes = !p.Own && since < 2.5f; if (w.Pushes) { w.Blow = (float)Math.Exp(-since / 0.45f); w.Shove = (float)Math.Exp(-since / 0.07f); }
                        w.Force = (float)Math.Sqrt(Math.Min(6f, Math.Abs(p.Sink))); w.Young = Math.Min(1f, since * 1.2f); w.Calm = (float)Math.Exp(-since / 5f); w.Fine = f; w.Drift = since * 0.35f; w.Gone = p.Along * f;
                    }
                    beats[count++] = new Beat { Step = step, From = from, To = all }; now += step;
                }
            }

            /// <summary>Carries one point through all of it.</summary>
            /// <param name="home">Where the smoke would be without any wake.</param>
            public Vec3 Carry(Vec3 pos, Vec3 home, ref float mixed)
            {
                float X = pos.X, Y = pos.Y, Z = pos.Z;
                for (int b = 0; b < count; b++)
                {
                    float step = beats[b].Step; int end = beats[b].To;
                    for (int i = beats[b].From; i < end; i++)
                    {
                        ref var p = ref whirls[i]; float rx = p.Right.X, ry = p.Right.Y, rz = p.Right.Z, ux = p.Up.X, uy = p.Up.Y, uz = p.Up.Z, ox = X - p.Middle.X, oy = Y - p.Middle.Y, oz = Z - p.Middle.Z, side = ox * rx + oy * ry + oz * rz, over = ox * ux + oy * uy + oz * uz, side0 = side, over0 = over;
                        ox = home.X - p.Middle.X; oy = home.Y - p.Middle.Y; oz = home.Z - p.Middle.Z; float left0 = ox * rx + oy * ry + oz * rz, high0 = ox * ux + oy * uy + oz * uz;
                        // First one whirl, then the other. Turning around each by an angle keeps smoke on its circle, however fast it goes round.
                        float x = side - p.X0, y = over - p.Y0; double angle = p.Turn0 / (x * x + y * y + p.Core) * step; float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle); side = p.X0 + x * c - y * s; over = p.Y0 + x * s + y * c;
                        if (p.Ground) { x = side - p.X0; y = over - p.Under0; angle = -p.Turn0 / (x * x + y * y + p.Core) * step; c = (float)Math.Cos(angle); s = (float)Math.Sin(angle); side = p.X0 + x * c - y * s; over = p.Under0 + x * s + y * c; }
                        x = side - p.X1; y = over - p.Y1; angle = p.Turn1 / (x * x + y * y + p.Core) * step; c = (float)Math.Cos(angle); s = (float)Math.Sin(angle); side = p.X1 + x * c - y * s; over = p.Y1 + x * s + y * c;
                        if (p.Ground) { x = side - p.X1; y = over - p.Under1; angle = -p.Turn1 / (x * x + y * y + p.Core) * step; c = (float)Math.Cos(angle); s = (float)Math.Sin(angle); side = p.X1 + x * c - y * s; over = p.Under1 + x * s + y * c; over = Math.Max(over, p.Flat + 0.05f); }
                        float a = side - side0, o = over - over0, mx = rx * a + ux * o, my = ry * a + uy * o, mz = rz * a + uz * o;
                        if (p.Pushes)
                        {
                            // The body pushes the air aside, and the engines blow it back.
                            float mine = (float)Math.Exp(-(left0 * left0 + high0 * high0) / p.Wide), blow = -62f * mine * p.Blow * step, push = 0.70f * mine * p.Shove / 0.07f * step; mx += p.Ahead.X * blow; my += p.Ahead.Y * blow; mz += p.Ahead.Z * blow;
                            a = left0 * push; o = high0 * push; mx += rx * a + ux * o; my += ry * a + uy * o; mz += rz * a + uz * o;
                        }
                        // What is left of the wake is rough.
                        float deep = high0 + p.Low, r2 = left0 * left0 + deep * deep, close = (float)Math.Exp(-r2 / p.Broad), rough = 0.62f * close * p.Force * p.Young * p.Calm * step; if (close > mixed) mixed = close;
                        if (rough > 1e-4f)
                        {
                            float gx = side * p.Fine, gy = over * p.Fine, gz = p.Gone, u = p.Drift; a = (Grain.At(gx + u, gy, gz) - 0.5f) * rough * 5f; o = (Grain.At(gx + 19.7f, gy + u, gz) - 0.5f) * rough * 5f; float g = (Grain.At(gx, gy + 41.3f, gz + u) - 0.5f) * rough * 5f;
                            mx += rx * a + ux * o + p.Ahead.X * g; my += ry * a + uy * o + p.Ahead.Y * g; mz += rz * a + uz * o + p.Ahead.Z * g;
                        }
                        X += mx; Y += my; Z += mz;
                    }
                }
                return new Vec3(X, Y, Z);
            }
        }

        /// <summary>When the first of the wakes reached smoke that came to be at this time.</summary>
        internal static float Begins(Pass[] passes, int count, float left) { float now = float.MaxValue; for (int i = 0; i < count; i++) now = Math.Min(now, passes[i].When); return Math.Max(now, left); }

        /// <summary>Carries one point of smoke along until now.</summary>
        /// <param name="mixed">0 to 1: how much of it has been torn apart.</param>
        public static Vec3 Carry(Vec3 pos, float left, float t, Pass[] passes, int count, out float mixed)
        {
            mixed = 0f; if (count == 0) return pos; if (flow == null) flow = new Flow(); flow.Set(Begins(passes, count, left), t, passes, count); return flow.Carry(pos, pos, ref mixed);
        }

        [ThreadStatic] private static Flow flow;
        [ThreadStatic] private static Pass[] mine;
        /// <summary>How far a puff has been carried since it left.</summary>
        public Vec3 Moved(Vec3 pos, float left, float t, out float mixed)
        {
            mixed = 0f; if (mine == null) mine = new Pass[3]; int n = Passes(pos, 0f, left, t, mine); return n == 0 ? new Vec3(0, 0, 0) : Carry(pos, left, t, mine, n, out mixed) - pos;
        }
    }
}
