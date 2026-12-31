using System;
using System.Collections.Generic;
using System.Linq;

namespace Debrief.Core
{
    /// <summary>
    /// A television crew on the ground. It stands somewhere with a free view, finds the aircraft with a wide lens and zooms in on it.
    /// When something is fired it swings over to that and stays with it until it hits, if the place of the hit can be seen from a
    /// place where a crew could stand. Where it stands and what it films follows from the recording alone, so every moment always
    /// looks the same, also paused or backwards.
    /// </summary>
    public sealed class Telecast
    {
        /// <summary>What the crew needs to know about the map.</summary>
        public sealed class Land
        {
            /// <summary>The height of whatever one can stand on.</summary>
            public Func<float, float, float> Height = (x, z) => 0f;
            /// <summary>Whether nothing is between a camera and a place. The last number is how close to that place no longer matters.</summary>
            public Func<Vec3, Vec3, float, bool> Sees = (from, to, near) => true;
            /// <summary>Flat roofs of buildings, which make good places to stand.</summary>
            public List<Vec3> Roofs = new List<Vec3>();
            /// <summary>Whether a camera cannot stand here.</summary>
            public Func<Vec3, bool> Taken = at => false;
        }

        /// <summary>One place to stand, for some time. With a shot it also looks at what was fired.</summary>
        public sealed class Stand
        {
            public float From, To; public Track Subject; public Shot Shot;
            /// <summary>Whether it starts with whoever fires, and whether it stays until the hit.</summary>
            public bool Launch, Hit;
            /// <summary>What else arrives at the same place while the crew is still there, in order of time.</summary>
            public List<Shot> More = new List<Shot>();
            public Vec3 Place;
            /// <summary>The ship on whose deck the crew stands, if it does, and where it stands there. It moves along with that.</summary>
            public Track Deck; public Vec3 Aboard;
            /// <summary>Where the camera is at a moment.</summary>
            public Vec3 Spot(float t) { if (Deck == null) return Place; var p = Deck.At(t); return p.Pos + p.Rot.Rotate(Aboard); }
            /// <summary>How much of what happens can be seen from here, 0 to 1. With too little of it another camera is better.</summary>
            public float Seen;
            /// <summary>Who flies together with the subject.</summary>
            public Formation Group;
            // For a hit it is worth missing half of the flight. When nothing happens, the aircraft itself is all there is to see.
            public bool Works => Seen >= (Shot != null ? 0.34f : 0.55f);
            /// <summary>When the crew leaves the wreck and turns back to whoever fired. Never: infinity.</summary>
            public float Back = float.PositiveInfinity;
            /// <summary>What the operator does from beginning to end, once it has been worked out.</summary>
            internal Frame[] Film; internal Vec3[] Goal; internal float[] Wish; internal int Ready;
            /// <summary>The stand before this one, when the crew has not moved since. Then it goes on filming without a cut.</summary>
            internal Stand Same;
        }

        /// <summary>A stretch of time, planned before anybody looks for a place to stand.</summary>
        public struct Piece { public float From, To; public Shot Shot; public bool Launch, Hit; /// <summary>Which piece of the plan its scene starts with. All pieces of a scene are filmed from one place, if that is possible.</summary>
            internal int Scene; }

        /// <summary>The camera at one step of its film: which way, and its lens.</summary>
        internal struct Frame { public Vec3 Way; public float Lens; }

        /// <summary>One picture: from where, which way, and what is filmed there.</summary>
        public struct View { public Stand Stand; public Vec3 Place, Way; public float Lens, Distance; public Track Main; public Vec3 At; }

        /// <summary>A flight up to this long is followed all the way. Of a longer one the start and the end are shown.</summary>
        public const float Whole = 20f;
        private const float Before = 2.5f, Start = 5.5f, Last = 8f, Stare = 3.4f, Return = 9f, Scenery = 40f, Apart = 450f, Tallest = 1.8f, Narrowest = 0.4f, Widest = 60f;
        private readonly Recording rec; private readonly Analysis analysis; private readonly Func<Shot, Strike> strikeOf; private readonly Land land;
        private readonly Dictionary<(Track, bool), List<Piece>> plans = new Dictionary<(Track, bool), List<Piece>>();
        private readonly Dictionary<Track, Downfall> downs;
        private readonly Dictionary<(Track, float, float, Shot), List<Stand>> stands = new Dictionary<(Track, float, float, Shot), List<Stand>>();

        public Telecast(Recording rec, Analysis analysis, Func<Shot, Strike> strikeOf, Land land)
        {
            this.rec = rec; this.analysis = analysis; this.strikeOf = strikeOf; downs = Downfall.All(Crash.All(rec));
            // Every question to the map is remembered until a place is found, so that the search can stop and go on later.
            this.land = new Land
            {
                Roofs = land.Roofs, Taken = land.Taken,
                Height = (x, z) => { if (heights.TryGetValue((x, z), out float h)) return h; Hurry(); return heights[(x, z)] = land.Height(x, z); },
                Sees = (a, b, near) => { var key = (a.X, a.Y, a.Z, b.X, b.Y, b.Z, near); if (sights.TryGetValue(key, out bool yes)) return yes; Hurry(); return sights[key] = land.Sees(a, b, near); }
            };
        }

        // ---- ahead of time ----

        private sealed class Later : Exception { }
        private readonly Dictionary<(float, float), float> heights = new Dictionary<(float, float), float>();
        private readonly Dictionary<(float, float, float, float, float, float, float), bool> sights = new Dictionary<(float, float, float, float, float, float, float), bool>();
        private System.Diagnostics.Stopwatch clock; private double limit;
        private void Hurry() { if (clock != null && clock.Elapsed.TotalMilliseconds > limit) throw new Later(); }

        /// <summary>
        /// Looks for the next place to stand while the one before is still on the screen, a few milliseconds at a time. Otherwise the
        /// picture would stop for a moment at every change.
        /// </summary>
        /// <param name="find">Asks for the stand that will be needed.</param>
        /// <returns>False when it needs more time.</returns>
        public bool Prepare(Func<Stand> find, double milliseconds)
        {
            limit = milliseconds; clock = System.Diagnostics.Stopwatch.StartNew();
            try { var s = find(); if (s.Works && s.Film == null) s.Film = Filmed(s); return true; }
            catch (Later) { return false; }
            finally { clock = null; }
        }

        // ---- when ----

        private float Ends(Shot s) => Math.Min(s.End, s.Weapon.LastSample);
        /// <summary>How long before a hit the crew waits for it. One without smoke cannot be seen coming.</summary>
        private float Long(Shot s) => Ends(s) - s.Burnt > Last ? 5f : Last;
        /// <summary>When the operator gives up on a weapon that has burnt out: there is nothing to see any more but sky.</summary>
        private static float Lost(Shot s) => Math.Max(s.Burnt + 1.2f, s.Launch + 2.8f);

        /// <summary>What to film of a unit from beginning to end: what it fires, and its own way in between.</summary>
        /// <param name="shots">Without them the crew stays with the unit, whatever it fires.</param>
        public List<Piece> Plan(Track k, bool shots = true)
        {
            if (plans.TryGetValue((k, shots), out var done)) return done;
            var wanted = new List<Piece>();
            foreach (var s in analysis.Shots)
            {
                if (!shots && s.Weapon != k) continue;
                if (s.Shooter != k && s.Weapon != k || s.Weapon.Samples.Count < 2) continue;
                float hit = Ends(s); var strike = strikeOf(s);
                if (s.Weapon == k) { if (strike != null) wanted.Add(new Piece { From = Math.Max(s.Launch, hit - Long(s)), To = strike.To, Shot = s, Hit = true }); continue; }
                if (strike != null && hit - s.Launch <= Whole) wanted.Add(new Piece { From = s.Launch - Before, To = strike.To, Shot = s, Launch = true, Hit = true });
                else
                {
                    wanted.Add(new Piece { From = s.Launch - Before, To = Math.Min(s.Launch + Start, hit + 1f), Shot = s, Launch = true });
                    if (strike != null) wanted.Add(new Piece { From = hit - Long(s), To = strike.To, Shot = s, Hit = true });
                }
            }
            // Several at the same target are one event. The crew stays with that place until the last one is in, and does not hurry
            // back into the sky for each of them.
            for (int i = 0; i < wanted.Count; i++) if (wanted[i].Hit) { var w = wanted[i]; var (_, last, until) = Salvo(w.Shot, w.To); w.To = w.Shot.Weapon == k ? until : Math.Min(until, last + Stare + 0.6f); wanted[i] = w; }
            var plan = new List<Piece>(); float from = Math.Max(0f, k.Start), at = from, end = Math.Max(rec.Duration, from + 1f);
            foreach (var w in wanted.OrderBy(w => w.From))
            {
                var p = w;
                if (p.From < at)
                {
                    // Still busy with the one before. A launch that is only just missed the start of can begin late; of any other the hit may still come.
                    if (p.Launch && p.Shot.Launch - 0.6f >= at) p.From = at;
                    else if (p.Hit && Ends(p.Shot) - 3f >= at) { p.Launch = false; p.From = Math.Max(at, Ends(p.Shot) - Long(p.Shot)); }
                    else continue;
                }
                GoBack(p.From); Quiet(plan, ref at, p.From); p.From = at; plan.Add(p); at = p.To;
            }
            GoBack(end); Quiet(plan, ref at, end);
            // Whoever fires again and again is still one scene. The crew does not pack up between two missiles.
            for (int i = 0, first = 0; i < plan.Count; i++)
            {
                if (plan[i].To - plan[first].From > Scenery || i - first > 5) first = i;
                var p = plan[i]; p.Scene = first; plan[i] = p;
            }
            return plans[(k, shots)] = plan;

            // When nothing else happens, the same crew stays and turns back to the aircraft.
            void GoBack(float free)
            {
                if (plan.Count == 0) return; var p = plan[plan.Count - 1]; if (!p.Hit || p.Shot.Weapon == k || free - p.To < 1.2f || !Returns(p.Shot)) return;
                p.To = free - p.To < Return + 3f ? free : p.To + Return; plan[plan.Count - 1] = p; at = p.To;
            }
        }

        /// <summary>What else hits the same place shortly after a shot, and until when that lasts.</summary>
        private (List<Shot> More, float Last, float Until) Salvo(Shot first, float until)
        {
            var more = new List<Shot>(); var one = strikeOf(first); float at = Ends(first), last = at; if (one == null) return (more, last, until);
            foreach (var s in analysis.Shots.OrderBy(Ends))
            {
                float hit = s.Weapon.Samples.Count < 2 ? 0f : Ends(s);
                if (s == first || hit < at || hit > Math.Max(until + 3f, last + 10f) || s.Shooter != first.Shooter && s.Target != first.Target) continue;
                var other = strikeOf(s); if (other == null || s.Target != first.Target && Vec3.Distance(other.Middle(hit), one.Middle(hit)) > 2600f) continue;
                more.Add(s); until = Math.Max(until, other.To); last = Math.Max(last, hit);
            }
            return (more, last, until);
        }

        /// <summary>Nothing is fired: a new place every now and then.</summary>
        private static void Quiet(List<Piece> plan, ref float at, float until)
        {
            float gap = until - at; if (gap <= 0.01f) return;
            // Too short to find anything: the piece before lasts a little longer.
            if (gap < 2.5f && plan.Count > 0) { var p = plan[plan.Count - 1]; p.To = until; plan[plan.Count - 1] = p; at = until; return; }
            int n = Math.Max(1, (int)Math.Round(gap / 17f)); float each = gap / n;
            for (int i = 0; i < n; i++) plan.Add(new Piece { From = at + i * each, To = i == n - 1 ? until : at + (i + 1) * each });
            at = until;
        }

        // ---- where ----

        /// <summary>Who stands where at a moment of the unit's own plan.</summary>
        public Stand At(Track k, float t, bool shots = true)
        {
            var plan = Plan(k, shots); int lo = 0, hi = plan.Count - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (plan[mid].From <= t) lo = mid; else hi = mid - 1; }
            List<Stand> all = null; for (int i = plan[lo].Scene; i <= lo; i++) all = Cover(k, plan[i], all?[all.Count - 1]);
            return Of(all, t);
        }

        /// <summary>The same for one shot of the director.</summary>
        public Stand At(Track k, float t, float from, float to, Shot shot, Formation group = null)
        {
            var all = Cover(k, new Piece { From = from, To = to, Shot = shot, Launch = shot != null && shot.Launch >= from, Hit = shot != null && strikeOf(shot) != null && Ends(shot) < to });
            // The film is made only when it is first shown, so this is still in time.
            if (group != null) foreach (var s in all) if (s.Group == null) s.Group = group;
            return Of(all, t);
        }

        private readonly Dictionary<(Track, float), Stand> kept = new Dictionary<(Track, float), Stand>();
        /// <summary>How long somebody who has been told to stay is counted on to stay. The next one after that takes over at the same place.</summary>
        private const float Patient = 90f;
        /// <summary>
        /// The live camera of a player: the unit's own plan, with or without what it fires, or one crew that stays where it is. The way it is asked here
        /// is the same while a shot is recorded and when it is played again, so both show the same.
        /// </summary>
        public Stand At(Track k, float t, Angle angle)
        {
            if (!angle.Stays || angle.Ride) return At(k, t, angle.Ride);
            float from = Math.Max(k.Start, Math.Min(angle.Since, Math.Max(k.Start, k.LastSample - 1f))); int n = Math.Max(0, (int)Math.Floor((t - from) / Patient)); var first = Keeps(k, from, from, null); for (int i = 1; i <= n; i++) first = Keeps(k, from + i * Patient, from, first); return first;
        }
        private Stand Keeps(Track k, float from, float since, Stand last)
        {
            if (kept.TryGetValue((k, from), out var s)) return s; float to = Math.Max(from + 1f, Math.Min(k.LastSample, from + Patient));
            if (last != null) s = new Stand { From = from, To = to, Subject = k, Place = last.Place, Deck = last.Deck, Aboard = last.Aboard, Seen = 1f, Same = last };
            // The next half minute decides where it is good to stand. What comes later is far away in any case.
            else { var here = Along(k, from, Math.Max(from + 1f, Math.Min(to, from + 20f))); heights.Clear(); sights.Clear(); s = new Stand { From = from, To = to, Subject = k, Place = here.Place, Deck = here.Deck, Aboard = here.Aboard, Seen = here.Seen }; }
            return kept[(k, from)] = s;
        }

        private static Stand Of(List<Stand> all, float t) { for (int i = all.Count - 1; i > 0; i--) if (t >= all[i].From) return all[i]; return all[0]; }

        /// <param name="stays">Where the crew stands already. It only moves when it has to.</param>
        private List<Stand> Cover(Track k, Piece p, Stand stays = null)
        {
            var key = (k, p.From, p.To, p.Shot); if (stands.TryGetValue(key, out var done)) return done;
            var all = new List<Stand>(); stay = stays;
            if (p.Shot == null) Stretch(all, k, p.From, p.To);
            else
            {
                float launch = p.Shot.Launch, hit = Ends(p.Shot);
                if (p.Launch && p.Hit)
                {
                    // One place that sees it all, or else one for each end of the flight.
                    var one = Watch(k, p.Shot, p.From, p.To, true, true);
                    if (one != null) Rest(all, one, k, p.To);
                    else
                    {
                        float split = Math.Max(launch + 2f, hit - 7f); var second = hit - split > 1.5f ? Watch(k, p.Shot, split, p.To, false, true) : null;
                        if (second != null)
                        {
                            var begin = Watch(k, p.Shot, p.From, split, true, false);
                            // Two places next to each other show the same thing twice. The one that sees the hit has to do then.
                            if (Vec3.Distance(begin.Place, second.Place) < Apart && land.Sees(second.Place, Up(p.Shot.Shooter ?? p.Shot.Weapon, launch), (p.Shot.Shooter ?? p.Shot.Weapon).Size * 0.6f + 3f)) { second.From = p.From; second.Launch = true; }
                            else { all.Add(begin); stay = null; }
                            Rest(all, second, k, p.To);
                        }
                        else Leave(all, k, p);
                    }
                }
                else if (p.Hit) { var one = Watch(k, p.Shot, p.From, p.To, false, true); if (one != null) Rest(all, one, k, p.To); else all.Add(Along(k, p.From, p.To)); }
                else all.Add(Watch(k, p.Shot, p.From, p.To, true, false));
            }
            stay = null; Turned(all, k);
            // A weapon that does not hit anything is let go of when its smoke ends, and the picture returns to whoever fired it.
            foreach (var s in all) if (s.Shot != null && !s.Hit && s.Shot.Shooter != null && s.Shot.Weapon != k && float.IsInfinity(s.Back) && s.To - Lost(s.Shot) > 1.5f) s.Back = Lost(s.Shot);
            heights.Clear(); sights.Clear();
            for (int i = 0; i < all.Count; i++) { var last = i > 0 ? all[i - 1] : stays; if (last != null && last.Works && all[i].Works && last.Deck == null && all[i].Deck == null && Vec3.Distance(last.Place, all[i].Place) < 0.5f) all[i].Same = last; }
            return stands[key] = all;
        }

        /// <summary>Adds a stand, and another one from the first of the later hits that cannot be seen from it.</summary>
        private void Rest(List<Stand> all, Stand s, Track k, float to)
        {
            all.Add(s); float last = Ends(s.Shot);
            for (int i = 0; i < s.More.Count; i++)
            {
                var m = s.More[i]; float hit = Ends(m); if (land.Sees(s.Place, strikeOf(m).Middle(hit) + new Vec3(0, 2, 0), (m.Target?.Size ?? 5f) * 0.6f + 5f)) { last = hit; continue; }
                float from = Math.Max(last + 2f, hit - 6f); var next = hit - from > 1.5f ? Watch(k, m, from, to, false, true) : null; if (next == null) { s.More.RemoveAt(i--); continue; }
                s.More.RemoveRange(i, s.More.Count - i); s.To = from; Rest(all, next, k, to); return;
            }
        }

        /// <summary>Decides whether the crew can turn back to the aircraft after the hit. If not, it leaves, and another one takes over.</summary>
        private void Turned(List<Stand> all, Track k)
        {
            var s = all[all.Count - 1]; var home = s.Shot?.Shooter; if (!s.Hit || home == null || home == s.Shot.Weapon) return;
            float leave = Ends(s.Shot); foreach (var m in s.More) leave = Math.Max(leave, Ends(m));
            // A film about the one that is shot down ends with its fall, and not with whoever fired.
            if (k == s.Shot.Target && k.DestroyedAt < s.To && k.DestroyedAt > Ends(s.Shot) - 1f) return;
            // Some fly on for seconds after the hit before they break up. Nobody turns away just before that.
            foreach (var m in s.More.Append(s.Shot)) if (m.Target != null && m.Target.DestroyedAt > Ends(m) && m.Target.DestroyedAt < Ends(m) + 8f) leave = Math.Max(leave, m.Target.DestroyedAt);
            // With little time left the wreck gets a shorter look, so that the way back to the aircraft still fits in.
            leave += Math.Max(1.6f, Math.Min(Stare, s.To - leave - 3.2f)); float left = s.To - leave; if (left < 2.4f || !Returns(s.Shot) && left < 7f) return;
            int seen = 0; foreach (float t in new[] { leave + 1.8f, leave + 1.8f + (left - 1.8f) * 0.5f, s.To - 0.2f })
                if (home.ExistsAt(t) && !(t >= home.DestroyedAt) && Vec3.Distance(s.Place, home.At(t).Pos) < 14000f && land.Sees(s.Place, Up(home, t), home.Size * 0.6f + 3f)) seen++;
            if (seen >= 2) { s.Back = leave; return; }
            if (left < 4f || k == s.Shot.Weapon) { if (seen == 1) s.Back = leave; return; }
            // A new place next to the old one is no change of view, only a jump.
            float to = s.To; var next = Along(k, leave + 0.6f, to); if (seen > 0 && Vec3.Distance(next.Place, s.Place) < Apart) { s.Back = leave; return; }
            s.To = leave + 0.6f; all.Add(next);
        }

        /// <summary>The hit cannot be seen from anywhere: the launch, and then back to whoever fired.</summary>
        private void Leave(List<Stand> all, Track k, Piece p)
        {
            float until = Math.Min(p.To, p.Shot.Launch + 4.5f); all.Add(Watch(k, p.Shot, p.From, until, true, false));
            if (p.To - until < 2.5f) { all[0].To = p.To; return; }
            int n = Math.Max(1, (int)Math.Round((p.To - until) / 12f)); float each = (p.To - until) / n;
            for (int i = 0; i < n; i++) all.Add(Along(k, until + i * each, until + (i + 1) * each));
        }

        private Stand stay;   // while a place is looked for: where the crew is already
        private struct Spot { public Vec3 At; public float Near, Weight; public bool Must; }

        /// <summary>
        /// Follows a unit through a stretch of time. Where it goes behind a hill or a wood for longer than a moment, the crew is somewhere else by then.
        /// </summary>
        private void Stretch(List<Stand> all, Track k, float from, float to, int left = 3)
        {
            var s = Along(k, from, to); all.Add(s); if (left == 0 || s.Deck != null || !s.Works) return;
            float near = k.Size * 0.6f + 3f, hidden = float.NaN;
            for (float t = from; t < to; t += 0.6f)
            {
                if (land.Sees(s.Place, Up(k, t), near)) { hidden = float.NaN; continue; }
                if (float.IsNaN(hidden)) hidden = t; if (t - hidden < 1f) continue;
                if (hidden - from < 4f || to - hidden < 4f) return;
                s.To = hidden - 0.2f; stay = null; Stretch(all, k, s.To, to, left - 1); return;
            }
        }

        /// <summary>Beside the way of a unit.</summary>
        private Stand Along(Track k, float from, float to)
        {
            var ship = Aboard(k, from, to); if (ship != null) return ship;
            var spots = new List<Spot>(); float near = k.Size * 0.6f + 3f;
            const int N = 16; for (int i = 0; i <= N; i++) spots.Add(new Spot { At = Up(k, from + (to - from) * i / N), Near = near, Weight = 1f });
            float speed = Vec3.Distance(spots[0].At, spots[N].At) / Math.Max(1f, to - from), room = Math.Max(35f, Math.Min(450f, k.Size * 4f + speed * 1.1f));
            var s = new Stand { From = from, To = to, Subject = k };
            Search(s, spots, new[] { spots[N / 2].At, spots[N * 7 / 10].At, spots[N * 3 / 10].At }, room, Math.Max(Math.Max(20f, k.Size * 2f), speed * 0.7f), default, 0f, float.PositiveInfinity);
            return s;
        }

        /// <summary>
        /// An aircraft that starts from a ship or lands on one is filmed from the deck. How high that is follows from the aircraft that stand on
        /// it, and where there is room from where they move: beside the way of this one, on the side of the middle of the ship.
        /// </summary>
        private Stand Aboard(Track k, float from, float to)
        {
            if (!k.IsFlyer) return null;
            foreach (var ship in rec.Tracks)
            {
                if (ship.Kind != UnitKind.Ship || ship.Size < 60f || ship.Samples.Count == 0) continue;
                // The first snapshot is a moment after the recording begins, and a shot that starts with the recording starts before it.
                float begin = Math.Max(from, Math.Max(ship.Start, k.Start)); if (begin > from + 1f && k.Start <= from || !ship.ExistsAt(begin) || !(Vec3.Distance(ship.At(begin).Pos, k.At(begin).Pos) < 3000f || Vec3.Distance(ship.At(to).Pos, k.At(to).Pos) < 3000f)) continue;
                bool Over(Vec3 p) => Math.Abs(p.Z) < ship.Size * 0.55f && Math.Abs(p.X) < ship.Size * 0.2f && p.Y > 1f && p.Y < 70f;
                // Somewhere around this time it stands there, or rolls so slowly that it cannot be flying.
                float deck = float.NaN;
                for (float t = Math.Max(k.Start, from - 20f); t < Math.Min(k.LastSample, to + 20f); t += 0.25f) { var p = On(ship, k, t); if (ship.ExistsAt(t) && Over(p) && (On(ship, k, t + 0.25f) - p).Length < 1f) { deck = p.Y; break; } }
                if (float.IsNaN(deck)) continue;
                var way = new List<Vec3>(); int steps = 0; for (float t = from; t <= to; t += 0.25f) { steps++; var p = On(ship, k, t); if (Over(p) && Math.Abs(p.Y - deck) < 1.5f) way.Add(p); }
                if (way.Count < 6 || way.Count < steps * 0.12f) continue;
                var others = rec.Tracks.Where(o => o != k && o != ship && (o.IsFlyer || o.Kind == UnitKind.Vehicle) && o.ExistsAt(begin) && Over(On(ship, o, begin))).Select(o => (On(ship, o, begin), o.Size)).ToList();
                float best = float.MinValue; var found = default(Vec3); int look = (int)(from * 7f) + k.Index * 13, n = 0;
                foreach (float u in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
                    foreach (float ahead in new[] { 0f, 14f, 28f })
                        foreach (float aside in new[] { 13f, -13f, 18f, -18f, 25f, -25f })
                        {
                            var middle = way[(int)(u * (way.Count - 1))]; var at = new Vec3(middle.X + aside, deck + 0.4f, middle.Z + ahead); n++;
                            if (Math.Abs(at.Z) > ship.Size * 0.42f || Math.Abs(at.X) > ship.Size * 0.08f) continue;
                            float near = way.Min(p => Vec3.Distance(p, at)); if (near < k.Size * 0.6f + 3f || others.Any(o => Vec3.Distance(o.Item1, at) < o.Item2 * 0.6f + 2f)) continue;
                            float score = -Math.Abs(near - k.Size - 4f) * 0.08f - Math.Abs(at.X) * 0.05f - Vec3.Distance(way[0], at) * 0.012f + 0.4f * Chance(look + n * 17); if (score > best) { best = score; found = at; }
                        }
                if (best == float.MinValue) continue;
                var s = new Stand { From = from, To = to, Subject = k, Deck = ship, Aboard = found, Seen = 1f }; s.Place = s.Spot(from); return s;
            }
            return null;
        }

        /// <summary>Where something is as a ship sees it: right, up, and towards the bow.</summary>
        private static Vec3 On(Track ship, Track k, float t) { var p = ship.At(t); return new Quat(-p.Rot.X, -p.Rot.Y, -p.Rot.Z, p.Rot.W).Rotate(k.At(t).Pos - p.Pos); }

        /// <summary>For something that is fired. Nothing when the hit is wanted and cannot be seen.</summary>
        private Stand Watch(Track k, Shot s, float from, float to, bool launch, bool hit)
        {
            var spots = new List<Spot>(); var w = s.Weapon; var shooter = s.Shooter ?? w; float near = shooter.Size * 0.6f + 3f, end = Ends(s); var strike = hit ? strikeOf(s) : null;
            Vec3 fired = Up(shooter, s.Launch), arrives = hit ? strike.Middle(end) + new Vec3(0, 2, 0) : Up(w, Math.Min(end, to)); float room;
            float first = launch ? s.Launch : from, last = hit ? end : Math.Min(end, to);
            if (launch) { spots.Add(new Spot { At = Up(shooter, Math.Max(from, s.Launch - 1.5f)), Near = near, Weight = 1f }); spots.Add(new Spot { At = fired, Near = near, Weight = 2f }); }
            foreach (float u in new[] { 0.15f, 0.4f, 0.7f, 0.95f }) spots.Add(new Spot { At = w.At(first + (last - first) * u).Pos, Near = 4f, Weight = 1f });
            var made = new Stand { From = from, To = to, Subject = k, Shot = s, Launch = launch, Hit = hit };
            if (hit) made.More = Salvo(s, strike.To).More.Where(x => Ends(x) < to).ToList();
            Vec3[] around;
            if (hit)
            {
                foreach (var m in made.More.Take(4)) spots.Add(new Spot { At = strikeOf(m).Middle(Ends(m)) + new Vec3(0, 2, 0), Near = (m.Target?.Size ?? 5f) * 0.6f + 5f, Weight = 1.5f });
                spots.Add(new Spot { At = arrives, Near = (s.Target?.Size ?? 5f) * 0.6f + 5f, Weight = 3f, Must = true });
                float apart = launch ? Vec3.Distance(fired, arrives) : 0f; room = Math.Max(strike.Room * 1.6f, launch ? Math.Min(2500f, apart * 0.35f) : 350f);
                around = launch ? new[] { arrives, (fired + arrives) * 0.5f, fired } : new[] { arrives };
                Search(made, spots, around, room, 25f, arrives, strike.Room * 1.15f, launch ? 7000f : float.PositiveInfinity);
                return made.Seen > 0f ? made : null;
            }
            float speed = shooter.At(s.Launch).Vel.Length; room = Math.Max(45f, Math.Min(450f, shooter.Size * 4f + speed * 1.1f));
            Search(made, spots, new[] { fired, spots[2].At }, room, Math.Max(Math.Max(20f, shooter.Size * 2f), speed * 0.7f), default, 0f, float.PositiveInfinity);
            return made;
        }

        /// <summary>
        /// Whether the crew turns back to whoever fired after this hit. About half of the time: always would be a habit, and people have
        /// those less than machines. The same shot always gets the same answer.
        /// </summary>
        public static bool Returns(Shot s) => Chance((int)(s.Launch * 10f) * 7 + s.Weapon.Index * 131 + 5) < 0.55f;

        private static Vec3 Up(Track k, float t) => k.At(t).Pos + new Vec3(0, Math.Max(1f, Math.Min(4f, k.Size * 0.12f)), 0);

        /// <summary>Tries many places around some middles, best looking first, and takes the one from where most can be seen.</summary>
        /// <param name="blast">Where something explodes, and how far away from it to stay.</param>
        /// <param name="reach">How far away anything may be, on top of its height.</param>
        private void Search(Stand s, List<Spot> spots, Vec3[] around, float room, float least, Vec3 blast, float clear, float reach)
        {
            var tries = new List<(float Score, Vec3 At)>(); int seed = (int)(s.From * 7f) + s.Subject.Index * 13;
            var going = (spots[spots.Count - 1].At - spots[0].At); going.Y = 0; going = going.Normalized;
            for (int c = 0; c < around.Length; c++)
                foreach (float far in new[] { 0.6f, 1f, 1.8f, 3.5f })
                    for (int i = 0; i < 16; i++)
                    {
                        double a = (i + 0.5 * (c & 1)) * Math.PI / 8; float x = around[c].X + (float)Math.Sin(a) * room * far, z = around[c].Z + (float)Math.Cos(a) * room * far;
                        float ground = land.Height(x, z); var at = new Vec3(x, Math.Max(0f, ground) + Tallest, z);
                        if (clear > 0f && Vec3.Distance(at, blast) < clear || land.Taken(at)) continue;
                        float nearest = float.MaxValue, sum = 0f, steep = 0f, tall = 0f; bool ok = true;
                        for (int n = 0; n < spots.Count; n++)
                        {
                            var p = spots[n]; if (n > 0) nearest = Math.Min(nearest, Passes(at, spots[n - 1].At, p.At));
                            float d = Vec3.Distance(at, p.At), up = Math.Max(0f, p.At.Y - at.Y); nearest = Math.Min(nearest, d); sum += (float)Math.Log(Math.Max(1f, d)); steep = Math.Max(steep, up / Math.Max(1f, d)); tall = Math.Max(tall, up);
                            if (d > reach + 1.2f * up) ok = false;
                        }
                        if (!ok || nearest < least) continue;
                        // Neither far away nor right below it. It is best to see it come, and then go past.
                        float score = -Math.Abs(sum / spots.Count - (float)Math.Log(Math.Sqrt(room * room + tall * tall)));
                        if (steep > 0.9f) score -= (steep - 0.9f) * 12f;
                        score += 0.5f * Vec3.Dot((at - spots[0].At).Normalized, going) + (ground <= 0.01f ? -0.6f : 0f) + 0.35f * Chance(seed + i * 31 + c * 7 + (int)(far * 10f));
                        tries.Add((score, at));
                    }
            // Where hills, houses or woods are in the way of every place on the ground, the crew has a helicopter. It hangs still, and is only taken when it sees clearly more.
            for (int c = 0; c < around.Length; c++)
                foreach (float far in new[] { 1f, 2f })
                    foreach (float high in new[] { 45f, 110f, 240f })
                        for (int i = 0; i < 8; i++)
                        {
                            double a = (i + 0.25) * Math.PI / 4; float x = around[c].X + (float)Math.Sin(a) * room * far, z = around[c].Z + (float)Math.Cos(a) * room * far; var at = new Vec3(x, Math.Max(0f, land.Height(x, z)) + high, z);
                            if (clear > 0f && Vec3.Distance(at, blast) < clear || land.Taken(at)) continue; float nearest = float.MaxValue, sum = 0f; bool ok = true;
                            for (int n = 0; n < spots.Count; n++) { if (n > 0) nearest = Math.Min(nearest, Passes(at, spots[n - 1].At, spots[n].At)); float d = Vec3.Distance(at, spots[n].At); sum += (float)Math.Log(Math.Max(1f, d)); if (d > reach + 1.2f * Math.Max(0f, spots[n].At.Y - at.Y)) ok = false; }
                            if (ok && nearest >= Math.Max(least, 40f)) tries.Add((-1.5f - high * 0.002f - Math.Abs(sum / spots.Count - (float)Math.Log(room * 1.2f)) + 0.35f * Chance(seed + i * 37 + c * 5 + (int)high), at));
                        }
            // From up there one looks over the trees and the houses.
            var middle = around[0];
            foreach (var r in land.Roofs)
            {
                var at = r + new Vec3(0, Tallest, 0); float dx = r.X - middle.X, dz = r.Z - middle.Z, away = (float)Math.Sqrt(dx * dx + dz * dz); if (away > room * 4f + 150f || away < least) continue;
                if (clear > 0f && Vec3.Distance(at, blast) < clear || land.Taken(at)) continue;
                float nearest = float.MaxValue; bool ok = true;
                for (int n = 0; n < spots.Count; n++) { if (n > 0) nearest = Math.Min(nearest, Passes(at, spots[n - 1].At, spots[n].At)); if (Vec3.Distance(at, spots[n].At) > reach + 1.2f * Math.Max(0f, spots[n].At.Y - at.Y)) ok = false; }
                if (ok && nearest >= least) tries.Add((0.6f - 0.5f * Math.Abs((float)Math.Log(Math.Max(1f, away) / room)), at));
            }
            s.Seen = 0f; float best = float.MinValue, all = spots.Sum(p => p.Weight); int looked = 0;
            if (stay != null && stay.Works && stay.Deck == null)
            {
                float here = 0f, far = 0f; bool must = true; foreach (var p in spots) { far = Math.Max(far, Vec3.Distance(stay.Place, p.At)); if (land.Sees(stay.Place, p.At, p.Near)) here += p.Weight; else must &= !p.Must; }
                // It has to see most of it from there, and not from the other end of the map.
                if (must && here / all >= 0.6f && far < Math.Max(4500f, room * 9f) && (clear <= 0f || Vec3.Distance(stay.Place, blast) >= clear)) { s.Place = stay.Place; s.Seen = here / all; return; }
            }
            foreach (var (score, at) in tries.OrderByDescending(x => x.Score))
            {
                if (score + 6f <= best || ++looked > 90) break;
                float seen = 0f; bool must = true;
                float left = all;
                for (int i = spots.Count - 1; i >= 0; i--)
                {
                    left -= spots[i].Weight; if (land.Sees(at, spots[i].At, spots[i].Near)) seen += spots[i].Weight; else if (spots[i].Must) { must = false; break; }
                    if (score + 6f * (seen + left) / all <= best) { must = false; break; }   // it cannot win any more
                }
                if (!must || score + 6f * seen / all <= best) continue;
                best = score + 6f * seen / all; s.Place = at; s.Seen = seen / all;
            }
        }

        /// <summary>How close something comes that goes straight from one place to another.</summary>
        private static float Passes(Vec3 at, Vec3 a, Vec3 b) { var way = b - a; float l = Vec3.Dot(way, way); return Vec3.Distance(at, a + way * (l < 0.01f ? 0f : Math.Max(0f, Math.Min(1f, Vec3.Dot(at - a, way) / l)))); }
        private static float Chance(int n) { unchecked { n = (n << 13) ^ n; return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; } }

        // ---- how ----

        private static float Ease(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
        private static float Lerp(float a, float b, float u) => a + (b - a) * u;
        private static float Angle(Vec3 a, Vec3 b) => (float)(2.0 * Math.Asin(Math.Min(1.0, (a - b).Length * 0.5)) * 180 / Math.PI);   // also exact for tiny ones

        /// <summary>How much of the way from the shooter to the weapon the operator has turned.</summary>
        private static float Swung(Stand s, float t) => s.Shot == null ? 0f : !s.Launch || s.Shot.Shooter == null ? 1f : Ease((t - s.Shot.Launch - 0.35f) / 0.9f);

        /// <summary>
        /// How far the operator has gone on to a later hit of a salvo, 0 to 1. That takes two seconds, and if there is time for it the
        /// picture is there when it is hit. The hit before that is looked at for a moment first, however quickly they follow.
        /// </summary>
        private float Moved(Stand s, int number, float t)
        {
            float begins = Ends(s.Shot) - 1.2f;
            for (int i = 0; i <= number; i++) begins = Math.Max(begins + 2f, Alone(s, i) ? Previous(s, i) + 2.4f : Ends(s.More[i]) - 2.2f);
            return Ease((t - begins) / 2f);
        }

        private float Previous(Stand s, int i) => Ends(i == 0 ? s.Shot : s.More[i - 1]);
        /// <summary>Whether there is so much time before a hit that nobody would keep looking at the wreck of the one before.</summary>
        private bool Alone(Stand s, int i) => Ends(s.More[i]) - Previous(s, i) > 5f;

        /// <summary>What the crew looks at after the hit: the target, and then the one that is hit next, or what flies towards it.</summary>
        private Vec3 Focus(Stand s, float t)
        {
            var at = strikeOf(s.Shot).Middle(t); if (s.Shot.Target != null && downs.TryGetValue(s.Shot.Target, out var end)) at = at + (end.Aim(t) - at) * Ease((t - end.T + 0.2f) / 1.5f); if (s.Shot.Target != null && t > Ends(s.Shot) && s.Shot.Target.Debris is Debris field) at = field.Aim(t, at);
            for (int i = 0; i < s.More.Count; i++)
            {
                float u = Moved(s, i, t); if (u <= 0f) break; var m = s.More[i]; float hit = Ends(m); var there = strikeOf(m).Middle(t);
                if (Alone(s, i) && t < hit + 0.3f) { var comes = m.Weapon.At(Math.Max(m.Launch, Math.Min(t, hit))).Pos; there = comes + (there - comes) * Ease((t - hit + 0.4f) / 0.6f); }
                at = at + (there - at) * u;
            }
            return at;
        }

        private static Track Home(Stand s) => s.Shot != null && s.Shot.Shooter != null ? s.Shot.Shooter : s.Subject;

        /// <summary>The aircraft itself, the middle of its formation, or the place where it came down.</summary>
        private Vec3 Own(Stand s, float t)
        {
            var who = Home(s); if (downs.TryGetValue(who, out var end) && t > end.T - 0.2f) return end.Aim(t); if (who.Debris is Debris field && t > field.From) return field.Aim(t, Up(who, t));
            return s.Group != null && s.Group.Lead == who && !(t >= who.DestroyedAt) ? Middle(s.Group, t) + new Vec3(0, 1.5f, 0) : Up(who, t);
        }

        private static Vec3 Middle(Formation g, float t) { g.Room(t, out var at); return at; }

        /// <summary>How much of the way the operator has turned from a burnt-out weapon to its target, 0 to 1, to wait for it there.</summary>
        private float Waits(Stand s, float t) => s.Shot == null || !s.Hit || Ends(s.Shot) - Lost(s.Shot) < 2.5f ? 0f : Ease((t - Lost(s.Shot)) / 1.6f);

        /// <summary>Which way the operator wants to look.</summary>
        private Vec3 Direction(Stand s, float t)
        {
            var me = (Own(s, t) - s.Spot(t)).Normalized; float swung = Swung(s, t); if (swung <= 0f || t >= s.Back) return me;
            float end = Ends(s.Shot); var it = s.Shot.Weapon.At(Math.Min(t, end)).Pos;
            if (s.Hit) { var after = Focus(s, t) + new Vec3(0, 1.5f, 0); it = it + (after - it) * Ease((t - end + 0.25f) / 0.6f); }
            var there = (it - s.Spot(t)).Normalized; float waits = Waits(s, t);
            if (waits > 0f && t < end) there = (there + ((Focus(s, t) + new Vec3(0, 1.5f, 0) - s.Spot(t)).Normalized - there) * waits).Normalized;
            return (me + (there - me) * swung).Normalized;
        }

        /// <summary>The height of the picture in metres, at the distance of what is filmed.</summary>
        private float Tall(Stand s, float t)
        {
            var who = Home(s); float own = Math.Max(5f, Math.Min(who.Size, 150f)) * (who.IsFlyer ? 2f : 2.6f);
            // The picture is nearly twice as wide as it is high, and a formation is mostly wide.
            if (s.Group != null && s.Group.Lead == who) own = Math.Max(own, s.Group.Room(t, out _) * 1.25f + who.Size * 0.3f);
            if (downs.TryGetValue(who, out var down)) own = Math.Max(own, down.Room(t)); else if (who.Debris is Debris field) own = Math.Max(own, field.Across(t));
            float swung = Swung(s, t); if (swung <= 0f || t >= s.Back) return own;
            float it = Math.Max(16f, s.Shot.Weapon.Size * 5f), end = Ends(s.Shot);
            if (s.Hit)
            {
                // Open up before it arrives, so that the target and the whole explosion are in the picture. From far away that begins
                // earlier and goes further, to show where all of this is.
                var strike = strikeOf(s.Shot); float big = strike.Room, off = Vec3.Distance(s.Spot(t), strike.Middle(end)), context = Ease((off - 500f) / 2000f);
                for (int i = 0; i < s.More.Count; i++) big = Lerp(big, Math.Max(big, strikeOf(s.More[i]).Room), Moved(s, i, t));
                big *= 0.85f + 0.75f * context; if (s.Shot.Target != null && downs.TryGetValue(s.Shot.Target, out var falls)) big = Math.Max(big, falls.Room(t)); else if (s.Shot.Target?.Debris is Debris field && t > end) big = Math.Max(big, field.Across(t));
                it = (float)Math.Exp(Lerp((float)Math.Log(it), (float)Math.Log(Math.Max(it, big)), Math.Max(Waits(s, t), Ease((t - end + 3.4f + context) / (2.6f + 0.4f * context))))) * (1f + 0.5f * Ease((t - end) / 5f));
            }
            return Lerp(own, it, swung);
        }

        /// <summary>The lens the operator wants, without a thought for how long it takes to get there.</summary>
        private float Wished(Stand s, float t)
        {
            float swung = Swung(s, t), end = s.Shot != null ? Ends(s.Shot) : 0f; bool own = s.Shot == null || swung < 0.5f || t >= s.Back;
            var at = own ? Own(s, t) : s.Hit && (t >= end || Waits(s, t) > 0.5f) ? Focus(s, t) : s.Shot.Weapon.At(Math.Min(t, end)).Pos;
            return (float)(2 * Math.Atan(Tall(s, t) * 0.5f / Math.Max(3f, Vec3.Distance(at, s.Spot(t)))) * 180 / Math.PI);
        }

        // ---- the operator ----

        // What a person with a heavy camera on a tripod can do. Everything is in seconds and degrees.
        private const float Step = 1f / 60f, Fastest = 80f, Reaction = 0.1f, Hold = 0.9f;

        /// <summary>
        /// Films a stand from beginning to end, as a person would: the camera has weight, a long lens is turned slowly, and zooming
        /// starts and ends softly. Whoever crosses too quickly for a long lens is lost for a moment, seen again with a wider one, and
        /// then zoomed in on once more.
        /// </summary>
        private Frame[] Filmed(Stand s)
        {
            int n = Math.Max(2, (int)Math.Ceiling((s.To - s.From) / Step) + 2); var film = new Frame[n];
            // What is wanted at each step, a little in advance: an operator sees where things are heading.
            // This is most of the work, so it can stop here and go on in the next picture.
            if (s.Goal == null || s.Goal.Length != n) { s.Goal = new Vec3[n]; s.Wish = new float[n]; s.Ready = 0; }
            var goal = s.Goal; var wish = s.Wish; var pace = new float[n];
            for (; s.Ready < n; s.Ready++) { int i = s.Ready; if (i % 16 == 0) Hurry(); float t = s.From + i * Step; goal[i] = Direction(s, t - Reaction); wish[i] = Wished(s, t); }
            for (int i = 1; i < n; i++) pace[i] = Angle(goal[i - 1], goal[i]) / Step; pace[0] = pace[1];
            // A lens so long that the hands cannot keep up is no use, and that is known half a second before.
            for (int i = 0; i < n; i++) { float quick = 0f; for (int j = Math.Max(0, i - 6); j < Math.Min(n, i + 36); j += 3) quick = Math.Max(quick, Math.Min(pace[j], 150f)); wish[i] = Math.Max(Narrowest, Math.Min(Widest, Math.Max(wish[i], quick * 0.85f))); }
            var way = goal[0]; var turning = (goal[1] - goal[0]) * (1f / Step); if (turning.Length > Rate(wish[0])) turning = turning.Normalized * Rate(wish[0]);
            // It finds its subject with a wide lens, waits until it has it, and only then zooms in.
            float open = Math.Max(wish[0], Math.Min(48f, Math.Max(20f, wish[0] * 6f))), lens = (float)Math.Log(open), zooming = 0f; bool goes = s.Same != null;
            // The same operator goes on: from the picture that was on the screen, with the movement that was in the hands.
            if (goes)
            {
                var before = s.Same.Film ?? (s.Same.Film = Filmed(s.Same)); int e = Math.Max(1, Math.Min(before.Length - 1, (int)Math.Round((s.From - s.Same.From) / Step)));
                // What comes next may be behind the back of the operator. Then a second camera at the same place already has it, and that is a cut.
                goes = Vec3.Dot(before[e].Way, goal[0]) > 0.57f;
                if (goes) { way = before[e].Way; turning = (before[e].Way - before[e - 1].Way) * (1f / Step); lens = (float)Math.Log(before[e].Lens); zooming = (lens - (float)Math.Log(before[e - 1].Lens)) / Step; }
            }
            for (int i = 0; i < n; i++)
            {
                film[i] = new Frame { Way = way, Lens = (float)Math.Exp(lens) };
                float now = film[i].Lens, off = Angle(way, goal[i]), want = !goes && i * Step < Hold ? open : wish[i];
                // Out of the picture: open up until it is there again. On the way back from a wreck this shows the land in between.
                if (off > now * 0.38f) want = Math.Max(want, Math.Min(50f, off * 1.7f));
                // The zoom: out is quicker than in, because something is about to be missed.
                float pull = ((float)Math.Log(want) - lens) * 5.3f - zooming * 4.1f; pull = Math.Max(-2.6f, Math.Min(4.6f, pull));
                zooming = Math.Max(-1.05f, Math.Min(1.7f, zooming + pull * Step)); lens += zooming * Step;
                // The hands: they follow the movement and make up for what they are behind, within what the lens allows.
                float most = Rate(now); var seen = i + 1 < n ? (goal[i + 1] - goal[i]) * (1f / Step) : new Vec3(0, 0, 0);
                var hands = seen + (goal[i] - way) * 4.2f; hands -= way * Vec3.Dot(hands, way); if (hands.Length > most) hands = hands.Normalized * most;
                var push = hands - turning; float hard = Math.Max(most * 3.2f, 0.12f) * Step; if (push.Length > hard) push = push.Normalized * hard;
                turning += push; turning -= way * Vec3.Dot(turning, way); way = (way + turning * Step).Normalized;
            }
            s.Goal = null; s.Wish = null; return film;
        }

        /// <summary>How fast the camera turns at most with a lens, in radians per second: about two pictures.</summary>
        private static float Rate(float lens) => Math.Min(Fastest, 1.8f + lens * 2f) * (float)Math.PI / 180f;

        /// <summary>The picture of a moment. The hands of the operator are not in it yet.</summary>
        public View Show(Stand s, float t)
        {
            var film = s.Film ?? (s.Film = Filmed(s)); float at = Math.Max(0f, Math.Min(film.Length - 1.001f, (t - s.From) / Step)); int i = (int)at; float u = at - i;
            var way = (film[i].Way + (film[i + 1].Way - film[i].Way) * u).Normalized; float lens = Lerp(film[i].Lens, film[i + 1].Lens, u), end = s.Shot != null ? Ends(s.Shot) : 0f;
            var main = s.Shot == null || t >= s.Back || Swung(s, t) < 0.5f ? Home(s) : t < end || s.Shot.Target == null || !s.Hit ? s.Shot.Weapon : s.Shot.Target;
            if (main == s.Shot?.Weapon && t < end && Waits(s, t) > 0.5f && s.Shot.Target != null) main = s.Shot.Target;
            var there = s.Hit && t < s.Back && (t >= end || Waits(s, t) > 0.5f) ? Focus(s, t) : main == Home(s) ? Own(s, t) : main.At(main == s.Shot?.Weapon ? Math.Min(t, end) : t).Pos;
            return new View { Stand = s, Place = s.Spot(t), Way = way, Lens = lens, Distance = Math.Max(3f, Vec3.Distance(there, s.Spot(t))), Main = main, At = there };
        }
    }
}
