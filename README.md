# Debrief 0.7.9

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

New in 0.7.9: the Cockpit view shows a copy of the game's own head-up display and lights up the cockpit screens; turrets and tank tracks move; the TV camera moves like a person; the director varies its cameras more; new explosion, crash, wind and sea sounds; moving water; and a "disconnected" screen for the nose camera. All of this was checked outside the game and has not been seen in the game yet.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. Cockpit: the game's own head-up display with the selected weapon, and working screens in front of the pilot.
2. Nose: static and a flashing "DISCONNECTED" once the aircraft, vehicle or missile is destroyed.
3. TV camera: zooms in later and slower, turns only as fast as a person can, zooms out a little before distant hits, and sweeps back to the aircraft afterwards.
4. TV camera on any unit: it follows missiles only while "Ride missiles" is on.
5. Director: level chase shots, and a mix of cameras instead of mostly TV.
6. Tank tracks and turrets move. In older recordings turrets are an estimate.
7. Sound: explosions differ, crashes are heard at the impact, wind and sea have no hum, and vehicles idle.
8. The sea moves, also in slow motion and backwards, and stands still when paused.
9. Fewer short freezes.
10. The recordings list says "Keep unlocked recordings: 7 days".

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
| 1 2 3 4 5 6 7 8 | Chase, nose, flyby, free, wing, front, cockpit, TV camera |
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

The list shows which version made each recording, in red if it is not the one you have. Older recordings still open. Recordings made with 0.7.9 do not open in earlier versions. A file that cannot be opened says so and has no "Watch" button.

## Known gaps in 0.7.9
- Enemy markers in Cockpit and Nose, and the dots on the cockpit radar, are an estimate. What a radar really saw is not recorded, so Debrief goes by distance and a clear line of sight.
- Recordings from before 0.7.9 do not hold turret angles, the selected weapon, fuel or flares. Turrets point at what they fire at or the nearest enemy, the weapon is the one fired next or last, and fuel and flares are left out.
- Cockpit: it copies the flat version of the game's display (the game switches between two with F8). The target camera, heat, weight, nozzle and rotor readings are missing, and thrust and RPM follow the throttle. If the copy cannot be made, the display drawn by Debrief takes its place and the log says why.
- The sounds of wind and sea are made by Debrief, because the game has none that fit.
- TV camera: clouds are not taken into account, so one may drift in front of an aircraft that flies high. Flights longer than 20 seconds are shown at the launch and again for the last 8 seconds, with the aircraft in between. Inside a hangar it becomes the chase camera.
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
