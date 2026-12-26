# Debrief 0.4.1

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

Version 0.4.0 could crash the game while a fire or smoke effect was on screen. 0.4.1 fixes that: the replay kept using an effect after it had been removed. The fix was checked outside the game and has not been seen in the game yet.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. Record a new flight. Broken-off parts, fires and smoke only show in recordings made with 0.4.0 or later.
2. Shoot something down, and get shot down yourself.
3. Press **F9**, click **Watch this match so far** and move the mouse to see the controls.
4. If replays stutter, lower **Far detail** under **Camera and director**. When a replay closes, the log says how long each part of Debrief took per frame.

## Watching a recording
Replays freeze time, so they only open in single player. Start any single player mission on the same map, press F9, pick a file.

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
| F | Choose what to follow in Cinematic mode |
| Right mouse, wheel | Look around, zoom |
| WASD, Q, E | Move the free camera (Shift is faster) |
| M, L, T | Map, name labels, flight trails (the last two in Tactical) |
| H | Hide everything for a clean picture |

"Tacview file" in the list saves a copy that opens in the real Tacview.

## Known gaps in 0.4.1
- Swing wings, tilting engines, weapon bay doors and gun turrets do not move.
- Nuclear explosions miss their shock wave.
- Sound: no sonic booms or voices. An aircraft with several kinds of guns uses the sound of the first.
- Aircraft wear the paint of one living aircraft of the same type, or the default paint if there is none. Individual liveries are not recorded.
- An aircraft that rearms with different weapons keeps showing the first ones.
- Destroyed buildings still stand in the replay.
- As a client in someone else's match, you record only what the host sends you.
- Kill credit is worked out from flight paths. Gun kills and crashes show as "destroyed" with no killer.
- Settings are in `BepInEx/config/debrief.replay.cfg` after the first start.

The game also has its own Tacview recorder, in its settings. It makes files for the real Tacview and is separate from this mod.

## Building it from source
Install the .NET 8 SDK, run `./fetch-libs.sh` once, then `dotnet build Debrief.csproj -c Release`.
Tests: `dotnet run --project tests -c Release`. Everything it knows about the game is in `src/Mod/GameBridge.cs`.

The first list of game class names came from the documentation and source of Nuclear Replay by Talamander (0BSD licence). No code was copied.
