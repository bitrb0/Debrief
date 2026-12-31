# Debrief 0.18.2

> **Early access.** Debrief is a work in progress: expect bugs, rough edges and big changes between versions. On the [releases page](https://github.com/bitrb0/Debrief/releases), "Latest" is the version to play with. "Pre-release" is a beta that may not have been tested in the game yet, and older versions may not open its recordings.

## This mod is 100% AI

Everything we made here was made by AI: the replay system, the cameras, the editor, the video renderer, the smoke and vapor, the interface, the code, even this page. A human decided what a replay mode should be, flew it and complained until it was right. The one exception is the pilot's breathing: those are real recordings, see [Credits](#credits). If that bothers you, feel free to cry about it. Everyone else: have fun.

## What it does

**Fly the mission. Then watch it like a movie, take it apart like an analyst, or cut it into a film of your own.**

Debrief records every match by itself and rebuilds the whole battle inside Nuclear Option: every aircraft, missile, explosion and falling building, with the game's own models, sounds and weather. Pause it, rewind it, fly a camera through it, sit in any cockpit, ride a missile to its target, then render the best part to a 4K video. You never have to leave the game.

*Features marked **(beta)** are only in the pre-release for now. Everything else is in the "Latest" download too.*

### Recording
- **Fully automatic.** Start a mission and it records. There is nothing to press and nothing to set up.
- **Works in multiplayer,** as host or as guest. It runs on your own computer only, and the other players do not need it.
- **The whole battle, not only you:** aircraft, helicopters, ships, vehicles, missiles, bombs, gunfire, flares, lasers, damage, ejections, turrets, bay doors, time of day and weather.
- **Small files.** A huge battle of 67 minutes takes about 25 MB.
- **Bookmarks.** Press F3 in flight when something great happens, and find the flag on the timeline later.
- **Modded aircraft and weapons (beta):** their moving parts are recorded and replayed too, without support for each single mod.
- **A tidy library:** sorted by day, with rename, lock and delete, and automatic clean-up of old recordings that you did not lock.

### Full control over time
- Play, pause, **play backwards**, step frame by frame, or go from 0.1x slow motion to 16x.
- Jump from kill to kill, or straight to any event or bookmark on the timeline.
- **Everything rewinds:** smoke, fire, explosions, wrecks, even a mushroom cloud. Collapsed buildings stand up again.
- Watch from the main menu, and the right map loads by itself. Or press F9 in a single player mission.

### Cameras for every shot
- **Ten cameras:** Chase, Nose, Flyby, Free, Wing, Front, Cockpit, TV, Canopy and Pair, which keeps two aircraft in the picture.
- **Custom cameras:** bolt a camera of your own to any place on an aircraft, like an action camera on a real jet. Save it, name it and use it again.
- **TV camera:** a camera operator on the ground who finds a clear view, zooms in by hand, follows the launch to the hit, and sometimes has to find the focus.
- **Ride along** with missiles and bombs, or use **Impact view** to see the hit from the target's side.
- **Automatic director:** sit back while it films the battle, picks the angles, looks ahead for launches and kills, and cuts between cameras. It can show big moments again from several angles, with slow motion on the hit.
- **Free camera** with its own zoom, speed and roll.

### In the cockpit
- **The game's own head-up display and cockpit screens, working in the replay,** with the selected weapon, gunsights, radar and target camera.
- **Gun camera:** the Nose view has F-16 style symbols, and turns to static when the aircraft is lost.
- **See what the missile sees:** a TV picture, a heat picture, radar echoes or enemy radar signals, depending on how it is guided.
- **Warnings and cockpit voice:** missile alarms, radar pings, stall, overspeed, low fuel and engine fire.
- **A pilot who breathes.** Real recorded breaths follow the g. 112 different breaths, and panting after a brutal turn **(beta)**.

### A battlefield that comes back to life
- **Nuclear explosions** with fireball, mushroom cloud, a shock wave that races over the ground, burnt land and collapsing buildings.
- **Aircraft in motion:** landing gear and suspension, swing wings, air brakes, nozzles, rotors, canopies, bay doors and cargo ramps.
- **Aftermath:** aircraft that break apart, burning wrecks, scorched ground, water splashes, ejection seats and parachutes.
- **Takeoffs and landings:** rocket-assisted takeoffs, smoke from the tires at touchdown, hangar doors and carrier lifts that move.
- **Sound with distance:** far explosions arrive late, supersonic jets boom, and an afterburner crackles for kilometres. Distant gunfire turns dull and echoes **(beta)**.
- **Change the sky:** pick another time of day, anything from a clear sky to a storm, and the height of the clouds. One button brings the real conditions back.

### Tactical mode: find out what really happened
- **One key** switches from the clean film picture to labels, numbers, lists and flight trails.
- **A sharp map** drawn from the real terrain, with zoom, icons and trails.
- **Every shot and every kill in a list,** with who fired at whom and what came of it.
- **Four views for the big picture:** Dogfight, Top down, Whole fight and Missile shot.
- **Never lose anybody:** aircraft too far away to see become small 3D models that show which way they fly.
- **Search, pin and follow** any unit, and see the targets it had selected.
- **Clear view** takes away clouds and haze, so nothing hides the fight.
- **Tacview export** for the real Tacview.

### A film editor inside the game
- **Record like a camera crew:** press R, let the battle run and switch cameras. Every switch becomes a new shot.
- **Pick a moment** from a list of kills, crashes and ejections, or let Debrief **make a first draft** for you. The draft tells the story of your own aircraft **(beta)**.
- **A film strip with pictures:** drag shots to reorder them, and pull their ends to trim them. Several pictures along each shot **(beta)**.
- **Moving cameras:** fly along with an aircraft, turn with it, or sweep the scene on a path with points of your own.
- **Speed curves:** go from fast to slow motion and back in the middle of a shot.
- **Undo, redo and automatic saving.** To share a film, send its small file together with the recording.

### Videos that look better than the game can in real time
- **Renders to MP4 with sound,** from 720p to **4K**, at 24, 30 or 60 pictures per second.
- **Up to 32 passes for every picture,** for real motion blur and smooth edges.
- **Effects made only for videos:** vapor with real volume over the wings, Mach cones, rolling flames, and lit smoke that swirls into spirals when an aircraft flies through it.
- **Six film looks:** Natural, Cinema, Golden, Cold, Noir and Old film. Add background blur, glow, grain, cinema bars or fades, and set brightness, contrast, color and warmth.
- **Made for long renders:** it estimates the time, saves its progress, and can go on after a crash. You can also render only a part of a film.

### Make it yours
- **Six designs for the whole interface:** Original, Glass cockpit, Broadcast, Clear glass, Briefing room and Night ops.
- Sliders for the lens, distance, camera shake, blur, haze, sound and more, and a key that hides everything for a clean screenshot.

What does not work yet is listed under "Known gaps" further down.

## What's new

### 0.18 (beta)
- 112 different breaths for the pilot instead of 34, louder and more even.
- The breathing follows the g better: working from about 3 g, straining from about 7 g.
- After a turn of about 7 g or more, the pilot pants and then calms down.

### 0.17 (beta)
- Moving parts of modded aircraft and weapons are recorded and replayed.
- Rockets leave their own tubes, and missiles their own rails.
- The first draft of a film is about your own aircraft.
- Several small pictures along every shot in the editor.
- A preview picture when you choose the part of a film to render.
- Distant gunfire sounds distant.

### 0.16
- Films play back exactly as they were recorded.
- Time of day and weather can be changed.
- Camera paths with several points, and the Pair camera for two aircraft.
- Bookmarks, in flight and in the replay.
- Videos of only a part of a film.

### 0.15
- A new editor: a toolbar and a film strip, recording while you switch cameras, and a first draft made for you.
- Long videos are saved in pieces and can go on after a crash. Heavy smoke renders with much less work.
- Vapor over the wings breaks up in dry air and lies in the shadow of the wing.
- Scorched ground at crashes, and a speed scale for the free camera.
- The Q-4D Hammerhead opens its wings.

### 0.14
- Six designs for the interface.
- Realistic flames, tire smoke and rocket-assisted takeoffs.
- A nuclear shock wave that runs along the ground.
- Mach cones that belong to the air: they flicker, break up and no longer roll with the aircraft.

### 0.13
- Debrief makes videos: MP4 files up to 4K, in better quality than the screen can show.
- Vapor and Mach cones with real volume, and smoke with its own light and shadow that aircraft wind into spirals.
- Tactical has views of its own.

The [changelog](CHANGELOG.md) has every detail, back to the first version.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If other mods already work, you have it.
2. Open the game's folder (Steam: right-click Nuclear Option, Manage, Browse local files).
3. Copy the `BepInEx` folder from this zip into it. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To remove it, delete `BepInEx/plugins/Debrief`. Recordings are in `Debrief Replays` in the game folder and are yours to delete.

## What to look at in this version
1. Record a new flight with a modded aircraft or rocket pod, fire it, then watch the replay up close.
2. In the editor, "First draft": it should tell your own flight only.
3. The film strip: several pictures along each shot.
4. "Only a part" in the Render window: move the mouse over the bar.
5. Pull a hard turn for 10 seconds or more, level out, and listen in the Nose and Cockpit cameras: the pilot pants, then calms down.
6. A wreck's large smoke cloud, a landing and hard turns in a video.

Recordings from 0.9.0 on hold every explosion and every fallen house exactly. In older ones, what a nuclear weapon knocked down is worked out by the game's own rules.

**Multiplayer:** the mod records on your own computer while you play, also as a guest. Watch the recording after you have left the match, from the main menu. Each player can record on their own. The mod adds nothing to the match itself.

## Making a cinematic
Open a recording in Cinematic and press O, or the "Editor" button. A toolbar and a film strip appear above the main timeline. There are three ways to begin:

- **Record.** Press R, or the red button, and let the replay run. Every time you switch to another camera, a new shot begins. Press R again to stop.
- **Pick a moment.** A list of kills, crashes and ejections. A click adds that moment as a shot.
- **Make a first draft for me.** Debrief puts the best moments together. Change what you do not like.

Then work on the shots:

1. Click a picture on the strip to choose that shot. Drag it to another place in the film, and drag its ends to make it shorter or longer.
2. "Camera" shows all cameras for this shot. One press changes it.
3. "Movement" lets the camera travel. "Fly along" keeps it beside an aircraft, "Turn with it" also turns when the aircraft does, and "Sweep the scene" goes from one view to another. You are taken to the end of the shot: move the camera to where it should finish, then press "Show it". Under "On the way" you can add points in between, each with its own place, view, zoom and roll.
4. "Speed" makes a shot slow or fast. Click the line to add a point, and drag points up or down to change the speed in the middle of a shot.
5. The switch "Recording" and "Cinematic" says what you are looking at: the whole recording, or your film.
6. "Undo" or Ctrl+Z takes back the last change, Ctrl+Y brings it back. "Help", in the menu with the name of the film, shows these steps at any time.

It saves by itself, and later plays from the page "Cinematics" of the Debrief menu. While a film plays, the camera keys do nothing, so a stray key cannot end it. Esc goes one step back.

A cinematic is a small file that refers to its recording. To share one, send both files: the cinematic goes into `Debrief Replays/Cinematics`. Edits from older versions are moved there by themselves.

## Making a video
1. Press "Render" in the editor, or beside a cinematic on the page "Cinematics" of the main menu.
2. Choose size, pictures per second, quality and look. "Only in videos" lists what the normal replay does not have: realistic vapor and Mach cone, smoke that swirls when an aircraft flies through it, realistic flames, and finer textures.
3. Choose a folder. Without a choice, videos go to `Debrief Replays/Videos`.
4. The box at the bottom right says how long it will take. It is a rough guess that gets better with every video on your own computer. Heavy smoke can make it take much longer. "Only a part" makes a video of a piece of the film.
5. Press "Start rendering". First the sound is recorded once at normal speed, which you do not hear. Then every picture is made from several passes. Leave the game open meanwhile. "Stop" ends it without a file.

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
| 1 2 3 4 5 6 7 8 9 | Chase, nose, flyby, free, wing, front, cockpit, TV, canopy camera. Tactical only has chase and free |
| P | Pair: keeps two aircraft in the picture |
| F3 | Bookmark, while flying and in the replay |
| [ and ] | Roll the free camera |
| K | Custom camera: one of your own, fixed to the aircraft |
| 0 | Director on or off |
| O | Editor, in Cinematic |
| R | In the editor: starts and stops recording |
| Ctrl+Z, Ctrl+Y | In the editor: undo, redo |
| B | Ride along with what the followed aircraft fires, then return to it |
| J | Follow its current target from the same angle, then return to it |
| I | Impact view: show a hit with a TV camera, or from a place the target flies past. On or off |
| G | Chase camera looks at the current target, or straight ahead again |
| F | Choose what to follow in Cinematic mode |
| Right mouse, wheel | Look around, zoom |
| WASD, Q, E | Move the free camera (Shift is faster) |
| Wheel, free camera | Zoom |
| Right mouse held and wheel, free camera | How fast it flies. The scale is at the right |
| M, L, T | Map, name labels (all, aircraft only, off), flight trails (the last two in Tactical) |
| H | Hide everything for a clean picture |

"Tacview file" in the list saves a copy that opens in the real Tacview. "Delete" removes a recording for good, after asking once more. "Rename" changes the name and keeps the date.

"Lock" moves a recording to **Saved Recordings** and protects it. Recordings that are not locked are deleted when they are older than 30 days. This happens when the game starts, and the log names each file. The list says "Auto-deletes in ... days" for the last week. The button at the bottom of the list changes the number of days or turns it off. Tacview files are never deleted.

The list shows which version made each recording, in red if it is not the one you have. Older recordings still open. Recordings made with 0.17.0 or later only open in 0.17.0 or later. A file that cannot be opened says so and has no "Watch" button.

## Known gaps in 0.18.2
- Mods: what moves on a modded aircraft or weapon, and what is hidden or shown, is only in recordings made with 0.17.0 or later. Smoke, light and sound that a mod makes with its own code are not recorded. Of a unit, up to 255 parts are followed.
- A long recording says how long it is by the times of its file. A copied file may give no warning.
- Videos of the Cockpit camera show the display drawn by Debrief, not the copy of the game's own one that a replay shows. The Nose camera is the same in both.
- Crashes: the game lets the middle part of a broken aircraft slide on for hundreds of metres. Debrief slows it down to match the other pieces and adds a blast at the impact. The recording and the Tacview export keep what the game did.
- Canopy camera: its place is worked out from the size of the aircraft's parts. The first time you pause a replay, this version saves one picture per aircraft in `Debrief Replays/Canopy pictures 0.13.0`, so all of them can be checked. You can delete that folder.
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
- Bay doors and cargo ramps: recordings since 0.12.0 say when they were open. In older ones it is worked out from what was fired or dropped. Cargo in the hold is only known once it leaves, so what was never unloaded is not shown.
- Impact view: a target more than 18,000 ft above the ground is too far away for a TV crew, so it flies past a standing camera instead.
- Multiplayer: positions of other players arrive with small errors. Debrief evens them out while playing. The file and the Tacview export keep what was recorded.
- The small pictures on the film strip are taken one after the other when nothing is played, so new shots show an empty frame for a moment.
- The renderer is a first version. There is no music. The game's clouds are drawn at the size of your screen, so in 4K they are softer than the rest. Burning wrecks and explosions swirl a little less than missile smoke when an aircraft flies through them.
- Realistic vapor goes by speed, load, angle of attack and height. The recording does not know how damp the air was.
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

## Credits
- **Breathing sounds:** the breaths and the background noise inside the mask are cut and stitched together by AI from real, declassified military recordings in the public record.
- **Nuclear Replay** by Talamander (0BSD licence): the first list of game class names came from its [documentation and source](https://github.com/Talamander/nuclear-replay). No code was copied.
- **Nuclear Option:** the aircraft, the world and most of the sounds you see and hear in a replay are the game's own.
- **AI:** Claude, by Anthropic.
