using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Debrief
{
    // Until both are finished only one of them may run. When Particle Effects Overhaul is there as well, BepInEx does not start Debrief.
    [BepInIncompatibility("particle.effects")]
    [BepInPlugin(Id, "Debrief", Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "debrief.replay", Version = "0.19.1";
        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> OpenKey, MarkKey;
        /// <summary>Also while other keys are held, as they are while flying.</summary>
        internal static bool Pressed(KeyboardShortcut k) { if (k.MainKey == KeyCode.None || !Input.GetKeyDown(k.MainKey)) return false; foreach (var m in k.Modifiers) if (!Input.GetKey(m)) return false; return true; }
        internal static ConfigEntry<bool> AutoRecord;
        internal static ConfigEntry<float> FastRate, SlowRate;
        internal static string Folder;

        private void Awake()
        {
            Log = Logger;
            // The game clears out the mod loader's object on its first loading screen unless it is hidden.
            gameObject.hideFlags |= HideFlags.HideAndDontSave;
            OpenKey = Config.Bind("Keys", "OpenReplays", new KeyboardShortcut(KeyCode.F9), "Opens and closes the replay window.");
            MarkKey = Config.Bind("Keys", "SetBookmark", new KeyboardShortcut(KeyCode.F3), "Sets a bookmark while you fly, to find the moment again in the replay. In a replay it sets or removes one. Joystick buttons work too, for example JoystickButton5.");
            AutoRecord = Config.Bind("Recording", "AutoRecord", true, "Record every match automatically.");
            FastRate = Config.Bind("Recording", "FastRate", 20f, new ConfigDescription("Snapshots per second for aircraft and missiles.", new AcceptableValueRange<float>(5f, 60f)));
            SlowRate = Config.Bind("Recording", "SlowRate", 4f, new ConfigDescription("Snapshots per second for ships, vehicles and buildings.", new AcceptableValueRange<float>(1f, 20f)));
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
