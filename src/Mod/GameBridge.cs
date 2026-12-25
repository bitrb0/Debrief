using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Debrief.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Debrief
{
    /// <summary>
    /// The only file that knows anything about Nuclear Option's own code. Every game class is looked up by name when the
    /// game starts, so the mod builds without the game and a renamed class switches off one feature instead of crashing.
    /// Names were taken from public mods for game version 0.34 and have NOT been checked against the game by us yet;
    /// Report() lists which ones were found.
    /// </summary>
    internal static class GameBridge
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();
        private static readonly Dictionary<(Type, string), MemberInfo> members = new Dictionary<(Type, string), MemberInfo>();
        private static readonly List<string> report = new List<string>();
        private static Type unit, registry, aircraft, missile, ship, vehicle, building, rotor, definition, cameras, missions, game, datum, cursor;

        /// <summary>True when there is enough of the game to record with.</summary>
        public static bool CanRecord { get; private set; }

        public static void Init()
        {
            Assembly code = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "Assembly-CSharp") code = a;
            if (code == null) { report.Add("MISSING  the game's own code (Assembly-CSharp)"); return; }
            Type[] all;
            try { all = code.GetTypes(); }
            catch (ReflectionTypeLoadException e) { all = Array.FindAll(e.Types, t => t != null); }
            foreach (var t in all)
                if (!t.IsNested && (!types.ContainsKey(t.Name) || string.IsNullOrEmpty(t.Namespace))) types[t.Name] = t;

            unit = Need("Unit", "transform"); registry = Need("UnitRegistry", "allUnits"); aircraft = Need("Aircraft", "gearDeployed", "Player");
            missile = Need("Missile", "ownerID", "targetID"); ship = Need("Ship"); vehicle = Need("GroundVehicle"); building = Need("Building"); rotor = Need("RotorShaft");
            definition = Need("UnitDefinition", "jsonKey", "unitName", "code", "length"); cameras = Need("CameraStateManager", "i", "mainCamera", "cockpitCamRender");
            missions = Need("MissionManager", "IsRunning", "CurrentMission"); game = Need("GameManager", "gameState"); datum = Need("Datum", "originPosition"); cursor = Need("CursorManager", "Refresh");
            if (unit != null) foreach (var n in new[] { "disabled", "unitName", "definition", "persistentID", "NetworkHQ" }) Note("Unit." + n, Member(unit, n) != null);
            CanRecord = unit != null && registry != null && Member(registry, "allUnits") != null;
        }

        private static Type Need(string name, params string[] parts)
        {
            types.TryGetValue(name, out var t);
            Note(name, t != null);
            if (t != null) foreach (var p in parts) Note(name + "." + p, Member(t, p) != null);
            return t;
        }

        private static void Note(string what, bool found) => report.Add((found ? "found    " : "MISSING  ") + what);
        public static int MissingCount => report.FindAll(r => r.StartsWith("MISSING")).Count;
        public static string Report()
        {
            var b = new StringBuilder("Game check: " + (report.Count - MissingCount) + " of " + report.Count + " game hooks found");
            foreach (var r in report) b.Append("\n  ").Append(r);
            return b.ToString();
        }

        // ---- reading values by name ----

        private static MemberInfo Member(Type t, string name)
        {
            if (members.TryGetValue((t, name), out var m)) return m;
            for (var c = t; c != null && m == null; c = c.BaseType)
            {
                var p = c.GetProperty(name, Any);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0) m = p;
                if (m == null) m = c.GetField(name, Any);
                if (m == null) try { m = c.GetMethod(name, Any, null, Type.EmptyTypes, null); } catch (AmbiguousMatchException) { }
                if (m == null) foreach (var c2 in c.GetMethods(Any)) if (c2.Name == name && Array.TrueForAll(c2.GetParameters(), a => a.IsOptional)) m = c2;
            }
            return members[(t, name)] = m;
        }

        internal static object Read(Type t, object from, string name)
        {
            if (t == null) return null;
            var m = Member(t, name);
            try
            {
                if (m is PropertyInfo p) return p.GetValue(p.GetGetMethod(true).IsStatic ? null : from, null);
                if (m is FieldInfo f) return f.GetValue(f.IsStatic ? null : from);
                if (m is MethodInfo c) return c.Invoke(c.IsStatic ? null : from, Array.ConvertAll(c.GetParameters(), a => a.DefaultValue));
            }
            catch (TargetInvocationException) { }   // the game was not ready to answer
            return null;
        }

        internal static object Read(object from, string name) => IsGone(from) ? null : Read(from.GetType(), from, name);
        private static bool IsGone(object o) => o == null || o is UnityEngine.Object u && u == null;
        private static string Text(object o) => o == null ? "" : o.ToString().Trim();
        private static float Number(object o) => o is float f ? f : o is double d ? (float)d : o is int i ? i : 0f;

        // ---- the match ----

        public static bool MissionRunning => Read(missions, null, "IsRunning") is bool b ? b : Read(missions, null, "CurrentMission") != null;
        public static object Mission => Read(missions, null, "CurrentMission");
        public static string MissionName { get { var m = Mission; return m == null ? "" : Text(Read(m, "Name") ?? Read(m, "name")); } }
        public static string MapName
        {
            get
            {
                var m = Mission; var key = m == null ? null : Read(m, "MapKey");
                string path = key == null ? "" : Text(Read(key, "Path"));
                return path != "" ? path : SceneManager.GetActiveScene().name ?? "";
            }
        }
        /// <summary>Unknown counts as multiplayer: replaying freezes time, which must never happen in a shared match.</summary>
        public static bool IsMultiplayer { get { string s = Text(Read(game, null, "gameState")); return s == "" || s.IndexOf("Multi", StringComparison.OrdinalIgnoreCase) >= 0; } }

        /// <summary>The game slides the whole world around to keep numbers small. This is where the map's true origin is now.</summary>
        public static Vector3 Origin => Read(datum, null, "originPosition") is Vector3 v ? v : Vector3.zero;

        // ---- units ----

        public static IEnumerable<Component> Units()
        {
            if (Read(registry, null, "allUnits") is IEnumerable list)
                foreach (var o in list)
                {
                    var c = (o is DictionaryEntry e ? e.Value : o) as Component;
                    if (c != null) yield return c;
                }
        }

        public static UnitKind KindOf(Component u)
        {
            var t = u.GetType();
            bool Is(Type k) => k != null && k.IsAssignableFrom(t);
            if (Is(aircraft)) return rotor != null && u.GetComponentInChildren(rotor, true) != null ? UnitKind.Helicopter : UnitKind.Aircraft;
            return Is(missile) ? UnitKind.Missile : Is(ship) ? UnitKind.Ship : Is(vehicle) ? UnitKind.Vehicle : Is(building) ? UnitKind.Building : UnitKind.Other;
        }

        public static bool IsDisabled(Component u) => Read(u, "disabled") is bool b && b;
        public static bool GearDown(Component u) => Read(u, "gearDeployed") is bool b && b;
        public static string NameOf(Component u) => Text(Read(u, "unitName"));
        private static uint IdOf(object id) => id == null ? 0 : Read(id, "Id") is uint n ? n : 0;
        public static uint GameId(Component u) => IdOf(Read(u, "persistentID"));
        public static uint OwnerId(Component u) => IdOf(Read(u, "ownerID"));
        public static uint TargetId(Component u) => IdOf(Read(u, "targetID"));

        public static string SideOf(Component u)
        {
            var hq = Read(u, "NetworkHQ"); var side = hq == null ? null : Read(hq, "faction");
            return side == null ? "" : Text(Read(side, "factionName"));
        }

        public static string PlayerOf(Component u) => PlayerName(Read(u, "Player"));
        public static string LocalPlayerName
        {
            get
            {
                types.TryGetValue("Player", out var t);
                if (t == null || !typeof(Component).IsAssignableFrom(t)) return "";
                foreach (var p in UnityEngine.Object.FindObjectsOfType(t)) if (Read(p, "IsLocalPlayer") is bool b && b) return PlayerName(p);
                return "";
            }
        }
        private static string PlayerName(object player)
        {
            var n = IsGone(player) ? null : Read(player, "GetPlayerName");
            return n == null ? "" : n is string s ? s : Text(Read(n, "SanitizedName") ?? Read(n, "RawSteamName"));
        }

        public static object DefinitionOf(Component u) { var d = Read(u, "definition"); return IsGone(d) ? null : d; }
        public static string ModelKey(object def)
        {
            if (def == null) return "";
            string k = Text(Read(def, "jsonKey"));
            return k != "" ? k : def is UnityEngine.Object o ? o.name : "";
        }
        public static string TypeName(object def) => def == null ? "" : Text(Read(def, "unitName"));
        public static string TypeCode(object def) => def == null ? "" : Text(Read(def, "code"));
        public static float SizeOf(object def, Component u)
        {
            float s = def == null ? 0 : Mathf.Max(Number(Read(def, "length")), Number(Read(def, "width")));
            return s > 0.5f ? s : Mathf.Max(3f, Number(Read(u, "maxRadius")) * 2f);
        }

        /// <summary>The original model for every unit type the game has loaded.</summary>
        public static Dictionary<string, GameObject> Models()
        {
            var found = new Dictionary<string, GameObject>();
            if (definition != null)
                foreach (var d in Resources.FindObjectsOfTypeAll(definition))
                {
                    string key = ModelKey(d);
                    if (key == "" || found.ContainsKey(key)) continue;
                    var model = ModelIn(d);
                    if (model != null) found[key] = model;
                }
            // Whatever is flying around right now also works as a model.
            foreach (var u in Units()) { string key = ModelKey(DefinitionOf(u)); if (key != "" && !found.ContainsKey(key)) found[key] = u.gameObject; }
            return found;
        }

        private static GameObject ModelIn(object def)
        {
            // "unitPrefab" is our guess at the name; otherwise take any object in the definition that carries a Unit.
            if (Read(def, "unitPrefab") is GameObject g && g != null) return g;
            for (var c = def.GetType(); c != null; c = c.BaseType)
                foreach (var f in c.GetFields(Any))
                    if (!f.IsStatic && typeof(GameObject).IsAssignableFrom(f.FieldType) && f.GetValue(def) is GameObject o && o != null && unit != null && o.GetComponent(unit) != null) return o;
            return null;
        }

        // ---- camera and cursor ----

        public static Behaviour CameraManager => Read(cameras, null, "i") as Behaviour;
        public static Camera MainCamera
        {
            get
            {
                var m = CameraManager;
                var c = m != null ? Read(m, "mainCamera") as Camera : null;
                return c != null ? c : Camera.main;
            }
        }
        public static Behaviour CockpitCamera { get { var m = CameraManager; return m != null ? Read(m, "cockpitCamRender") as Behaviour : null; } }
        public static void RefreshCursor() => Read(cursor, null, "Refresh");
    }
}
