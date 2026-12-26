# Debrief 0.2.0 (first test build)

An in-game replay mode for Nuclear Option: Ace Combat style cameras plus Tacview style analysis.

**This build has never run inside the game.** It compiles, its recording, analysis, camera plan and Tacview export pass
their tests, and the game parts it relies on were checked against the files of Nuclear Option 0.35.3 (Unity 6000.3.28).
What it looks like in the game is unknown until the first test below.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## First test (about 10 minutes)
1. Start any single player mission, fly for two minutes and fire something.
2. Press **F9**. The window should say "Recording now". Click **Watch this match so far**.
3. Note what looks wrong: missing or plain box aircraft, wrong positions, a camera that jumps, panels that do not click.
4. Press **F9** again. The mission should carry on as before.
5. Keep `BepInEx/LogOutput.log` from the game folder before starting the game again. It has a "Game check" list and any errors.

Do this first test in single player. After it works, try recording a match with friends. Only you need the mod.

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
| 1 2 3 4 5 | Chase, orbit, nose, flyby, free camera |
| 6 | Director: automatic camera cuts |
| Right mouse, wheel | Look around, zoom |
| WASD, Q, E | Move the free camera (Shift is faster) |
| M, L, T | Map, name labels, flight trails |
| H | Hide everything for a clean picture |

"Tacview file" in the list saves a copy that opens in the real Tacview.

## Known gaps in 0.2.0
- No guns or tracers, no sound, no engine glow, and control surfaces do not move.
- Aircraft wear the paint of one living aircraft of the same type, or the default paint if there is none. Individual liveries are not recorded.
- Destroyed buildings still stand in the replay.
- As a client in someone else's match, you record only what the host sends you.
- Kill credit is worked out from flight paths. Gun kills and crashes show as "destroyed" with no killer.
- Settings are in `BepInEx/config/debrief.replay.cfg` after the first start.

The game also has its own Tacview recorder, in its settings. It makes files for the real Tacview and is separate from this mod.

## Building it from source
Install the .NET 8 SDK, run `./fetch-libs.sh` once, then `dotnet build Debrief.csproj -c Release`.
Tests: `dotnet run --project tests -c Release`. Everything it knows about the game is in `src/Mod/GameBridge.cs`.

The first list of game class names came from the documentation and source of Nuclear Replay by Talamander (0BSD licence). No code was copied.
