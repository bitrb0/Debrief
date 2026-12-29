using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Debrief.Core;

namespace Debrief
{
    internal enum Corner { BottomRight, BottomLeft, TopRight, TopLeft }

    /// <summary>Everything the player can change in the replay itself. Kept in the mod's settings file between games.</summary>
    internal static class Settings
    {
        public static ConfigEntry<bool> Cinematic, SlowHits, ImpactView, RideMissiles, FollowTarget, MuteTactical, Launches, Missiles, Kills, Flying, PlayersOnly, WholeBattle, Aims, DynamicShots, TargetCamera, ClearView, Hud, MenuButton, FoldTools, FoldUnits, FoldNumbers, FoldLists, FoldZoom, FoldBar;
        public static ConfigEntry<float> Distance, Height, Side, Lens, Delay, Shake, MotionBlur, Focus, Detail, Volume, ShotLength, TrailWidth, CabinLight, Haze;
        public static ConfigEntry<ChaseStyle> Chase; public static ConfigEntry<Corner> MenuPlace;
        public static ConfigEntry<int> KeepDays;
        public static readonly Dictionary<CameraKind, ConfigEntry<bool>> Angles = new Dictionary<CameraKind, ConfigEntry<bool>>();
        private static ConfigFile file;

        public static void Bind(ConfigFile f)
        {
            file = f;
            ConfigEntry<float> Range(string group, string name, float start, float from, float to, string about) => f.Bind(group, name, start, new ConfigDescription(about, new AcceptableValueRange<float>(from, to)));
            Cinematic = f.Bind("Replay", "Cinematic", true, "Start replays in Cinematic mode. Off is Tactical mode.");
            KeepDays = f.Bind("Recording", "KeepDays", 30, "Recordings that are not locked are deleted when they are older than this many days. 0 keeps everything.");
            RideMissiles = f.Bind("Camera", "RideMissiles", false, "With the director off: ride along with what the followed aircraft fires, then return to it.");
            ImpactView = f.Bind("Camera", "ImpactView", true, "Just before a followed weapon hits, switch to a camera beside the target that shows the hit and the wreck.");
            FollowTarget = f.Bind("Camera", "FollowTarget", false, "With the director off: show the followed aircraft's current target from the same angle, and return when it has none.");
            SlowHits = f.Bind("Director", "SlowMotionOnHits", false, "Slow down for a moment when something is hit, in Cinematic mode with the director on.");
            Distance = Range("Camera", "Distance", 1f, 0.4f, 4f, "How far the camera stands from what it follows.");
            Height = Range("Camera", "Height", 0f, -1f, 1f, "Lower or higher than normal.");
            Side = Range("Camera", "Side", 0f, -180f, 180f, "Turns the chase camera around the aircraft, in degrees.");
            Chase = f.Bind("Camera", "ChaseCamera", ChaseStyle.Unlocked, "Follow: the chase camera rolls and pitches with the aircraft. Level: it keeps the horizon level and only follows the heading. Unlocked: it keeps its own direction.");
            Lens = Range("Camera", "Zoom", 45f, 12f, 100f, "Field of view in degrees. Smaller zooms in.");
            Delay = Range("Camera", "Delay", 0.35f, 0f, 1.5f, "How late the chase camera follows turns, in seconds.");
            Shake = Range("Camera", "Shake", 0.25f, 0f, 1f, "Camera shake in Cinematic mode.");
            MotionBlur = Range("Look", "MotionBlurAmount", 0f, 0f, 1f, "Motion blur in Cinematic mode.");
            Focus = Range("Look", "BackgroundBlur", 0f, 0f, 1f, "Blurs what is not at the distance of the aircraft, in Cinematic mode.");
            Detail = Range("Look", "Detail", 1.5f, 1f, 4f, "Keeps full detail on objects that are further away, in Cinematic mode. Lower this if replays stutter.");
            Volume = Range("Sound", "Volume", 0.8f, 0f, 1f, "How loud replays are.");
            MuteTactical = f.Bind("Sound", "MuteInTactical", true, "No sound in Tactical mode.");
            TrailWidth = Range("Look", "TrailWidth", 1f, 0.3f, 4f, "How thick flight and missile trails are in Tactical mode.");
            Haze = Range("Look", "HazeAmount", 1f, 0f, 1f, "How much of the game's haze hides what is far away. 1 is as in the game, 0 is none.");
            CabinLight = Range("Look", "CabinLight", 1f, 0f, 4f, "How bright the lamp is for the Canopy camera inside the cabin of a large aircraft.");
            Hud = f.Bind("Look", "Instruments", true, "Shows the instruments in the Cockpit view, and turns the Nose view into a gun camera.");
            TargetCamera = f.Bind("Look", "TargetCamera", true, "Shows the selected target on the cockpit screen and in a corner of the Nose view. Costs some frame rate there.");
            ClearView = f.Bind("Tactical", "ClearView", true, "No clouds, haze or heat blur in Tactical mode, so that nothing hides what happens. Cinematic always shows the recorded weather.");
            MenuButton = f.Bind("Display", "MenuButton", true, "Shows a button for the replay window in the game's main menu.");
            MenuPlace = f.Bind("Display", "MenuButtonPlace", Corner.BottomRight, "The corner of the main menu in which that button is.");
            Launches = f.Bind("Director", "Launches", true, "Show the shooter just before a launch."); Missiles = f.Bind("Director", "Missiles", true, "Ride along with missiles.");
            Kills = f.Bind("Director", "Kills", true, "Show the target when it is hit."); Flying = f.Bind("Director", "Flying", true, "Show aircraft flying between fights.");
            WholeBattle = f.Bind("Director", "WholeBattle", false, "Off: the director stays with the selected aircraft and what it fires. On: it cuts to fights anywhere on the map.");
            PlayersOnly = f.Bind("Director", "PlayersOnly", false, "With WholeBattle on: only show fights that involve a player.");
            Aims = f.Bind("Director", "LookAtTargets", true, "The director turns the camera to targets and enemies close by, and varies its angles.");
            DynamicShots = f.Bind("Director", "DynamicShots", true, "The director chooses how long each shot lasts: short in a fight, long in quiet flight. Off: ShotLength counts.");
            FoldTools = f.Bind("Tactical", "FoldTools", false, "The buttons at the top are folded away."); FoldUnits = f.Bind("Tactical", "FoldUnits", false, "The list of units is folded away."); FoldNumbers = f.Bind("Tactical", "FoldNumbers", false, "The numbers of the followed unit are folded away.");
            FoldLists = f.Bind("Tactical", "FoldLists", false, "The list of shots and kills is folded away."); FoldZoom = f.Bind("Tactical", "FoldZoom", false, "The zoom slider is folded away."); FoldBar = f.Bind("Tactical", "FoldBar", false, "Only the timeline is left of the bar at the bottom.");
            ShotLength = Range("Director", "ShotLength", 9f, 3f, 25f, "Seconds between camera changes while flying.");
            foreach (var k in new[] { CameraKind.Chase, CameraKind.Nose, CameraKind.Flyby, CameraKind.Wing, CameraKind.Front, CameraKind.TV, CameraKind.Canopy, CameraKind.Mount, CameraKind.Movie }) Angles[k] = f.Bind("Director", k == CameraKind.Mount ? "UseCustom" : "Use" + k, k != CameraKind.Chase && k != CameraKind.Movie, "Let the director use the " + (k == CameraKind.Mount ? "custom cameras" : k + " camera") + ".");
        }

        /// <param name="star">The selected unit.</param>
        public static DirectorOptions ForDirector(Track star = null)
        {
            var o = new DirectorOptions { Launches = Launches.Value, Missiles = Missiles.Value, Kills = Kills.Value, Flying = Flying.Value, PlayersOnly = PlayersOnly.Value, Impact = ImpactView.Value, Aims = Aims.Value, Dynamic = DynamicShots.Value, Star = WholeBattle.Value ? null : star, ShotLength = ShotLength.Value };
            o.Angles.Clear();
            foreach (var a in Angles) if (a.Value.Value) o.Angles.Add(a.Key);
            return o;
        }

        /// <summary>Dragging a slider changes a setting many times a second, so the file is only written when the replay closes.</summary>
        public static void HoldSaving(bool hold) { file.SaveOnConfigSet = !hold; if (!hold) file.Save(); }

        public static void ResetSliders() { foreach (var e in new[] { Distance, Height, Side, Lens, Delay, Shake, MotionBlur, Focus, Detail, Volume, TrailWidth, Haze, ShotLength }) e.Value = (float)e.DefaultValue; }
    }
}
