using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Debrief
{
    [BepInPlugin(Id, "Debrief", Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "debrief.replay", Version = "0.8.4";
        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> OpenKey;
        internal static ConfigEntry<bool> AutoRecord, Imperial;
        internal static ConfigEntry<float> FastRate, SlowRate;
        internal static string Folder;

        private void Awake()
        {
            Log = Logger;
            // The game clears out the mod loader's object on its first loading screen unless it is hidden.
            gameObject.hideFlags |= HideFlags.HideAndDontSave;
            OpenKey = Config.Bind("Keys", "OpenReplays", new KeyboardShortcut(KeyCode.F9), "Opens and closes the replay window.");
            AutoRecord = Config.Bind("Recording", "AutoRecord", true, "Record every match automatically.");
            FastRate = Config.Bind("Recording", "FastRate", 20f, new ConfigDescription("Snapshots per second for aircraft and missiles.", new AcceptableValueRange<float>(5f, 60f)));
            SlowRate = Config.Bind("Recording", "SlowRate", 4f, new ConfigDescription("Snapshots per second for ships, vehicles and buildings.", new AcceptableValueRange<float>(1f, 20f)));
            Imperial = Config.Bind("Display", "Imperial", false, "Show heights in feet and distances in nautical miles instead of metres and kilometres. Speeds are always in knots.");
            Settings.Bind(Config);
            Folder = Path.Combine(Paths.GameRootPath, "Debrief Replays");
            try { GameBridge.Init(); } catch (Exception e) { Log.LogError("Could not look through the game's code: " + e); }
            Log.LogInfo("Debrief " + Version + " loaded. " + GameBridge.Report());

            var host = new GameObject("Debrief") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            var recorder = host.AddComponent<Recorder>();
            host.AddComponent<Theater>().Recorder = recorder;
            Patches.Recorder = recorder;
            try { Patches.Apply(); } catch (Exception e) { Log.LogError("Could not hook into the game: " + e); }
            Theater.SelfTest.Begin(host, Config);   // does nothing unless somebody asked for a test
        }
    }
}
