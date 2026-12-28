# Debrief 0.9.0

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

New in 0.9.0: nuclear explosions, with everything that belongs to them. The fireball, the mushroom cloud, the shock wave with its ground dust, holes in the clouds, burnt land, felled trees and collapsing buildings are all in the replay, and all of it runs backwards.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. A nuclear explosion, forward, backward and with jumps. Nothing may stay on the map when you go back before it, or after closing.
2. Houses and buildings that come down, and stand again when you rewind.
3. The director stays on a nuclear explosion for about 20 seconds, from kilometres away. The sound arrives with the shock wave.
4. Launch smoke of missiles: one closed trail without stripes.
5. Canopy camera: no trembling, and a dim red lamp.
6. Cockpit: the dark corners come and go softly.
7. Breathing. To use your own sounds, put WAV files named "breath in", "breath out", "gasp" or "strain" (with a number behind it for more than one) into `Debrief Replays/Sounds`.
8. Missile launches are quieter than jets, and the afterburner is a little louder.
9. Tactical: "Clear view in Tactical" takes away clouds, haze and heat blur.

Recordings from 0.9.0 on hold every explosion and every fallen house exactly. In older ones, what a nuclear weapon knocked down is worked out by the game's own rules.

**Multiplayer:** the mod records on your own computer while you play, also as a guest. Watch the recording after you have left the match, from the main menu.

## Watching a recording
Use the "Debrief replays" button in the main menu, or press F9 there or in any single player mission on the same map, and pick a file. It opens paused. Replays freeze time, so they do not open in multiplayer.

One mission is one recording, however often you watch it in between. Missions shorter than 5 seconds are not kept. The list is sorted by day, and restarts of the same mission within half an hour are put together.

Current targets are only recorded from 0.5.0 on. For older files the replay goes by the target of the missile in the air.

| Key | Does |
| --- | --- |
| F9 | Open, close |
| Space, R | Play or pause, play backwards |
| Left, Right (+Shift) | Jump 10 s (1 s) |
| , and . | One frame back or forward (1/30 s). Hold to keep going |
| Up, Down | Faster, slower (0.1x to 16x) |
| X | Back to normal speed (1x) |
| N | Next kill |
| Tab | Next aircraft |
| C | Switch between Cinematic and Tactical |
| V | Camera and director settings |
| 1 2 3 4 5 6 7 8 9 | Chase, nose, flyby, free, wing, front, cockpit, TV, canopy camera |
| 0 | Director on or off |
| B | Ride along with what the followed aircraft fires, then return to it |
| J | Follow its current target from the same angle, then return to it |
| I | Impact view: show a hit from beside the target. On or off |
| G | Chase camera looks at the current target, or straight ahead again |
| F | Choose what to follow in Cinematic mode |
| Right mouse, wheel | Look around, zoom |
| WASD, Q, E | Move the free camera (Shift is faster) |
| M, L, T | Map, name labels (all, aircraft only, off), flight trails (the last two in Tactical) |
| H | Hide everything for a clean picture |

"Tacview file" in the list saves a copy that opens in the real Tacview. "Delete" removes a recording for good, after asking once more. "Rename" changes the name and keeps the date.

"Lock" moves a recording to **Saved Recordings** and protects it. Recordings that are not locked are deleted when they are older than 30 days. This happens when the game starts, and the log names each file. The list says "Auto-deletes in ... days" for the last week. The button at the bottom of the list changes the number of days or turns it off. Tacview files are never deleted.

The list shows which version made each recording, in red if it is not the one you have. Older recordings still open. Recordings made with 0.9.0 or later do not open in versions before 0.9.0. A file that cannot be opened says so and has no "Watch" button.

## Known gaps in 0.9.0
- Crashes: the game lets the middle part of a broken aircraft slide on for hundreds of metres. Debrief slows it down to match the other pieces and adds a blast at the impact. The recording and the Tacview export keep what the game did.
- Canopy camera: its place is worked out from the size of the aircraft's parts. The first time you pause a replay, this version saves one picture per aircraft in `Debrief Replays/Canopy pictures 0.9.0`, so all of them can be checked. You can delete that folder.
- Cloud quality follows the game's own graphics menu.
- What a missile's seeker had in sight is not recorded. Debrief works it out from where everything was, so a lock may come or go a little earlier than it did.
- The brightness of the cabin lamp is `CabinLight` in the settings file.
- The pilot's breath is worked out from the recorded turns, because the game does not record it.
- Enemy markers in Cockpit and Nose, and the dots on the cockpit radar, are an estimate. What a radar really saw is not recorded, so Debrief goes by distance and a clear line of sight.
- Recordings from before 0.7.9 do not hold turret angles, the selected weapon, fuel or flares. Turrets point at what they fire at or the nearest enemy, the weapon is the one fired next or last, and fuel and flares are left out.
- Cockpit: it copies the flat version of the game's display (the game switches between two with F8). Nozzle and rotor readings are missing. Heat, thrust and RPM follow the throttle, and mass is worked out from the airframe, fuel and remaining weapons.
- The target camera shows one target at a time and has no landing view. Recordings from before 0.5.0 show the target of the last shot. It costs some frame rate and can be turned off under "Camera & director".
- Canopies: the recording does not say when they move, so it is worked out from the spawn and from the pilot climbing out. When a pilot leaves at an air base, the canopy may stay closed.
- If the copy of the cockpit display cannot be made, the display drawn by Debrief takes its place and the log says why.
- Wind, the crackle of a distant afterburner and the roar of a missile's booster are made by Debrief, because the game has none that fit. The sea is made from the game's own water sounds.
- Radar pings and alarms are worked out from the recorded positions and the game's own radar numbers, so they may not match the flight exactly.
- At most 32 sounds play at once, the most important first. In a very large battle quiet ones are left out.
- TV camera: clouds are not taken into account, so one may drift in front of an aircraft that flies high. Flights longer than 20 seconds are shown at the launch and again for the last 5 to 8 seconds, with the aircraft in between. Inside a hangar it becomes the chase camera.
- Swing wings, tilting engines and weapon bay doors do not move.
- Nuclear explosions miss their shock wave.
- Sound: no voices. An aircraft with several kinds of guns uses the sound of the first.
- Aircraft wear the paint of one living aircraft of the same type, or the default paint if there is none. Individual liveries are not recorded.
- An aircraft that rearms with different weapons keeps showing the first ones.
- A building of the map that was destroyed in the recording still stands if it stands in the mission you watch from.
- As a client in someone else's match, you record only what the host sends you.
- Kill credit is worked out from flight paths. Gun kills and crashes show as "destroyed" with no killer.
- Settings are in `BepInEx/config/debrief.replay.cfg` after the first start.

The game also has its own Tacview recorder, in its settings. It makes files for the real Tacview and is separate from this mod.

## Building it from source
Install the .NET 8 SDK, run `./fetch-libs.sh` once, then `dotnet build Debrief.csproj -c Release`.
Tests: `dotnet run --project tests -c Release`. Everything it knows about the game is in `src/Mod/GameBridge.cs`.

The first list of game class names came from the documentation and source of Nuclear Replay by Talamander (0BSD licence). No code was copied.
