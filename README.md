# Debrief 0.7.7

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

New in 0.7.7: a TV camera (key 8), a handheld camera on the ground that zooms in on the aircraft and follows what it fires to the target. From 0.7.6, which was not flown before this: a first person view from the cockpit and a gun camera look for Nose (both prototypes), turning wheels, nosewheel steering and thrust vectoring, cameras that steer around obstacles, pinned units, less haze at a distance, and a button in the main menu. All of this was checked outside the game and has not been seen in the game yet.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version (0.7.6 and 0.7.7)
1. A recording opens paused, in Chase, on the player who recorded it.
2. Shot-down missiles leave smoke that hangs in the air.
3. Impact view pulls back slowly until the shot ends.
4. Director: aircraft first, a flyby when there is nothing to look at, and the followed aircraft stays in the picture. The wing camera sits further back.
5. Cameras move aside for ground, buildings, trees and other aircraft.
6. Wheels turn, the nosewheel steers, and thrust vectoring nozzles move.
7. Units list: the recording player is always on top, and the pin beside a unit puts it right below. The same units lead the "Look at" list.
8. "Distant haze" in Camera & director. 0% turns it off.
9. The speed number between - and + goes back to 1x (key X).
10. The "Debrief replays" button at the top of the main menu.
11. File list: the version that made each recording, in red if it is not this one, and "Auto-deletes in 6 days".
12. Prototype: Cockpit view (key 7).
13. Prototype: gun camera look in Nose (key 2).
14. TV camera (key 8): it stands on the ground, finds the aircraft with a wide view and zooms in, with the movement of a handheld camera.
15. TV camera on a launch: it swings to the missile or bomb and stays with it until the hit, if that place can be seen from the ground.
16. TV camera when the hit is behind a hill or a building: it goes back to the aircraft after the launch.
17. The director uses the TV camera now and then. "TV" in Camera & director turns that off.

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

The list shows which version made each recording, in red if it is not the one you have. Older recordings still open. Recordings made with 0.7.5 or newer do not open in versions before 0.7.5. A file that cannot be opened says so and has no "Watch" button.

## Known gaps in 0.7.7
- TV camera: clouds are not taken into account, so one may drift in front of an aircraft that flies high. Flights longer than 20 seconds are shown at the launch and again for the last 8 seconds, with the aircraft in between. Inside a hangar it becomes the chase camera.
- Cockpit view: the instruments over the glass are drawn by Debrief in the color set for the game's own display, because the original only works in a living aircraft. The screens inside the cockpit stay blank. "Instruments in Cockpit, gun camera in Nose" in Camera & director turns both looks off.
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
