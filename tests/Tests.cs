using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using Debrief.Core;

static class Tests
{
    static int failed, passed;
    static byte Srgb(double l) => (byte)Math.Round(255 * (l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055));
    private static void Cones()
    {
        var o = Outline.Usual(16f);
        // The Mach cone is mist wherever the cooling beats the dryness of that bit of air. So it comes and goes, and it belongs to the air.
        var ring = new Mist(); float Ring(Mist q, int half) { float s = 0; for (float y = 1.2f; y < 7; y += .7f) for (float z = -6; z < 4; z += .6f) for (float x = -3; x <= 3; x += 3) s += q.Thick(x, y * half, z, false); return s; }
        int there = 0, moments = 0, above = 0, below = 0, turns = 0; bool was2 = false; float jump = 0, before = -1, best = 0, bestAt = 0; for (int seed = 0; seed < 4; seed++) for (float t = 5; t < 65; t += .1f) { var at = Slipstream.Level(t); at.Height = 300 + 9 * t; ring.Make(o, new Damp { Cone = 1, Swift = 1 }, t, seed, at); float up = Ring(ring, 1), dn = Ring(ring, -1), s = up + dn; moments++; if (seed == 0 && s > best) { best = s; bestAt = t; } bool v = s > 3.5f; if (v) there++; if (v != was2) turns++; was2 = v; if (v && up > 4 * dn) above++; if (v && dn > 4 * up) below++; }
        Check(there > .6f * moments && there < .95f * moments && turns > 40 && turns < 480, $"the cone flickers: there {100 * there / moments}% of the time, {turns / 480f:0.0} times a second"); Check(above > .02f * there && below > .02f * there, $"sometimes only above ({100 * above / there}%) or only below ({100 * below / there}%)");
        for (float t = bestAt - .5f; t < bestAt + .5f; t += 1 / 60f) { ring.Make(o, new Damp { Cone = 1, Swift = 1 }, t, 0); float s = Ring(ring, 1) + Ring(ring, -1); if (before >= 0) jump = Math.Max(jump, Math.Abs(s - before)); before = s; } Check(jump < .3f * best, $"but never jumps between two pictures ({jump / best:0.00})");
        ring.Make(o, new Damp { Cone = 1, Swift = 1 }, bestAt, 0); float full2 = 0, thin2 = 0; for (float z = -6.5f; z < 8; z += .02f) { float q = ring.Thick(0, 2.5f, z, false); if (q > full2) full2 = q; } float fore = 8, rear = -8; while (fore > -8 && ring.Thick(0, 2.5f, fore, false) < .1f * full2) fore -= .02f; while (rear < 8 && ring.Thick(0, 2.5f, rear, false) < .1f * full2) rear += .02f; thin2 = ring.Thick(0, 2.5f, fore - .2f * (fore - rear), false); Check(fore - rear > .8f && full2 > .3f && thin2 < .75f * full2, $"thin in front and full at the shock ({fore - rear:0.0} m deep, {full2:0.00}, {thin2:0.00})");
        // The outline of an aircraft drifts a little before the mist is painted again. Next to the edge, on both sides, the mist has to be whole.
        foreach (int T in new[] { 192, 512, 768 }) { ring.Make(o, new Damp { Cone = 1, Swift = 1 }, bestAt, 0); var light = new Mist.Glow { ToSun = new Vec3(0, 1, 0), Up = new Vec3(0, 1, 0), Sun = new Vec3(3, 3, 3), High = new Vec3(.3f, .4f, .6f), Low = new Vec3(.1f, .1f, .1f) }; ring.Shade(light.ToSun, light.Up); Vec3 X0 = new Vec3(1, 0, 0), Y0 = new Vec3(0, 1, 0), Z0 = new Vec3(0, 0, 1), E0 = new Vec3(0, 0, -40); ring.Frame(E0, X0, Y0, Z0, 1f, .6f, out var win); var solid = new float[T * T]; int edgeAt = T / 2; for (int i = 0; i < solid.Length; i++) solid[i] = i % T < edgeAt ? 36f : 1e9f; var paint = new ushort[T * T * 8]; ring.March(E0, X0, Y0, Z0, win, light, T, solid, paint); float gap = 1f; int drift = T / 130 + 1;
            for (int y = T / 4; y < T * 3 / 4; y++) { float All(int x) { float back = Mist.Whole(paint[(y * T * 2 + x) * 4 + 3]), front = Mist.Whole(paint[(y * T * 2 + x + T) * 4 + 3]); return 1f - (1f - back) * (1f - front); } float near = All(edgeAt + drift + 2); if (near > .3f) for (int x = edgeAt - drift; x < edgeAt + drift; x++) gap = Math.Min(gap, All(x) / near); } Check(gap > .75f, $"no dark line around a rolling aircraft, painting of {T} ({gap:0.00})");
            foreach (float deep in new[] { 38f, 40f, 42f }) { for (int i = 0; i < solid.Length; i++) solid[i] = i % T < edgeAt ? deep : 1e9f; ring.March(E0, X0, Y0, Z0, win, light, T, solid, paint);
            // The graphics card mixes neighbouring points of both halves. Half way between two of them nothing may shine through that neither of them lets through.
            float line = 1f; for (int y = T / 4; y < T * 3 / 4; y++) for (int x = T / 4; x < T * 3 / 4; x++) { float B(int q) => 1f - Mist.Whole(paint[(y * T * 2 + q) * 4 + 3]); float F(int q) => 1f - Mist.Whole(paint[(y * T * 2 + q + T) * 4 + 3]); float half = 1f - (B(x) + B(x + 1)) / 2f * (F(x) + F(x + 1)) / 2f, least = Math.Min(1f - B(x) * F(x), 1f - B(x + 1) * F(x + 1)); if (x != edgeAt - 1 && least > .3f) line = Math.Min(line, half / least); } Console.WriteLine($"SEAM {T} {line:0.000}"); Check(line > .97f, $"nor a thin line at the end of its rim, painting of {T} ({line:0.000})"); } }
        // An aircraft that has rolled: the same place in the air has the same mist, except for the small part that sits on it.
        bool same = true; foreach (float roll in new[] { 40f, 90f, 180f }) { var qr = Euler(0, 0, roll); var inv = new Quat(-qr.X, -qr.Y, -qr.Z, qr.W); var st = Slipstream.Level(bestAt); st.Side = inv.Rotate(st.Side); st.Over = inv.Rotate(st.Over); st.Up = inv.Rotate(st.Up); var rolled = new Mist(); rolled.Make(o, new Damp { Cone = 1, Swift = 1 }, bestAt, 0, st); for (int i = 0; i < 300; i++) { float r = 1.5f + 5f * (i % 20) / 20f, f = i * .7f; var p = new Vec3(r * (float)Math.Cos(f), r * (float)Math.Sin(f), -3.4f + 4f * (i % 13) / 13f); var q = inv.Rotate(p); if (Math.Abs(ring.Thick(p.X, p.Y, p.Z, true) - rolled.Thick(q.X, q.Y, q.Z, true)) > .01f) same = false; } } Check(same, "the cone does not roll with the aircraft");
        var spin = new Track { Kind = UnitKind.Aircraft }; for (int i = 0; i <= 200; i++) { float t = i * .1f; spin.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 1000, 330 * t), Rot = Euler(0, 0, 180 * t) }); } var c1 = new Course(spin); var late = c1.At(12.34f); var early = c1.At(3.21f); var again = new Course(spin).At(3.21f); var s0 = spin.At(3.21f).Rot.Rotate(early.Side); var s1 = spin.At(12.34f).Rot.Rotate(late.Side); Check((s0 - s1).Length < .02f && Math.Abs(late.Way - early.Way - 330 * 9.13f) < 5, "its patterns stay put in a roll and pass by with the speed"); Check((again.Side - early.Side).Length < 1e-4f && Math.Abs(again.Way - early.Way) < .01, "and are the same after rewinding");
    }

    /// <summary>Vapor, stirred smoke and dropped cargo.</summary>
    static void AirIn13()
    {
        // A jet drawn with a known wing: does the shadow give it back?
        const int n = 256; const float cell = 0.09f; bool In(float z, float front, float rear) => z < front && z > rear;
        bool Above(int cx, int cz) { float x = (cx + .5f) * cell, z = (cz + .5f - n / 2) * cell; return x < .95f && In(z, 8, -8) || x < 5.1f && In(z, 1.9f - .85f * (x - 1), -4.2f + .06f * x) || x < 3f && In(z, -5.6f - .5f * x, -7.9f) || Math.Abs(x - 3.4f) < .12f && In(z, 1.6f, -3f) || Math.Abs(x - 5.15f) < .1f && In(z, 0f, -4.6f); }
        bool Ahead(int cx, int cy) { float x = (cx + .5f) * cell, y = (cy + .5f - n / 2) * cell; return x < .95f && Math.Abs(y) < .9f || x < 5.1f && Math.Abs(y - .1f + .05f * x) < .08f || x < .1f && y > 0 && y < 3; }
        var o = Shadow.Read(Above, Ahead, n, cell); Check(o != null, "the wings are found"); float worst = 0, high = 0; for (int i = 0; i < 24; i++) { float x = o.X[i]; if (x > 1.5f && x < 4.9f) { worst = Math.Max(worst, Math.Max(Math.Abs(o.Front[i] - (1.9f - .85f * (x - 1))), Math.Abs(o.Rear[i] - (-4.2f + .06f * x)))); high = Math.Max(high, Math.Abs(o.Y[i] - (.18f - .05f * x))); } }
        Check(worst < .35f && high < .12f, $"with their edges ({worst:0.00} m off) and height ({high:0.00} m off)"); Check(o.X[0] > .8f && o.X[0] < 1.4f && Math.Abs(o.X[23] - 5.1f) < .25f && Math.Abs(o.Length - 16) < .3f, $"from the body to the tip ({o.X[0]:0.0} to {o.X[23]:0.0} m)");
        Check(Shadow.Read((x, z) => x < 8 && z > 60 && z < 200, (x, y) => false, n, cell) == null, "a missile has no wings to put vapor on");
        // When there is vapor at all.
        Damp Air(float g, float a, float m, float h = 500) => Damp.Of(g, a, m, h); Check(Air(1, 3, .7f).Sheet == 0 && Air(1, 3, .7f).Tip == 0 && Air(1, 3, .7f).Cone < .01f, "none in level flight"); Check(Air(8, 14, .8f).Sheet > .9f && Air(8, 14, .8f).Rope > .5f && Air(8, 14, .8f).Tip > .9f, "all of it in a hard turn"); Check(Air(8, 14, .8f, 9600).Sheet == 0, "none in the dry air high up"); Check(Air(1, 1, .985f).Cone > .99f && Air(1, 1, 1.08f).Cone == 0 && Air(1, 1, .9f).Cone == 0, "the cone only at the speed of sound"); Check(Air(8, 20, .15f).Sheet == 0, "none when slow");
        var v = new Vapor(); Func<int, float, Vec3> tip = (side, ago) => new Vec3(side * 5, 0, -240 * ago); var full = new Damp { Sheet = 1, Rope = 1, Tip = 1, Cone = 1, Swift = .5f }; v.Trail(_ => 1f, 1234.5f, 4, new Vec3(30, 8, -20), tip); Check(v.Points.All(q => q.IsFinite) && v.Solid.All(q => q >= 0 && q <= 1) && v.Faces.Max() < v.Points.Length, "every point of the tip lines is a number");
        v.Trail(_ => 0f, 5, 4, default, tip); Check(v.Solid.All(q => q == 0), "and they go away completely");
        // The mist itself: a volume, painted in two layers.
        var m = new Mist(); m.Make(o, full, 1234.5f, 4); Check(m.Any && m.High.Y < 14 && m.Low.Z > -14 && m.High.Z < 14, "the mist stays at the aircraft"); float Sum(Mist q, Vec3 a, Vec3 b) { float s = 0; for (int i = 0; i <= 200; i++) { var p = a + (b - a) * (i / 200f); s += q.Thick(p.X, p.Y, p.Z, true); } return s * (b - a).Length / 200; }
        { // Looked at from below the wing hides it, also when nobody knows how far away the aircraft is. With the sun on the other side it is dark.
            float Seen(bool below, Vec3 sun, out float bright) { var q = new Mist(); q.Make(o, new Damp { Sheet = 1 }, 50, 4); var eye = new Vec3(0, below ? -26 : 26, -3); var ahead = new Vec3(0, below ? 1 : -1, 0); var right = new Vec3(1, 0, 0); var over = new Vec3(0, 0, 1); q.Shade(sun, new Vec3(0, 1, 0)); q.Frame(eye, right, over, ahead, .4f, .4f, out var win); var pic = new ushort[96 * 96 * 8]; q.March(eye, right, over, ahead, win, new Mist.Glow { ToSun = sun, Up = new Vec3(0, 1, 0), Sun = new Vec3(3, 3, 3), High = new Vec3(.3f, .3f, .3f), Low = new Vec3(.1f, .1f, .1f) }, 96, null, pic); float all = 0, light = 0; for (int i = 0; i < 96 * 96 * 2; i++) { float s = Mist.Whole(pic[i * 4 + 3]); all += s; light += s * Mist.Whole(pic[i * 4]); } bright = light / Math.Max(.001f, all); return all; }
            float top = Seen(false, new Vec3(0, 1, 0), out float lit), under = Seen(true, new Vec3(0, 1, 0), out _); Seen(false, new Vec3(0.2f, -0.98f, 0), out float dark); Check(top > 50 && under < top * .03f, "vapor on a wing cannot be seen from below"); Check(dark < lit * .5f, "and lies in the shadow of the wing");
        }
        var wing = new Mist(); wing.Make(o, new Damp { Sheet = 1 }, 50, 4); var w = o.At(.35f); float amid = w.Front - .45f * (w.Front - w.Rear); Check(Sum(wing, new Vec3(w.X, w.Y, amid), new Vec3(w.X, w.Y + 3, amid)) > .5f, "it lies on the wing"); Check(Sum(wing, new Vec3(w.X, w.Y - 3, amid), new Vec3(w.X, w.Y - .05f, amid)) < .001f, "and not below it"); Check(Sum(wing, new Vec3(w.X, w.Y, w.Front + 1), new Vec3(w.X, w.Y + 3, w.Front + 1)) == 0, "nor in front of it");
        wing.Make(o, new Damp { Sheet = .3f }, 50, 4); float little = Sum(wing, new Vec3(w.X, w.Y, amid), new Vec3(w.X, w.Y + 3, amid)); wing.Make(o, new Damp { Sheet = 1 }, 50, 4); Check(little < .7f * Sum(wing, new Vec3(w.X, w.Y, amid), new Vec3(w.X, w.Y + 3, amid)), "less of it in a gentler turn");
        Cones();
        var light = new Mist.Glow { ToSun = new Vec3(0, 1, 0), Up = new Vec3(0, 1, 0), Sun = new Vec3(3, 3, 3), High = new Vec3(.3f, .4f, .6f), Low = new Vec3(.1f, .1f, .1f) }; m.Shade(light.ToSun, light.Up); const int T = 96; var paint = new ushort[T * T * 8]; Vec3 E0 = new Vec3(0, 5, -40), X0 = new Vec3(1, 0, 0), Y0 = new Vec3(0, 1, 0), Z0 = new Vec3(0, 0, 1); Check(m.Frame(E0, X0, Y0, Z0, 1f, .6f, out var win) && win.L < 0 && win.R > 0 && win.Near < win.Far, "the mist is in the picture"); Check(!m.Frame(E0, X0, Y0, Z0 * -1f, 1f, .6f, out _), "and not when the camera looks away"); m.March(E0, X0, Y0, Z0, win, light, T, null, paint);
        float A(ushort[] of, int x, int y, bool front) => Mist.Whole(of[(y * T * 2 + x + (front ? T : 0)) * 4 + 3]); bool sane = true, seen = false, rim = false, fore2 = false; for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) { float a = A(paint, x, y, false); if (!(a >= 0 && a <= 1) || !(Mist.Whole(paint[(y * T * 2 + x) * 4]) < 20)) sane = false; if (a > .05f) seen = true; if (A(paint, x, y, true) > 0) fore2 = true; if (a > 0 && (x == 0 || y == 0 || x == T - 1 || y == T - 1)) rim = true; } Check(sane && seen, "the picture of the mist holds real colors"); Check(!rim, "and never runs into the next one"); Check(!fore2, "without an aircraft all of it is one layer");
        // An aircraft in the way parts the mist in two, and together the two are the whole again.
        var wall = Enumerable.Repeat(40f, T * T).ToArray(); var two = new ushort[paint.Length]; m.March(E0, X0, Y0, Z0, win, light, T, wall, two); bool less = true; int parted = 0; for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) { float f0 = A(two, x, y, true); if (f0 > A(paint, x, y, false) + .02f) less = false; if (f0 > .05f) parted++; if (A(two, x, y, false) > 0) less = false; } Check(less && parted > 20, "behind an aircraft nothing is drawn, in front of it only what is there"); for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) wall[y * T + x] = (x + y) % 2 == 0 ? 40f : 1e9f; m.March(E0, X0, Y0, Z0, win, light, T, wall, two); float apart2 = 0; for (int y = 3; y < T - 3; y++) for (int x = 3; x < T - 3; x++) apart2 = Math.Max(apart2, Math.Abs(1 - (1 - A(two, x, y, true)) * (1 - A(two, x, y, false)) - A(paint, x, y, false))); Check(apart2 < .12f, $"and at its edge both together are the whole ({apart2:0.000})");
        var again = new ushort[paint.Length]; m.Make(o, full, 1234.5f, 4); m.Shade(light.ToSun, light.Up); m.March(E0, X0, Y0, Z0, win, light, T, null, again); Check(paint.SequenceEqual(again), "the same moment looks the same"); m.Make(o, default, 5, 4); Check(!m.Any, "and it goes away completely");
        Check(new[] { 0f, .001f, .5f, 1f, 7.3f, 900f }.All(q => Math.Abs(Mist.Whole(Mist.Half(q)) - q) <= q * .001f), "small numbers for the graphics card");
        // The hand on the focus ring.
        int soft = 0; bool within = true, ends = true, steady = true; for (int b = 0; b < 400; b++) { float from2 = b * 7.3f; if (FocusPull.Has(from2, b % 9)) soft++; float ago2 = FocusPull.At(0, from2, b % 9); for (float q = 0; q < 2.4f; q += .02f) { float f = FocusPull.At(q, from2, b % 9); if (f < 0 || f > 1) within = false; if (Math.Abs(f - ago2) > .08f) steady = false; ago2 = f; } if (FocusPull.At(2.2f, from2, b % 9) != 0) ends = false; } Check(soft > 110 && soft < 230, $"some shots begin out of focus ({soft} of 400)"); Check(within && ends && steady, "and each gets sharp within two seconds, without a jump"); float st = 2f; float set = FocusPull.Distance(900f, .5f, ref st); Check(Math.Abs(st * Math.Abs(1f / set - 1f / 900f) - .5f) < .01f, "however far away the subject is");
        // Smoke that an aircraft flies through.
        var rec = new Recording { Duration = 60 }; var jet = new Track { Kind = UnitKind.Aircraft, Index = 0 }; for (float t = 0; t <= 60; t += .1f) jet.Samples.Add(new Sample { T = t, Pos = new Vec3(200 * (t - 30), 1000, 0), Rot = Euler(0, 90, 0) }); rec.Tracks.Add(jet); var air = new Stir(rec, 0, 60, k => 6);
        Check(air.Moved(new Vec3(0, 1000, 2), 10, 29.9f, out _).Length == 0, "smoke stays where it is until something comes"); float D(float t) => air.Moved(new Vec3(0, 1000, 2), 10, t, out _).Length; Check(D(30.02f) < 1.5f && D(31) > 2f && D(36) > D(31), $"then it is carried off ({D(30.02f):0.0}, {D(31):0.0}, {D(36):0.0} m)"); var mid = air.Moved(new Vec3(0, 1000, 0), 10, 34, out float mixed); Check(mid.Y < -3 && mid.X < -3 && mixed > .5f, $"down and back in the middle ({mid.X:0.0} {mid.Y:0.0} {mixed:0.0})"); Check(air.Moved(new Vec3(0, 1000, 80), 10, 40, out _).Length == 0, "not far beside it");
        // Outside the tips the air goes up, between them down, and near a tip smoke goes round and round.
        Check(air.Moved(new Vec3(0, 1000, -9), 10, 30.5f, out _).Y > .3f && air.Moved(new Vec3(0, 1000, 9), 10, 30.5f, out _).Y > .3f, "up outside the tips"); float turned = 0, ago = 0; for (float t = 30.05f; t < 32; t += .02f) { var q = new Vec3(0, 1000, 5.9f) + air.Moved(new Vec3(0, 1000, 5.9f), 10, t, out _); var c = Stir.Turning(6, 200, 1) / (6.2832f * 9.42f) * 7f * (1 - (float)Math.Exp(-(t - 30) / 7f)); float a = (float)Math.Atan2(q.Y - 1000 + c, q.Z - 4.71f); if (t > 30.06f) { float d = a - ago; if (d > 3.1416f) d -= 6.2832f; if (d < -3.1416f) d += 6.2832f; turned += d; } ago = a; } Check(Math.Abs(turned) > 6.2832f, $"round and round behind a tip ({turned / 6.2832f:0.0} turns in two seconds)");
        float jump = 0; Vec3 last = default; for (float t = 29.9f; t <= 36; t += .01f) { var at = air.Moved(new Vec3(0, 1000, 3), 10, t, out _); if (t > 29.95f) jump = Math.Max(jump, Vec3.Distance(at, last)); last = at; } Check(jump < 1.3f, $"without jumps from picture to picture ({jump:0.00} m)"); var fresh = air.Moved(new Vec3(100, 1000, 0), 30.5f, 30.52f, out _); Check(fresh.Length < .3f, "its own smoke leaves quietly"); Check(Stir.Turning(7, 200, 5) > 4 * Stir.Turning(7, 200, 1) && Stir.Turning(7, 200, -2) < 0, "a hard turn makes a stronger wake, and pushing over turns it around");
        // The smoke of videos.
        {
            Smoke Row() { var q = new Smoke(); for (int i = 0; i < 40; i++) q.Add(new Puff { Pos = new Vec3(0, 1000, i - 20), Size = 2, Alpha = .8f, Age = .2f, Lives = 8, Left = 29, Seed = (uint)i * 77u }); return q; }
            var once = Row(); once.Wind(air, 32.5f); var film = new Smoke(); for (float at = 30.5f; at < 32.5f; at += 0.004f) { film.Clear(); foreach (var x in Row().Of.Take(40)) film.Add(x); film.Wind(air, at); } film.Clear(); foreach (var x in Row().Of.Take(40)) film.Add(x); film.Wind(air, 32.5f);
            float off = 0; for (int i = 0; i < Math.Min(once.Count, film.Count); i++) off += Vec3.Distance(once.Of[i].Pos, film.Of[i].Pos) / once.Count; Check(once.Count == film.Count && off < 0.6f, $"smoke followed from picture to picture ends where it does in one go ({off:0.000} m off)");
        }
        var puff = new Smoke(); for (int i = 0; i < 40; i++) puff.Add(new Puff { Pos = new Vec3(0, 1000, i - 20), Size = 2, Alpha = .8f, Age = .2f, Lives = 8, Left = 29, Seed = (uint)i * 77u, Color = new Vec3(.8f, .8f, .8f) }); int whole0 = puff.Count; puff.Wind(air, 29.9f); Check(puff.Count == whole0 && puff.Split == 0, "nothing torn before the aircraft comes"); puff.Wind(air, 31.2f); Check(puff.Count > whole0 * 3 && puff.Split > 5, $"then lines of smoke fall into many pieces ({puff.Count})"); Check(puff.Of.Take(puff.Count).All(q => q.Pos.IsFinite && q.Long.IsFinite && q.Size > 0 && q.Alpha >= 0 && q.Alpha <= 1), "all of them in order");
        // The water of a map. The game's own rule is compared with the quick way.
        {
            var lakes = new Lakes(); var luck = new Random(3); float Any(float a, float b) => a + (float)luck.NextDouble() * (b - a); var pools = new List<(Vec3 At, Vec3 R, Vec3 U, Vec3 F, Vec3 S)>();
            for (int i = 0; i < 60; i++) { double turn = Any(0, 6), tilt = i % 7 == 0 ? .05 : 0; var r = new Vec3((float)Math.Cos(turn), 0, -(float)Math.Sin(turn)); var f0 = new Vec3((float)Math.Sin(turn), 0, (float)Math.Cos(turn)); var u = (new Vec3(0, 1, 0) * (float)Math.Cos(tilt) + f0 * (float)Math.Sin(tilt)).Normalized; var f = Vec3.Cross(r, u).Normalized; var b = (new Vec3(Any(-20000, 20000), Any(0, 400), Any(-20000, 20000)), r, u, f, new Vec3(i == 5 ? 60000 : Any(20, 3000), Any(2, 60), i == 5 ? 60000 : Any(20, 3000))); pools.Add(b); lakes.Add(b.Item1, r, u, f, b.Item5); }
            double apart = 0; int wet = 0; for (int i = 0; i < 20000; i++)
            {
                var near = pools[i % pools.Count]; var p = i % 2 == 0 ? new Vec3(Any(-21000, 21000), Any(-20, 450), Any(-21000, 21000)) : near.At + new Vec3(Any(-900, 900), Any(-40, 40), Any(-900, 900)); double deep = -p.Y;
                foreach (var b in pools) { var off = p - b.At; double x = Vec3.Dot(off, b.R) / b.S.X, y = Vec3.Dot(off, b.U) / b.S.Y, z = Vec3.Dot(off, b.F) / b.S.Z; if (Math.Abs(x) < .5 && Math.Abs(y) < .5 && Math.Abs(z) < .5) { wet++; deep = Math.Max(deep, (.5 - y) * b.S.Y); } } apart = Math.Max(apart, Math.Abs(p.Y + deep - lakes.Surface(p)));
            }
            Check(wet > 500 && apart < .02, $"lakes are where the game has them ({wet} places in a lake, {apart:0.0000} m apart at most)"); Check(new Lakes().Surface(new Vec3(5, 700, 9)) == 0 && new Lakes().Top == 0, "without lakes there is only the sea");
        }
        // Nobody sees the smoke outside of the picture, so less is done for it. What is in the picture must not change by that.
        {
            var sun = new Vec3(.4f, .8f, .45f).Normalized; var shadeOf = typeof(Smoke).GetField("shade", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Smoke Field(Smoke.Sight view) { var q = new Smoke(); var luck = new Random(5); for (int i = 0; i < 1500; i++) q.Add(new Puff { Pos = new Vec3((float)luck.NextDouble() * 3000 - 1500, 985 + (float)luck.NextDouble() * 35, (float)luck.NextDouble() * 120 - 60), Size = 2 + (float)luck.NextDouble() * (i % 10 == 0 ? 30 : 4), Alpha = .7f, Age = .2f, Lives = 20, Left = 27, Seed = (uint)i * 7919u + 3u, Color = new Vec3(.8f, .8f, .8f) }); q.Wind(air, 30.6f, view); q.Shade(sun); return q; }
            Smoke.Sight Look(Vec3 eye, Vec3 at) => new Smoke.Sight(eye, at - eye, new Vec3(0, 1, 0), .9f, .5f, sun); var entire = Field(null); Vec3 stands = new Vec3(60, 1003, -60), way = new Vec3(60, 1000, 0); var part = Field(Look(stands, way)); var sky = Field(Look(new Vec3(60, 1500, -60), new Vec3(60, 1900, -200)));
            var dark = (float[])shadeOf.GetValue(entire); var darkPart = (float[])shadeOf.GetValue(part); var found = new Dictionary<uint, int>(); for (int i = 0; i < part.Count; i++) found[part.Of[i].Seed] = i; var ahead = (way - stands).Normalized; var right = Vec3.Cross(new Vec3(0, 1, 0), ahead).Normalized; var up = Vec3.Cross(ahead, right); int looked = 0, other = 0;
            for (int i = 0; i < entire.Count; i++) { var p = entire.Of[i]; var to = p.Pos - stands; float far = Vec3.Dot(to, ahead), r = p.Size + p.Long.Length; if (far < -r || Math.Abs(Vec3.Dot(to, right)) > far * .9f + r * 1.35f || Math.Abs(Vec3.Dot(to, up)) > far * .5f + r * 1.12f) continue; looked++; if (!found.TryGetValue(p.Seed, out int k) || part.Of[k].Alpha != p.Alpha || Vec3.Distance(part.Of[k].Pos, p.Pos) > 1e-4f || Math.Abs(dark[i] - darkPart[k]) > 1e-4f) other++; }
            Check(looked > 200 && other == 0, $"smoke in the picture is the same, with its shadows, when the rest is left out ({other} of {looked} puffs differ)"); Check(part.Count < entire.Count && part.Count + part.Ghosts == entire.Count, $"what is left out still counts ({part.Count} and {part.Ghosts} of {entire.Count})");
            var bright = Enumerable.Repeat(1f, 64).ToArray(); sky.Lay(stands, bright, new Vec3(1, 1, 1), 0f, new Vec3(1, 1, 1), null); Check(sky.Count == 1500 && sky.Squares == 0, $"a picture of the sky needs no smoke ({sky.Count} puffs, {sky.Squares} squares)");
        }
        // The smoke of tires, in the wake of the aircraft that just landed.
        {
            var field = new Recording { Duration = 60 }; var lands = new Track { Kind = UnitKind.Aircraft, Index = 0 }; for (float t = 20; t <= 45; t += .1f) lands.Samples.Add(new Sample { T = t, Pos = new Vec3(70 * (t - 30), 502 + Math.Max(0, 30 - t) * 1.5f, 0), Rot = Euler(0, 90, 0) }); field.Tracks.Add(lands); var wake = new Stir(field, 0, 60, k => 6.8f);
            Smoke Bank(float t, bool still = true) { var q = new Smoke(); for (int i = 0; i < 80; i++) { float left = 30 + i / 160f; q.Add(new Puff { Pos = new Vec3(70 * (left - 30) + 2, 500.6f, i % 2 == 0 ? 1.6f : -1.6f), Size = 1 + (t - left) * .5f, Alpha = .5f, Age = .2f, Lives = 8, Left = left, Seed = (uint)i * 77u + 5u, Still = still, Floor = 500 }); } q.Wind(wake, t); return q; }
            var rolled = Bank(33); var bits = rolled.Of.Take(rolled.Count).ToArray(); Check(rolled.Count > 800, $"the wake winds up the smoke of tires ({rolled.Count} pieces)"); Check(bits.All(q => q.Pos.Y > 500 && q.Pos.IsFinite && q.Alpha >= 0 && q.Alpha <= 1), "never through the ground"); float tall = bits.Max(q => q.Pos.Y) - 500, across2 = bits.Max(q => Math.Abs(q.Pos.Z)); Check(tall > 3 && tall < 14 && across2 > 6 && across2 < 20, $"it runs to the sides and curls up there ({across2:0.0} m out, {tall:0.0} m up)"); Check(bits.Count(q => q.Size > 1.5f && q.Alpha > .1f) >= 60, "and some of it stays together");
            float leap = 0; var ago3 = new Dictionary<uint, Vec3>(); for (float t = 30.6f; t < 34; t += 1 / 60f) { var q = Bank(t); var now3 = new Dictionary<uint, Vec3>(); for (int i = 0; i < q.Count; i++) { var p = q.Of[i]; now3[p.Seed] = p.Pos; if (p.Alpha > .05f && ago3.TryGetValue(p.Seed, out var was)) leap = Math.Max(leap, Vec3.Distance(was, p.Pos)); } ago3 = now3; } Check(leap < .9f, $"without jumps from picture to picture ({leap:0.00} m)");
        }
        var billow = new Billow(); billow.Draw(new Vec3(0, 0, 1), new Vec3(0, 1, 0), new Vec3(2, 2, 2), new Vec3(.4f, .5f, .7f), new Vec3(.2f, .2f, .2f), 32); bool whole = true, clean = true; int across = 32 * Billow.Across; for (int i = 0; i < billow.Paint.Length; i += 4) { float a = Mist.Whole(billow.Paint[i + 3]); if (!(a >= 0 && a <= 1) || !(Mist.Whole(billow.Paint[i]) < 20)) whole = false; int px = i / 4 % across % 32, py = i / 4 / across % 32; if (a > .02f && (px == 0 || py == 0 || px == 31 || py == 31)) clean = false; } Check(whole, "puffs hold real colors"); Check(clean, "and never run into the next one"); Check(billow.Mean[0] > 1.5f * billow.Mean[Billow.Levels - 1], "darker behind other smoke");
        puff.Shade(new Vec3(0, 1, 0)); puff.Lay(new Vec3(-60, 1000, 0), billow.Mean, new Vec3(.5f, .5f, .5f), .0001f, new Vec3(1, .3f, .1f), new Floor((i, j) => 995)); Check(puff.Squares >= puff.Count / 2 && puff.Corners.Take(puff.Squares * 4).All(a => a.Solid >= 0 && a.Solid <= 1) && puff.Points.Take(puff.Squares * 4).All(q => q.IsFinite), "laid out as squares"); float nearer = float.MaxValue; bool order = true; for (int i = 0; i < puff.Squares; i++) { float d = Vec3.Distance((puff.Points[i * 4] + puff.Points[i * 4 + 3]) * .5f, new Vec3(-60, 1000, 0)); if (d > nearer + .01f) order = false; nearer = d; } Check(order, "the farthest first");
        var line = new Smoke(); for (int i = 0; i < 5; i++) line.Add(new Puff { Pos = new Vec3(i * 10, 0, 0), Size = 2, Alpha = .5f, Left = i * .1f, Seed = (uint)i, Lives = 5 }); line.Join(0); Check(line.Count > 40, $"a line with gaps is filled ({line.Count})");
        var pearls = new Smoke(); for (int i = 0; i < 5; i++) pearls.Add(new Puff { Pos = new Vec3(i * 4, 0, 0), Size = 2, Alpha = .5f, Left = i * .1f, Seed = (uint)i, Lives = 5 }); pearls.Join(0, true); var burst = new Smoke(); for (int i = 0; i < 5; i++) burst.Add(new Puff { Pos = new Vec3(i * 4, 0, 0), Size = 2, Alpha = .5f, Left = 1, Seed = (uint)i, Lives = 5 }); burst.Join(0, true); Check(pearls.Count > 12 && burst.Count == 5, "puffs like pearls on a string become a trail, those of a burst stay apart");
        var below = Smoke.Land(new Vec3(0, -4, 0), new Vec3(5, -5, 0), 3, 7u, 0); Check(below.Y > 0 && below.X != 0 && Smoke.Land(new Vec3(1, 2, 3), new Vec3(5, -5, 0), 3, 7u, 0).Y == 2 && Smoke.Land(new Vec3(0, -4, 0), new Vec3(0, 0, 0), 3, 7u, -10000).Y == -4, "smoke does not go into the ground");
        // A crate that jitters because the network sends it in jumps.
        var box = new Recording { Duration = 40 }; Track Make(string key, UnitKind kind, int i) { var k = new Track { Kind = kind, Index = i, ModelKey = key, Size = kind == UnitKind.Aircraft ? 30 : 6 }; box.Tracks.Add(k); return k; } var plane = Make("CargoJet1", UnitKind.Aircraft, 0); for (float t = 0; t <= 40; t += .1f) plane.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 1500, 150 * t), Rot = Quat.Identity });
        var crate = Make("Truck", UnitKind.Vehicle, 1); var dice = new Random(5); for (float t = 20; t <= 40; t += .1f) { float u = t - 20, fall = u < 1 ? 5 * u * u : 5 + 9 * (u - 1); crate.Samples.Add(new Sample { T = t, Pos = new Vec3((float)dice.NextDouble() - .5f, 1498 - fall, u < .5f ? 2982 : 2982 + 150 * (1 - (float)Math.Exp(-u)) + (float)Math.Sin(u * 9) * 6), Rot = Quat.Identity }); }
        double Rough() { double s = 0; for (int i = 5; i < crate.Samples.Count - 1; i++) s += (crate.Samples[i - 1].Pos + crate.Samples[i + 1].Pos - crate.Samples[i].Pos * 2).Length; return s; } double before = Rough(); var all = Cargo.All(box); Check(all.Count == 1 && all[0].Carrier == plane && all[0].Airborne, "a crate that leaves an aircraft in the air is dropped cargo"); Cargo.Smooth(box); Check(Rough() < before * .5, $"it falls evenly ({before:0} before, {Rough():0} now)");
        { var c = all[0]; var floor = new Vec3(0, 0, 2); const float hold = 12; bool inside = true, still = true; Vec3 was = default; float open = c.T - c.Rolls(6); for (float t = c.T - 12; t < c.T; t += .05f) { if (!c.Aboard(t, new[] { 6f }, floor, hold, 4, out var at)) { inside = false; break; } if (t < open) inside &= at.Z - 3 >= floor.Z - hold / 2 - .01f; if (t > c.T - 11.9f) still &= Vec3.Distance(at, was) < 1.2f; was = at; }
          Check(inside, "cargo stays off the ramp until the door is wide open"); Check(still && Math.Abs(was.Z - c.Edge(floor, hold).Z) < 1.2f, "then rolls out without a jump to where it is let go"); }
    }

    static void NewIn13()
    {
        // ---- sound ----
        var tape = new SoundTape(44100, 1f); var wave = new float[44100 * 2 * 2]; for (int i = 0; i < 88200; i++) wave[2 * i] = wave[2 * i + 1] = (float)(0.5 * Math.Sin(i * 2 * Math.PI * 440 / 44100)); for (int i = 0; i < wave.Length; i += 2048) tape.Add(wave.Skip(i).Take(2048).ToArray(), 2);
        Check(Math.Abs(tape.Seconds - 2.0) < 0.001, "the tape knows its length"); var cut = tape.Cut(24000, 9600, 48000); float bad = 0; for (int n = 0; n < 9600; n++) bad = Math.Max(bad, Math.Abs(cut[2 * n] / 32767f - (float)(0.5 * Math.Sin((24000 + n) * 2 * Math.PI * 440 / 48000)))); Check(bad < 0.003f, "sound at another rate is the same sound: " + bad);
        Check(tape.Cut(96000 - 10, 100, 48000).Skip(60).All(s => s == 0), "after the end there is silence"); var six = new SoundTape(48000, 1f); six.Add(new float[] { 0, 0, 1, 0, 0, 0 }, 6); var mid = six.Cut(0, 1, 48000); Check(mid[0] == mid[1] && mid[0] > 5000, "the middle loudspeaker is heard on both sides");

        // ---- Track Following ----
        var jet = new Track { Kind = UnitKind.Aircraft, RemovedAt = 60 }; for (int i = 0; i <= 600; i++) { float t = i * .1f; jet.Samples.Add(new Sample { T = t, Pos = new Vec3((float)(2000 * Math.Sin(t * 0.1)), 1000 + 10 * t, (float)(2000 * Math.Cos(t * 0.1))), Rot = Quat.Identity }); }
        Vec3 InPicture(View v, Vec3 p) => new Quat(-v.Turn.X, -v.Turn.Y, -v.Turn.Z, v.Turn.W).Rotate(p - v.At);
        var a = new View { At = jet.At(10).Pos + new Vec3(-60, 15, -40), Lens = 50f, Turn = Quat.Identity }; a.Turn = Following.Same(a, Follow.Turn, jet, 10, 10).Turn; { var w = jet.At(10).Pos - a.At; double yaw = Math.Atan2(w.X, w.Z) + 0.15; a.Turn = new Quat(0, (float)Math.Sin(yaw / 2), 0, (float)Math.Cos(yaw / 2)); }
        var first = InPicture(a, jet.At(10).Pos);
        foreach (var how in new[] { Follow.Along, Follow.Turn })
        {
            var b = Following.Same(a, how, jet, 10, 20); bool same = true, near = true, soft = true; View was = a; for (int i = 0; i <= 200; i++) { float t = 10 + i * .05f; var v = Following.At(a, b, how, jet, 10, 20, t, i / 200f); var p = InPicture(v, jet.At(t).Pos); same &= Math.Abs(p.X / p.Z - first.X / first.Z) < 0.01 && Math.Abs(p.Y / p.Z - first.Y / first.Z) < 0.01; if (how == Follow.Along) near &= Math.Abs(p.Length - first.Length) < 1f; soft &= Vec3.Distance(v.At, was.At) < 15f && Quat.AngleDegrees(v.Turn, was.Turn) < (how == Follow.Turn ? 14f : 4f); was = v; }
            Check(same, "the unit keeps its place in the picture, " + how); Check(near, "and its distance, " + how); Check(soft, "and nothing jumps, " + how); Check(how == Follow.Along || Vec3.Distance(b.At, a.At) < 0.01f, "turning only does not move the camera");
            var ends = Following.At(a, b, how, jet, 10, 20, 10, 0f); Check(Vec3.Distance(ends.At, a.At) < 0.05f && Quat.AngleDegrees(ends.Turn, a.Turn) < 0.1f, "it starts where it was put, " + how);
        }
        var across = a; across.At = jet.At(20).Pos + new Vec3(60, 15, 40); float least = 1e9f; for (int i = 0; i <= 100; i++) least = Math.Min(least, Vec3.Distance(Following.At(a, across, Follow.Along, jet, 10, 20, 10 + i * .1f, i / 100f).At, jet.At(10 + i * .1f).Pos)); Check(least > 70f, "to the other side it goes around the aircraft: " + least);
        var shot = new EditShot { From = 10, To = 20, PlanFrom = 10, PlanTo = 20, Camera = CameraKind.Free, View = a, Goal = across, Follow = Follow.Along, Tracked = 3, TrackFrom = 10, TrackTo = 20 }; var film = new Edit { Name = "x" }; film.Shots.Add(shot); var again = Edit.Read(film.Write()).Shots[0]; Check(again.Follow == Follow.Along && again.Tracked == 3 && again.TrackFrom == 10 && again.TrackTo == 20 && again.Goal != null, "Track Following is saved"); Check(Edit.Read(film.Write().Where(l => !l.StartsWith("track"))).Shots[0].Follow == Follow.Off, "older files sweep as before");
        var mid1 = shot.Seen(4f, i => jet); var one = shot.Copy(); one.To = 14; one.Goal = mid1; one.TrackTo = 14; Check(Vec3.Distance(one.Seen(4f, i => jet).At, mid1.At) < 0.1f, "a split shot meets in the middle");

        // ---- the views of Tactical ----
        foreach (var gap in new[] { 50f, 900f, 40000f }) { var pts = new[] { new Vec3(-gap, 0, 0), new Vec3(gap, gap * .3f, 0) }; float far = Overview.Fit(pts, new Vec3(0, 0, 0), Quat.Identity, 45f, 16f / 9f, 0.54f, 0.56f); double x = gap / far / Math.Tan(22.5 * Math.PI / 180) / (16.0 / 9), y = gap * .3 / far / Math.Tan(22.5 * Math.PI / 180); Check(x <= 0.541 && y <= 0.561 && Math.Max(x / 0.54, y / 0.56) > 0.98, "both fit and fill the picture at " + gap); }

        // ---- the first draft of a film ----
        {
            Track Flyer(string n) { var k = new Track { Kind = UnitKind.Aircraft, Name = n, Size = 16f }; for (int i = 0; i <= 600; i++) k.Samples.Add(new Sample { T = i, Pos = new Vec3(i * 200, 3000, 0), Rot = Quat.Identity }); return k; }
            Track shooter1 = Flyer("one"), victim1 = Flyer("victim1"); var plan = new List<Cut>(); for (int i = 0; i < 60; i++) plan.Add(new Cut { Start = i * 10, End = i * 10 + 10, Camera = i % 2 == 0 ? CameraKind.Wing : CameraKind.TV, Subject = i % 3 == 0 ? victim1 : shooter1 });
            BigEvent Kill(float t, Moment kind = Moment.Hit) { var w = new Track { Kind = UnitKind.Missile, Size = 3f }; for (int i = 0; i <= 10; i++) w.Samples.Add(new Sample { T = t - 10 + i, Pos = new Vec3((t - 10 + i) * 200, 3000, 0), Rot = Quat.Identity }); var e = new BigEvent { Kind = kind, T = t, From = t - 4, To = t + 5, Subject = victim1, Shot = kind == Moment.Hit ? new Shot { Weapon = w, Shooter = shooter1, Target = victim1, Launch = t - 10, End = t } : null }; e.Cast.Add(shooter1); e.Cast.Add(victim1); return e; }
            foreach (var (name, events) in new[] { ("nothing", new List<BigEvent>()), ("one kill", new List<BigEvent> { Kill(200) }), ("three", new List<BigEvent> { Kill(100), Kill(300), Kill(420, Moment.Crash) }), ("twelve", Enumerable.Range(1, 12).Select(i => Kill(i * 45f)).ToList()), ("a salvo", Enumerable.Range(0, 9).Select(i => Kill(250 + i)).ToList()) })
            {
                var reel = Draft.Of(events, plan, 600f, (k, t) => true); string say = "a first draft of " + name + " (" + reel.Count + " shots, " + reel.Sum(f => f.Cut.End - f.Cut.Start).ToString("0") + " s)";
                Check(reel.Count >= 2 && reel.Count <= Draft.Most + 5, say); Check(reel.All(f => f.Cut.End - f.Cut.Start >= 1f && f.Cut.Start >= 0 && f.Cut.End <= 600f && f.Cut.Subject != null), say + ": each has a length and a subject");
                bool rises = true; for (int i = 1; i < reel.Count; i++) rises &= reel[i].Cut.Start >= reel[i - 1].Cut.Start - 0.01f; Check(rises, say + ": in order of time");
                Check(reel.All(f => float.IsNaN(f.Slow) || f.Slow > f.Cut.Start && f.Slow < f.Cut.End), say + ": slow only inside its shot"); if (events.Count > 0) Check(events.Any(e => reel.Any(f => f.Cut.Start < e.T && f.Cut.End > e.T)), say + ": a moment is in it");
            }
            Check(Draft.Of(new List<BigEvent>(), new List<Cut>(), 600f, (k, t) => true).Count == 0, "without aircraft there is no draft, and no error");
        }

        // ---- wings that open once, on the Q-4D ----
        {
            Track Drone(float start, float speed) { var k = new Track { Kind = UnitKind.Aircraft, Size = 9f }; for (int i = 0; i <= 200; i++) k.Samples.Add(new Sample { T = start + i * .1f, Pos = new Vec3(0, 10, speed * i * .1f), Rot = Quat.Identity }); return k; }
            var parked = Drone(30, 0); Check(Unfolding.At(parked, 30, .5f) == 0f && Math.Abs(Unfolding.At(parked, 31, .5f) - .5f) < .01f && Unfolding.At(parked, 32.1f, .5f) == 1f && Unfolding.At(parked, 49, .5f) == 1f, "a drone that appears opens its wings in two seconds and keeps them open");
            Check(Unfolding.At(parked, 31, .5f) == .5f, "and the same when the time runs back"); Check(Unfolding.At(Drone(0, 15), 0.5f, .5f) < .3f, "also on a ship under way"); Check(Unfolding.At(Drone(0, 180), 0, .5f) == 1f, "one that already flies has them open");
        }

        // ---- wreckage ----
        var broken = new Track { Kind = UnitKind.Aircraft, DestroyedAt = 5, RemovedAt = 40 }; for (int i = 0; i <= 400; i++) { float t = i * .1f; broken.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 3000 - (t > 5 ? 5 * (t - 5) * (t - 5) : 0), 200 * Math.Min(t, 8)), Rot = Quat.Identity }); }
        var dice = new Random(4); for (int n = 0; n < 12; n++) { var way = new Vec3((float)dice.NextDouble() * 40 - 20, (float)dice.NextDouble() * 20 - 10, (float)dice.NextDouble() * 40 + 120); var piece = new Piece(); for (int i = 0; i <= 100; i++) { float t = 5 + i * .1f, d = t - 5; piece.Path.Samples.Add(new Sample { T = t, Pos = new Vec3(way.X * d, 3000 - 5 * d * d + way.Y * d, 1000 + way.Z * d), Rot = Quat.Identity }); } piece.Path.RemovedAt = 15; broken.Pieces.Add(piece); }
        var field = broken.Debris; Check(field != null, "a broken aircraft has a field of pieces"); if (field != null) { bool close = true; foreach (float t in new[] { 7f, 9f, 11f }) { var aim = field.Aim(t, broken.At(t).Pos); close &= broken.Pieces.Select(p => p.Path.At(t).Pos).Append(broken.At(t).Pos).Min(p => Vec3.Distance(p, aim)) < field.Across(t) * 0.35f; } Check(close, "the camera looks at a piece of the wreck and not at the sky between them"); Check(field.Across(field.From) < 0.01f, "it opens up softly"); }
        {
            var torn = new Track { Kind = UnitKind.Aircraft, Size = 16f, DestroyedAt = 5f }; for (int i = 0; i <= 30; i++) torn.Samples.Add(new Sample { T = i * .2f, Pos = new Vec3(0, 3000 - i, i * 10), Rot = Quat.Identity });
            for (int n = 0; n < 24; n++) { var p = new Piece { Name = "p" + n }; p.States.Add(new Piece.State { T = 5f, Health = 0, Loose = true }); bool crowd = n < 14; for (int i = 25; i <= 80; i++) { float t = i * .2f, s = t - 5f; p.Path.Samples.Add(new Sample { T = t, Rot = Quat.Identity, Pos = new Vec3(crowd ? 150 * Math.Min(1, s) + n % 4 * 5 : -(n - 13) * 40 * Math.Min(1, s), 3000 - s * 30 - (crowd ? n / 4 * 6 : n * 9), 250 + s * 20) }); } torn.Pieces.Add(p); }
            var f2 = torn.Debris; var crowded = new Vec3(157, 3000 - 6 * 30 - 9, 250 + 120); Check(f2 != null && Vec3.Distance(f2.Aim(11f, torn.At(11f).Pos), crowded) < 25f && f2.Across(11f) < 100f, "it looks at the crowd of pieces and leaves out the rest" + (f2 == null ? "" : ": " + Vec3.Distance(f2.Aim(11f, torn.At(11f).Pos), crowded) + " m off, " + f2.Across(11f) + " m wide"));
            }
        {
            // The pieces brake and fall behind, and the burning hull flies on for ten seconds.
            var burns = new Track { Kind = UnitKind.Aircraft, Size = 16f, DestroyedAt = 5f }; for (int i = 0; i <= 80; i++) burns.Samples.Add(new Sample { T = i * .2f, Pos = new Vec3(0, 3000 - i * 6, i * 36), Rot = Quat.Identity });
            for (int n = 0; n < 24; n++) { var p = new Piece { Name = "p" + n }; p.States.Add(new Piece.State { T = 5f, Health = 0, Loose = true }); for (int i = 25; i <= 80; i++) { float t = i * .2f, s = t - 5f; p.Path.Samples.Add(new Sample { T = t, Rot = Quat.Identity, Pos = new Vec3(n % 6 * 6 - 15, 2850 - s * 25 - n / 6 * 6, 900 + 180 * (float)(1 - Math.Exp(-s))) }); } burns.Pieces.Add(p); }
            var d = burns.Debris; float off = 0f, step = 0f; Vec3 was = d.Aim(5f, burns.At(5f).Pos); for (float t = 5.1f; t < 15.5f; t += .1f) { var at = d.Aim(t, burns.At(t).Pos); off = Math.Max(off, Vec3.Distance(at, burns.At(t).Pos)); step = Math.Max(step, Vec3.Distance(at, was) / .1f); was = at; }
            Check(!float.IsNaN(d.Left) && off < 130f, "the camera stays with a burning hull that leaves its pieces behind: " + off + " m off at most"); Check(Vec3.Distance(d.Aim(13f, burns.At(13f).Pos), burns.At(13f).Pos) < 10f, "and the hull is in the middle later"); Check(step < 520f, "without a jump: " + step + " m/s");
        }
        Check(new Track { Kind = UnitKind.Aircraft }.Debris == null, "an aircraft in one piece has none");

        // ---- several angles ----
        var weapon = new Track { Kind = UnitKind.Missile, RemovedAt = 30 }; for (int i = 0; i <= 200; i++) weapon.Samples.Add(new Sample { T = 10 + i * .1f, Pos = new Vec3(0, 1000, i * 30), Rot = Quat.Identity }); var hit = new BigEvent { Kind = Moment.Hit, T = 30, From = 27, To = 34, Subject = jet, Shot = new Shot { Weapon = weapon, Target = jet } };
        foreach (var kind in new[] { CameraKind.Impact, CameraKind.TV, CameraKind.Chase }) { var ways = Encore.Angles(hit, kind, (k, t) => true); Check(ways.Count >= 4 && ways.Take(3).Select(c => (c.Camera, c.Subject, c.Framing.Turn)).Distinct().Count() == 3 && ways[0].Camera != kind, "three more angles that are not the first one: " + kind); }
    }

    static void DarkroomTests()
    {
        // A picture of plain grey comes out as the same grey, whatever the size and the number of passes.
        foreach (var (iw, ih, w, h, n) in new[] { (320, 180, 320, 180, 1), (320, 180, 640, 360, 4), (320, 180, 640, 360, 8), (344, 144, 320, 180, 16), (320, 200, 160, 90, 2) })
        {
            var d = new Darkroom(iw, ih, w, h, n); var pic = new byte[iw * ih * 4]; for (int i = 0; i < pic.Length; i++) pic[i] = 120; for (int p = 0; p < n; p++) d.Add(pic, p); var o = new byte[w * h * 3 / 2]; d.Finish(o, new Grade(), 0);
            int want = (int)Math.Round(16 + 219 * 120 / 255.0); bool ok = true; for (int i = 0; i < w * h; i++) ok &= Math.Abs(o[i] - want) <= 1; for (int i = w * h; i < o.Length; i++) ok &= Math.Abs(o[i] - 128) <= 1; Check(ok, "grey stays grey at " + w + " x " + h + " from " + n);
            // And the next picture knows nothing of the one before.
            Array.Clear(pic, 0, pic.Length); for (int p = 0; p < n; p++) d.Add(pic, p); d.Finish(o, new Grade(), 1); Check(o.Take(w * h).All(b => b <= 17), "black after grey is black");
        }
        // Lines finer than the pixels of the screen are there in a picture of twice the size, and are lost without the extra passes.
        double Scene(double u) => ((int)Math.Floor(u * 2)) % 2 == 0 ? 0.0 : 1.0; double Contrast(int n)
        {
            var d = new Darkroom(320, 180, 640, 360, n); for (int p = 0; p < n; p++) { var (jx, _) = d.Offset(p); var pic = new byte[320 * 180 * 4]; for (int y = 0; y < 180; y++) for (int x = 0; x < 320; x++) { byte v = Srgb(Scene(x + 0.5 + jx + (n == 1 ? 0.25 : 0))); for (int c = 0; c < 3; c++) pic[(y * 320 + x) * 4 + c] = v; } d.Add(pic, p); }
            var o = new byte[640 * 360 * 3 / 2]; d.Finish(o, new Grade(), 0); return Math.Abs(o[640 * 100 + 300] - o[640 * 100 + 301]);
        }
        Check(Contrast(16) > 90 && Contrast(4) > 150 && Contrast(1) < 5, "4K has more detail than the screen: " + Contrast(16) + " " + Contrast(4) + " " + Contrast(1));
        { var d = new Darkroom(100, 100, 100, 100, 16); double sx = 0, sy = 0; var cells = new HashSet<int>(); for (int p = 0; p < 16; p++) { var (x, y) = d.Offset(p); sx += x; sy += y; cells.Add((int)((x + 0.5f) * 4) * 4 + (int)((y + 0.5f) * 4)); } Check(Math.Abs(sx) < 0.01 && Math.Abs(sy) < 0.01 && cells.Count == 16, "the passes cover a pixel evenly"); }
        // Up stays up: the bottom row of the game is the last row of the film.
        { var d = new Darkroom(64, 64, 64, 64, 1); var pic = new byte[64 * 64 * 4]; for (int x = 0; x < 64; x++) for (int c = 0; c < 4; c++) pic[x * 4 + c] = 255; d.Add(pic, 0); var o = new byte[64 * 96]; d.Finish(o, new Grade(), 0); Check(o[63 * 64 + 5] > 230 && o[5] < 20, "the picture is the right way up"); }
        // Instruments: a half covering red on black and on white, and a line that only adds light.
        { var black = new byte[] { Srgb(0.5), 0, 0, 0, 60, 60, 60, 0, 0, 0, 0, 0 }; var white = new byte[] { 255, Srgb(0.5), Srgb(0.5), 0, 255, 255, 255, 0, 255, 255, 255, 0 }; Check(Darkroom.Layer(black, white) && Math.Abs(black[3] - 127) <= 2 && black[7] <= 16 && black[7] > 0 && black[11] == 0, "how much instruments cover: " + black[3] + " " + black[7] + " " + black[11]); }
        { var d = new Darkroom(64, 64, 64, 64, 1); var pic = new byte[64 * 64 * 4]; var over = new byte[64 * 64 * 4]; for (int i = 0; i < 64 * 64; i++) { pic[i * 4] = pic[i * 4 + 1] = pic[i * 4 + 2] = 200; if (i / 64 < 32) over[i * 4 + 3] = 255; } d.Add(pic, 0); var o = new byte[64 * 96]; d.Finish(o, new Grade(), 0, over); Check(o[60 * 64 + 9] < 20 && o[4 * 64 + 9] > 150, "instruments cover the picture"); }
        { var d = new Darkroom(64, 36, 64, 36, 1); var pic = new byte[64 * 36 * 4]; for (int i = 0; i < pic.Length; i++) pic[i] = 200; d.Add(pic, 0); var o = new byte[64 * 54]; d.Finish(o, new Grade { Bars = 2.39f }, 0); Check(o[64 * 2 + 5] == 16 && o[64 * 18 + 5] > 150 && o[64 * 34 + 5] == 16, "black bars"); }
        foreach (FilmLook l in Enum.GetValues(typeof(FilmLook))) { var d = new Darkroom(64, 36, 64, 36, 1); var pic = new byte[64 * 36 * 4]; for (int i = 0; i < pic.Length; i += 4) { pic[i] = (byte)(i / 40); pic[i + 1] = 90; pic[i + 2] = 160; } d.Add(pic, 0); var o = new byte[64 * 54]; d.Finish(o, new Grade { Look = l, Glow = 1f, Grain = 1f, Corners = 1f, Exposure = 1f, Contrast = 1f, Saturation = -1f, Warmth = 1f }, 3); Check(o.Take(64 * 36).All(b => b >= 16 && b <= 235), "look " + l + " stays in range"); }
        var s = new Shutter { Fps = 60, Passes = 8, Open = 0.5f }; double before = -1; bool rising = true; for (int f = 0; f < 3; f++) for (int p = 0; p < 8; p++) { rising &= s.At(f, p) > before; before = s.At(f, p); } Check(rising && Math.Abs(s.At(2, 7) - s.At(2, 0) - 7 / 8.0 * 0.5 / 60) < 1e-9, "the shutter opens for half of the time");
    }

    static void Check(bool ok, string what) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL  " + what); } }
    static void Near(double a, double b, double tol, string what) => Check(Math.Abs(a - b) <= tol, what + $" (got {a:0.####}, wanted {b:0.####})");

    static Quat Euler(double pitchUp, double heading, double rollRight)
    {
        // Same order as Unity's Quaternion.Euler(-pitchUp, heading, -rollRight): roll, then pitch, then heading.
        Quat Axis(double x, double y, double z, double deg) { double r = deg * Math.PI / 360; return new Quat((float)(x * Math.Sin(r)), (float)(y * Math.Sin(r)), (float)(z * Math.Sin(r)), (float)Math.Cos(r)); }
        Quat Mul(Quat a, Quat b) => new Quat(a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y, a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W, a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        return Mul(Mul(Axis(0, 1, 0, heading), Axis(1, 0, 0, -pitchUp)), Axis(0, 0, 1, -rollRight));
    }

    // Two jets, a parked truck and a building. Jet A shoots B down with one missile and misses with another.
    static MemoryStream Fight(out long bytes, bool close = true)
    {
        var ms = new MemoryStream();
        var w = new ReplayWriter(ms, "Heartland", "Test, fight", "", "test", new DateTime(2026, 12, 25, 6, 0, 0, DateTimeKind.Utc));
        w.SetClock(0);
        int a = w.AddTrack(11, UnitKind.Aircraft, 15, "A-1", "Compass", "CI-22", "compass", "Boscali", "Pilot");
        int b = w.AddTrack(12, UnitKind.Aircraft, 15, "B-1", "Vortex", "FS-20", "vortex", "Primeva", "");
        int truck = w.AddTrack(13, UnitKind.Vehicle, 6, "Truck", "Truck", "", "truck", "Primeva", "");
        int m1 = -1, m2 = -1, wing = -1;
        for (int i = 0; i <= 1200; i++)
        {
            float t = i * 0.05f;
            w.SetClock(t);
            var pa = new Vec3(200 * t, 3000, 0);
            var pb = new Vec3(8000 + 150 * t, 3000, 500);
            w.AddSample(a, pa, Euler(0, 90, 0), i < 100 ? SampleFlags.GearDown : 0);
            if (t <= 32) w.AddSample(b, pb, Euler(0, 90, 0), t >= 30 ? SampleFlags.Disabled : 0);
            if (i == 600) w.MarkDestroyed(b);
            if (i == 600) { wing = w.AddPiece(b, "wing_L#0"); w.SetPiece(b, wing, 40, false, false, false); }
            if (i == 604) { w.SetPiece(b, wing, -30, true, true, false); w.AddBurning(b, wing, "fire_small", new Vec3(1, 0, 0), Quat.Identity, pb); }
            if (i >= 604 && i < 640) w.AddPieceSample(b, wing, new Vec3(12530 + 100 * (t - 30.2f), 3000 - 50 * (t - 30.2f), 500), Quat.Identity);
            if (i == 640) w.SetPiece(b, wing, -30, true, true, true);
            if (i == 641) w.MarkRemoved(b);
            if (i == 40) w.SetLocalPlayer("Pilot");
            w.SetControls(a, 0, 0, 0, i < 200 ? 0.5f : 1f, 0, 0);
            if (i == 10) { w.SetLoadout(a, "0\t0\taam\n"); w.SetSpent(a, new byte[] { 0, 0 }); }
            if (i == 200) w.SetSpent(a, new byte[] { 0, 2 });
            if (i == 100) w.SetAim(a, b);
            if (i == 160) w.SetAim(a, -1);
            if (i == 700) w.Sync();   // someone watches the match so far, then flies on
            if (i == 220) w.AddTracer(new Tracer { Shooter = a, Start = 10.5f, Seconds = 2, Size = 1, R = 3, From = new Vec3(0, 100, 0), Velocity = new Vec3(1000, 0, 0), To = new Vec3(1800, 80, 0) });
            w.AddSample(truck, i < 1000 ? new Vec3(1, 10, 1) : new Vec3(1 + (t - 50) * 10, 10, 1), Quat.Identity, 0);
            if (i == 200) { m1 = w.AddTrack(20, UnitKind.Missile, 3, "", "AAM", "AAM", "aam", "Boscali", ""); w.SetLinks(m1, a, b); }
            if (i >= 200 && i < 600) { float u = (t - 10) / 20; var from = new Vec3(2000, 2995, 0); var to = new Vec3(8000 + 150 * 30, 3000, 505); w.AddSample(m1, from + (to - from) * u, Euler(0, 90, 0), 0); }
            if (i == 600) w.MarkRemoved(m1);
            if (i == 300) { m2 = w.AddTrack(21, UnitKind.Missile, 3, "", "AAM", "AAM", "aam", "Boscali", ""); w.SetLinks(m2, a, b); w.SetLinks(m2, -1, -1); }
            if (i >= 300 && i < 500) w.AddSample(m2, new Vec3(3000 + (t - 15) * 100, 2500, -4000), Euler(0, 90, 0), 0);
            if (i == 500) w.MarkRemoved(m2);
        }
        bytes = ms.Length;
        if (close) { w.Dispose(); bytes = ms.ToArray().Length; }
        return new MemoryStream(ms.ToArray());
    }

    /// <summary>Holding an angle, paths, two in one picture, sky, bookmarks, time estimate, and where things leave the aircraft.</summary>
    static void NewIn17()
    {
        KeyValuePair<float, byte[]> Bits(float t, int bits) => new KeyValuePair<float, byte[]>(t, new[] { (byte)bits });
        // ---- a rocket leaves its own tube ----
        {
            var rec = new Recording { Duration = 30 }; var jet = new Track { Kind = UnitKind.Aircraft, Index = 0, ModelKey = "jet" }; for (int i = 0; i <= 300; i++) jet.Samples.Add(new Sample { T = i * .1f, Pos = new Vec3(0, 1000, i * 20), Rot = Quat.Identity }); foreach (var x in new[] { Bits(0, 0), Bits(10, 1), Bits(10.4f, 3) }) jet.Spent.Add(x); rec.Tracks.Add(jet);
            Track Rocket(int n, float t, Vec3 off) { var m = new Track { Kind = UnitKind.Missile, Index = n, Owner = 0, ModelKey = "rocket" }; for (int i = 0; i <= 40; i++) m.Samples.Add(new Sample { T = t + i * .05f, Pos = jet.At(t).Pos + off + new Vec3(0, 0, i * 25), Rot = Quat.Identity }); rec.Tracks.Add(m); return m; }
            var a = Rocket(1, 10.1f, new Vec3(-3.4f, -1, 9)); var b = Rocket(2, 10.5f, new Vec3(3.2f, -1.2f, 8)); var far = a.Samples[40].Pos; Slot S(float x) => new Slot { At = new Vec3(x, -1, 0), Way = new Vec3(0, 0, 1), Length = 2, Speed = 20, Shot = "rocket" };
            var slots = new List<Slot> { S(-3), S(3) }; Check(Salvo.Match(rec, k => slots) == 2 && jet.Left.Count == 2 && jet.Left[0].Item1 == 0 && jet.Left[1].Item1 == 1, "each rocket finds the tube it came from");
            Check(Vec3.Distance(a.Samples[0].Pos, jet.At(10.1f).Pos + slots[0].End) < .01f && Vec3.Distance(b.Samples[0].Pos, jet.At(10.5f).Pos + slots[1].End) < .01f, "and starts at the end of it"); Check(Vec3.Distance(a.Samples[40].Pos, far) < .001f, "and is soon back on its recorded way");
            Check(!jet.IsSpent(0, 10.05f) && jet.IsSpent(0, 10.11f), "it is not gone from the pod before it is seen in front of it");
            var gone = new List<float> { 10.1f }; Check(Salvo.Slid(gone, slots[0], 9.9f) == 0f && Math.Abs(Salvo.Slid(gone, slots[0], 10.05f) - 1f) < .01f && Salvo.Slid(gone, slots[0], 10.2f) == 0f, "it slides out on the way"); Check(Salvo.Turned(gone, 60, 120, .2f, 10.2f) == 0f && Math.Abs(Salvo.Turned(gone, 60, 120, .2f, 10.55f) - 30f) < .1f && Salvo.Turned(gone, -60, 120, .2f, 20) == -60f, "a drum turns one step");
            Check(Salvo.Match(rec, k => new List<Slot>()) == 0 && Salvo.Match(rec, k => null) == 0, "an aircraft nobody knows is left alone");
        }
        // ---- moving parts of mods are in the file ----
        {
            var file = new MemoryStream(); using (var w = new ReplayWriter(file, "m", "", "", "", DateTime.UtcNow)) { int a = w.AddTrack(1, UnitKind.Aircraft, 15, "a", "a", "a", "a", "x", ""); for (int i = 0; i < 60; i++) { w.SetClock(i * .1f); w.AddSample(a, new Vec3(0, 900, i * 10), Quat.Identity, 0); if (i == 0) w.AddPart(a, "hull/arm"); if (i >= 20 && i <= 30) w.SetPart(a, 0, new Vec3((i - 20) * .1f, 0, 0), Euler(0, (i - 20) * 9, 0), i < 30); } }
            var back = ReplayFile.Load(new MemoryStream(file.ToArray())).Tracks[0]; Check(back.Parts.Count == 1 && back.Parts[0].Name == "hull/arm" && back.Parts[0].Poses.Count == 11, "a moving part of a mod is in the file"); var built = new PartPose { Rot = Quat.Identity, Shown = true }; var part = back.Parts[0];
            Check(part.At(1f, built).Pos.X == 0 && Math.Abs(part.At(2.55f, built).Pos.X - .55f) < .02f && Math.Abs(part.At(5, built).Pos.X - 1f) < .001f, "it moves when it moved"); Check(part.At(2.5f, built).Shown && !part.At(5, built).Shown && part.At(0, built).Shown, "and is hidden when it was hidden"); Check(Quat.AngleDegrees(part.At(5, built).Rot, Euler(0, 90, 0)) < .2f, "and turned as it was turned");
        }
        // ---- far away ----
        {
            Check(Outdoors.Cutoff(50) == 20000f && Outdoors.Echo(50) == 0f && Outdoors.Cutoff(3000) < 2000f && Outdoors.Echo(3000) > .4f, "a gun beside the camera is as it was, one far away is dull and echoes"); bool falls = true; for (float d = 0; d < 9000; d += 50) falls &= Hearing.Gun(d + 50) <= Hearing.Gun(d) && Outdoors.Cutoff(d + 50) <= Outdoors.Cutoff(d); Check(falls, "further is never louder or clearer");
            float[] Work(float d, float hz) { var o = new Outdoors(48000); var x = new float[96000]; for (int i = 0; i < 48000; i++) x[2 * i] = x[2 * i + 1] = i < 24000 ? (float)Math.Sin(i * 2 * Math.PI * hz / 48000) * .5f : 0; for (int i = 0; i < 96000; i += 2048) { var part = x.Skip(i).Take(2048).ToArray(); o.Work(part, 2, d); part.CopyTo(x, i); } return x; }
            double Loud(float[] x, int from, int to) => Math.Sqrt(x.Skip(from).Take(to - from).Average(q => (double)q * q)); var near = Work(50, 6000); var away = Work(4000, 6000); var low = Work(4000, 200); Check(Loud(away, 4000, 48000) < Loud(near, 4000, 48000) * .1 && Loud(low, 4000, 48000) > Loud(near, 4000, 48000) * .25, "the high tones go, the low ones stay"); Check(Loud(low, 50000, 58000) > .005 && Loud(near, 50000, 58000) < .001 && low.All(q => Math.Abs(q) < 1.2f), $"far away it rings on, and never too loud ({low.Max():0.00})");
        }
        // ---- the first draft is about the player ----
        {
            Track Flyer(string n) { var k = new Track { Kind = UnitKind.Aircraft, Name = n, Size = 16f }; for (int i = 0; i <= 600; i++) k.Samples.Add(new Sample { T = i, Pos = new Vec3(i * 200, 3000, 0), Rot = Quat.Identity }); return k; }
            Track me = Flyer("me"), other = Flyer("other"), third = Flyer("third"); BigEvent Kill(float t, Track by, Track of) { var e = new BigEvent { Kind = Moment.Hit, T = t, From = t - 4, To = t + 5, Subject = of }; e.Cast.Add(by); e.Cast.Add(of); return e; }
            var events = new List<BigEvent> { Kill(50, other, third), Kill(150, me, third), Kill(250, third, other), Kill(350, other, third), Kill(450, other, me) }; var plan = Enumerable.Range(0, 60).Select(i => new Cut { Start = i * 10, End = i * 10 + 10, Camera = CameraKind.TV, Subject = other }).ToList();
            var reel = Draft.Of(events, plan, 600f, (k, t) => true, new List<Track> { me }); bool In(float t) => reel.Any(f => f.Cut.Start < t && f.Cut.End > t); Check(In(150) && In(450), "the player's moments are in the draft"); Check(reel.Count > 2 && reel.All(f => f.Cut.Subject == me || events[1].Cast.Contains(f.Cut.Subject) && f.Cut.Start < 160 && f.Cut.End > 140), "and nobody else's: " + string.Join(" ", reel.Select(f => f.Cut.Subject?.Name + f.Cut.Start.ToString("0"))));
            var calm = Draft.Of(new List<BigEvent>(), plan, 600f, (k, t) => true, new List<Track> { me }); Check(calm.Count >= 2 && calm.All(f => f.Cut.Subject == me), "a quiet flight gets calm shots of the player");
        }
        // ---- the button in the main menu ----
        {
            var none = new List<(float, float, float, float)>(); Check(Berth.Free(false, false, 1920, 1080, 200, 34, none) == (1702f, 1028f), "with nothing in the way the button stays in its corner");
            var bar = new List<(float, float, float, float)> { (1500, 1010, 1900, 1075), (1700, 960, 1900, 1000) }; var at = Berth.Free(false, false, 1920, 1080, 200, 34, bar); Check(at.X == 1702f && at.Y + 34 < 960 && at.Y > 880, "it moves up from another mod's button, " + at);
            var wall = new List<(float, float, float, float)> { (1500, 0, 1920, 1080) }; Check(Berth.Free(false, false, 1920, 1080, 200, 34, wall).X == 18f, "or to the other side"); Check(Berth.Free(false, false, 1920, 1080, 200, 34, new List<(float, float, float, float)> { (0, 0, 1920, 1080) }) == (1702f, 1028f), "and stays when nothing is free");
        }
    }
    /// <summary>How long a video will take.</summary>
    static void Foretelling()
    {
        Check(Forecast.ShareOf(30, 6, .5f, .0019f) == 1f && Forecast.ShareOf(30, 32, .5f, .0019f) is > .2f and < .35f && Forecast.ShareOf(60, 32, .5f, .0019f) is > .1f and < .2f, "smoke is worked out in every frame at Good and in few at Best"); Check(Forecast.ShareOf(60, 1, .5f, .0019f) == 1f && Forecast.ShareOf(60, 8, .5f, .0019f) == .5f && Forecast.ShareOf(60, 8, 0f, .0019f) == .125f, "with several passes in a frame it is worked out in more of the frames");
        // A film of a minute with five shots. Every shot costs something else than expected, and smoke twice as much.
        var job = new Job { Fps = 60, Passes = 32, Frames = 8, ScreenMP = 4.7, FilmMP = 2.07 }; var cuts = new[] { 9.0, 22, 30, 47 }; var load = Enumerable.Range(0, 120).Select(i => i >= 28 && i < 40 || i >= 80 && i < 92 ? 60f : 10f).ToArray(); var off = new[] { .7, 1.9, 1.2, 2.4, .9 };
        double Real(double t) => off[cuts.Count(c => c <= t)] * (Math.Max(8 * (.020 + .0006 * load[Math.Min(119, (int)(t * 2))]) + 32 * .0045, 32 * .0022 * 4.7) + .002 * 2.07); double Sum(double from, double to) { double all = 0; for (double t = from + 1 / 120.0; t < to; t += 1 / 60.0) all += Real(t); return all; } Forecast Fresh() => new Forecast(load, .5, cuts, Costs.Usual, job);
        var none = Fresh(); double guess = none.Between(0, 60), truth = Sum(0, 60); var wideOpen = none.Range(0, 60); Check(wideOpen.Low < guess / 1.8 && wideOpen.High > guess * 1.8 && wideOpen.Low < truth && wideOpen.High > truth, $"without a trial the range is wide ({wideOpen.Low:0} to {wideOpen.High:0} s for {truth:0} s)"); Check(none.At(12) == none.Prior(12), "and nothing is corrected"); var mine = Costs.Usual; mine.Learned = true; var sure = new Forecast(load, .5, cuts, mine, job).Range(0, 60); Check(sure.High < wideOpen.High * .9 && sure.Low > wideOpen.Low * 1.1, "it is narrower on a PC that is known");
        var spots = Forecast.Places(load, .5, cuts, 0, 60, 12); Check(spots.Length == 12, $"a film of a minute gets all of its trials ({spots.Length})"); double worst = 0, shotOff = 0, widest = 0; int outside = 0; for (int go = 0; go < 20; go++)
        {
            var dice = new Random(100 + go); var f = Fresh(); foreach (double t in spots.OrderBy(_ => dice.Next())) f.Seen(t, t + .1, Real(t) * (.9 + .2 * dice.NextDouble())); double told = f.Between(0, 60); var r = f.Range(0, 60); worst = Math.Max(worst, Math.Abs(told / truth - 1)); widest = Math.Max(widest, r.High / r.Low); if (truth < r.Low || truth > r.High) outside++;
            for (int i = 0; i < 5; i++) { double from = i == 0 ? 0 : cuts[i - 1], to = i == 4 ? 60 : cuts[i]; shotOff = Math.Max(shotOff, Math.Abs(f.Between(from, to) / Sum(from, to) - 1)); }
        }
        Check(worst < .12 && outside == 0 && widest < 1.6, $"twelve trials tell how long it takes (at most {worst:0.00} off, {outside} times outside of the range, up to {widest:0.00} wide)"); Check(shotOff < .2, $"and which of the shots are the slow ones ({shotOff:0.00})");
        double hurt = 0; foreach (double bad in spots) { var good = Fresh(); var ill = Fresh(); foreach (double t in spots) { good.Seen(t, t + .1, Real(t)); ill.Seen(t, t + .1, Real(t) * (t == bad ? 10 : 1)); } hurt = Math.Max(hurt, Math.Abs(ill.Between(0, 60) / good.Between(0, 60) - 1)); } Check(hurt < .1, $"a hiccup in one trial does not spoil it ({hurt:0.000})");
        // While it renders.
        var slow = Fresh(); for (int i = 0; i < 10; i++) slow.Seen(i * .5, i * .5 + .5, 2 * slow.Prior(i * .5 + .25)); Near(slow.Between(5, 60) / none.Between(5, 60), 2, .06, "a PC half as fast is noticed after five seconds, for all of the rest"); double shaken = 0; foreach (int bad in new[] { 0, 3, 9 }) { var even = Fresh(); var ill = Fresh(); for (int i = 0; i < 10; i++) { double x = Real(i * .5 + .25); even.Seen(i * .5, i * .5 + .5, x); ill.Seen(i * .5, i * .5 + .5, i == bad ? 10 * x : x); } shaken = Math.Max(shaken, Math.Abs(ill.Between(5, 60) / even.Between(5, 60) - 1)); } Check(shaken < .1, $"one hiccup changes nothing, also when it is the first or the last ({shaken:0.000})");
        var ahead = new Forecast(new float[0], .5, new[] { 20.0, 40 }, Costs.Usual, job); double plain = ahead.Prior(0); ahead.Seen(50, 50.1, plain); for (int i = 0; i < 20; i++) ahead.Seen(i * .5, i * .5 + .5, 2 * plain); Check(ahead.At(30) > 1.5 * plain, $"the pace of now counts for a shot nobody has tried ({ahead.At(30) / plain:0.00})"); Check(ahead.At(50) < 1.15 * plain, $"but not where a trial says otherwise ({ahead.At(50) / plain:0.00})");
        var twice = Fresh(); twice.Seen(10, 10.5, 1.2 * twice.Prior(10)); twice.Seen(10, 10.5, 1.6 * twice.Prior(10)); Near(twice.At(10.25) / twice.Prior(10.25), 1.6, .05, "the newest measurement of a place replaces the older one");
        double joined = none.Between(0, 7.3) + none.Between(7.3, 33.33) + none.Between(33.33, 60); Near(joined / guess, 1, 1e-9, "the parts add up to the whole");
        // Twenty minutes, half a second at a time, with a hiccup now and then.
        var film = new Forecast(new float[2400], .5, new[] { 300.0, 700 }, Costs.Usual, job); double every = film.Prior(0); for (int i = 0; i < 2000; i++) film.Seen(i * .5, i * .5 + .5, every * (i % 50 == 20 ? 15 : 1.5)); Near(film.Between(0, 1200) / (1200 * 60 * every), 1.5, .05, "a long film stays right when old measurements are put together"); var end = film.Range(1000, 1200); Check(end.High / end.Low < 1.5, $"and by then it is quite sure ({end.High / end.Low:0.00})");
        // What the processor and what the graphics card has to do.
        double Each(int frames, double screen, float smoke) => new Forecast(new[] { smoke }, 1, null, Costs.Usual, new Job { Fps = 30, Passes = 32, Frames = frames, ScreenMP = screen, FilmMP = 8 }).Between(0, 1) / 30; Near(Each(32, 2, 0), 32 * .020 + 32 * .0045 + .016, 1e-9, "the processor sets the pace on a small screen"); Near(Each(4, 20, 0), 32 * .0022 * 20 + .016, 1e-9, "the graphics card on a large one"); Near(Each(32, 2, 100) - Each(32, 2, 0), 32 * 100 * .0003, 1e-9, "smoke costs the processor"); Near(Each(4, 20, 100), Each(4, 20, 0), 1e-9, "and nothing while that waits anyway");
        { var held = new Forecast(new[] { 100f }, 1, null, Costs.Usual, new Job { Fps = 30, Passes = 32, Frames = 32, ScreenMP = 2 }); double before = held.Between(0, 1); held.Share = .25f; Near(before - held.Between(0, 1), 30 * .75 * 32 * 100 * .0003, 1e-6, "smoke that is kept costs less, also when that is said later"); }
        // Places for the trials.
        bool Clear(double[] of, double[] at, double from, double to) => of.All(t => t >= from && t <= to && new[] { from, to }.Concat(at.Where(c => c > from && c < to)).All(c => Math.Abs(c - t) >= .3 - 1e-9)) && of.Zip(of.Skip(1), (x, y) => y - x).All(d => d > .01);
        var one = Forecast.Places(load, .5, null, 0, 60, 6); Check(one.Length == 6 && Clear(one, new double[0], 0, 60) && one[0] < 12 && one[5] > 48, "one long shot is tried all over"); var brief = Forecast.Places(new float[0], .5, null, 0, 1, 12); Check(brief.Length == 1 && Math.Abs(brief[0] - .5) < .11, "a film of a second once"); Check(Forecast.Places(new float[10], .5, null, 0, 5, 12).Length is > 1 and < 6, "one of a few seconds a few times"); Check(Clear(spots, cuts, 0, 60) && Enumerable.Range(0, 5).All(i => spots.Any(t => cuts.Count(c => c <= t) == i)), "every shot gets a trial, away from the cuts");
        var many = new List<double>(); double cut = 0; for (int i = 0; i < 199; i++) many.Add(cut += i % 20 == 7 ? 3 : 1); var few = Forecast.Places(new float[0], .5, many.ToArray(), 0, cut + 1, 12); Check(few.Length == 12 && Clear(few, many.ToArray(), 0, cut + 1) && few.Count(t => { int i = many.FindIndex(c => c > t); return i >= 0 && i % 20 == 7; }) == 10, "of two hundred shots the longest ones");
        var part = Forecast.Places(load, .5, cuts, 20, 33, 12); Check(part.Length >= 3 && Clear(part, cuts, 20, 33) && part.Any(t => t < 22) && part.Any(t => t > 30), "only inside of the part that is wanted"); var burst = Enumerable.Range(0, 120).Select(i => i >= 100 && i < 112 ? 70f : 10f).ToArray(); var both = Forecast.Places(burst, .5, null, 0, 60, 4); Check(both.Any(t => burst[(int)(t * 2)] > 50) && both.Any(t => burst[(int)(t * 2)] < 50), "in the smoke and outside of it"); Check(Forecast.Places(load, .5, cuts, 0, 60, 0).Length == 0 && Forecast.Places(load, .5, cuts, 30, 30, 5).Length == 0 && Forecast.Places(null, 0, new[] { double.NaN, .4 }, 0, .8, 5).Length == 2, "and nowhere when there is nothing to try");
        // What is learned about the PC.
        var first = Forecast.Learn(Costs.Usual, new Costs { Frame = .05, Smoke = double.NaN, Draw = 0, Card = -1, Picture = 1e9 }, .3); Check(first.Learned && first.Frame == .05 && first.Smoke == Costs.Usual.Smoke && first.Draw == Costs.Usual.Draw && first.Card == Costs.Usual.Card && first.Picture == Costs.Usual.Picture, "the first real number replaces the usual one, nonsense does not"); var second = Forecast.Learn(first, new Costs { Frame = .2, Draw = .009 }, .5); Near(second.Frame, .1, 1e-9, "later ones are mixed"); Near(second.Draw, .009, 1e-9, "each cost has a first time of its own"); Check(Forecast.Learn(second, new Costs { Frame = .4 }, 0).Frame == second.Frame && Forecast.Learn(second, new Costs { Frame = .4 }, double.NaN).Frame == second.Frame && !Forecast.Learn(Costs.Usual, default, 1).Learned && Forecast.Learn(default, default, 1).Frame == Costs.Usual.Frame, "nothing rendered, nothing learned");
        // Questions that make no sense.
        slow.Seen(double.NaN, 3, 1); slow.Seen(3, 2, 1); slow.Seen(70, 80, 1); slow.Seen(2, 3, 0); slow.Seen(2, 3, double.PositiveInfinity); Near(slow.Between(5, 60) / none.Between(5, 60), 2, .06, "nonsense is not a measurement"); Check(slow.At(-5) == slow.At(0) && slow.At(900) == slow.At(60) && slow.At(double.NaN) > 0 && slow.Between(60, 90) == 0 && slow.Between(-9, 0) == 0 && slow.Between(9, 3) == 0 && slow.Range(9, 3) == (0, 0), "outside of the film there are no pictures"); Near(none.Between(-10, 100) / guess, 1, 1e-9, "only those of the film count");
        var blank = new Forecast(new float[0], .5, null, default, job); Near(blank.Between(0, 90), 90 * 60 * blank.Prior(0), 1e-6, "a film nobody knows the smoke of"); blank.Seen(3, 3.5, 1.5 * blank.Prior(3)); Check(blank.At(80) > 1.4 * blank.Prior(80) && new Forecast(null, 0, null, default, default).Between(0, 1) > 0, "is learned about all the same");
    }

    static void NewIn16()
    {
        // ---- the angle of a shot, and a path with stops, survive the file ----
        var e = new Edit { Name = "x", Print = "p", Mood = new Mood { Hour = 17.6f, Height = 900f } }; var s = new EditShot { From = 10, To = 20, Unit = 0, Live = true, Camera = CameraKind.Free, Angle = new Angle { Every = 0, Since = 12.25f, Side = 3, Ride = true, Chase = 2 } };
        View V(float x, float y, float z, float yaw, float roll, float lens) => new View { At = new Vec3(x, y, z), Turn = Euler(0, yaw, roll), Lens = lens }; s.View = V(0, 100, 0, 0, 0, 50); s.Goal = V(400, 100, 400, 90, 0, 50); s.Follow = Follow.Off; s.Stops = new[] { new EditShot.Stop { U = .3f, T = 13, View = V(100, 200, 50, 20, 30, 20) }, new EditShot.Stop { U = .7f, T = 17, View = V(300, 60, 250, 70, -10, 80) } }; e.Shots.Add(s);
        var back = Edit.Read(e.Write()); var b = back.Shots[0]; Check(back.Mood.Hour == 17.6f && back.Mood.Clouds == null && back.Mood.Height == 900f, "the sky of a film is kept in its file"); Check(b.Live && b.Angle.Stays && b.Angle.Side == 3 && b.Angle.Ride && b.Angle.Chase == 2 && Math.Abs(b.Angle.Since - 12.25f) < 1e-3, "the angle of a shot too");
        Check(b.Stops.Length == 2 && b.Stops[1].U == .7f && b.Stops[1].T == 17 && Vec3.Distance(b.Stops[0].View.At, s.Stops[0].View.At) < .01f, "and the places on a path"); Check(!new Edit().Write().Any(l => l.StartsWith("sky")), "a film without a sky of its own has no line for it");
        // ---- the path goes through all places, without a jolt ----
        Track None(int i) => null; foreach (var (u, v) in new[] { (0f, s.View.Value), (.3f, s.Stops[0].View), (.7f, s.Stops[1].View), (1f, s.Goal.Value) }) { var at = b.Seen(u * b.Length, None); Check(Vec3.Distance(at.At, v.At) < .1f && Quat.AngleDegrees(at.Turn, v.Turn) < .3f && Math.Abs(at.Lens - v.Lens) < .1f, $"the path passes its place at {u}"); }
        float jolt = 0; Vec3 p0 = default, v0 = default; for (int i = 0; i <= 600; i++) { var p = b.Seen(i / 60f, None).At; var v = (p - p0) * 60f; if (i > 1) jolt = Math.Max(jolt, Vec3.Distance(v, v0)); p0 = p; v0 = v; } Check(jolt < 4f, $"without a jolt ({jolt:0.0} m/s from one picture to the next)");
        s.Goal = null; Check(s.Stops.Length == 0, "without an end there is no path");
        // Flying along with a jet, the camera keeps its places beside it and never goes through it.
        var jet = new Track { Kind = UnitKind.Aircraft, Size = 15, Index = 0 }; for (int i = 0; i <= 300; i++) jet.Samples.Add(new Sample { T = i * .1f, Pos = new Vec3(0, 1000, i * 25f), Rot = Quat.Identity });
        var way = new EditShot { From = 0, To = 20, Camera = CameraKind.Free, Follow = Follow.Along, Tracked = 0, TrackFrom = 0, TrackTo = 20 }; way.View = V(-30, 1000, 0, 90, 0, 50); way.Goal = V(-30, 1000, 5000, 90, 0, 50); way.Stops = new[] { new EditShot.Stop { U = .5f, T = 10, View = V(30, 1010, 2500, -90, 0, 50) } }; float nearest = 1e9f, off = 0; for (float f = 0; f <= 20; f += .05f) { var c = way.Seen(f, i => jet); var j = jet.At(way.Time(f)).Pos; nearest = Math.Min(nearest, Vec3.Distance(c.At, j)); var z = new Quat(-c.Turn.X, -c.Turn.Y, -c.Turn.Z, c.Turn.W).Rotate((j - c.At).Normalized); off = Math.Max(off, 1f - z.Z); } Check(nearest > 25f && off < .06f, $"a path around a jet stays clear of it ({nearest:0} m) and keeps it in the picture");
        // ---- two in one picture ----
        var other = new Track { Kind = UnitKind.Aircraft, Size = 15, Index = 1 }; for (int i = 0; i <= 300; i++) { double q = i * .05; other.Samples.Add(new Sample { T = i * .1f, Pos = new Vec3(900 * (float)Math.Sin(q), 1000 + 300 * (float)Math.Sin(q * 1.7), i * 25f + 900 * (float)Math.Cos(q * 1.3)), Rot = Quat.Identity }); }
        int outside = 0; float swing = 0; Quat last = Quat.Identity; for (int i = 60; i < 1700; i++) { float t = i / 60f; foreach (float yaw in new[] { 0f, 70f }) { var c = Duo.At(jet.At(t).Pos, other.At(t).Pos, x => other.At(Math.Max(0, Math.Min(30, x))).Pos - jet.At(Math.Max(0, Math.Min(30, x))).Pos, t, 15, 15, 1f, yaw, 0f, 45f, 16 / 9f); var un = new Quat(-c.Turn.X, -c.Turn.Y, -c.Turn.Z, c.Turn.W); double h = Math.Tan(c.Lens * Math.PI / 360); foreach (var k in new[] { jet, other }) { var v = un.Rotate(k.At(t).Pos - c.At); if (v.Z <= 0 || Math.Abs(v.X / v.Z) > h * 16 / 9 || Math.Abs(v.Y / v.Z) > h) outside++; } if (yaw == 0f) { if (i > 60) swing = Math.Max(swing, Quat.AngleDegrees(last, c.Turn)); last = c.Turn; } } } Check(outside == 0 && swing < 4f, $"both aircraft stay in the picture ({outside} times not), at most {swing:0.0} degrees from one picture to the next");
        // ---- sky ----
        var rec = new Recording(); rec.Skies.Add(new Sky { T = 0, Hour = 10, Clouds = .4f, CloudHeight = 2000 }); rec.Mood = new Mood { Hour = 18f }; Check(rec.SkyAt(5).Hour == 18f && rec.SkyAt(5).Clouds == .4f && rec.RecordedSky(5).Hour == 10f, "an own time of day leaves the clouds as recorded"); rec.Mood = default; Check(rec.SkyAt(5).Hour == 10f, "and goes back to what was recorded");
        // ---- bookmarks ----
        string file = Path.Combine(Path.GetTempPath(), "bm " + Guid.NewGuid().ToString("N") + ".debrief"), moved = file.Replace(".debrief", " 2.debrief"); Bookmarks.Add(file, 12.5f); Bookmarks.Add(file, 3f); Bookmarks.Add(file, 3.2f); var m = Bookmarks.Load(file); Check(m.Count == 2 && m[0] == 3f && m[1] == 12.5f, "bookmarks are sorted and not doubled"); Bookmarks.Follow(file, moved); Check(Bookmarks.Load(file).Count == 0 && Bookmarks.Load(moved).Count == 2, "they follow a renamed recording"); Bookmarks.Save(moved, new float[0]); Check(!File.Exists(Bookmarks.Of(moved)), "and leave nothing behind");
        // ---- how long a video takes ----
        { var wings = Outline.Usual(16f); var swirl = new Mist(); float under = 0f, above = 0f, behind = 0f; for (int go = 0; go < 6; go++) { swirl.Make(wings, new Damp { Rope = 1f }, 40f + go * 3.1f, go); for (float z = -7.5f; z < 4f; z += .25f) for (float x = -5f; x <= 5f; x += .25f) { for (float y = -1.5f; y <= 0f; y += .15f) under = Math.Max(under, swirl.Thick(x, y, z, true)); for (float y = .2f; y < 2f; y += .15f) above = Math.Max(above, swirl.Thick(x, y, z, true)); } for (float x = -5f; x <= 5f; x += .25f) for (float y = -1.5f; y < 0f; y += .15f) behind = Math.Max(behind, swirl.Thick(x, y, -8f, true, true)); }
          Check(under == 0f && above > .5f, $"the swirls from the wing roots stay above the wing ({under:0.00} below, {above:0.00} above)"); Check(swirl.Thick(1f, .5f, 0f, true, true) == 0f, "and cannot be seen through the belly"); }
        Check(Hearing.Engine(1000) == 1f && Hearing.Engine(5500) < .15f && Hearing.Engine(3000) is > .45f and < .55f && Hearing.Engine(float.NaN) == 1f, "a jet far away does not drown out the one in the picture"); Check(Hearing.Blast(2500) == 1f && Hearing.Blast(6000) is > .35f and < .5f, "a far blast is quieter, not gone");
        Foretelling();
        // ---- the vapor drifts with the air ----
        float level = Slipstream.Drift(200, 1, 3000, 16), hard = Slipstream.Drift(200, 7, 3000, 16), fast = Slipstream.Drift(300, 1, 3000, 16), big = Slipstream.Drift(200, 1, 3000, 30); Check(hard > level * 1.15f && fast > level * 1.3f && big < level, $"faster in a turn and at speed, slower over a big wing ({level:0} {hard:0} {fast:0} {big:0})");
        // ---- a jet of somebody else's computer: missiles and flares leave from where they hang ----
        var net = new Recording(); var plane = new Track { Kind = UnitKind.Aircraft, Size = 16, Index = 0, ModelKey = "J" }; for (int i = 0; i <= 600; i++) plane.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 2000, i * 12.5f), Rot = Quat.Identity }); net.Tracks.Add(plane); var rnd = new Random(5); for (int i = 0; i < 24; i++) { float t = 2 + i; net.Flares.Add(new Flare { T = t, Unit = 0, From = plane.At(t).Pos + new Vec3(0, -1, -5 + 9f * (float)rnd.NextDouble()), Velocity = new Vec3(0, -20, 200) }); }
        Relayed.Attach(net, new[] { true }); var ahead = net.Flares.Select(f => f.From.Z - plane.At(f.T).Pos.Z).ToArray(); Check(ahead.Max() - ahead.Min() < .5f && ahead.Average() < 0f, $"flares leave from one place ({ahead.Min():0.0} to {ahead.Max():0.0} m)");
    }

    static int Main()
    { if (Environment.GetEnvironmentVariable("NEW") == "1") { NewIn17(); NewIn16(); Console.WriteLine(passed + " ok, " + failed + " wrong"); return failed; } NewIn17(); NewIn16(); DarkroomTests(); NewIn13(); AirIn13();
        // Attitude signs match Tacview's (nose up +, right roll +, clockwise heading).
        Euler(20, 270, 0).ToAttitude(out var p, out var r, out var h); Near(p, 20, .01, "pitch"); Near(r, 0, .01, "roll"); Near(h, 270, .01, "heading");
        Euler(10, 45, 60).ToAttitude(out p, out r, out h); Near(p, 10, .01, "pitch 2"); Near(r, 60, .01, "roll right"); Near(h, 45, .01, "heading 2");
        Check(Euler(20, 0, 0).Rotate(new Vec3(0, 0, 1)).Y > 0.3f, "nose up points up");

        // Rotation packing.
        var rnd = new Random(4); double worst = 0;
        for (int i = 0; i < 20000; i++)
        {
            var q = new Quat((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f).Normalized;
            ReplayFile.PackRotation(q, out var which, out var x, out var y, out var z);
            var u = ReplayFile.UnpackRotation(which, x, y, z);
            var d = Vec3.Distance(q.Rotate(new Vec3(0, 0, 1)), u.Rotate(new Vec3(0, 0, 1))); worst = Math.Max(worst, d);
        }
        Check(worst < 0.0005, "rotation survives packing, worst " + worst);

        var rec = ReplayFile.Load(Fight(out _));
        Check(rec.Complete, "complete"); Check(rec.Map == "Heartland" && rec.LocalPlayer == "Pilot", "header");
        Check(rec.Tracks.Count == 5, "tracks"); Near(rec.Duration, 60, .01, "duration");
        var A = rec.Tracks[0]; var B = rec.Tracks[1]; var truck = rec.Tracks[2]; var M1 = rec.Tracks[3]; var M2 = rec.Tracks[4];
        Near(A.At(12.345f).Pos.X, 200 * 12.345, .2, "interpolated position"); Near(A.At(12.345f).Vel.X, 200, 1, "speed");
        Check(A.At(2).Flags.HasFlag(SampleFlags.GearDown) && !A.At(10).Flags.HasFlag(SampleFlags.GearDown), "gear");
        Check(A.GearDown(2, out var ago) && float.IsPositiveInfinity(ago), "gear down from the start"); Check(!A.GearDown(8, out ago), "gear up later"); Near(ago, 3, .06, "time since gear moved");
        Near(A.LoadFactor(20), 1, .05, "level flight is 1 G");
        // Random order lookups agree with a plain search (the lookup remembers its last answer).
        bool same = true;
        for (int i = 0; i < 5000; i++) { float t = (float)rnd.NextDouble() * 62 - 1; int want = A.Samples.FindLastIndex(s => s.T <= t); same &= A.IndexAt(t) == Math.Max(0, want); }
        Check(same, "sample lookup when jumping around");
        // Standing still, then moving: no early creep.
        Check(truck.Samples.Count < 220, "parked units cost almost nothing, samples " + truck.Samples.Count);
        Near(truck.At(49).Pos.X, 1, .01, "truck still parked at 49 s"); Near(truck.At(55).Pos.X, 51, .2, "truck driving at 55 s");
        Near(B.DestroyedAt, 30, .06, "destroyed time"); Check(B.ExistsAt(31) && !B.AliveAt(31) && !B.ExistsAt(33), "wreck stays then goes");
        Check(M1.Owner == 0 && M1.Target == 1 && M2.Owner == 0 && M2.Target == 1, "links kept after losing lock");

        // Damage.
        var W = B.Pieces.Single(); Check(W.Name == "wing_L#0" && W.StateAt(10).Health == 100 && !W.StateAt(10).Loose, "wing whole at first");
        Check(W.StateAt(30.1f).Health == 40 && !W.FliesAt(30.1f) && W.FliesAt(31) && W.StateAt(31).Burst && !W.StateAt(31).Gone && W.StateAt(32.01f).Gone, "wing is hit, breaks off, goes");
        Near(W.Path.At(31.2f).Pos.X, 12630, .5, "loose wing flies its own way"); Check(rec.Fires.Count == 1 && rec.Fires[0].Unit == 1 && rec.Fires[0].Effect == "fire_small" && rec.Fires[0].Offset.X == 1, "fire kept"); Near(rec.Fires[0].T, 30.2, .01, "fire time");

        // Turning flight: smooth curve and a sensible G.
        var turn = new Track { Kind = UnitKind.Aircraft };
        double R = 1000, V = 200;
        for (int i = 0; i <= 400; i++) { double t = i * .05, th = V * t / R; turn.Samples.Add(new Sample { T = (float)t, Pos = new Vec3((float)(R * Math.Sin(th)), 1000, (float)(R * Math.Cos(th))), Rot = Euler(0, 90 + th * 180 / Math.PI, Math.Atan(V * V / R / 9.81) * 180 / Math.PI) }); }
        Near(turn.LoadFactor(10), Math.Sqrt(1 + Math.Pow(V * V / R / 9.81, 2)), .05, "turning G");
        double off = 0; for (float t = 5; t < 15; t += .007f) off = Math.Max(off, Math.Abs(new Vec3(turn.At(t).Pos.X, 0, turn.At(t).Pos.Z).Length - R)); Check(off < .02, "curve stays on the circle, off by " + off);

        // Shot analysis.
        var an = Analysis.Of(rec); Check(an.Shots.Count == 2, "two shots");
        var s1 = an.Shots.First(s => s.Weapon == M1); var s2 = an.Shots.First(s => s.Weapon == M2);
        Check(s1.Result == ShotResult.Kill, "first shot is the kill"); Check(s2.Result == ShotResult.Miss, "second shot missed: " + s2.Result);
        Near(s1.RangeAtLaunch, Vec3.Distance(new Vec3(2000, 2995, 0), new Vec3(9500, 3000, 500)), 2, "launch range"); Check(s1.ClosestApproach < 30, "closest approach " + s1.ClosestApproach);
        Near(s1.ShooterSpeed, 200, 1, "shooter speed");
        Check(an.Events.Count(e => e.Kind == EventKind.Kill) == 1 && an.Events.Single(e => e.Kind == EventKind.Kill).Other == A, "one kill, credited to A");

        // What an aircraft is aiming at: its own choice first, then where its missile is heading.
        Check(A.AimAt(4) == -1 && A.AimAt(6) == rec.Tracks.IndexOf(B) && A.AimAt(9) == -1, "chosen target is kept");
        Check(an.TargetOf(rec, A, 6) == B, "look at the chosen target"); Check(an.TargetOf(rec, A, 4) == null, "nobody before that"); Check(an.TargetOf(rec, A, 9) == B && an.TargetOf(rec, A, 13) == null, "it stays for a moment, and nobody else is made up"); Check(an.TargetOf(rec, s1.Weapon, 15) == B, "a missile's target is what it flies at");

        // Riding along: from when there is room behind the missile until just after it ended, one at a time.
        Check(s1.Clear > s1.Launch && Vec3.Distance(s1.Weapon.At(s1.Clear).Pos, A.At(s1.Clear).Pos) > A.Size * .75f + 19, "room for the camera after a launch");
        var rides = an.RidesOf(A); Check(rides.Count == 1 && rides[0].Subject == s1.Weapon && rides[0].End > s1.End && an.RidesOf(B).Count == 0, "one ride at a time, and only the shooter's own");
        Check(Director.Plan(rec, an).Where(c => c.Subject == s1.Weapon).All(c => c.Start >= s1.Clear), "the director waits for room too");

        // The impact camera: beside the target, clear of the blast, steady, and still there for the wreck.
        var hit = Strike.Of(s1, 10f); Check(hit != null && Strike.Of(s2, 10f) == null, "only a shot that arrives gets the impact camera");
        hit.Choose(new Vec3(5, 0, 0), null); Near(hit.Side.Length, 1, .001, "camera direction"); Check(hit.From < hit.Impact && hit.To > hit.Impact + 2, "seen before and after");
        Check(hit.Opened(hit.Impact) == 0 && hit.Opened(hit.To) == 1 && Enumerable.Range(0, 60).All(i => hit.Opened(hit.Impact + (i + 1) * .1f) >= hit.Opened(hit.Impact + i * .1f)) && hit.Distance(hit.To) > hit.Distance(hit.Impact) * 2, "it draws back until the end of the shot");
        double nearest = 1e9, swing = 0; Vec3 looked = default; for (float t = hit.From; t < hit.To; t += 1 / 60f)
        {
            var from = hit.Place(t, hit.Side, 1); nearest = Math.Min(nearest, Vec3.Distance(from, hit.Middle(t))); if (t < hit.Impact) nearest = Math.Min(nearest, Vec3.Distance(from, M1.At(t).Pos));
            var way = (hit.Aim(t) - from).Normalized; if (t > hit.From) swing = Math.Max(swing, Math.Acos(Math.Min(1, Vec3.Dot(way, looked))) * 180 / Math.PI * 60); looked = way;
        }
        Check(nearest > 35 && swing < 120, $"impact camera keeps its distance ({nearest:0} m) and is calm ({swing:0} degrees a second)");
        var left = hit.Side; hit.Choose(new Vec3(5, 0, 0), (a, b) => Vec3.Dot(b - a, left) < 0); Check(Vec3.Dot(hit.Side, left) < 0, "it moves to where the view is free");
        var noCrew = new DirectorOptions { Impact = true }; noCrew.Angles.Remove(CameraKind.TV); var film = Director.Plan(rec, an, noCrew); var ending = film.Where(c => c.Camera == CameraKind.Impact).ToList(); Check(ending.Count == 1 && ending[0].Shot == s1 && ending[0].Subject == B, "the director ends a missile shot with it");
        for (int i = 1; i < film.Count; i++) Check(Math.Abs(film[i].Start - film[i - 1].End) < .01, "still no gap at cut " + i);
        Check(an.RidesOf(A, s => Strike.Of(s, 10f))[0].End >= hit.To - .01, "a ride waits for the wreck");

        // With the crew on the ground allowed, the hit is theirs, and what is chased is seen from close behind.
        { var most = Director.Plan(rec, an); Check(most.Any(c => c.Shot == s1 && c.Start < s1.End && c.End > s1.End) && most.All(c => c.Camera != CameraKind.Chase || c.Framing.Turn == 0 && c.Framing.Rise == 0 && c.Look == null), "the director shows the hit, and chases level and straight ahead"); }

        // An aircraft that creeps on its brakes moves smoothly, also in recordings that hold it as steps with pauses.
        {
            var slow = new MemoryStream(); using (var w = new ReplayWriter(slow, "m", "n", "", "t", DateTime.UtcNow)) { int a = w.AddTrack(1, UnitKind.Aircraft, 15, "a", "a", "a", "a", "x", ""); for (int i = 0; i <= 200; i++) { w.SetClock(i * .05f); w.AddSample(a, new Vec3(i * .002f, 0, 0), Euler(-i * .01f, 0, 0), 0); } }
            var k = ReplayFile.Load(new MemoryStream(slow.ToArray())).Tracks[0]; float step = 0, last = k.At(1).Pos.X; for (float t = 1.05f; t < 9; t += .05f) { float x = k.At(t).Pos.X; step = Math.Max(step, Math.Abs(x - last - .002f)); last = x; }
            Check(step < .004f && k.Samples.Count > 40, $"an aircraft on its brakes creeps smoothly ({step * 1000:0.0} mm off, {k.Samples.Count} samples)");
        }

        // A wreck that comes down hits the ground once, slides, and is quiet afterwards. A burnt vehicle looks burnt at once.
        {
            var fell = new Track { Kind = UnitKind.Aircraft, DestroyedAt = 1 }; for (int i = 0; i <= 200; i++) { float t = i * .05f, y = Math.Max(0, 100 - 40 * t); fell.Samples.Add(new Sample { T = t, Pos = new Vec3(t < 2.5f ? 80 * t : 200 + 60 * (1 - (float)Math.Exp(-(t - 2.5f))), y, 0), Rot = Quat.Identity }); }
            var one = new Recording { Duration = 10 }; one.Tracks.Add(fell); var hits = Crash.All(one);
            Check(hits.Count == 1 && Math.Abs(hits[0].T - 2.5f) < .3f, $"one crash is heard ({string.Join(" ", hits.Select(h => h.T.ToString("0.00")))})"); Check(Crash.Slides(fell, 2f) == 0 && Crash.Slides(fell, 3.2f) > .5f && Crash.Slides(fell, 9f) == 0, "it scrapes while it slides");
            var hauler = new Track { Kind = UnitKind.Vehicle, DestroyedAt = 5, RemovedAt = 40 }; Check(hauler.WreckAt() < 5.2f, "a vehicle looks burnt at once");
        }

        // The television crew: on the ground, everything in the picture, and with the missile only when the place of the hit can be seen.
        {
            Telecast Crew(Func<Vec3, Vec3, float, bool> sees) => new Telecast(rec, an, s => Strike.Of(s, 10f), new Telecast.Land { Height = (x, z) => 100f, Sees = sees ?? ((a, b, n) => true) });
            var tv = Crew(null); var plan = tv.Plan(A); Check(plan.Count > 0 && plan.Any(p => p.Shot == s1 && p.Hit), "the crew plans for the shot that hits");
            for (int i = 1; i < plan.Count; i++) Check(Math.Abs(plan[i].From - plan[i - 1].To) < .01, "the crew never stops filming, " + i);
            int lost = 0, frames = 0; float fastest = 0, quickest = 0, before = 0; bool low = true, follows = false, both = false; float biggest = 0; Telecast.Stand was = null; Vec3 way = default;
            for (float t = Math.Max(0, A.Start); t < rec.Duration; t += 1 / 30f)
            {
                var stand = tv.At(A, t); var v = tv.Show(stand, t); low &= Math.Abs(v.Place.Y - 101.8f) < .01; float aside = (float)(Math.Acos(Math.Min(1, Vec3.Dot((v.At - v.Place).Normalized, v.Way))) * 180 / Math.PI);
                frames++; if (aside > v.Lens * .5f && !(t > stand.Back && t < stand.Back + 4)) lost++; if (stand.Hit && t > s1.Launch + 2 && t < s1.End - .1f) follows |= v.Main == s1.Weapon; if (stand.Hit && t > s1.End + .5f) both |= v.Main == s1.Target;
                if (stand == was) biggest = Math.Max(biggest, (float)(Math.Acos(Math.Min(1, Vec3.Dot(way, v.Way))) * 180 / Math.PI) / v.Lens); if (stand == was) { fastest = Math.Max(fastest, (float)(Math.Acos(Math.Min(1, Vec3.Dot(way, v.Way))) * 180 / Math.PI * 30)); quickest = Math.Max(quickest, (float)Math.Abs(Math.Log(v.Lens / before)) * 30); } was = stand; way = v.Way; before = v.Lens;
            }
            Check(low, "the crew stands on the ground"); Check(lost < frames * .03f, $"what it films stays in the picture ({lost} of {frames} frames without)"); Check(fastest < 90 && quickest < 1.8f, $"it turns and zooms like a person ({fastest:0} degrees a second, zoom {quickest:0.0})"); Check(tv.Plan(A, false).All(p => p.Shot == null), "without riding along it stays with the aircraft"); Check(follows && both, "it goes with the missile and stays with the target"); Check(biggest < .4f, $"no jerks ({biggest:0.00} of the picture)");
            var again = Crew(null); Check(Vec3.Distance(again.At(A, s1.Launch + 1).Place, tv.At(A, s1.Launch + 1).Place) < .001, "always from the same place");
            // Something hides the target from everywhere.
            var spot = hit.Middle(hit.Impact); var blind = Crew((a, b, n) => Vec3.Distance(b, spot) > 30); bool gone = true;
            for (float t = s1.Launch + 6; t < s1.End + 3; t += .1f) { var v = blind.Show(blind.At(A, t), t); gone &= v.Main == A && !blind.At(A, t).Hit; }
            Check(gone, "without a view of the hit it goes back to the aircraft"); Check(!Crew((a, b, n) => false).At(A, 1).Works, "and it says so when nothing can be seen at all");
            var solely = new DirectorOptions(); solely.Angles.Clear(); solely.Angles.Add(CameraKind.TV); Check(Director.Plan(rec, an, solely).Any(c => c.Camera == CameraKind.TV), "the director can use the crew");
        }

        // Wheels: they turn with the way over the ground, backwards too, and not in the air.
        {
            Track Drive(UnitKind kind, double speed, double climb, SampleFlags flags) { var k = new Track { Kind = kind }; for (int i = 0; i <= 100; i++) k.Samples.Add(new Sample { T = i * .1f, Pos = new Vec3(0, (float)(5 + climb * i * .1), (float)(speed * i * .1)), Rot = Quat.Identity, Flags = flags }); return k; }
            Near(new Rolling(Drive(UnitKind.Vehicle, 12, 0, 0)).MetresAt(5.05f), 60.6, .05, "a truck rolls as far as it drives"); Near(new Rolling(Drive(UnitKind.Vehicle, -3, 0, 0)).MetresAt(10), -30, .05, "and backwards");
            Near(new Rolling(Drive(UnitKind.Aircraft, 60, 0, SampleFlags.GearDown)).MetresAt(10), 600, .5, "an aircraft on the runway"); Near(new Rolling(Drive(UnitKind.Aircraft, 60, 5, SampleFlags.GearDown)).MetresAt(10), 0, .01, "wheels do not turn in the air"); Near(new Rolling(Drive(UnitKind.Aircraft, 60, 0, 0)).MetresAt(10), 0, .01, "nor with the gear up");
        }
        // New in 0.8.3: steady ways, warnings, noises, formations, crashes and missiles that have burnt out.
        {
            Track Fly(Func<float, Vec3> at, UnitKind kind = UnitKind.Aircraft, string side = "Blue", int index = 0, float roll = 0f, float until = 40f, float size = 15f)
            {
                var k = new Track { Kind = kind, Side = side, Index = index, Size = size };
                for (float t = 0; t <= until; t += .1f) { double r = roll * t * Math.PI / 360; k.Samples.Add(new Sample { T = t, Pos = at(t), Rot = new Quat(0, 0, (float)Math.Sin(r), (float)Math.Cos(r)) }); }
                return k;
            }
            // A barrel roll: the camera in front stays level and never flips.
            var roller = Fly(t => new Vec3((float)Math.Sin(t) * 30, 2000 + (float)Math.Cos(t) * 30, 200 * t), roll: 180f); var calm = new Steady(roller); bool level = true; Vec3 last = default;
            for (float t = 1f; t < 38f; t += .05f) { calm.At(t, out _, out var up, out _); level &= up.Y > .6f && (t < 1.1f || (up - last).Length < .1f); last = up; }
            Check(level, "a rolling aircraft does not roll the camera in front of it");
            var rec2 = new Recording(); var lead = Fly(t => new Vec3(0, 1000, 180 * t)); var wing = Fly(t => new Vec3(60, 1010, 180 * t - 40), index: 1); var foe = Fly(t => new Vec3(-60, 1000, 180 * t), side: "Red", index: 2); var away = Fly(t => new Vec3(100, 1000, 8000 - 180 * t), index: 3); var leaves = Fly(t => new Vec3(80 + 20 * t, 1000, 180 * t), index: 4);
            rec2.Tracks.AddRange(new[] { lead, wing, foe, away, leaves });
            var group = Formation.Of(rec2, lead, 5, 14); Check(group != null && group.Members.Count == 2 && group.Members[1] == wing, "a formation: same side, same way, close together"); Check(Formation.Of(rec2, away, 5, 14) == null, "nobody else goes that way");
            Near(group.Centre(10).X, 30, .5, "the middle between the two"); Check(group.Radius(10) > 40 && group.Radius(10) < 50, "and room for both");
            // An aircraft that falls onto a hill, and a piece that rolls on.
            var falls = Fly(t => t < 10 ? new Vec3(0, 500 - 50 * t, 100 * t) : new Vec3(0, 0, 1000 + 8 * (t - 10)), until: 30f); falls.DestroyedAt = 9f; var rec3 = new Recording(); rec3.Tracks.Add(falls);
            var down = Downfall.All(Crash.All(rec3)); Check(down.ContainsKey(falls), "a crash is found"); var end = down[falls]; Near(end.T, 10, .4, "at the right moment");
            Near((end.Aim(5) - falls.At(5).Pos).Length, 0, .01, "before it the aircraft is in the middle"); Check(Vec3.Distance(end.Aim(11.6f), end.At) < 40, "at the crash its place"); Check(Vec3.Distance(end.Aim(28), falls.At(28).Pos) < 25, "and in the end the wreck, not an empty field"); Check(end.Room(5) == 0 && end.Room(11.6f) > 60 && end.Room(28) < 50, "with room for all of it, and closer later");
            Check(float.IsNaN(end.Blow), "no blow before a plain crash");
            // One that catches a mast three seconds before it comes down.
            var mast = Fly(t => t < 6 ? new Vec3(0, 200, 240 * t) : t < 10 ? new Vec3(0, 200 - 12.5f * (t - 6) * (t - 6), 1440 + 90 * (t - 6)) : new Vec3(0, 0, 1800 + 4 * (t - 10)), until: 30f); mast.DestroyedAt = 6.5f; var rec4 = new Recording(); rec4.Tracks.Add(mast);
            var struck4 = Downfall.All(Crash.All(rec4))[mast]; Near(struck4.Blow, 6, .3, "the first blow"); Near(struck4.T, 10, .4, "and the crash after it"); Check(struck4.Room(6.2f) > 40 && struck4.Room(4) == 0, "the picture opens for the first blow");
            var parked = new Recording(); parked.Tracks.Add(Fly(t => new Vec3(0, 0, 3 * t))); parked.Tracks.Add(Fly(t => new Vec3(40, 0, 3 * t), index: 1)); Check(Formation.Of(parked, parked.Tracks[0], 5, 14) == null, "two that roll beside each other are no formation");
            var both = new Recording { Duration = 40f }; for (int i = 0; i < 2; i++) { int n = i; both.Tracks.Add(Fly(t => new Vec3(180 * n, 1000, 180 * t), index: i)); } var filmed = new DirectorOptions { Dynamic = true, Star = both.Tracks[0] }; var ofBoth = Director.Plan(both, Analysis.Of(both), filmed);
            Check(ofBoth.Any(c => c.Group != null) && ofBoth.All(c => c.Camera != CameraKind.Movie), "a formation is shown together, without film moves: " + string.Join(", ", ofBoth.Select(c => $"{c.Start:0}-{c.End:0} {c.Camera} {c.Group != null}")));
            // A missile whose motor burns for four seconds.
            var shot = Fly(t => new Vec3(0, 1000, t < 4 ? 200 * t + 80 * t * t : 200 * t + 1280 + 640 * (t - 4) - 5 * (t - 4) * (t - 4)), UnitKind.Missile, index: 5, size: 3f); shot.Owner = 0; rec2.Tracks.Add(shot);
            float burnt = Analysis.Of(rec2).Shots[0].Burnt; Check(burnt > 3.4f && burnt < 5f, "the motor stops after four seconds, found " + burnt);
        }
        // The director looks at aircraft, not at missiles that nobody can see.
        Check(film.Concat(Director.Plan(rec, an)).All(c => c.Look == null || c.Look.Kind != UnitKind.Missile), "never a look at a missile");

        // The director stays with one aircraft and what it fires, unless it is told otherwise.
        foreach (var star in new[] { A, B })
        {
            var solo = Director.Plan(rec, an, new DirectorOptions { Impact = true, Star = star });
            Check(solo.All(c => c.Subject == star || c.Shot != null && (c.Shot.Shooter == star || c.Subject == star) || c.Subject.Kind == UnitKind.Missile && c.Subject.Owner == star.Index || c.Start > star.DestroyedAt + 8f), "the director stays with " + star.Label);
            Near(solo[0].Start, 0, .01, "from the start"); Near(solo.Last().End, rec.Duration, .02, "to the end"); for (int i = 1; i < solo.Count; i++) Check(Math.Abs(solo[i].Start - solo[i - 1].End) < .01, "without a gap at cut " + i);
        }
        Check(Director.Plan(rec, an, new DirectorOptions { Star = B }).All(c => c.Subject == B || c.Start > B.DestroyedAt + 8f), "and does not visit whoever shot it down");

        // The whole battle: everyone gets a turn, not only the player.
        var wide = Director.Plan(rec, an, new DirectorOptions { ShotLength = 3 });
        Check(wide.Any(c => c.Subject == A) && wide.Any(c => c.Subject == B), "the whole battle shows both sides");
        for (int i = 1; i < wide.Count; i++) Check(wide[i].Start >= wide[i - 1].End - .01, "and one thing at a time");
        Check(wide.All(c => c.Look != c.Subject), "nobody looks at themselves"); Check(Director.Plan(rec, an, new DirectorOptions { Aims = false }).All(c => c.Look == null && c.Framing.Turn == 0), "looking at targets can be switched off");

        // Time of day and weather, over midnight and without a moon.
        using (var file = new MemoryStream())
        {
            var w = new ReplayWriter(file, "m", "", "", "t", DateTime.UtcNow); w.SetClock(0);
            w.AddSky(new Sky { Hour = 23.9f, Clouds = .2f, CloudHeight = 1800, CloudX = 5, Wind = new Vec3(3, 0, 4), Moon = 27.9f }); w.SetClock(10); w.AddSky(new Sky { Hour = .1f, Clouds = .6f, CloudHeight = 1000, CloudX = 25, Wind = new Vec3(5, 0, 4), Moon = .1f }); w.Dispose();
            var sky = ReplayFile.Load(new MemoryStream(file.ToArray())); Check(sky.Skies.Count == 2, "skies are kept");
            Near(sky.SkyAt(2.5f).Hour, 23.95, .001, "before midnight"); Near(sky.SkyAt(7.5f).Hour, .05, .001, "after midnight"); Near(sky.SkyAt(5).Clouds, .4, .001, "clouds in between"); Near(sky.SkyAt(5).Wind.X, 4, .001, "wind in between");
            Near(sky.SkyAt(7.5f).Moon, .05, .001, "the moon starts over"); Near(sky.SkyAt(99).CloudHeight, 1000, .01, "the last one stays"); Near(sky.SkyAt(-1).CloudX, 5, .01, "and the first");
        }

        // Splashes: fast things only, not again at once, and not above the water.
        var wet = new Recording(); Track Fall(UnitKind kind, float speed) { var k = new Track { Kind = kind, Size = 15 }; for (int i = 0; i <= 200; i++) k.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 100 - i * .05f * speed, 0), Rot = Quat.Identity }); wet.Tracks.Clear(); wet.Tracks.Add(k); return k; }
        Fall(UnitKind.Other, 50); var drops = Splash.Find(wet, 0, p => 0); Near(drops[0].T, 2, .06, "splash when it reaches the water"); Near(drops[0].Place.Y, 0, 1e-4, "on the surface"); Near(drops[1].T - drops[0].T, 2, .06, "and not again for two seconds");
        Fall(UnitKind.Other, 15); Check(Splash.Find(wet, 0, p => 0).Count == 0, "slow things make none"); Fall(UnitKind.Other, 50); Near(Splash.Find(wet, 50, p => 50)[0].T, 1, .06, "a lake up in the hills"); Check(Splash.Find(wet, 50, p => float.NegativeInfinity).Count == 0, "no water, no splash");
        Fall(UnitKind.Aircraft, 50); Check(Splash.Find(wet, 0, p => 0).Count(d => d.T < 2.1f) == 5, "a whole aircraft hits with all its parts"); Fall(UnitKind.Missile, 50).DestroyedAt = 2; wet.Tracks[0].Samples.RemoveAll(q => q.T > 2.05f); Check(Splash.Find(wet, 0, p => 0).Count == 0, "a warhead has its own explosion");

        // Movement survives packing: big jumps, standing still, and every largest part of the rotation.
        var odd = new MemoryStream(); var chance = new Random(5); var put = new List<(float T, Vec3 P, Quat R)>();
        using (var w = new ReplayWriter(odd, "", "", "", "", DateTime.UtcNow))
        {
            w.SetClock(0); for (int i = 0; i < 200; i++) w.AddTrack((uint)i, UnitKind.Aircraft, 10, "", "", "", "", "", "");
            for (int i = 0; i < 2000; i++)
            {
                float t = i * .05f; w.SetClock(t); if (i % 100 > 60) continue;
                var at = i % 17 == 0 ? new Vec3((float)(chance.NextDouble() - .5) * 400000, 9000, -50000) : new Vec3(i * 11.7f, i % 7, -i * 3.3f); var turned = Euler(chance.Next(-90, 90), chance.Next(360), chance.Next(-180, 180));
                w.AddSample(199, at, turned, i % 2 == 0 ? SampleFlags.GearDown : 0); put.Add((t, at, turned));
            }
        }
        var strange = ReplayFile.Load(new MemoryStream(odd.ToArray())).Tracks[199]; double far = 0, skew = 0; bool gears = true;
        foreach (var x in put) { var y = strange.Samples[strange.IndexAt(x.T)]; far = Math.Max(far, Vec3.Distance(x.P, y.Pos)); skew = Math.Max(skew, Quat.AngleDegrees(x.R, y.Rot)); gears &= y.Flags == ((int)Math.Round(x.T / .05f) % 2 == 0 ? SampleFlags.GearDown : 0); }
        Check(far < .03 && skew < .1 && gears, $"packed movement is exact enough ({far:0.0000} m, {skew:0.000} degrees)");

        // Automatic director: covers the whole replay, no overlaps, subjects exist.
        Check(A.ControlsAt(5, out var c5) && Math.Abs(c5.Throttle - .5f) < .011, "throttle held"); Check(A.ControlsAt(20, out var c20) && Math.Abs(c20.Throttle - 1f) < .011, "throttle later"); Check(!M1.ControlsAt(12, out _), "missiles have no stick");
        Check(A.Loadout == "0\t0\taam\n" && !A.IsSpent(9, 9) && A.IsSpent(9, 11) && !A.IsSpent(8, 11), "weapons and when they left");
        Check(rec.Tracers.Count == 1, "gun round kept"); Near(rec.Tracers[0].At(10.5f).X, 0, .01, "round starts at the muzzle"); Near(rec.Tracers[0].At(12.5f).Y, 80, .01, "round ends where it hit"); Near(rec.Tracers[0].At(10.51f).X, 10, .1, "round leaves at muzzle speed");
        var only = new DirectorOptions { Missiles = false, ShotLength = 5 }; only.Angles.Clear(); only.Angles.Add(CameraKind.Front);
        var few = Director.Plan(rec, an, only); Check(few.Count > 3 && few.All(c => c.Camera == CameraKind.Front && c.Subject != M1), "director keeps to the chosen angles"); Near(few.Last().End, rec.Duration, .02, "and still fills the film");
        only.Flying = false; only.Launches = only.Kills = false; Check(Director.Plan(rec, an, only).Count == 0, "director with everything off");
        var cuts = Director.Plan(rec, an);
        Near(cuts[0].Start, 0, .01, "director starts at 0"); Near(cuts.Last().End, rec.Duration, .02, "director reaches the end");
        for (int i = 1; i < cuts.Count; i++) Check(Math.Abs(cuts[i].Start - cuts[i - 1].End) < .01, "no gap at cut " + i);
        Check(cuts.All(c => c.End > c.Start && c.Subject.ExistsAt(c.Start)), "every cut has a subject"); Check(cuts.Any(c => c.Subject == M1 || c.Shot != null && c.Shot.Weapon == M1), "director shows the missile that hit");

        // Crash: cut the file anywhere, everything before the cut still loads.
        var full = Fight(out var openBytes, close: false).ToArray(); Check(openBytes > 1000, "data reaches the disk during recording");
        foreach (var keep in new[] { full.Length, full.Length * 3 / 4, full.Length / 2 })
        { var part = ReplayFile.Load(new MemoryStream(full, 0, keep)); Check(!part.Complete && part.Duration > 60.0 * keep / full.Length * .5 - 4, $"cut file keeps {part.Duration:0} s"); }
        var live = new MemoryStream(); using (var w = new ReplayWriter(live, "m", "", "", "", DateTime.UtcNow))
        {
            w.SetClock(0); int u = w.AddTrack(1, UnitKind.Aircraft, 10, "u", "", "", "", "a", "");
            for (int i = 0; i <= 100; i++) { w.SetClock(i * .05f); w.AddSample(u, new Vec3(i * 10, 100, 0), Quat.Identity, 0); }
            w.Sync(); var soFar = ReplayFile.Load(new MemoryStream(live.ToArray())); Near(soFar.Duration, 5, .06, "watching mid-match shows everything so far");
            for (int i = 101; i <= 200; i++) { w.SetClock(i * .05f); w.AddSample(u, new Vec3(i * 10, 100, 0), Quat.Identity, 0); }
        }
        var whole = ReplayFile.Load(new MemoryStream(live.ToArray())); Check(whole.Complete && whole.Tracks.Count == 1, "still one recording afterwards"); Near(whole.Duration, 10, .06, "and it goes on to the end"); Near(whole.Tracks[0].At(7.5f).Pos.X, 1500, 1, "without a gap");
        var bad = (byte[])full.Clone(); bad[full.Length / 2] ^= 0xFF; Check(ReplayFile.Load(new MemoryStream(bad)).Duration > 5, "damaged file plays up to the damage");
        try { ReplayFile.Load(new MemoryStream(new byte[100])); Check(false, "junk refused"); } catch (InvalidDataException) { Check(true, ""); }

        // Map squares: neighbours must fit, sea and land must differ, and level ground must not fill up with lines.
        float Hill(double x, double z) => (float)(400 * Math.Sin(x / 900) * Math.Cos(z / 700) + 60);
        byte[] Square(double west, double south, Func<double, double, float> h) { int n = Relief.Side(64); var g = new float[n * n]; for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) g[z * n + x] = h(west + (x - Relief.Apron) * 20, south + (z - Relief.Apron) * 20); return Relief.Paint(g, 64, 20, 256); }
        var here = Square(0, 0, Hill); var east = Square(1280, 0, Hill); double jump = 0, inside = 0;
        for (int y = 0; y < 256; y++) { jump += Math.Abs(here[(y * 256 + 255) * 4] - east[y * 256 * 4]); inside += Math.Abs(here[(y * 256 + 255) * 4] - here[(y * 256 + 254) * 4]); }
        Check(jump < inside * 1.6 + 256, $"map squares fit together ({jump} at the seam, {inside} beside it)");
        var flat = Square(0, 0, (x, z) => 100f); var sea = Square(0, 0, (x, z) => Relief.NoGround); bool even = true; for (int i = 0; i < flat.Length; i++) even &= flat[i] == flat[i % 4] && sea[i] == sea[i % 4];
        Check(even, "level ground is one colour"); Check(flat[0] > sea[0] + 20, "land is lighter than sea");

        // A recording without selected targets goes by the shots.
        var kept = A.Aims.ToList(); A.Aims.Clear(); Check(an.TargetOf(rec, A, 12) == B && an.TargetOf(rec, A, 5) == null && an.TargetOf(rec, B, 12) == null, "older recordings use the shots"); A.Aims.AddRange(kept);

        // Empty recording must not break anything.
        var none = new MemoryStream(); new ReplayWriter(none, "", "", "", "", DateTime.UtcNow).Dispose();
        var empty = ReplayFile.Load(new MemoryStream(none.ToArray())); Check(empty.Complete && Director.Plan(empty, Analysis.Of(empty)).Count == 0, "empty recording");

        // Flares: recorded by their start, then falling on their own.
        {
            var ms = new MemoryStream();
            using (var w = new ReplayWriter(ms, "m", "", "", "", DateTime.UtcNow))
            {
                w.SetClock(0); w.AddTrack(1, UnitKind.Aircraft, 15, "A", "", "", "a", "x", "");
                for (int i = 0; i < 200; i++) { w.SetClock(i * .05f); w.AddSample(0, new Vec3(i * 10, 500, 0), Quat.Identity, 0); if (i == 40 || i == 44) w.AddFlare(0, new Vec3(i * 10, 499, 0), new Vec3(200, -10, 0)); }
                w.AddFlare(0, new Vec3(float.NaN, 0, 0), new Vec3(0, 0, 0));
            }
            var f = ReplayFile.Load(new MemoryStream(ms.ToArray())); Check(f.Complete && f.Flares.Count == 2, "both flares are there, the broken one is not"); Near(f.Flares[0].T, 2, .06, "when it was thrown"); Near(f.Flares[1].From.X, 440, .1, "where"); Check(f.Flares[0].Unit == 0, "by whom");
            var one = f.Flares[0]; one.Fall(5, 0.02f, new Vec3(0, 0, 0), (x, y) => null, x => -1000);
            Near(one.At(one.T).Pos.Y, 499, .01, "starts where it was thrown"); Check(one.At(one.T + 1).Vel.Length < 60, "the air slows it"); Check(one.At(one.T + 4).Pos.Y < 460 && float.IsNaN(one.LandsAt), "it falls " + one.At(one.T + 4).Pos.Y + " " + one.LandsAt); Near(one.OutAt - one.T, 5, .01, "and burns out");
            float leap = 0; for (float t = one.T; t < one.T + 5; t += .01f) leap = Math.Max(leap, Vec3.Distance(one.At(t).Pos, one.At(t + .01f).Pos)); Check(leap < 2.5f, "without jumps " + leap);
            one.Fall(30, 0.02f, new Vec3(0, 0, 0), (x, y) => y.Y < 450 ? new Vec3(y.X, 450, y.Z) : (Vec3?)null, x => -1000); Check(one.LandsAt > one.T + 1, "lands"); Near(one.At(one.T + 25).Pos.Y, 450, .01, "stays on the ground");
            one.Fall(30, 0.02f, new Vec3(0, 0, 0), (x, y) => null, x => 450); Check(one.OutAt < one.T + 10, "water puts it out");
        }

        // A pilot: thrown up, falling, under the parachute, on the ground.
        {
            var ms = new MemoryStream();
            using (var w = new ReplayWriter(ms, "m", "", "", "", DateTime.UtcNow))
            {
                w.SetClock(0); w.AddTrack(1, UnitKind.Other, 2, "Pilot", "", "", "p", "x", ""); float y = 300;
                for (int i = 0; i < 1200; i++) { float t = i * .05f, vy = t < 1.5f ? 30 - 20 * t : t < 4 ? -12 : -6; w.SetClock(t); if (y > 0) y = Math.Max(0, y + vy * .05f); w.AddSample(0, new Vec3(t < 4 ? t * 20 : 80, y, 0), Quat.Identity, 0); }
            }
            var k = ReplayFile.Load(new MemoryStream(ms.ToArray())).Tracks[0]; var d = new Descent(k, p => p.Y);
            Check(!d.OnFoot, "ejected"); Check(d.Opens > 1 && d.Opens < 3, "opens on the way down " + d.Opens); Check(d.SeatGone >= 2 && d.SeatGone < 4, "seat " + d.SeatGone); Check(d.Lands > 30 && d.Lands < 59, "lands " + d.Lands + " last " + k.LastSample + " vy " + k.At(55).Vel.Y + " y " + k.At(55).Pos.Y);
            Near(d.Open(d.Opens, .5f), 0, .001, "packed"); Check(d.Open(d.Opens + 8, .5f) > .9f, "open"); Check(!d.Shows(d.Lands + 6) && d.Shows(d.Lands + 1), "then taken away");
        }

        // Turrets, the selected weapon, fuel and flares (0.7.9).
        {
            var ms = new MemoryStream();
            using (var w = new ReplayWriter(ms, "m", "", "", "", DateTime.UtcNow))
            {
                w.SetClock(0); w.AddTrack(1, UnitKind.Vehicle, 7, "Tank", "", "", "t", "x", ""); w.AddTrack(2, UnitKind.Aircraft, 15, "A", "", "", "a", "y", "");
                for (int i = 0; i <= 200; i++)
                {
                    w.SetClock(i * .1f); w.AddSample(0, new Vec3(0, 0, 0), Quat.Identity, 0); w.AddSample(1, new Vec3(1000, 100, i * 10), Quat.Identity, 0);
                    if (i == 0) { w.SetTurret(0, 0, 0f, 0f); w.SetStatus(1, "GUN", 300, 1f, 60); }
                    if (i == 100) { w.SetTurret(0, 0, 90f, -5f); w.SetStatus(1, "AAM-1", 2, .5f, 58); }
                }
            }
            var f = ReplayFile.Load(new MemoryStream(ms.ToArray())); Check(f.Complete && f.Tracks[0].Turrets[0].Count == 2, "turret angles are kept");
            var aim = new Aiming(f, Analysis.Of(f), f.Tracks[0]); var mount = new Aiming.Mount { Number = 0 }; Near(aim.At(mount, 5).Side, 0, .2, "turret at first"); Near(aim.At(mount, 15).Side, 90, .5, "turret later"); Near(aim.At(mount, 15).Up, -5, .5, "turret up");
            var early = f.Tracks[1].StatusAt(5).Value; var late = f.Tracks[1].StatusAt(15).Value; Check(early.Weapon == "GUN" && early.Rounds == 300 && early.Flares == 60, "first weapon"); Check(late.Weapon == "AAM-1" && late.Rounds == 2 && late.Flares == 58, "second weapon"); Near(late.Fuel, .5, .011, "fuel"); Check(f.Tracks[0].StatusAt(5) == null, "none for a tank");
            // Without recorded angles it turns to the enemy, no faster than it can, and the same after a jump.
            f.Tracks[0].Turrets.Clear(); var slow = new Aiming.Mount { Number = 0, Turn = 20f }; float was = aim.At(slow, 0).Side, most = 0; for (float t = .1f; t < 19; t += .1f) { float now = aim.At(slow, t).Side; most = Math.Max(most, Math.Abs(now - was) / .1f); was = now; }
            Check(most < 21f, "turret speed " + most); var goal = f.Tracks[1].At(18.5f).Pos; Near(aim.At(slow, 18.5f).Side, Math.Atan2(goal.X, goal.Z) * 57.2958, 4, "points at the enemy"); var fresh = new Aiming.Mount { Number = 0, Turn = 20f }; Near(aim.At(fresh, 18.5f).Side, aim.At(slow, 18.5f).Side, 3, "the same after a jump"); Near(aim.At(slow, 1f).Up, aim.At(fresh, 1f).Up, 6, "and back");
        }

        // Wind and sea made of numbers: no silence, no clipping, and no click where the loop closes.
        foreach (var (name, wave) in new[] { ("wind", Noise.Wind(22050, 8, 3)), ("surf", Noise.Surf(22050, 12, 4)), ("water", Noise.Lap(22050, 8, 5)) })
        {
            float top = wave.Max(x => Math.Abs(x)), step = 0; for (int i = 1; i < wave.Length; i++) step = Math.Max(step, Math.Abs(wave[i] - wave[i - 1]));
            Check(top > .1f && top <= 1f && wave.All(x => !float.IsNaN(x)), name + " level " + top); Check(Math.Abs(wave[0] - wave[wave.Length - 1]) <= step * 1.2f, name + " closes");
            // A whirring is one steady tone. In noise no single tone stands out.
            double all = wave.Sum(x => (double)x * x), loudest = 0; int n = 8192; for (int f = 40; f < 2000; f += 3) { double c = 0, d = 0; for (int i = 0; i < n; i++) { double a = 6.28318 * f * i / 22050; c += wave[i] * Math.Cos(a); d += wave[i] * Math.Sin(a); } loudest = Math.Max(loudest, 2 * (c * c + d * d) / n); }
            Check(loudest / wave.Take(n).Sum(x => (double)x * x) < .25, name + " has no tone " + loudest / wave.Take(n).Sum(x => (double)x * x));
        }

        // An aircraft that hits a hill, bounces, and is only counted as destroyed later.
        {
            var ms = new MemoryStream();
            using (var w = new ReplayWriter(ms, "m", "", "", "", DateTime.UtcNow))
            {
                w.SetClock(0); w.AddTrack(1, UnitKind.Aircraft, 15, "A", "", "", "a", "x", "");
                for (int i = 0; i <= 240; i++) { float t = i * .05f, x = t < 5 ? t * 100 : 500 + (t - 5) * 30, y = t < 5 ? 100 - t * 20 : t < 6 ? 8 * (t - 5) * (6 - t) : 0; w.SetClock(t); w.AddSample(0, new Vec3(x, y, 0), Quat.Identity, t >= 9 ? SampleFlags.Disabled : 0); if (i == 180) w.MarkDestroyed(0); }
            }
            var f = ReplayFile.Load(new MemoryStream(ms.ToArray())); var hits = Crash.All(f); Check(hits.Count > 0 && hits.Any(h => h.First && Math.Abs(h.T - 5) < .6f), "the first impact makes the noise, not the end: " + string.Join(" ", hits.Select(h => h.T.ToString("0.0"))));
        }

        // The director chooses the length itself.
        foreach (bool all in new[] { false, true })
        {
            var free = Director.Plan(rec, an, new DirectorOptions { Dynamic = true, Star = all ? null : rec.Tracks[0] });
            Check(free.Count > 1 && free[0].Start < .5f && Math.Abs(free[free.Count - 1].End - rec.Duration) < .5f, "dynamic covers everything");
            for (int i = 1; i < free.Count; i++) Near(free[i].Start, free[i - 1].End, .02, "dynamic without gaps");
            Check(free.All(c => c.End - c.Start > 1.5f && c.End - c.Start < 24f), "dynamic lengths " + string.Join(" ", free.Select(c => (c.End - c.Start).ToString("0.0"))));
        }

        // Tacview export.
        var acmi = new MemoryStream(); AcmiExport.Write(rec, acmi);
        var lines = System.Text.Encoding.UTF8.GetString(acmi.ToArray()).TrimStart('\uFEFF').Split('\n');
        Check(lines[0] == "FileType=text/acmi/tacview" && lines[1] == "FileVersion=2.2", "Tacview header"); Check(lines.Any(l => l == "0,Title=Test\\, fight"), "commas escaped");
        Check(lines.Any(l => l == "0,Event=Destroyed|2|") && lines.Contains("-2"), "destroyed and removed"); Check(lines.First(l => l.StartsWith("1,T=")).Contains("|90.0|0.0|0.0|90.0,Type=Air+FixedWing"), "Tacview position line: " + lines.First(l => l.StartsWith("1,T=")));

        Newer(rec, an);

        // Big battle: 150 movers and 600 parked units for 5 minutes. Size and speed.
        var big = new MemoryStream(); var clock = System.Diagnostics.Stopwatch.StartNew();
        using (var w = new ReplayWriter(big, "m", "", "", "", DateTime.UtcNow))
        {
            w.SetClock(0); for (int i = 0; i < 750; i++) w.AddTrack((uint)i, i < 150 ? UnitKind.Aircraft : UnitKind.Vehicle, 10, "u" + i, "", "", "", i % 2 == 0 ? "a" : "b", "");
            for (int f = 0; f < 6000; f++) { float t = f * .05f; w.SetClock(t); for (int i = 0; i < (f % 5 == 0 ? 750 : 150); i++) { double th = i < 150 ? t * .1 + i : 0; w.AddSample(i, new Vec3((float)Math.Sin(th) * 5000 + i, 1000 + i, (float)Math.Cos(th) * 5000), Euler(i < 150 ? Math.Sin(t + i) * 10 : 0, th * 57.3, 30), 0); } }
        }
        double write = clock.Elapsed.TotalMilliseconds / 6000, mb = big.ToArray().Length / 1e6; clock.Restart();
        var bigRec = ReplayFile.Load(new MemoryStream(big.ToArray())); double load = clock.Elapsed.TotalSeconds; clock.Restart();
        for (int f = 0; f < 600; f++) foreach (var t in bigRec.Tracks) t.At(f * .1f); double play = clock.Elapsed.TotalMilliseconds / 600;
        Console.WriteLine($"big battle: {mb:0.0} MB for 5 min, {write:0.00} ms per recorded frame, loads in {load:0.00} s, {play:0.00} ms per played frame");
        Check(bigRec.Duration > 299, "big battle loads");

        Console.WriteLine($"{passed} checks passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>What came with 0.8.0.</summary>
    static void Newer(Recording rec, Analysis an)
    {
        // An aircraft that rolls to and fro, seen sixty times a second: its speed of turning must not jump from sample to sample.
        {
            var k = new Track(); Quat Rolled(float t) { double h = 0.6 * Math.Sin(t * 2.2); return new Quat(0, 0, (float)Math.Sin(h), (float)Math.Cos(h)); }
            for (int i = 0; i < 200; i++) k.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 100, i * 10), Rot = Rolled(i * .05f) });
            float worst = 0, jump = 0, was = float.NaN, length = 0;
            for (float t = 1; t < 9; t += 1 / 60f)
            {
                var q = k.At(t).Rot; worst = Math.Max(worst, Quat.AngleDegrees(q, Rolled(t))); length = Math.Max(length, Math.Abs(Quat.Dot(q, q) - 1));
                float speed = Quat.AngleDegrees(q, k.At(t + 1 / 60f).Rot) * 60, meant = Quat.AngleDegrees(Rolled(t), Rolled(t + 1 / 60f)) * 60; if (!float.IsNaN(was)) jump = Math.Max(jump, Math.Abs(speed - meant)); was = speed;
            }
            Check(worst < .1f && length < 1e-4f, $"turns as it really did ({worst:0.000} degrees off)"); Check(jump < 3f, $"no jumps in the speed of turning ({jump:0.0} degrees a second off)");
        }

        // Rounds that end on an aircraft, damage to its pieces, and somebody who climbs out.
        {
            var fight = new Recording(); var target = new Track { Index = 0, Kind = UnitKind.Aircraft, Size = 14 }; for (int i = 0; i < 200; i++) target.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 100, i * 10), Rot = Quat.Identity }); fight.Tracks.Add(target);
            void Fires(float start, Vec3 to, int by) => fight.Tracers.Add(new Tracer { Start = start, Seconds = 1, From = new Vec3(500, 0, 0), To = to, Velocity = to - new Vec3(500, 0, 0), Size = 1, Shooter = by });
            Fires(2, target.At(3).Pos, 5); Fires(3, target.At(4).Pos + new Vec3(0, 60, 0), 5); Fires(4, target.At(5).Pos, 0);
            var wing = new Piece { Name = "wing" }; wing.States.Add(new Piece.State { T = 6, Health = 20 }); target.Pieces.Add(wing);
            var hits = Impacts.On(fight, target); Check(hits.Count == 2 && Math.Abs(hits[0].T - 3) < .01f && Math.Abs(hits[1].T - 6) < .11f && hits[1].Force > hits[0].Force, "hits: the round that arrives and the damage, not misses or its own rounds: " + string.Join(" ", hits.Select(h => h.T + "/" + h.Force)));
            var parked = new Track { Index = 1, Kind = UnitKind.Aircraft, Size = 14 }; parked.Samples.Add(new Sample { T = 0, Pos = new Vec3(900, 0, 0), Rot = Quat.Identity }); parked.Samples.Add(new Sample { T = 20, Pos = new Vec3(900, 0, 0), Rot = Quat.Identity }); fight.Tracks.Add(parked);
            var pilot = new Track { Index = 2, Kind = UnitKind.Other }; pilot.Samples.Add(new Sample { T = 8, Pos = new Vec3(902, 0, 0), Rot = Quat.Identity }); fight.Tracks.Add(pilot);
            Check(Descent.LeavesOnGround(fight, parked) == 8 && float.IsNaN(Descent.LeavesOnGround(fight, target)), "a canopy opens when its pilot climbs out, and no other one");
        }

        // What the television crew has in front of it, it films to the end.
        foreach (bool impact in new[] { false, true })
        {
            var cuts = Director.Plan(rec, an, new DirectorOptions { Dynamic = true, Impact = impact, Star = rec.Tracks[0] });
            for (int i = 0; i + 1 < cuts.Count; i++)
                if (cuts[i].Camera == CameraKind.TV) foreach (var shot in an.Shots) if (shot.Shooter == cuts[i].Subject && shot.Launch > cuts[i].Start + .5f && shot.Launch < cuts[i].End - .5f && cuts[i].Shot == null) Check(false, "a launch in front of the crew is filmed: " + shot.Launch);
            for (int i = 0; i < cuts.Count; i++)
            {
                var c = cuts[i]; if (c.Camera != CameraKind.TV || c.Shot == null || c.Shot.End - c.Shot.Launch > Telecast.Whole || c.End > Math.Min(c.Shot.End, rec.Duration) - .1f) continue;
                // Only another event may take the picture away.
                var next = cuts[i + 1]; Check(next.Shot != null && next.Shot != c.Shot || next.Subject != c.Subject && next.Subject != c.Shot.Weapon, $"the crew does not leave before the hit: {c.Start:0.0}-{c.End:0.0}, hit at {c.Shot.End:0.0}, then {next.Camera} {next.Subject.Label}");
            }
        }
        // Louder, without going over the edge and without bending the shape of the sound.
        {
            var limiter = new Limiter(0.95f); var data = new float[96000]; for (int i = 0; i < 48000; i++) { float x = (float)Math.Sin(i * 2 * Math.PI * 220 / 48000) * (i > 19200 && i < 28800 ? 0.9f : 0.05f); data[2 * i] = x; data[2 * i + 1] = -x * 0.5f; }
            var before = (float[])data.Clone(); for (int at = 0; at < data.Length; at += 2048) { var part = data.Skip(at).Take(2048).ToArray(); limiter.Work(part, 2, 7f); part.CopyTo(data, at); }
            float most = data.Max(Math.Abs), step = 0f; for (int i = 1; i < 48000; i++) step = Math.Max(step, Math.Abs(data[2 * i] - data[2 * i - 2]));
            Check(most <= 0.9501f && most > 0.85f, $"loud, but never too loud ({most:0.000})"); Check(step < 0.06f, $"nothing in it that crackles ({step:0.000})");
            float quiet = data.Skip(16000).Take(16000).Max(Math.Abs); Near(quiet, 0.35, 0.01, "what is quiet gets louder in full");
            int same = 0; for (int i = 240; i < 48000; i++) if (Math.Abs(data[2 * i + 1] + data[2 * i] * 0.5f) < 1e-4f) same++; Check(same == 48000 - 240, "both sides are turned down alike");
            var calm = new Limiter(0.92f); var plain = before.Take(4800).ToArray(); calm.Work(plain, 2, 1f); bool late = true; for (int i = 480; i < 4800; i++) late &= Math.Abs(plain[i] - before[i - 478]) < 1e-4f; Check(late, "and what fits already stays exactly as it is");
        }

        // An aircraft that breaks up on the ground, counted as destroyed three seconds later, whose middle slides on far too long.
        {
            Recording Wreck(float bounce)
            {
                var r = new Recording { Duration = 20 }; var k = new Track { Index = 0, Kind = UnitKind.Aircraft, Size = 14, DestroyedAt = 13 };
                for (int i = 0; i <= 400; i++) { float t = i * .05f; k.Samples.Add(new Sample { T = t, Pos = new Vec3(0, t < 10 ? 200 - t * 20 : t < 12 ? 0 : (t - 12) * bounce, t * 100), Rot = Quat.Identity }); }
                for (int n = 0; n < 8; n++) { var p = new Piece { Name = "p" + n }; if (n > 0) { p.States.Add(new Piece.State { T = 10.3f, Health = 50, Loose = true }); for (int i = 0; i < 100; i++) { float u = i * .1f; p.Path.Samples.Add(new Sample { T = 10.3f + u, Pos = new Vec3(n, 0, 1030 + 100 * (u < 5 ? u - u * u / 10 : 2.5f)), Rot = Quat.Identity }); } } k.Pieces.Add(p); }
                r.Tracks.Add(k); r.Fires.Add(new Burning { T = 11, Unit = 0, Effect = "fire_small" }); return r;
            }
            var one = Wreck(0); var me = one.Tracks[0]; Check(Wreckage.Settle(one) == 1 && Math.Abs(me.DestroyedAt - 10) < .2f, $"it ends at the crash ({me.DestroyedAt:0.00})");
            Check(one.Fires.Count == 2 && one.Fires[0].T == me.DestroyedAt, "with a blast at that moment"); float ends = me.At(19).Pos.Z; Check(ends > 1150 && ends < 1500, $"and comes to rest near its pieces ({ends:0} m)");
            float was = 101; bool slower = true; for (float t = 11; t < 19; t += .25f) { float v = me.At(t).Vel.Length; slower &= v <= was + .5f; was = v; } Check(slower, "slower and slower");
            var cliff = Wreck(-40); Wreckage.Settle(cliff); Near(cliff.Tracks[0].At(19).Pos.Z, 1900, 1, "one that falls over a cliff falls as before"); Check(Wreckage.Settle(one) == 0, "once is enough");
            var burns = new Track { Index = 0, Kind = UnitKind.Aircraft, Size = 14 }; for (int i = 0; i < 200; i++) burns.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 500, i * 5), Rot = Quat.Identity });
            var skin = new Piece { Name = "wing" }; foreach (var (t, h, off) in new[] { (2f, 60f, false), (3f, 56f, false), (4f, 52f, false), (5f, 48f, false), (6f, 48f, true) }) skin.States.Add(new Piece.State { T = t, Health = h, Loose = off }); burns.Pieces.Add(skin);
            var fight = new Recording(); fight.Tracks.Add(burns); var hits = Impacts.On(fight, burns); Check(hits.Count == 2 && !hits[0].Torn && hits[1].Torn, "fire that eats away at a wing makes no sound of a hit, and a wing that tears off makes one of its own");
        }

        // Parts that follow a wish at a limited speed: every step is as small as it can be, forwards, backwards and after a jump.
        {
            var servo = new Servo(); float Wish(float t) => t > 1f && t < 3f ? 1f : 0f; float was = 0f, most = 0f; int still = 0, moving = 0;
            for (int i = 0; i <= 60 * 5; i++) { float t = i / 60f, v = servo.At(t, 1.2f, 1f, Wish); if (i > 0) { most = Math.Max(most, Math.Abs(v - was)); if (t > 1.1f && t < 1.7f) { moving++; if (Math.Abs(v - was) < 1e-4f) still++; } } was = v; }
            Check(most < 1.2f / 60f * 2.05f && still == 0 && moving > 30, $"an air brake moves in every picture at 60 a second (largest step {most:0.000}, {still} of {moving} without movement)");
            float ahead = new Servo().At(1.5f, 1.2f, 1f, Wish); servo.At(4.8f, 1.2f, 1f, Wish); Near(servo.At(1.5f, 1.2f, 1f, Wish), ahead, 0.02, "the same after going back");
        }

        // A director without the chase camera, and one with cameras of the player's own.
        foreach (bool lone in new[] { true, false })
        {
            var o = new DirectorOptions { Dynamic = true, Star = lone ? rec.Tracks[0] : null }; o.Angles.Remove(CameraKind.Chase);
            Check(Director.Plan(rec, an, o).All(c => c.Camera != CameraKind.Chase), "no chase camera when it is not ticked");
            o.Angles.Add(CameraKind.Mount); o.Own.Add(new Mount { Name = "Tail", MadeOn = rec.Tracks[0].TypeLabel }); o.Own.Add(new Mount { Name = "Elsewhere", MadeOn = "Something else" });
            var plan = Director.Plan(rec, an, o); var own = plan.Where(c => c.Camera == CameraKind.Mount).ToList();
            Check(own.All(c => c.Own != null && c.Own.MadeOn == c.Subject.TypeLabel) && (own.Count > 0 || !lone), $"custom cameras only on their own aircraft ({own.Count} of {plan.Count} shots)");
            Check(plan.All(c => c.Camera != CameraKind.Chase), "and still no chase camera"); for (int i = 1; i < plan.Count; i++) if (Math.Abs(plan[i].Start - plan[i - 1].End) > .02f) Check(false, "no gap at " + plan[i].Start);
        }
        {
            var one = Mounts.Read(new[] { "Old\tVagrant\t1\t2\t3\t0\t0\t0\t1\t50" }); Check(one.Count == 1 && one[0].Use, "a camera from before 0.11 is still read"); one[0].Use = false; Check(!Mounts.Read(Mounts.Write(one))[0].Use, "and keeps its tick");
        }

        // Edits: the file, and the way from a second of the film to a moment in the recording.
        {
            var e = new Edit { Name = "My\tfilm", Recording = "2026-12-28 Battle", Print = Edit.PrintOf(rec), Version = "0.11.0" };
            e.Shots.Add(new EditShot { From = 10, To = 18, Camera = CameraKind.TV, Unit = 0, PlanFrom = 9, PlanTo = 20 });
            e.Shots.Add(new EditShot { From = 30, To = 34, Camera = CameraKind.Mount, Unit = 1, PlanFrom = 30, PlanTo = 34, Named = "Belly", Pace = 1f, PaceTo = 0.25f, View = new View { At = new Vec3(1, 2, 3), Turn = Quat.Identity, Lens = 50 }, Goal = new View { At = new Vec3(5, 2, 3), Turn = new Quat(0, 0.7071068f, 0, 0.7071068f), Lens = 20 } });
            e.Shots.Add(new EditShot { From = 5, To = 6, Camera = CameraKind.Wing, Unit = 0, Look = 1, PlanFrom = 5, PlanTo = 6, Pace = 2, PaceTo = 2, Yaw = 30, Zoom = 0.5f });
            var b = Edit.Read(e.Write()); Check(b.Write().SequenceEqual(e.Write()) && b.Name == "My film" && b.Shots.Count == 3 && b.Shots[1].Goal.Value.Lens == 20 && b.Shots[0].PlanTo == 20, "an edit is the same after saving and opening");
            Near(e.Shots[0].Length, 8, .001, "a shot at normal speed"); Near(e.Shots[2].Length, .5, .001, "at double speed"); Near(e.Shots[1].Length, 4 * Math.Log(4) / .75, .01, "and one that slows down");
            var bent = e.Shots[1]; float at = 30f, dt = 0.001f; for (float f = 0; f < bent.Length; f += dt) at += bent.PaceAt(at) * dt; Near(at, 34, .02, "the speed adds up to the whole piece"); Near(bent.Time(bent.Length), 34, .01, "it ends at its end"); Near(bent.Time(0), 30, .001, "and begins at its beginning");
            Check(e.At(8.1f).Shot == 1 && e.At(-5).Shot == 0 && e.At(1000).Shot == 2 && new Edit().At(3).Shot == -1, "the right shot for every second"); Near(e.Start(2) + e.Shots[2].Length, e.Length, .001, "one after the other");
            var mid = View.Between(bent.View.Value, bent.Goal.Value, .5f); Near(mid.At.X, 3, .001, "half way"); Near(View.Between(bent.View.Value, bent.Goal.Value, 1).Lens, 20, .001, "all the way"); Check(View.Between(bent.View.Value, bent.Goal.Value, .02f).At.X < 1.001f, "it starts softly");
            string Fails(params string[] l) { try { Edit.Read(l); return ""; } catch (System.IO.InvalidDataException x) { return x.Message; } } Check(Fails("nonsense") != "" && Fails() != "" && Fails("debrief edit\t99").Contains("newer"), "other files are refused with a reason");
            var dip = new EditShot { From = 10, To = 18, Camera = CameraKind.Chase }; dip.SlowAround(14f); float dt2 = 0.001f, at2 = 10f; for (float f = 0; f < dip.Length; f += dt2) at2 += dip.PaceAt(at2) * dt2; Near(at2, 18, .03, "slow in the middle: the speed adds up"); Near(dip.PaceAt(14f), .3, .001, "slow at the hit"); Near(dip.PaceAt(11f), 1, .001, "normal before it"); Near(dip.Time(dip.Length), 18, .001, "it ends at the end");
            for (float w = 10.2f; w < 18f; w += 0.7f) Near(dip.Time(dip.Film(w)), w, .005, "film and recording are each other's opposite at " + w); var late = new EditShot { From = 13.2f, To = 14.5f }; late.SlowAround(14f); Check(late.Pace < .9f && late.Pace > .3f && late.PaceTo == .3f, "a short shot begins and ends inside the slow part");
            var kept = new Edit(); kept.Shots.Add(dip); var back = Edit.Read(kept.Write()).Shots[0]; Check(back.Points.Length == 4 && Math.Abs(back.Length - dip.Length) < .001f, "the points are saved");
            var bad = Edit.Read(new[] { "debrief edit\t1", "camera\tWing", "shot\tNaN\t-4", "camera\tNothing", "speed\t0\t900", "view\tx" }); Check(bad.Shots.Count == 1 && bad.Shots[0].Length > 0 && bad.Shots[0].Pace == EditShot.Slowest, "a damaged one does no harm");
            var old = Edit.Read(new[] { "debrief edit\t1", "shot\t3\t9", "camera\tMovie\t", "unit\t2\t-1", "planned\t3\t9\tVista\t0" }); Check(old.Shots.Count == 1 && old.Shots[0].Camera == CameraKind.TV && old.Shots[0].Unit == 2, "an old edit with a film move opens, with the TV camera in its place");
        }

        // No film moves any more, and no gaps where they were.
        {
            var cuts = Director.Plan(rec, an, new DirectorOptions { Dynamic = true, Star = rec.Tracks[0] });
            Check(cuts.All(c => c.Camera != CameraKind.Movie), "the film moves are gone");
            for (int i = 1; i < cuts.Count; i++) if (Math.Abs(cuts[i].Start - cuts[i - 1].End) > .02f) Check(false, $"no gap in the film at {cuts[i].Start:0.0}");
        }
        // Nobody holds a camera from a tumbling wreck, and no ride with a missile is over in a moment.
        foreach (bool star in new[] { true, false })
        {
            var cuts = Director.Plan(rec, an, new DirectorOptions { Dynamic = true, Impact = true, Star = star ? rec.Tracks[0] : null });
            Check(cuts.All(c => c.Camera != CameraKind.Movie), "no film moves here either");
            Check(cuts.All(c => !c.Subject.IsFlyer || !(c.End > c.Subject.DestroyedAt + 1.6f) || c.Camera == CameraKind.TV || c.Camera == CameraKind.Chase || c.Camera == CameraKind.Impact || c.Camera == CameraKind.Flyby), "a wreck is only shown by cameras that stay level");
            Check(cuts.All(c => c.Subject.Kind != UnitKind.Missile || c.End - c.Start >= Analysis.ShortestRide - .01f), "a ride with a missile lasts, or there is none: " + string.Join(" ", cuts.Where(c => c.Subject.Kind == UnitKind.Missile).Select(c => (c.End - c.Start).ToString("0.0"))));
        }
        {
            int back = an.Shots.Count == 0 ? 0 : Enumerable.Range(0, 2000).Count(i => Telecast.Returns(new Shot { Launch = i * 7.3f, Weapon = new Track { Index = i % 90 } })); Check(back > 800 && back < 1300, $"the crew turns back about half of the time ({back} of 2000)");
        }

        // A carrier that turns while an aircraft starts from it: the crew stands on the deck and goes along with it.
        {
            var sea = new Recording { Duration = 60 }; var ship = new Track { Index = 0, Kind = UnitKind.Ship, Size = 300 }; var jet = new Track { Index = 1, Kind = UnitKind.Aircraft, Size = 16 };
            Quat Turned(float t) => new Quat(0, (float)Math.Sin(t * .002), 0, (float)Math.Cos(t * .002));
            for (int i = 0; i <= 1200; i++)
            {
                float t = i * .05f; var at = new Vec3(5000 + t * 3, 0, t * 8); ship.Samples.Add(new Sample { T = t, Pos = at, Rot = Turned(t) });
                float z = t < 12 ? -80 : -80 + (t - 12) * (t - 12) * 9, y = 22 + (t < 17 ? 0 : (t - 17) * 9); jet.Samples.Add(new Sample { T = t, Pos = at + Turned(t).Rotate(new Vec3(-6, y, z)), Rot = Turned(t) });
            }
            sea.Tracks.Add(ship); sea.Tracks.Add(jet); var tv = new Telecast(sea, Analysis.Of(sea), s => null, new Telecast.Land());
            var stand = tv.At(jet, 2f); Check(stand.Works && stand.Deck == ship, "the crew stands on the ship"); Vec3 On(Vec3 p, float t) { var q = Turned(t); return new Quat(-q.X, -q.Y, -q.Z, q.W).Rotate(p - ship.At(t).Pos); }
            var first = On(tv.Show(stand, 1f).Place, 1f); bool stays = true, sees = true, room = true; for (float t = 1; t < Math.Min(stand.To, 20); t += .25f) { var v = tv.Show(stand, t); stays &= Vec3.Distance(On(v.Place, t), first) < .1f; room &= Vec3.Distance(v.Place, jet.At(t).Pos) > 9f; sees &= Vec3.Dot(v.Way, (jet.At(t).Pos - v.Place).Normalized) > .8f; }
            Check(stays && Math.Abs(first.Y - 22.4f) < .3f && Math.Abs(first.X) < 30, $"on the deck, at one place of it ({first.X:0} {first.Y:0.0} {first.Z:0})"); Check(room, "not in the way"); Check(sees, "and keeps the aircraft in the picture");
            Check(tv.At(jet, 50f).Deck == null, "later it films from elsewhere");
        }

        // The breath of a pilot: calm when nothing happens, strained in a hard turn, and gone with the aircraft.
        {
            Track Turns(double g) { var k = new Track { Index = 3, Kind = UnitKind.Aircraft, Size = 14 }; double w = (g - 1) * 9.81 / 200, r = 200 / Math.Max(w, 1e-6); for (int i = 0; i <= 1200; i++) { double t = i * .05, a = w * t; k.Samples.Add(new Sample { T = (float)t, Pos = w < 1e-6 ? new Vec3(0, 900, (float)(200 * t)) : new Vec3(0, (float)(900 + r * (1 - Math.Cos(a))), (float)(r * Math.Sin(a))), Rot = new Quat((float)-Math.Sin(a / 2), 0, 0, (float)Math.Cos(a / 2)) }); } return k; }
            var calm = new Breath(Turns(1)); var hard = new Breath(Turns(8)); Check(calm.Puffs.Count > 12 && calm.Puffs.Count < 24 && calm.Puffs.All(p => p.Kind == Breath.Kind.Calm), $"calm breath ({calm.Puffs.Count} rounds in a minute)");
            foreach (var b in new[] { calm, hard, new Breath(Turns(3)) }) Check(b.Puffs.Zip(b.Puffs.Skip(1), (p, q) => p.T + p.Length <= q.T && !(p.Kind == q.Kind && p.Clip == q.Clip)).All(x => x) && b.Puffs.All(p => p.Force <= 1f && p.Length <= Breath.Lengths[(int)p.Kind][p.Clip] + .001f) && b.At(b.Puffs[3].T + .1f) == 3, "one round at a time, never the same twice running");
            Check(Breath.Lengths.SelectMany((all, k) => all.Select((s, n) => { var w = WaveFile.Load(File.OpenRead("../src/Sound/" + ((Breath.Kind)k).ToString().ToLowerInvariant() + (n + 1) + ".wav"), out int r); return Math.Abs(w.Length / (float)r - s) < .02f && w.All(x => Math.Abs(x) <= 1f); })).All(x => x), "every breath recording is there, and as long as the plan says");
            Check(hard.Puffs.Count(p => p.Kind == Breath.Kind.Hard) > 10 && hard.Strain(30) > .3f && calm.Strain(30) == 0, $"strain under load ({hard.Strain(30):0.00})"); var gone = Turns(7); gone.DestroyedAt = 20; Check(new Breath(gone).Puffs.All(p => p.T < 20) && new Breath(gone).Strain(21) == 0, "and none after the end");
            // Twenty seconds of a turn, then level flight: only the hard one takes the breath away.
            Track Turned(double g) { var turn = new Track { Index = 3, Kind = UnitKind.Aircraft, Size = 14 }; double at = 0, x = 0, y = 900; for (int i = 0; i <= 2400; i++) { double t = i * .05; at += (t > 10 && t < 30 ? g * 9.81 / 200 : 0) * .05; x += 200 * Math.Cos(at) * .05; y += 200 * Math.Sin(at) * .05; turn.Samples.Add(new Sample { T = (float)t, Pos = new Vec3(0, (float)y, (float)x), Rot = new Quat((float)-Math.Sin(at / 2), 0, 0, (float)Math.Cos(at / 2)) }); } return turn; }
            var after = new Breath(Turned(7.5)).Puffs; string way = string.Join(" ", after.Select(p => p.T.ToString("0") + p.Kind.ToString().Substring(0, 1))); var pant = after.Where(p => p.Kind == Breath.Kind.Pant).ToList(); Check(pant.Count >= 3 && pant.All(p => p.T > 29) && after.Any(p => p.Kind == Breath.Kind.Work && p.T > pant.Average(q => q.T)) && after.Last().Kind == Breath.Kind.Calm, "panting after a hard turn, then quick, then calm: " + way); Console.WriteLine(way);
            foreach (double g in new[] { 3.5, 4.5, 5.4 }) { var b = new Breath(Turned(g)); var kinds = b.Puffs.Select(p => p.Kind).Distinct().ToList(); Check(!kinds.Contains(Breath.Kind.Pant) && !kinds.Contains(Breath.Kind.Strain) && !kinds.Contains(Breath.Kind.Hard) && (g > 4 ? b.Puffs.Count(p => p.Kind == Breath.Kind.Work && p.T > 10 && p.T < 33) >= 6 : true) && b.Puffs.Where(p => p.T > 36).All(p => p.Kind == Breath.Kind.Calm), $"{g} g is work, without panting: {string.Join(" ", kinds)}, load {b.Load(20):0.0}"); }
            Check(new Breath(Turned(7.3)).Puffs.Count(p => p.T > 13 && p.T < 28 && (p.Kind == Breath.Kind.Strain || p.Kind == Breath.Kind.Hard)) > 4, "7 g and more is a fight"); Check(new Breath(Turned(2)).Puffs.All(p => p.Kind == Breath.Kind.Calm || p.Kind == Breath.Kind.Work) , "a gentle turn is not");
        }
        // Hangar doors, laser beams, missiles that lose their target, and the gunsight (0.9.2).
        {
            Track Path(int n, Func<float, Vec3> at, float from = 0, float until = 60, UnitKind kind = UnitKind.Aircraft, float size = 14, string side = "A") { var k = new Track { Index = n, Kind = kind, Size = size, Side = side }; for (float t = from; t <= until; t += .1f) k.Samples.Add(new Sample { T = t, Pos = at(t), Rot = Quat.Identity }); return k; }
            var door = new Gate(.25f); Check(door.Seconds > 3 && door.Seconds < 30, $"a hangar door takes {door.Seconds:0.0} s"); var leaves = Path(0, t => new Vec3(0, 0, t < 30 ? 0 : 5 * (t - 30)), 10); var passes = Path(1, t => new Vec3(0, 60, 100 * t - 500));
            door.Watch(new[] { leaves, passes }, t => new Vec3(0, 0, 0), 25, false); Check(door.Visits.Count == 1 && door.At(9.9f) == 0 && door.At(10.5f) > 0 && door.At(10.5f) < .3f && door.At(10 + door.Seconds) == 1 && door.At(34) == 1 && door.At(36 + door.Seconds * .5f) < 1 && door.At(37 + door.Seconds) == 0, "it opens for whoever appears inside, closes behind them, and stays shut for others");
            bool smooth = true; for (float t = 0; t < 60; t += .02f) smooth &= Math.Abs(door.At(t + .02f) - door.At(t)) < .02f; Check(smooth, "without a jump"); var lift = new Gate(.25f); lift.Watch(new[] { leaves }, t => new Vec3(0, 0, 0), 25, true); Check(lift.At(10 - .1f) > .9f && lift.At(10 + lift.Seconds + .1f) == 0, "a lift opens before");

            var file = new MemoryStream(); using (var w = new ReplayWriter(file, "M", "X", "", "t", DateTime.UtcNow))
            {
                int me = w.AddTrack(1, UnitKind.Aircraft, 14, "a", "a", "a", "a", "A", ""), it = w.AddTrack(2, UnitKind.Missile, 3, "m", "m", "m", "m", "B", ""), far = w.AddTrack(3, UnitKind.Aircraft, 14, "b", "b", "b", "b", "A", "");
                for (int i = 0; i <= 200; i++)
                {
                    float t = i * .05f; w.SetClock(t); w.AddSample(me, new Vec3(0, 1000, 200 * t), Quat.Identity, SampleFlags.None); w.AddSample(it, new Vec3(0, 1000, 400 * t - 3000), Quat.Identity, SampleFlags.None); w.AddSample(far, new Vec3(50, 1000, 200 * t), Quat.Identity, SampleFlags.None);
                    w.SetLinks(it, -1, me); w.SetLock(it, t < 4 ? me : t < 7 ? -1 : far); if (i % 4 == 0 && t >= 2 && t <= 5) w.AddBeam(new Beam { Unit = me, Number = 0, Power = t < 5 ? .5f : 0, Target = it, Hits = true, End = new Vec3(0, 0, 1) });
                }
            }
            var back = ReplayFile.Load(new MemoryStream(file.ToArray())); var m2 = back.Tracks[1]; Check(m2.LockedOn(0, 2) == true && m2.LockedOn(0, 5) == false && m2.LockedOn(2, 8) == true, "whom a missile is after, at every moment"); Check(Warnings.Hunts(m2, back.Tracks[0], 2) && !Warnings.Hunts(m2, back.Tracks[0], 5) && !Warnings.Hunts(m2, back.Tracks[0], 8) && Warnings.Hunts(m2, back.Tracks[2], 8), "no alarm once it has lost its target or taken another");
            var rays = new Lasers(back); Check(rays.Has(back.Tracks[0]) && !rays.Has(back.Tracks[2]) && rays.Of(back.Tracks[0]).Count() == 1, "one laser shot"); Check(!rays.At(back.Tracks[0], 0, 1.9f, out _, out _, out _, out _) && rays.At(back.Tracks[0], 0, 3f, out float power, out var ends, out bool hits, out _) && hits && Math.Abs(power - .5f) < .02 && Vec3.Distance(ends, m2.At(3).Pos + new Vec3(0, 0, 1)) < .2 && !rays.At(back.Tracks[0], 0, 5.1f, out _, out _, out _, out _), "it burns while it was on, and ends on what it hit");

            // An older recording knows only the last target. One that flies past is after nobody.
            var old = Path(0, t => new Vec3(0, 1000, 0)); var past = Path(1, t => new Vec3(300, 1000, 500 * t - 5000), 0, 30, UnitKind.Missile, 3, "B"); past.Target = 0; Check(Warnings.Hunts(past, old, 5) && !Warnings.Hunts(past, old, 15), "a missile that went past is no threat");

            Check(Aim.Lead(new Vec3(0, 0, 0), new Vec3(0, 0, 200), new Vec3(0, 0, 1), 1000, new Vec3(0, 0, 1000), new Vec3(100, 0, 200), new Vec3(0, 0, 0), out var point, out float flies) && Math.Abs(flies - 1) < .01 && Math.Abs(point.X - 100) < 1 && Math.Abs(point.Y - 4.9f) < .1 && Math.Abs(point.Z - 1000) < 1, "the gunsight leads the target and allows for the fall of the rounds");
            Check(Aim.Impact(new Vec3(0, 490.5f, 0), new Vec3(0, 0, 200), v => 0, out var hole, out float drop) && Math.Abs(drop - 10) < .1 && Math.Abs(hole.Z - 2000) < 20 && Math.Abs(hole.Y) < 1, $"a bomb falls for {drop:0.0} s"); Check(Math.Abs(Aim.Release(new Vec3(0, 490.5f, 0), new Vec3(0, 0, 200), new Vec3(0, 0, 3000)) - 5) < .05, "and has to go in five seconds");
            float meets = Aim.Meets(new Vec3(0, 0, 0), 1000, new Vec3(0, 0, 5000), new Vec3(0, 0, 200), new Vec3(0, 0, 0)); Check(Math.Abs(meets - 6.25f) < .05, "where a missile meets its target");
        }
        // Skipped steps of the game's physics: smoothed. Real braking: left alone.
        {
            Track Flies(bool lag) { var k = new Track { Index = 4, Kind = UnitKind.Aircraft, Size = 14 }; float z = 0; for (int i = 0; i <= 400; i++) { float v = i < 300 ? 200 : Math.Max(60, 200 - (i - 300) * 2f); if (i > 0) z += v * .05f; k.Samples.Add(new Sample { T = i * .05f, Pos = new Vec3(0, 500, z - (lag && i >= 100 ? 2.5f : 0)), Rot = Quat.Identity }); } return k; }
            float Jerk(Track k) { float most = 0; for (float t = 2; t < 18; t += 1 / 60f) { var a = k.At(t - 1 / 60f).Pos; var b = k.At(t).Pos; var c = k.At(t + 1 / 60f).Pos; most = Math.Max(most, (c - b - (b - a)).Length); } return most; }
            var held = Flies(true); float before = Jerk(held); int n = Hiccups.Smooth(held); Check(n == 1 && before > .4f && Jerk(held) < .06f, $"a skipped step is smoothed ({n}: {before:0.00} to {Jerk(held):0.000} m)");
            Check(Vec3.Distance(held.At(1).Pos, Flies(true).At(1).Pos) < .001f && Vec3.Distance(held.At(12).Pos, Flies(true).At(12).Pos) < .001f, "only near the step"); Check(Hiccups.Smooth(Flies(false)) == 0, "braking is left alone");
        }
        // Nuclear explosions: recorded exactly, and nothing on screen goes before them.
        {
            MemoryStream Bomb(bool armed)
            {
                var file = new MemoryStream(); using var w = new ReplayWriter(file, "Heartland", "", "Pilot", "t", DateTime.UtcNow); w.SetClock(0); w.AddRazed(new Vec3(5, 6, 7));
                int a = w.AddTrack(1, UnitKind.Aircraft, 30, "A", "Darkreach", "SFB", "darkreach", "x", "Pilot"), b = w.AddTrack(2, UnitKind.Building, 40, "B", "Depot", "", "depot", "y", ""), m = -1;
                for (int i = 0; i <= 2400; i++)
                {
                    float t = i * .05f; w.SetClock(t); w.AddSample(a, new Vec3(200 * t, 6000, 0), Euler(0, 90, 0), 0); w.AddSample(b, new Vec3(12000, 0, 0), Quat.Identity, t >= 62 && t < 100 ? SampleFlags.Disabled : 0); if (i == 1240) w.MarkDestroyed(b);
                    if (i == 600) { m = w.AddTrack(3, UnitKind.Missile, 4, "", "ALND-4", "", "nuke", "x", ""); w.SetLinks(m, a, -1); }
                    if (i >= 600 && i < 1200) w.AddSample(m, new Vec3(6000 + 200 * (t - 30), 6000 - 6000 * (t - 30) / 30, 0), Euler(-45, 90, 0), 0);
                    if (i == 1200) { w.AddDetonation(new Detonation { Missile = m, Place = new Vec3(12000, 3, 0), Normal = new Vec3(0, 1, 0), Armed = armed, HitGround = true }); w.MarkRemoved(m); } if (i == 1230) w.AddRazed(new Vec3(12100, 1, 20));
                }
                return file;
            }
            var r = ReplayFile.Load(new MemoryStream(Bomb(true).ToArray())); Check(r.Format == 13 && r.Detonations.Count == 1 && r.Razed.Count == 2 && r.Complete, "detonations and fallen houses are in the file");
            var d = r.Detonations[0]; Check(d.Armed && d.HitGround && !d.HitArmor && Math.Abs(d.T - 60) < .06f && Vec3.Distance(d.Place, new Vec3(12000, 3, 0)) < .01f && r.Tracks[d.Missile].ModelKey == "nuke", "with everything about them"); Check(r.Razed[0].T == 0 && Math.Abs(r.Razed[1].T - 61.5f) < .06f, "and when");
            var depot = r.Tracks[1]; Check(!depot.LiesAt(61) && depot.LiesAt(63) && depot.LiesAt(90) && !depot.LiesAt(105), "a building that is repaired stands again");
            var study = Analysis.Of(r); var shot = study.Shots.Single(); shot.Burst = d.T; shot.BurstAt = d.Place; shot.Yield = 2e7f; var view = Strike.Of(shot, shot.Yield);
            Check(view != null && view.Room > 1900 && view.Room < 3000 && view.To > d.T + 17, "seen from far away, for long"); view.Choose(new Vec3(5, 0, 0), (x, y) => true); Check(Vec3.Distance(view.Place(60, view.Side, 1), d.Place) > 1900, "outside the fireball");
            Check(view.Blow(61, 3200) == 0 && view.Blow(69.5f, 3200) > .3f, "the blow comes with the shock wave");
            foreach (var star in new[] { null, r.Tracks[0] })
            {
                var film = Director.Plan(r, study, new DirectorOptions { Dynamic = true, Impact = true, Star = star }); var at = film.Where(c => c.Start <= 59.5f && c.End > 75).ToList(); Check(at.Count == 1 && at[0].Camera == CameraKind.Impact && at[0].Shot == shot, "the director stays with a nuclear explosion");
                for (int i = 1; i < film.Count; i++) if (Math.Abs(film[i].Start - film[i - 1].End) > .02f) Check(false, $"no gap in the film at {film[i].Start:0.0}");
            }
            Check(!ReplayFile.Load(new MemoryStream(Bomb(false).ToArray())).Detonations[0].Armed, "a warhead that only breaks is told apart");
        }
        // A player who gets out and takes another aircraft, and one who is shot down.
        {
            Track Life(int n, float from, float to, float dead) { var k = new Track { Index = n, Kind = UnitKind.Aircraft, Size = 15, Side = "A", Player = "P", DestroyedAt = dead }; for (float t = from; t <= to + 0.01f; t += 0.25f) k.Samples.Add(new Sample { T = t, Pos = new Vec3(n * 5000, 1000, 150 * t), Rot = Quat.Identity }); return k; }
            var match = new Recording { Duration = 200 }; match.Tracks.Add(Life(0, 5, 20, float.NaN)); match.Tracks.Add(Life(1, 40, 100, 95)); match.Tracks.Add(Life(2, 99, 200, float.NaN)); var bystander = Life(3, 0, 200, float.NaN); bystander.Player = ""; match.Tracks.Add(bystander);
            var lives = Lives.Of(match, match.Tracks[2]); Check(lives.Count == 3 && lives[0].Index == 0 && Lives.Of(match, bystander).Count == 1, "every aircraft of one player");
            Check(Lives.Now(lives, 10).Index == 0 && Lives.Now(lives, 30).Index == 0 && Lives.Now(lives, 41).Index == 1, "the camera goes to the next aircraft when it appears"); Check(Lives.Now(lives, 101).Index == 1 && Lives.Now(lives, 104).Index == 2 && Lives.Now(lives, 0).Index == 0, "but stays with a wreck for eight seconds");
            foreach (var star in lives)
            {
                var film = Director.Plan(match, Analysis.Of(match), new DirectorOptions { Dynamic = true, Star = star });
                Check(!film.Any(c => c.Subject.Index == 0 && c.End > 36), "the director leaves an aircraft that was left behind"); Check(film.Any(c => Math.Abs(c.Start - 40) < .1f && c.Subject.Index == 1), "and is there when the next one takes off");
                Check(film.Where(c => c.Start > 104).All(c => c.Subject.Index == 2), "the third one as well"); for (int i = 1; i < film.Count; i++) if (Math.Abs(film[i].Start - film[i - 1].End) > .02f) Check(false, $"no gap in the film at {film[i].Start:0.0}");
            }
        }
        // A small jet beside a big transport: a picture with room for both would lose the jet.
        {
            Track Beside(int n, float x, float size) { var k = new Track { Index = n, Kind = UnitKind.Aircraft, Size = size, Side = "A" }; for (float t = 0; t <= 30; t += 0.25f) k.Samples.Add(new Sample { T = t, Pos = new Vec3(x, 1000, 150 * t), Rot = Quat.Identity }); return k; }
            var pair = new Recording { Duration = 30 }; pair.Tracks.Add(Beside(0, 0, 13)); pair.Tracks.Add(Beside(1, 111, 75)); var wide = Formation.Of(pair, pair.Tracks[0], 5, 14); float room = wide.Room(8, out var mid); Check(room <= 65.1f && mid.X > 25 && mid.X < room - 6, $"a jet beside a big transport: both in the picture, but close, found {room} at {mid.X}");
            pair.Tracks[1] = Beside(1, 60, 13); room = Formation.Of(pair, pair.Tracks[0], 5, 14).Room(8, out mid); Check(Math.Abs(mid.X - 30) < .1 && room < 37, "two jets close together are one picture");
        }
        Check(!new DirectorOptions().Angles.Contains(CameraKind.Chase) && new DirectorOptions().Angles.Contains(CameraKind.Nose), "the director uses Nose and not Chase unless told otherwise");
        // Pieces of a wreck are written down more often than the snapshots, at uneven times.
        {
            var file = new MemoryStream(); using (var w = new ReplayWriter(file, "M", "X", "", "t", DateTime.UtcNow))
            {
                w.SetClock(0); int a = w.AddTrack(1, UnitKind.Aircraft, 15, "a", "a", "a", "a", "A", ""); int p = -1; float next = 0;
                for (int f = 0; f < 600; f++) { float t = f / 60f; bool snap = t >= next; if (snap) next += 0.05f; bool shakes = t >= 3 && t < 5; if (!snap && !(shakes && f % 2 == 0)) continue; w.SetClock(t); w.AddSample(a, new Vec3(0, 500, 200 * t), Quat.Identity, 0); if (t >= 3) { if (p < 0) { p = w.AddPiece(a, "wing"); w.SetPiece(a, p, 0, true, false, false); } w.AddPieceSample(a, p, new Vec3(0, 500 - 4.9f * (t - 3) * (t - 3), 600 + 180 * (t - 3)), Euler(0, 0, 500 * (t - 3))); } }
            }
            var piece = ReplayFile.Load(new MemoryStream(file.ToArray())).Tracks[0].Pieces[0]; float off = 0, turned = 0; Check(Math.Abs(piece.Path.Start - 3) < .02f && piece.FliesAt(3.01f), "a piece moves from the moment it breaks off");
            for (float t = 3.05f; t < 4.9f; t += 0.007f) { var at = piece.Path.At(t); off = Math.Max(off, Vec3.Distance(at.Pos, new Vec3(0, 500 - 4.9f * (t - 3) * (t - 3), 600 + 180 * (t - 3)))); turned = Math.Max(turned, Quat.AngleDegrees(at.Rot, Euler(0, 0, 500 * (t - 3)))); }
            Check(off < .1f && turned < 2f, $"and tumbles smoothly ({off:0.00} m, {turned:0.0} degrees off)");
        }
        // A friend's missile is shown sixty metres late, and the game says exactly where it went off.
        {
            var late = new Recording { Duration = 20 }; var m = new Track { Index = 0, Kind = UnitKind.Missile, DestroyedAt = 10.1f, RemovedAt = 10.2f }; late.Tracks.Add(m);
            for (float t = 0; t < 10.15f; t += 0.05f) m.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 5000, 1000 * t - 60), Rot = Quat.Identity });
            late.Detonations.Add(new Detonation { T = 10.03f, Missile = 0, Place = new Vec3(5, 5000, 10030) }); int moved = Arrival.Fit(late); float most = 0, least = 9999; for (float t = 1; t < 10; t += 0.05f) { float v = Vec3.Distance(m.At(t + 0.05f).Pos, m.At(t).Pos) / 0.05f; most = Math.Max(most, v); least = Math.Min(least, v); }
            Check(moved == 1 && Vec3.Distance(m.At(10.03f).Pos, new Vec3(5, 5000, 10030)) < .1f && Math.Abs(m.DestroyedAt - 10.03f) < 1e-3 && m.LastSample <= 10.031f, "a missile ends where it went off");
            Check(most < 1130 && least > 990 && Vec3.Distance(m.At(2).Pos, new Vec3(0, 5000, 1940)) < .1f, $"without a jump ({least:0} to {most:0} m/s)");
            var wild = new Recording(); var w = new Track { Kind = UnitKind.Missile }; for (float t = 0; t < 5; t += 0.05f) w.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 0, 300 * t), Rot = Quat.Identity }); wild.Tracks.Add(w); wild.Detonations.Add(new Detonation { T = 4.97f, Missile = 0, Place = new Vec3(0, 0, 9000) }); Arrival.Fit(wild); Near(w.At(4.9f).Pos.Z, 1470, 1, "one that is far off for another reason stays where it was");
        }
        // The voice in the cockpit.
        {
            var k = new Track { Index = 0, Kind = UnitKind.Aircraft }; float z = 0;
            for (float t = 0; t <= 60; t += 0.05f) { float v = t < 20 ? 100 : t < 40 ? 200 : 350; z += v * 0.05f; k.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 1000, z), Rot = Euler(t > 10 && t < 12 || t > 13 && t < 14 ? 20 : 3, 0, 0), Flags = t < 30 ? SampleFlags.GearDown : 0 }); }
            k.States.Add(new Status { T = 1, Fuel = .5f }); k.States.Add(new Status { T = 50, Fuel = .09f }); k.States.Add(new Status { T = 51, Fuel = .08f });
            var piece = new Piece { Name = "engine_L#0" }; piece.States.Add(new Piece.State { T = 52, Health = 60 }); piece.States.Add(new Piece.State { T = 55, Health = 10 }); k.Pieces.Add(piece);
            var limits = new Callouts.Limits { StallAngle = 15, Overspeed = 340, GearSpeed = 139, Fuel = 10, Fold = 3 }; var e = new Callouts.Engine(); e.Needs.Add(("engine_L#0", 1, 30)); limits.Engines.Add(e); var other = new Callouts.Engine { Sums = true }; other.Needs.Add(("engine_L#0", 1.5f, 80)); limits.Engines.Add(other); var fine = new Callouts.Engine(); fine.Needs.Add(("engine_R#0", 1, 30)); limits.Engines.Add(fine);
            var c = new Callouts(k, limits); string said = string.Join(" ", c.Calls.Select(x => x.Voice + "@" + x.T.ToString("0"))); Check(said == "Stall@10 RaiseGear@20 Overspeed@40 LowFuel@50 Engine@55 Engine@55", "the voice speaks when the game's would: " + said);
            Check(c.Horn.Count == 2 && c.Sounds(11) && !c.Sounds(12.5f) && c.Sounds(13.5f), "and the horn sounds for as long as the wing stalls"); Check(new Callouts(k, new Callouts.Limits()).Calls.Count == 0, "without limits it says nothing");
            Near(Callouts.Attack(k.At(5)), 3, .1, "angle of attack");
            float Loud(float hertz, int from) { var d = new float[48000]; for (int i = 0; i < d.Length; i++) d[i] = .3f * (float)Math.Sin(i * hertz * 2 * Math.PI / 48000); new Radio().Work(d, 1, 48000, 1f); Check(d.All(x => Math.Abs(x) < 1.6f), "no blast"); return (float)Math.Sqrt(d.Skip(from).Average(x => (double)x * x)); }
            float mid = Loud(1200, 9000), low = Loud(90, 9000), high = Loud(12000, 9000); Check(mid > .15f && mid < .45f && low < mid * .5f && high < mid * .35f, $"an intercom has no lows and no highs ({low:0.00} {mid:0.00} {high:0.00})"); var quiet = new float[4800]; new Radio().Work(quiet, 2, 48000, 1f); Check(quiet.All(x => x == 0), "and is silent when nobody speaks");
        }
        // New in 0.10.0: several targets, debris that takes less room, cameras of the player's own.
        {
            var m = new MemoryStream(); var w = new ReplayWriter(m, "map", "", "", "", DateTime.UtcNow); for (int i = 0; i < 4; i++) w.AddTrack((uint)i, i == 3 ? UnitKind.Missile : UnitKind.Aircraft, 15, "u" + i, "", "", "", i == 0 ? "A" : "B", "");
            w.SetClock(0.05f); int part = w.AddPiece(1, "wing");
            float Tumble(float t) => 40 * t; Vec3 Falls(float t) => new Vec3(80 * t, 3000 - 4.9f * t * t, 200 * t); int kept = 0, all = 0;
            for (int i = 1; i < 400; i++)
            {
                float t = i * 0.05f; w.SetClock(t); for (int k = 0; k < 4; k++) w.AddSample(k, new Vec3(k * 100 + (float)Math.Sin(t) * 20, 2000 + 3 * t, 200 * t), Euler(10 * (float)Math.Sin(t), 5 * t, 0), 0);
                all++; if (w.AddPieceSample(1, part, Falls(t), Euler(Tumble(t), 0, 0))) kept++;
                if (i == 100) { w.SetPicks(0, new System.Collections.Generic.List<int> { 2, 1 }); w.SetAim(0, 2); w.SetPicks(0, new System.Collections.Generic.List<int> { 2, 1 }); } if (i == 200) { w.SetPicks(0, new System.Collections.Generic.List<int> { 1 }); w.SetAim(0, 1); } if (i == 300) { w.SetPicks(0, new System.Collections.Generic.List<int>()); w.SetAim(0, -1); }
            }
            w.Dispose(); var r = ReplayFile.Load(new MemoryStream(m.ToArray())); float off = 0, turned = 0, unit = 0;
            for (float t = 0.2f; t < 19.5f; t += 0.013f) { var p = r.Tracks[1].Pieces[0].Path.At(t); off = Math.Max(off, Vec3.Distance(p.Pos, Falls(t))); turned = Math.Max(turned, Quat.AngleDegrees(p.Rot, Euler(Tumble(t), 0, 0))); unit = Math.Max(unit, Vec3.Distance(r.Tracks[2].At(t).Pos, new Vec3(200 + (float)Math.Sin(t) * 20, 2000 + 3 * t, 200 * t))); }
            Check(r.Complete && kept < all * 0.6f && kept > all * 0.2f, $"debris takes less room ({kept} of {all} places kept)"); Check(off < .05f && turned < 1f, $"and still falls the same way ({off:0.000} m, {turned:0.00} degrees)"); Check(unit < .02f, $"an aircraft keeps every place ({unit:0.000} m)");
            Check(r.Tracks[0].Picks.Count == 3, "a selection is written once"); var a = Analysis.Of(r); string Who(float t) => string.Join(" ", a.TargetsOf(r, r.Tracks[0], t).Select(x => x.Index));
            Check(Who(4) == "" && Who(6) == "2 1" && Who(12) == "1" && Who(19.5f) == "", $"all selected targets, the first one first ('{Who(4)}' '{Who(6)}' '{Who(12)}' '{Who(19.5f)}')");
            // A file that breaks off, and one with a damaged block, still open up to there.
            var cut = ReplayFile.Load(new MemoryStream(m.ToArray(), 0, (int)m.ToArray().Length / 2)); Check(!cut.Complete && cut.Tracks[2].LastSample > 5 && cut.Tracks[2].LastSample < 15, "half a file is half a replay");
            Track Go(Func<float, Vec3> way, int index) { var k = new Track { Index = index, Kind = UnitKind.Aircraft }; for (float t = 0; t < 10; t += .05f) k.Samples.Add(new Sample { T = t, Pos = way(t), Rot = Quat.Identity }); return k; }
            var old = new Recording { Duration = 10 }; for (int i = 0; i < 3; i++) { int n = i; old.Tracks.Add(Go(t => new Vec3(n * 50, 1000, 200 * t), i)); } foreach (int foe in new[] { 1, 2 }) { var shot = Go(t => new Vec3(foe * 20, 1000, 250 * t - 600), 2 + foe); shot.Kind = UnitKind.Missile; shot.Owner = 0; shot.Target = foe; shot.Locks.Add(new System.Collections.Generic.KeyValuePair<float, int>(0, foe)); old.Tracks.Add(shot); }
            Check(Analysis.Of(old).TargetsOf(old, old.Tracks[0], 3).Count == 2, "an older recording knows both from the missiles that are after them");
        }
        {
            var g = Cluster.Of(new (float, float)[] { (100, 100), (500, 500), (130, 90), (900, 100), (240, 100) }, 120, 60); Check(g.Count == 3 && g[0].SequenceEqual(new[] { 0, 2, 4 }) && g[1].SequenceEqual(new[] { 1 }), "marks that touch are one group, also over a third one"); Check(Cluster.Of(new (float, float)[0], 9, 9).Count == 0, "no marks, no groups");
            Near(Cluster.Room(new (float, float)[] { (0, 0), (30, 5) }, 0, 20, 6), 13.5, .01, "boxes shrink to stay apart"); Near(Cluster.Room(new (float, float)[] { (0, 0), (3, 0) }, 0, 20, 6), 6, .01, "but not to nothing");
            var mine = new System.Collections.Generic.List<Mount> { new Mount { Name = "Left\twing", MadeOn = "FS-12", At = new Vec3(-4.25f, 1.5f, -2), Turn = Euler(5, 30, 0), Lens = 70 }, new Mount { Name = "Tail" } }; var back = Mounts.Read(Mounts.Write(mine).Concat(new[] { "junk", "a\tb\tx\t0\t0\t0\t0\t0\t1\t50", "" }));
            Check(back.Count == 2 && back[0].Name == "Left wing" && back[0].At.X == -4.25f && Quat.AngleDegrees(back[0].Turn, mine[0].Turn) < .01 && back[0].Lens == 70, "saved cameras come back as they were, and junk is skipped");
            Check(Mounts.Unused(mine, "tail") == "tail 2" && Mounts.Unused(mine, "Tail", mine[1]) == "Tail" && Mounts.Unused(mine, "  ") == "Camera" && Mounts.Unused(mine, "#1") == "1", "every camera has a name of its own");
        }
        // Players on other computers: their aircraft jump a few metres along their way, and nobody else is touched.
        {
            Track Friend(bool shaken) { var dice = new Random(7); var k = new Track { Kind = UnitKind.Aircraft, Size = 15 }; for (int i = 0; i <= 400; i++) { float t = i * 0.1f, v = 220 * t + 1.5f * t * t + (shaken ? (float)(dice.NextDouble() - .5) * 6f : 0f); k.Samples.Add(new Sample { T = t, Pos = new Vec3(40 * (float)Math.Sin(t * .3f), 2000, v), Rot = new Quat(0, 0, 0, 1) }); } return k; }
            float Worst(Track k) { float w = 0f; foreach (var s in k.Samples) if (s.T > .5f && s.T < 39.5f) w = Math.Max(w, Math.Abs(s.Pos.Z - 220 * s.T - 1.5f * s.T * s.T)); return w; }
            var calm = Friend(false); var before = calm.Samples.Select(s => s.Pos.Z).ToArray(); Check(!Relayed.Smooth(calm) && calm.Samples.Select(s => s.Pos.Z).SequenceEqual(before), "an even flight is left as it is");
            var far = Friend(true); float was = Worst(far); var first = far.Samples[0].Pos; Check(Relayed.Smooth(far) && Worst(far) < was * .7f, $"a flight from the network is steadied ({was:0.0} m off, then {Worst(far):0.0})"); Check(Vec3.Distance(first, far.Samples[0].Pos) < .01f, "its first place stays"); Check(far.Samples.All(s => Math.Abs(s.Pos.X - 40 * (float)Math.Sin(s.T * .3f)) < 1.5f), "and to the side it hardly moves");
            var hit = Friend(true); hit.DestroyedAt = 20f; Relayed.Smooth(hit); Check(hit.Samples.All(s => !float.IsNaN(s.Pos.Z)), "also when it is shot down");
        }
        // Doors of weapon bays and cargo ramps.
        {
            KeyValuePair<float, byte[]> At(float t, int bits) => new KeyValuePair<float, byte[]>(t, new[] { (byte)bits });
            var k = new Track { Kind = UnitKind.Aircraft }; foreach (var x in new[] { At(0, 0), At(5, 1), At(5.4f, 5), At(20, 7) }) k.Spent.Add(x);
            var open = Bays.Fired(k, new[] { (0, .3f), (2, .3f) }, 2f); Check(open.Count == 1 && Bays.Within(open, 4.8f) && Bays.Within(open, 6.8f) && !Bays.Within(open, 4f) && !Bays.Within(open, 7.5f), "two weapons right after each other leave through one open door"); Check(!Bays.Within(open, 20), "the door of another weapon stays out of it");
            k.Doors.Add(At(3, 2)); k.Doors.Add(At(6, 0)); k.Doors.Add(At(9, 2)); var said = Bays.Said(k, 1); Check(said.Count == 2 && said[0] == (3f, 6f) && Bays.Within(said, 500) && Bays.Said(k, 0).Count == 0 && Bays.Said(k, 30).Count == 0, "a recording says when a door was open");
            var rec7 = new Recording(); Track Plane(string name, int n, UnitKind kind, float z, float start) { var x = new Track { Kind = kind, ModelKey = name, Index = n }; for (float t = start; t < 40; t += .1f) x.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 500, z + 100 * t), Rot = new Quat(0, 0, 0, 1) }); rec7.Tracks.Add(x); return x; }
            var jet = Plane("CargoJet1", 0, UnitKind.Aircraft, 0, 0); Plane("Truck", 1, UnitKind.Vehicle, -20, 12); Plane("Truck", 2, UnitKind.Vehicle, -900, 15); Plane("pilotDismounted", 3, UnitKind.Vehicle, -5, 17); var drops = Bays.Drops(rec7, jet); Check(drops.Count == 1 && Math.Abs(drops[0] - 12) < .01, "a drop is a vehicle that appears right behind the ramp: " + drops.Count);
            var ramp = Bays.Ramp(jet, drops, 2f, 3f); Check(ramp.Count == 1 && ramp[0].From < 9f && ramp[0].To >= 15f, "the ramp opens before it and stays open for a while");
            var file = new MemoryStream(); using (var w = new ReplayWriter(file, "m", "", "", "", DateTime.UtcNow)) { int a = w.AddTrack(1, UnitKind.Aircraft, 15, "a", "a", "a", "a", "x", ""); for (int i = 0; i < 60; i++) { w.SetClock(i * .1f); w.AddSample(a, new Vec3(0, 900, i * 10), new Quat(0, 0, 0, 1), 0); w.SetDoors(a, new[] { (byte)(i >= 20 && i < 40 ? 1 : 0), (byte)0 }); } }
            var back = ReplayFile.Load(new MemoryStream(file.ToArray())); var held = Bays.Said(back.Tracks[0], 0); Check(back.Format == 13 && back.Tracks[0].Doors.Count == 2 && held.Count == 1 && Math.Abs(held[0].From - 2) < .02 && Math.Abs(held[0].To - 4) < .02, "and it is still there after saving, written only when it changes");
            var door = new Servo(); float up = 0, down = 0; for (float t = 0; t < 12; t += .05f) { float at = door.At(t, 1f, 1f, x => x > 1 && x < 6 ? 1 : 0, .25f); if (t > 1.45f && t < 1.55f) up = at; if (t > 7.95f && t < 8.05f) down = at; } Check(up > .35f && up < .6f && down > .4f && down < .6f, $"a door closes at its own speed ({up:0.00} up, {down:0.00} down)");
        }
        // The camera of the impact view stands beside the way of the target.
        {
            var target = new Track { Kind = UnitKind.Aircraft, Size = 15, Index = 0 }; var missile = new Track { Kind = UnitKind.Missile, Size = 3, Index = 1 }; for (float t = 0; t <= 12; t += .1f) { target.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 7000, 250 * t), Rot = new Quat(0, 0, 0, 1) }); missile.Samples.Add(new Sample { T = t, Pos = new Vec3(0, 7000, 250 * t - 80 * (10 - t)), Rot = new Quat(0, 0, 0, 1) }); }
            var strike = Strike.Of(new Shot { Weapon = missile, Target = target, Launch = 1, End = 10, Result = ShotResult.Kill }, 50f); foreach (var side in new[] { new Vec3(1, .2f, 0), new Vec3(0, 0, 1), new Vec3(0, 0, -1), new Vec3(-.6f, .1f, .8f) }) { var at = strike.Beside(side, 1f); float past = (float)Math.Sqrt(at.X * at.X + (at.Y - 7000) * (at.Y - 7000)); Check(past > 15 && past < 600, $"it stands {past:0} m beside the way, whatever side was asked for"); }
        }
        // The breath keeps up with the picture without starting anew.
        {
            Near(Breath.Tempo(1f, 0f), 1f, .001, "normal speed"); Check(Breath.Tempo(1f, .3f) < 1f && Breath.Tempo(1f, -.3f) > 1f && Breath.Tempo(1f, 9f) > .92f, "a little slower when ahead, a little faster when behind"); Near(Breath.Tempo(.3f, 0f), .3f, .001, "as slow as the picture at a hit");
            // A film with stumbles and slow motion: how often does a breath have to start again half way?
            int cuts = 0; double heard = 0, time = 0; var dice = new Random(3); for (int i = 0; i < 60 * 60; i++) { double real = dice.Next(90) == 0 ? .16 : 1 / 60.0; float pace = i % 900 < 180 ? .3f : 1f; time += Math.Min(real, .1) * pace; heard += real * Breath.Tempo(pace, (float)(heard - time)); if (Math.Abs(heard - time) > Breath.Apart) { cuts++; heard = time; } } Check(cuts == 0, $"no breath is cut off ({cuts} times)");
        }
        // A sound file of the player's own.
        {
            string path = Path.GetTempFileName(); using (var o = new BinaryWriter(File.Create(path))) { void W(string t) => o.Write(System.Text.Encoding.ASCII.GetBytes(t)); W("RIFF"); o.Write(36 + 8); W("WAVE"); W("LIST"); o.Write(2); o.Write((short)0); W("fmt "); o.Write(16); o.Write((short)1); o.Write((short)2); o.Write(44100); o.Write(176400); o.Write((short)4); o.Write((short)16); W("data"); o.Write(8); foreach (short v in new short[] { 16384, 16384, -32768, 0 }) o.Write(v); }
            var wave = WaveFile.Load(File.OpenRead(path), out int rate); Check(rate == 44100 && wave.Length == 2 && Math.Abs(wave[0] - .5f) < 1e-4 && Math.Abs(wave[1] + .5f) < 1e-4, "a WAV file is read"); File.WriteAllText(path, "hello there, not a sound"); bool refused = false; try { WaveFile.Load(File.OpenRead(path), out _); } catch (Exception) { refused = true; } Check(refused, "and something else is refused"); File.Delete(path);
        }
        double Skew(float[] v, out double crest) { double m = v.Average(x => (double)x), sd = Math.Sqrt(v.Average(x => (x - m) * (x - m))); crest = v.Max(x => Math.Abs(x)) / sd; return v.Average(x => Math.Pow((x - m) / sd, 3)); }
        // What tells a crackle from wind: sharp peaks to one side, far above the rest.
        foreach (bool distant in new[] { false, true }) Check(Skew(Noise.Crackle(24000, 9f, distant, 61), out double tall) > .8 && tall > 7, "the afterburner crackles" + (distant ? " from afar" : "")); Check(Math.Abs(Skew(Noise.Wind(24000, 9f, 1), out _)) < .4, "and wind does not");

        foreach (var noise in new[] { Noise.Blow(24000, 2.6f, 3), Noise.Static(24000, 7f, 21) }) Check(noise.Max(x => Math.Abs(x)) <= 1f && noise.Any(x => Math.Abs(x) > .8f) && !noise.Any(float.IsNaN), "made sounds use the whole range");
    }
}
