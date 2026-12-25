using System;
using System.Collections.Generic;
using System.IO;
using Debrief.Core;
using UnityEngine;

namespace Debrief
{
    /// <summary>Watches the match and writes down where everything is. It only reads from the game, so it works as host or client.</summary>
    internal sealed class Recorder : MonoBehaviour
    {
        private sealed class Seen { public Component Unit; public int Track, Tick; public UnitKind Kind; public bool Fast, Down; public uint Id; public string Side, Player; }

        private readonly Dictionary<int, Seen> units = new Dictionary<int, Seen>();
        private readonly Dictionary<uint, int> trackById = new Dictionary<uint, int>();
        private readonly HashSet<int> ignored = new HashSet<int>();
        private readonly List<int> gone = new List<int>();
        private ReplayWriter writer;
        private object mission;
        private float clock, nextFast, nextSlow, nextIdentity;
        private int tick, errors, nameTries;

        public bool Paused;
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

        private void OnApplicationQuit() => Stop();

        private void Step()
        {
            if (!GameBridge.CanRecord || !Plugin.AutoRecord.Value || !GameBridge.MissionRunning) { Stop(); return; }
            var now = GameBridge.Mission;
            if (writer != null && !ReferenceEquals(now, mission)) Stop();
            if (writer == null)
            {
                bool any = false;
                foreach (var _ in GameBridge.Units()) { any = true; break; }
                if (!any) return;
                Begin(now);
            }
            clock += Time.deltaTime;   // stands still while the game is paused
            if (clock < nextFast) return;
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
            mission = now; nameTries = 15; clock = nextFast = nextSlow = nextIdentity = 0;
            units.Clear(); trackById.Clear(); ignored.Clear();
            Plugin.Log.LogInfo("Recording to " + CurrentFile + " (map " + map + ")");
        }

        private static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        public void Stop()
        {
            if (writer == null) return;
            int tracks = writer.TrackCount;
            try { writer.Dispose(); Plugin.Log.LogInfo("Recording finished: " + clock.ToString("0") + " s, " + tracks + " units, " + writer.BytesWritten / 1024 + " KB."); }
            catch (Exception e) { Plugin.Log.LogError("Could not finish the recording: " + e.Message); }
            writer = null; mission = null;
            units.Clear();
        }

        private void Snapshot(bool slow, bool identity)
        {
            tick++;
            Vector3 origin = GameBridge.Origin;
            foreach (var u in GameBridge.Units())
            {
                int key = u.GetInstanceID();
                if (!units.TryGetValue(key, out var s))
                {
                    if (ignored.Contains(key)) continue;
                    // Wrecks from before we started would look like fresh kills.
                    if (GameBridge.IsDisabled(u)) { ignored.Add(key); continue; }
                    s = Add(u, key);
                }
                s.Tick = tick;
                if (!s.Fast && !slow) continue;
                if (identity && s.Fast && s.Kind != UnitKind.Missile)
                {
                    string side = GameBridge.SideOf(u), player = GameBridge.PlayerOf(u);
                    // A pilot who ejects or leaves still flew this aircraft, so names are only ever filled in.
                    if (player == "") player = s.Player;
                    if (side == "") side = s.Side;
                    if (side != s.Side || player != s.Player) { s.Side = side; s.Player = player; writer.SetIdentity(s.Track, side, player); }
                }
                if (s.Kind == UnitKind.Missile) writer.SetLinks(s.Track, TrackOf(GameBridge.OwnerId(u)), TrackOf(GameBridge.TargetId(u)));
                bool down = GameBridge.IsDisabled(u);
                var flags = (down ? SampleFlags.Disabled : 0) | (s.Fast && s.Kind != UnitKind.Missile && GameBridge.GearDown(u) ? SampleFlags.GearDown : 0);
                Vector3 p = u.transform.position - origin; Quaternion r = u.transform.rotation;
                writer.AddSample(s.Track, new Vec3(p.x, p.y, p.z), new Quat(r.x, r.y, r.z, r.w), flags);
                if (down && !s.Down) { s.Down = true; writer.MarkDestroyed(s.Track); }
            }
            gone.Clear();
            foreach (var kv in units) if (kv.Value.Tick != tick) gone.Add(kv.Key);
            foreach (int k in gone)
            {
                var s = units[k];
                writer.MarkRemoved(s.Track);
                units.Remove(k);
                if (s.Id != 0 && s.Kind != UnitKind.Missile && trackById.TryGetValue(s.Id, out int t) && t == s.Track) trackById.Remove(s.Id);
            }
        }

        private Seen Add(Component u, int key)
        {
            var def = GameBridge.DefinitionOf(u);
            var s = new Seen { Unit = u, Kind = GameBridge.KindOf(u), Tick = tick, Id = GameBridge.GameId(u), Side = GameBridge.SideOf(u) };
            s.Fast = s.Kind == UnitKind.Aircraft || s.Kind == UnitKind.Helicopter || s.Kind == UnitKind.Missile;
            s.Player = s.Fast && s.Kind != UnitKind.Missile ? GameBridge.PlayerOf(u) : "";
            s.Track = writer.AddTrack(s.Id, s.Kind, GameBridge.SizeOf(def, u), GameBridge.NameOf(u), GameBridge.TypeName(def), GameBridge.TypeCode(def),
                GameBridge.ModelKey(def), s.Side, s.Player);
            units[key] = s;
            if (s.Id != 0) trackById[s.Id] = s.Track;
            return s;
        }

        private int TrackOf(uint id) => id != 0 && trackById.TryGetValue(id, out int t) ? t : -1;
    }
}
