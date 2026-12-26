# Debrief 0.6.0

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

New in 0.6.0: a redrawn, sharp map; enemies and their distances in the lists; much more zoom, with a slider; thin trails; a look-at camera that finds its target again by itself; and a loading screen when a replay opens from the main menu. It was checked outside the game and has not been seen in the game yet.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. Open the map (**M**) and zoom in and out. The ground sharpens within a second or two.
2. Look at the unit list: **All**, **Enemies**, **Friendly**, **Air** and **Ground**, each with distances.
3. Zoom with the wheel or the slider beside the picture. Trails should stay thin.
4. Keep a target in sight with **Look at**, drag with the right mouse button, and let go. The camera should turn back to it.
5. If replays stutter, lower **Far detail** under **Camera and director**. When a replay closes, the log says how long each part of Debrief took per frame.

## Watching a recording
Press F9 in the main menu or in any single player mission on the same map, and pick a file. Replays freeze time, so they do not open in multiplayer.

One mission is one recording, however often you watch it in between. Missions shorter than 5 seconds are not kept. The list is sorted by day, and restarts of the same mission within half an hour are put together.

Current targets are only recorded from 0.5.0 on. For older files the replay goes by the missile in the air or the nearest enemy.

| Key | Does |
| --- | --- |
| F9 | Open, close |
| Space, R | Play or pause, play backwards |
| Left, Right (+Shift) | Jump 10 s (1 s) |
| Up, Down | Faster, slower (0.1x to 16x) |
| N | Next kill |
| Tab | Next aircraft |
| C | Switch between Cinematic and Tactical |
| V | Camera and director settings |
| 1 2 3 4 5 6 | Chase, nose, flyby, free, wing tip, front camera |
| 0 | Director on or off |
| G | Chase camera looks at the current target, or straight ahead again |
| F | Choose what to follow in Cinematic mode |
| Right mouse, wheel | Look around, zoom |
| WASD, Q, E | Move the free camera (Shift is faster) |
| M, L, T | Map, name labels (all, aircraft only, off), flight trails (the last two in Tactical) |
| H | Hide everything for a clean picture |

"Tacview file" in the list saves a copy that opens in the real Tacview. "Delete" removes a recording for good, after asking once more.

## Known gaps in 0.6.0
- Swing wings, tilting engines, weapon bay doors and gun turrets do not move.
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
