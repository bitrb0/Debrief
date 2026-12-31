using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Watches the match and writes down where everything is. It only reads from the game, so it works as host or client.</summary>
    internal sealed class Recorder : MonoBehaviour
    {
        private sealed class Seen { public Component Unit; public int Track; public UnitKind Kind; public bool Fast, Flies, Down, PutAway; public float Shaken = -99f; public uint Id; public Component[] Turrets, Lasers = new Component[0]; public bool[] Lit; public string Side, Player, Loadout = ""; public readonly List<GameObject> Weapons = new List<GameObject>(); public Behaviour[] Doors = new Behaviour[0]; public float Since; public Watcher Watcher; public bool Watched; }

        private readonly Dictionary<int, Seen> units = new Dictionary<int, Seen>();
        private readonly Dictionary<uint, int> trackById = new Dictionary<uint, int>();
        private readonly List<int> gone = new List<int>();
        private readonly Dictionary<object, Tracer> rounds = new Dictionary<object, Tracer>();
        private int roundErrors, damageErrors;
        private sealed class Part { public Component Of; public Seen Owner; public string Name; public int Number = -1; public bool Loose, Burst; public float Health = 100f, Since; }
        private readonly Dictionary<int, Part> parts = new Dictionary<int, Part>();
        private readonly HashSet<int> partsKnown = new HashSet<int>();   // units whose parts are in the list above
        private readonly List<Part> flying = new List<Part>();
        private bool oddFrame;
        private ReplayWriter writer; private readonly List<int> picks = new List<int>();
        private object mission; private string missionName = "", mapName = "";
        private float clock, nextFast, nextSlow, nextIdentity, nextSky;
        private int errors, nameTries;

        /// <summary>True while a replay is open. The file stays open too, so one mission is one recording however often it is watched.</summary>
        public bool Paused { get; private set; }
        /// <summary>True for a mission that was only started to watch a replay in.</summary>
        public bool Off;
        private const float Shortest = 5f;
        public bool Recording => writer != null;
        public float Clock => clock;
        public int UnitCount => units.Count;
        public string CurrentFile { get; private set; }

        private void LateUpdate()
        {
            if (Paused || errors >= 5) return;
            try { Step(); }
            catch (Exception e)
            {
                errors++;
                Plugin.Log.LogError("Recording problem " + errors + " of 5: " + e);
                if (errors >= 5) { Plugin.Log.LogError("Recording is off until the game restarts. Please send this log."); Stop(); }
            }
        }

        /// <summary>A bookmark for this moment. Gives its time, or nothing when nothing is being recorded.</summary>
        public float? Mark() { if (writer == null || Paused || CurrentFile == null) return null; Bookmarks.Add(CurrentFile, clock); return clock; }
        public void Pause() { Paused = true; if (writer != null) writer.Sync(); }
        public void Resume() => Paused = false;

        private void OnApplicationQuit() => Stop();

        private void Step()
        {
            if (Off || !GameBridge.CanRecord || !Plugin.AutoRecord.Value || !GameBridge.MissionRunning) { Stop(); return; }
            var now = GameBridge.Mission;
            if (writer != null && !ReferenceEquals(now, mission))
            {
                // A guest in a multiplayer match is sent the mission by the host, and may get it again while the match goes on. That is still the same match.
                bool same = GameBridge.MissionName == missionName && GameBridge.MapName == mapName && units.Count > 0; int alive = 0;
                if (same) foreach (var s in units.Values) if (s.Unit != null) alive++;
                if (same && alive * 2 > units.Count) mission = now; else Stop();
            }
            if (writer == null)
            {
                bool any = false;
                foreach (var _ in GameBridge.Units()) { any = true; break; }
                if (!any) return;
                Begin(now);
            }
            clock += Time.deltaTime;   // stands still while the game is paused
            if (clock < nextFast) { Swift(); return; }
            nextFast = Mathf.Max(clock, nextFast + 1f / Plugin.FastRate.Value);
            bool slow = clock >= nextSlow, identity = clock >= nextIdentity;
            if (slow) nextSlow = clock + 1f / Plugin.SlowRate.Value;
            if (identity) nextIdentity = clock + 2f;
            writer.SetClock(clock);
            if (identity && nameTries > 0)
            {
                // Searching for the player object is slow, so give up after a few tries.
                nameTries--;
                string me = GameBridge.LocalPlayerName;
                if (me != "") { writer.SetLocalPlayer(me); nameTries = 0; }
            }
            if (clock >= nextSky) { nextSky = clock + 5f; if (GameBridge.Sky is Sky sky) writer.AddSky(sky); }
            Snapshot(slow, identity);
        }

        private void Begin(object now)
        {
            Directory.CreateDirectory(Plugin.Folder);
            string map = GameBridge.MapName, name = GameBridge.MissionName;
            string file = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + Safe(name != "" ? name : Path.GetFileNameWithoutExtension(map));
            CurrentFile = Path.Combine(Plugin.Folder, file.Trim() + ReplayFile.Extension);
            for (int n = 2; File.Exists(CurrentFile); n++) CurrentFile = Path.Combine(Plugin.Folder, file.Trim() + " (" + n + ")" + ReplayFile.Extension);
            var stream = new FileStream(CurrentFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            writer = new ReplayWriter(stream, map, name, "", Plugin.Version, DateTime.UtcNow);
            mission = now; missionName = name; mapName = map; nameTries = 15; clock = lastSwift = nextFast = nextSlow = nextIdentity = nextSky = 0;
            units.Clear(); trackById.Clear(); rounds.Clear(); parts.Clear(); partsKnown.Clear(); flying.Clear();
            Plugin.Log.LogInfo("Recording to " + CurrentFile + " (map " + map + ")");
        }

        internal static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        public void Stop()
        {
            if (writer == null) return;
            int tracks = writer.TrackCount;
            foreach (var r in rounds.Values) Finish(r, r.From + r.Velocity * Mathf.Clamp(clock - r.Start, 0f, 3f));
            rounds.Clear();
            try
            {
                writer.Dispose();
                if (clock < Shortest) { File.Delete(CurrentFile); Plugin.Log.LogInfo("That mission was over within " + Shortest + " s, so its recording was not kept."); }
                else Plugin.Log.LogInfo("Recording finished: " + clock.ToString("0") + " s, " + tracks + " units, " + writer.BytesWritten / 1024 + " KB.");
            }
            catch (Exception e) { Plugin.Log.LogError("Could not finish the recording: " + e.Message); }
            writer = null; mission = null;
            units.Clear();
        }

        // Something that breaks up does so within a second or two, and every piece tumbles. The usual snapshots are too far apart to follow that.
        private const float Shaking = 2f, SwiftStep = 0.024f; private float lastSwift;

        /// <summary>Between two snapshots: only what is breaking up right now.</summary>
        private void Swift()
        {
            if (clock - lastSwift < SwiftStep) return; lastSwift = clock; bool any = false; var origin = GameBridge.Origin;
            foreach (var p in flying) if (p.Of != null && clock - p.Since < Shaking) { if (!any) { any = true; writer.SetClock(clock); } Drop(p, origin); }
            foreach (var s in units.Values) if (clock - s.Shaken < Shaking && s.Fast && !s.PutAway && s.Unit != null) { if (!any) { any = true; writer.SetClock(clock); } Sample(s, origin); }
        }

        private void Drop(Part p, Vector3 origin) { var r = p.Of.transform.rotation; writer.AddPieceSample(p.Owner.Track, p.Number, U.V(p.Of.transform.position - origin), new Quat(r.x, r.y, r.z, r.w)); }

        private bool Sample(Seen s, Vector3 origin)
        {
            bool down = GameBridge.IsDisabled(s.Unit); var flags = (down ? SampleFlags.Disabled : 0) | (s.Flies && GameBridge.GearDown(s.Unit) ? SampleFlags.GearDown : 0); var r = s.Unit.transform.rotation;
            return writer.AddSample(s.Track, U.V(s.Unit.transform.position - origin), new Quat(r.x, r.y, r.z, r.w), flags);
        }

        private void Snapshot(bool slow, bool identity)
        {
            lastSwift = clock;
            Vector3 origin = GameBridge.Origin;
            // The game drops a unit from its list the moment it is destroyed, while the wreck is still falling. So its list is
            // only used to find new units; after that we follow each one ourselves until the game deletes it.
            foreach (var u in GameBridge.Units())
            {
                int key = u.GetInstanceID();
                if (!units.ContainsKey(key) && !GameBridge.IsDisabled(u)) Add(u, key);
            }
            gone.Clear(); bool looked = false;
            foreach (var kv in units)
            {
                var s = kv.Value; var u = s.Unit;
                if (u == null) { gone.Add(kv.Key); continue; }
                if (!s.Fast && !slow) continue;
                if (identity && s.Flies && !s.Down)
                {
                    string side = GameBridge.SideOf(u), player = GameBridge.PlayerOf(u);
                    // A pilot who ejects or leaves still flew this aircraft, so names are only ever filled in.
                    if (player == "") player = s.Player;
                    if (side == "") side = s.Side;
                    if (side != s.Side || player != s.Player) { s.Side = side; s.Player = player; writer.SetIdentity(s.Track, side, player); }
                }
                bool down = GameBridge.IsDisabled(u);
                if (down && !s.Down)
                {
                    s.Down = true; s.Shaken = clock;
                    if (GameBridge.IsReturned(u)) { s.PutAway = true; writer.MarkRemoved(s.Track); }
                }
                if (s.PutAway) continue;
                if (s.Kind == UnitKind.Missile && !down) writer.SetLinks(s.Track, TrackOf(GameBridge.OwnerId(u)), TrackOf(GameBridge.TargetId(u)));
                if (s.Kind == UnitKind.Missile && !down) writer.SetLock(s.Track, TrackOf(GameBridge.TargetId(u)));
                if (s.Lasers.Length > 0) Beams(s, down, origin);
                if (s.Flies && !down)
                {
                    var c = GameBridge.InputsOf(u);
                    if (c != null) writer.SetControls(s.Track, GameBridge.Value(c, "pitch"), GameBridge.Value(c, "roll"), GameBridge.Value(c, "yaw"), GameBridge.Value(c, "throttle"), GameBridge.Value(c, "brake"), GameBridge.Value(c, "customAxis1"));
                    if (slow) { Weapons(u, s); var (weapon, rounds, fuel, flares) = GameBridge.StatusOf(u); writer.SetStatus(s.Track, weapon, rounds, fuel, flares); writer.SetAim(s.Track, TrackOf(GameBridge.AimOf(u))); picks.Clear(); foreach (uint id in GameBridge.AimsOf(u)) { int who = TrackOf(id); if (who >= 0 && picks.Count < 60) picks.Add(who); } writer.SetPicks(s.Track, picks); }
                }
                if (s.Doors.Length > 0)
                {
                    var bits = new byte[(s.Doors.Length + 7) / 8];
                    for (int i = 0; !down && i < s.Doors.Length; i++) if (s.Doors[i] != null && s.Doors[i].enabled && GameBridge.HeldOpen(s.Doors[i])) bits[i / 8] |= (byte)(1 << i % 8);
                    writer.SetDoors(s.Track, bits);
                }
                if (slow && !down && s.Turrets.Length > 0)
                    for (int i = 0; i < s.Turrets.Length; i++) if (s.Turrets[i] != null) writer.SetTurret(s.Track, i, GameBridge.Value(s.Turrets[i], "traverseAngle"), GameBridge.Value(s.Turrets[i], "elevationAngle"));
                if (!down && (s.Flies || s.Kind == UnitKind.Missile))
                    try
                    {
                        // The weapons hang on a moment after the aircraft appears. One new aircraft in a snapshot, because looking through it takes a while.
                        if (!s.Watched && !looked && (s.Kind == UnitKind.Missile || s.Loadout != "" || clock - s.Since > 4f)) { s.Watched = looked = true; s.Watcher = Watcher.Of(u, s.Kind == UnitKind.Missile); }
                        s.Watcher?.Look(writer, s.Track, clock, slow);
                    }
                    catch (Exception e) { s.Watcher = null; if (watchErrors++ < 3) Plugin.Log.LogWarning("Moving parts of " + GameBridge.NameOf(u) + " are not recorded: " + e); }
                Sample(s, origin);
                if (down) writer.MarkDestroyed(s.Track);   // only the first call counts
            }
            // Later on, ten times a second is enough for falling pieces.
            oddFrame = !oddFrame;
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var p = flying[i]; if (oddFrame && clock - p.Since > 8f) continue;
                if (p.Of == null) { writer.SetPiece(p.Owner.Track, p.Number, p.Health, true, p.Burst, true); flying.RemoveAt(i); continue; }
                Drop(p, origin);
            }
            foreach (int k in gone)
            {
                writer.MarkRemoved(units[k].Track);
                units.Remove(k);
            }
        }

        private int watched, watchErrors;
        private void FindLasers(Seen s)
        {
            s.Lasers = GameBridge.LasersOf(s.Unit).ToArray(); s.Lit = new bool[s.Lasers.Length];
            if (s.Lasers.Length > 0 && s.Flies && watched++ < 20) Plugin.Log.LogInfo("Watching " + s.Lasers.Length + " laser" + (s.Lasers.Length == 1 ? "" : "s") + " on " + GameBridge.NameOf(s.Unit) + ".");
        }

        private void Beams(Seen s, bool down, Vector3 origin)
        {
            for (int i = 0; i < s.Lasers.Length; i++)
            {
                var (power, target, end, hits) = s.Lasers[i] == null || down ? (0f, 0u, default, false) : GameBridge.BeamOf(s.Lasers[i]); if (power <= 0f && !s.Lit[i]) continue;
                int who = TrackOf(target); if (target == 0) end -= origin; else if (who < 0) power = 0f;
                s.Lit[i] = power > 0f; writer.AddBeam(new Beam { Unit = s.Track, Number = i, Power = power, Target = who, End = U.V(end), Hits = hits });
            }
        }

        private void Weapons(Component u, Seen s)
        {
            // The weapons are hung on a moment after the aircraft appears, so keep looking until there are some.
            if (s.Loadout == "")
            {
                s.Loadout = GameBridge.LoadoutOf(u, s.Weapons);
                if (s.Loadout == "") return;
                writer.SetLoadout(s.Track, s.Loadout); FindLasers(s); s.Doors = GameBridge.DoorsOf(u, s.Weapons).Select(d => d.Door).Distinct().Take(2000).ToArray();
            }
            // After a landing the game may hang on new ones.
            if (Array.Exists(s.Lasers, l => l == null) && !Array.Exists(s.Lit, l => l)) FindLasers(s);
            if (s.Weapons.Count == 0) return;
            var bits = new byte[(s.Weapons.Count + 7) / 8];
            for (int i = 0; i < s.Weapons.Count; i++) if (s.Weapons[i] == null || !s.Weapons[i].activeSelf) bits[i / 8] |= (byte)(1 << i % 8);
            writer.SetSpent(s.Track, bits);
        }

        // ---- damage ----

        private Part PartOf(Component part)
        {
            if (parts.TryGetValue(part.GetInstanceID(), out var known)) return known;
            var unit = GameBridge.UnitOfPart(part);
            if (unit == null || !units.TryGetValue(unit.GetInstanceID(), out var s) || !partsKnown.Add(unit.GetInstanceID())) return null;
            foreach (var (p, name) in GameBridge.PartsOf(unit)) parts[p.GetInstanceID()] = new Part { Of = p, Owner = s, Name = name };
            return parts.TryGetValue(part.GetInstanceID(), out known) ? known : null;
        }

        private int NumberOf(Part p) => p.Number >= 0 ? p.Number : p.Number = writer.AddPiece(p.Owner.Track, p.Name);

        public void PartChanged(Component part, bool loose, bool burst)
        {
            var p = PartOf(part);
            // The aircraft's own object is followed anyway.
            if (p == null || p.Owner.PutAway) return;
            loose &= p.Of.transform != p.Owner.Unit.transform;
            float health = Mathf.Clamp(GameBridge.HealthOf(part), -100f, 100f);
            if (p.Loose == (p.Loose | loose) && p.Burst == (p.Burst | burst) && Mathf.Abs(health - p.Health) < 4f) return;
            bool starts = loose && !p.Loose, bursts = burst && !p.Burst;
            p.Loose |= loose; p.Burst |= burst; p.Health = health;
            // At the very moment it happens, and not with the next snapshot.
            writer.SetClock(clock); writer.SetPiece(p.Owner.Track, NumberOf(p), health, p.Loose, p.Burst, false);
            if (starts || bursts) p.Owner.Shaken = clock;
            if (starts) { p.Since = clock; flying.Add(p); Drop(p, GameBridge.Origin); }
            if (!bursts) return;
            foreach (var name in GameBridge.BurstsOf(part)) Burn(p.Owner, p, name, part.transform, part.transform);
        }

        public void FireStarted(Component fire)
        {
            string name = fire.gameObject.name.Replace("(Clone)", "").Trim();
            var part = GameBridge.PartAbove(fire); var p = part != null ? PartOf(part) : null;
            if (p != null) { Burn(p.Owner, p, name, fire.transform, part.transform); return; }
            var unit = GameBridge.UnitAbove(fire);
            Seen s = null; if (unit != null) units.TryGetValue(unit.GetInstanceID(), out s);
            Burn(s, null, name, fire.transform, s != null ? unit.transform : null);
        }

        private void Burn(Seen s, Part p, string effect, Transform at, Transform on)
        {
            Vector3 place = at.position - GameBridge.Origin, offset = on != null ? Quaternion.Inverse(on.rotation) * (at.position - on.position) : place;
            Quaternion r = on != null ? Quaternion.Inverse(on.rotation) * at.rotation : at.rotation;
            writer.AddBurning(s != null ? s.Track : -1, p != null ? NumberOf(p) : -1, effect, U.V(offset), new Quat(r.x, r.y, r.z, r.w), U.V(place));
        }

        public void FlareThrown(Component flare, Component from, Vector3 velocity)
        {
            Vector3 at = flare.transform.position - GameBridge.Origin;
            writer.AddFlare(from != null && units.TryGetValue(from.GetInstanceID(), out var s) ? s.Track : -1, U.V(at), U.V(velocity));
        }

        /// <summary>A rocket that stays on the aircraft and pushes it.</summary>
        public void RocketFired(Component rocket)
        {
            var unit = GameBridge.UnitAbove(rocket); if (unit == null || !units.TryGetValue(unit.GetInstanceID(), out var s)) return; int number = s.Weapons.FindIndex(w => w != null && (w == rocket.gameObject || rocket.transform.IsChildOf(w.transform))); if (number < 0) return;
            writer.SetClock(clock); Burn(s, null, Boosts.Of(number), rocket.transform, unit.transform);
        }

        /// <summary>The game tells every player where a warhead goes off, so this is right for a guest as well, whose own copy of the missile runs a little behind.</summary>
        public void Detonated(Rigidbody body, Vector3 place, Vector3 normal, bool armed, bool armor, bool ground)
        {
            var u = body != null ? GameBridge.UnitAbove(body) : null; int track = -1;
            if (u != null)
            {
                // Something that was fired from close by can go off before it was ever written down.
                if (!units.TryGetValue(u.GetInstanceID(), out var s)) { Add(u, u.GetInstanceID()); s = units[u.GetInstanceID()]; var p = u.transform.position - GameBridge.Origin; var r = u.transform.rotation; writer.AddSample(s.Track, U.V(p), new Quat(r.x, r.y, r.z, r.w), 0); }
                track = s.Track;
            }
            writer.AddDetonation(new Detonation { Missile = track, Place = U.V(place - GameBridge.Origin), Normal = U.V(normal), Armed = armed, HitArmor = armor, HitGround = ground });
        }

        // The first seconds are the game catching up with a match that was already going on: those houses fell before this recording began.
        public void HouseFell(Vector3 place) => writer.AddRazed(U.V(place - GameBridge.Origin));

        public void DamageTrouble(Exception e) { if (damageErrors++ < 5) Plugin.Log.LogWarning("Some damage was not recorded: " + e); }

        public void RoundFired(object gunfire, Vector3 muzzle, float size, Color color)
        {
            if (writer == null || Paused || roundErrors >= 5 || rounds.Count > 5000) return;
            var round = GameBridge.NewestRound(gunfire);
            if (round == null || rounds.ContainsKey(round)) return;
            var owner = GameBridge.RoundOwner(gunfire);
            Vector3 from = muzzle - GameBridge.Origin, speed = GameBridge.Vector(round, "velocity");
            rounds[round] = new Tracer { Start = clock, Size = size, R = color.r, G = color.g, B = color.b, From = U.V(from), Velocity = U.V(speed), Shooter = owner != null && units.TryGetValue(owner.GetInstanceID(), out var s) ? s.Track : -1 };
        }

        public void RoundEnded(object round)
        {
            if (writer == null || Paused || !rounds.TryGetValue(round, out var r)) return;
            rounds.Remove(round);
            Finish(r, U.V(GameBridge.RoundPosition(round)));
        }

        private void Finish(Tracer r, Vec3 to) { r.To = to; r.Seconds = Mathf.Max(0.02f, clock - r.Start); writer.AddTracer(r); }

        public void RoundTrouble(Exception e) { if (roundErrors++ < 5) Plugin.Log.LogWarning("Gun fire was not recorded: " + e.Message); }

        private void Add(Component u, int key)
        {
            var def = GameBridge.DefinitionOf(u);
            var s = new Seen { Since = clock, Unit = u, Kind = GameBridge.KindOf(u), Id = GameBridge.GameId(u), Side = GameBridge.SideOf(u) };
            s.Flies = s.Kind == UnitKind.Aircraft || s.Kind == UnitKind.Helicopter;
            s.Fast = s.Flies || s.Kind == UnitKind.Missile || GameBridge.IsPilot(u.gameObject);
            s.Player = s.Flies ? GameBridge.PlayerOf(u) : "";
            s.Track = writer.AddTrack(s.Id, s.Kind, GameBridge.SizeOf(def, u), GameBridge.NameOf(u), GameBridge.TypeName(def), GameBridge.TypeCode(def),
                GameBridge.ModelKey(def), s.Side, s.Player);
            s.Turrets = s.Kind == UnitKind.Missile || s.Kind == UnitKind.Building ? new Component[0] : GameBridge.TurretsOf(u.gameObject);
            if (s.Kind != UnitKind.Missile) FindLasers(s);
            units[key] = s;
            if (s.Id != 0) trackById[s.Id] = s.Track;
        }

        private int TrackOf(uint id) => id != 0 && trackById.TryGetValue(id, out int t) ? t : -1;
    }
}
