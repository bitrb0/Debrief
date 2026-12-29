# Debrief 0.11.0

An in-game replay mode for Nuclear Option with two modes: **Cinematic** (a clean picture with film cameras) and **Tactical** (labels, numbers and lists).

New in 0.11.0: a first editor for films of your own, custom cameras in the director, air brakes and wings that move smoothly, and a TV camera that does not stay behind a hill. `CHANGELOG.md` has the details.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. The editor (Cinematic, key O). See "Making an edit" below.
2. The director with custom cameras: it uses the ones you made, on the type of aircraft they were made on.
3. Air brakes and swing wings: smooth in every camera.
4. The TV camera in hilly land: it should not keep filming a hill.
5. Canopy camera: the screen of the back seat in the T/A-30.

Recordings from 0.9.0 on hold every explosion and every fallen house exactly. In older ones, what a nuclear weapon knocked down is worked out by the game's own rules.

**Multiplayer:** the mod records on your own computer while you play, also as a guest. Watch the recording after you have left the match, from the main menu. Each player can record on their own. The mod adds nothing to the match itself.

## Making an edit
1. Open a recording in Cinematic and press O.
2. Find a moment, choose a camera, press "Add shot". It takes 8 seconds from there. While the director is on, its whole current shot is added instead.
3. Click a shot in the list to work on it. Drag the two handles to trim it, or stop at a moment and press "Start here" or "End here". The two sliders set its speed at the start and at the end.
4. For another camera, choose or move one with the bar at the bottom, then press "Use the camera I see". With a free or custom camera, move on and press "End at the view I see" to let it glide there.
5. "Play all" plays it. It saves by itself, and later plays from "Edits" in the list of recordings.

An edit is a small file that refers to its recording. To share one, send both files: the edit goes into `Debrief Replays/Edits`.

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
| K | Custom camera: one of your own, fixed to the aircraft |
| 0 | Director on or off |
| O | Editor, in Cinematic |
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

The list shows which version made each recording, in red if it is not the one you have. Older recordings still open. Recordings made with 0.10.0 or later only open in 0.10.0 or later. A file that cannot be opened says so and has no "Watch" button.

## Known gaps in 0.11.0
- Crashes: the game lets the middle part of a broken aircraft slide on for hundreds of metres. Debrief slows it down to match the other pieces and adds a blast at the impact. The recording and the Tacview export keep what the game did.
- Canopy camera: its place is worked out from the size of the aircraft's parts. The first time you pause a replay, this version saves one picture per aircraft in `Debrief Replays/Canopy pictures 0.11.0`, so all of them can be checked. You can delete that folder.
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
- TV camera: when there are more than a few clouds, it does not film aircraft above them at all, because Debrief does not know where the gaps are. Flights longer than 20 seconds are shown at the launch and again for the last 5 to 8 seconds, with the aircraft in between. Where it can see nothing, for example inside a hangar, another camera takes over.
- Hangar doors: no recording says when they moved, so it is worked out from who appeared inside. A door that opened for nobody stays shut.
- Gunsights are worked out from the recorded flight with the game's own rules, without the drag of the rounds. The lead circle can be a little off at long range.
- Laser beams of aircraft are only in recordings from 0.9.3 on, and the moment at which a missile loses its target from 0.9.2 on.
- Missiles: in a multiplayer match a friend's missile is shown late. Debrief moves the last seconds of its flight so that it ends where the game says it went off. The file and the Tacview export of older versions keep what was recorded.
- Cockpit voice: worked out from the recorded flight with the limits of the game's own instruments. Warnings about rotor speed and about sinking into a helicopter's own downwash are missing.
- The game has no screen for the back seat of the T/A-30 and the VT-7. The one in the T/A-30 in the Canopy camera is added by Debrief and shows the same as the front one.
- Weapon bay doors do not move.
- The editor is a first version: no undo, no fades, no music, and it does not save a video. Record the screen for that.
- The director uses a custom camera only on the type of aircraft that it was made on.
- Recordings from before 0.10.0 know one selected target at a time, plus those with a missile on the way.
- Sound: no radio messages. An aircraft with several kinds of guns uses the sound of the first.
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
