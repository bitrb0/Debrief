# Debrief 0.19.1

> **Early access.** Debrief is a work in progress, so expect bugs, rough edges and big changes between versions. On the [releases page](https://github.com/bitrb0/Debrief/releases), "Latest" is the version to play with. A "Pre-release" is a beta that may not have been tested in the game yet, and older versions of Debrief may not open its recordings.

## This mod is 100% AI

Everything here was made by AI: the replay system, the cameras, the editor, the video renderer, the smoke and vapor, the UI, the code, even this page. A human decided what a replay mode should be, flew it and complained until it was right. The one exception is the pilot's breathing: those are real recordings, see [Credits](#credits). If that bothers you, feel free to cry about it. Everyone else: have fun.

## What it does

**Fly the mission. Then watch it like a movie, study it like an analyst, or cut it into a film of your own.**

Debrief automatically records every match and rebuilds the whole battle inside Nuclear Option: every aircraft, missile, explosion and falling building, with the game's own models, sounds and weather. Pause it, rewind it, fly a camera through it, sit in any cockpit, ride a missile to its target, then render the best part as a 4K video. You never have to leave the game.

*Features marked **(beta)** are only in the pre-release for now. Everything else is in the "Latest" download too.*

### Recording
- **Fully automatic.** Start a mission and it records. There is nothing to press and nothing to set up.
- **Works in multiplayer,** whether you host or join. It only runs on your computer, and the other players don't need it.
- **The whole battle, not just you:** aircraft, helicopters, ships, vehicles, missiles, bombs, gunfire, flares, lasers, damage, ejections, turrets, bay doors, time of day and weather.
- **Small files.** A huge 67-minute battle takes up about 25 MB.
- **Bookmarks.** Press F3 in flight when something great happens, and find the flag on the timeline later.
- **Modded aircraft and weapons (beta):** their moving parts are recorded and replayed too, with no need for special support for each mod.
- **A tidy library:** recordings are sorted by day, and you can rename, lock or delete them. Old ones that you haven't locked are cleaned up automatically.

### Full control over time
- Play, pause, **play in reverse**, step frame by frame, or go anywhere from 0.1x slow motion to 16x speed.
- Jump from kill to kill, or straight to any event or bookmark on the timeline.
- **Everything rewinds:** smoke, fire, explosions, wrecks, even a mushroom cloud. Collapsed buildings stand back up.
- Watch from the main menu, and the right map loads by itself. Or press F9 in a single-player mission.

### Cameras for every shot
- **Ten cameras:** Chase, Nose, Flyby, Free, Wing, Front, Cockpit, TV, Canopy and Pair, which keeps two aircraft in the picture.
- **Custom cameras:** mount your own camera anywhere on an aircraft, like an action camera on a real jet. Save it, name it and use it again.
- **TV camera:** a camera operator on the ground who finds a clear view, zooms in, follows a missile from launch to impact, and sometimes has to find the focus.
- **Ride along** with missiles and bombs, or use **Impact view** to see the hit from near the target.
- **Automatic director:** sit back while it films the battle, picks the angles and has the camera ready before a launch or a kill. It can replay big moments from several angles, with slow motion on the hit.
- **Free camera** with its own zoom, speed and roll.

### In the cockpit
- **The game's own head-up display and cockpit screens, working in the replay,** with the selected weapon, gunsights, radar and target camera.
- **Gun camera:** the Nose view has F-16 style symbols, and cuts to static when the aircraft is destroyed.
- **See what the missile sees:** a TV picture, a heat picture, radar echoes or enemy radar signals, depending on how it is guided.
- **Warnings and cockpit voice:** missile alarms, radar pings, stall, overspeed, low fuel and engine fire.
- **A pilot who breathes.** Real recorded breaths that react to the g-force. There are 112 of them now, plus panting after a brutal turn **(beta)**.

### A battlefield that comes back to life
- **Nuclear explosions** with a fireball, a mushroom cloud, a shock wave that races over the ground, scorched land and collapsing buildings.
- **Aircraft in motion:** landing gear and suspension, swing wings, air brakes, nozzles, rotors, canopies, bay doors and cargo ramps.
- **Aftermath:** aircraft that break apart, burning wrecks, scorched ground, water splashes, ejection seats and parachutes.
- **Takeoffs and landings:** rocket-assisted takeoffs, tire smoke at touchdown, and moving hangar doors and carrier lifts.
- **Sound with distance:** far-off explosions arrive late, supersonic jets boom, and an afterburner crackles for kilometers. Distant gunfire turns dull and echoes **(beta)**.
- **Change the sky:** pick another time of day, any weather from clear to stormy, and the height of the clouds. One button brings the real conditions back.

### Tactical mode: find out what really happened
- **One key** switches from the clean film picture to labels, numbers, lists and flight trails.
- **A sharp map** drawn from the real terrain, with zoom, icons and trails.
- **Every shot and kill in a list,** showing who fired at whom and whether it hit.
- **Four views for the big picture:** Dogfight, Top down, Whole fight and Missile shot.
- **Never lose track of anyone:** aircraft too far away to see become small 3D models that show which way they are flying.
- **Search, pin and follow** any unit, and see which targets it had selected.
- **Clear view** removes clouds and haze, so nothing hides the fight.
- **Tacview export,** for opening a recording in the real Tacview.

### A film editor inside the game
- **Record like a camera crew:** press R, let the battle run and switch cameras. Every switch becomes a new shot.
- **Pick a moment** from a list of kills, crashes and ejections, or let Debrief **make a first draft** for you. The draft focuses on your own aircraft **(beta)**.
- **A film strip with thumbnails:** drag shots to reorder them, and drag their ends to trim them. Longer shots show several thumbnails **(beta)**.
- **Moving cameras:** fly along with an aircraft, turn with it, or sweep across the scene on a path you set yourself.
- **Speed curves:** go from fast to slow motion and back in the middle of a shot.
- **Undo, redo and automatic saving.** To share a film, send its small file together with the recording.

### Videos that look better than the game can in real time
- **Renders to MP4 with sound,** from 720p to **4K**, at 24, 30 or 60 frames per second.
- **Up to 32 passes per frame,** for real motion blur and smooth edges.
- **Effects made just for videos:** realistic vapor over the wings, Mach cones, rolling flames, and naturally lit smoke that swirls into spirals when an aircraft flies through it.
- **Six film looks:** Natural, Cinema, Golden, Cold, Noir and Old film. Add background blur, glow, grain, cinema bars or fades, and adjust brightness, contrast, color and warmth.
- **Made for long renders:** it estimates the time, saves its progress, and can continue after a crash. You can also render just part of a film.

### Make it yours
- **Six designs for the whole UI:** Original, Glass cockpit, Broadcast, Clear glass, Briefing room and Night ops.
- Sliders for the lens, distance, camera shake, blur, haze, sound volume and more, and a key that hides everything for a clean screenshot.

What doesn't work yet is listed under "Known gaps" further down.

## What's new

### 0.19 (beta)
- Huge recordings should open without the long "not responding" moment.
- Videos render faster and look the same. The graphics card now puts the pictures together and paints the smoke, flames and vapor.
- Smoke outside the picture no longer costs render time.
- Before the graphics card helps, Debrief checks that it makes the same pictures as the processor. If not, the processor does the work as before.
- "Measure" in the Render window tries out the film and tells you between which times the render will most likely take.

### 0.18 (beta)
- The smoke of landing tires now swirls in the wake of the aircraft.
- The lines of the pitch ladder fade in and out instead of flickering at the edges.
- The picture no longer flashes for one frame when a missile with the Nose camera hits.
- While rendering, Debrief explains what "backed up" means and when the HUD is missing from the preview.
- 112 different breaths for the pilot instead of 34, all louder and more even in volume.
- The breathing matches the g-force better: the pilot works harder from about 3 g and strains from about 7 g.
- After a turn of about 7 g or more, the pilot pants and then calms down.
- Two breaths moved from calm flight to medium turns.

### 0.17 (beta)
- Moving parts of modded aircraft and weapons are recorded and replayed.
- Rockets fire from their own tubes, and missiles from their own rails.
- The first draft of a film focuses on your own aircraft.
- Longer shots in the editor show several thumbnails.
- A preview picture helps you choose which part of a film to render.
- Distant gunfire sounds distant.

### 0.16
- Films play back exactly as they were recorded.
- You can change the time of day and the weather.
- Camera paths with several points, and the Pair camera for two aircraft.
- Bookmarks, both in flight and in the replay.
- You can render just part of a film.

### 0.15
- A new editor with a toolbar and a film strip. It can record while you switch cameras, and make a first draft for you.
- Long videos are backed up in segments and can continue after a crash. Heavy smoke renders much faster.
- Vapor over the wings breaks up in dry air and is shaded by the wing.
- Scorched ground at crash sites, and a speed scale for the free camera.
- The Q-4D Hammerhead unfolds its wings.

### 0.14
- Six designs for the UI.
- Realistic flames, tire smoke and rocket-assisted takeoffs.
- A nuclear shock wave that runs along the ground.
- More natural Mach cones that flicker, break up and no longer roll with the aircraft.

### 0.13
- Debrief can make videos: MP4 files up to 4K, in better quality than the game can show on screen.
- Vapor and Mach cones with real depth, and smoke with its own light and shadow that swirls when aircraft fly through it.
- Tactical mode has its own views.

The [changelog](CHANGELOG.md) has every detail, back to the first version.

## Install
1. You need BepInEx 5, the mod loader that Nuclear Option mods use. If you already have other mods working, you have it.
2. Download the Debrief zip from the [releases page](https://github.com/bitrb0/Debrief/releases) and open it.
3. Open the game's folder. In Steam, right-click Nuclear Option, then choose Manage and Browse local files.
4. Copy the `BepInEx` folder from the zip into the game's folder. `Debrief.dll` should end up in `BepInEx/plugins/Debrief`.

To uninstall it, delete `BepInEx/plugins/Debrief`. Your recordings stay in `Debrief Replays` in the game's folder until you delete them yourself.

## What to test in this version
1. Record a new flight with a modded aircraft or rocket pod, fire some weapons, then watch the replay up close.
2. Let the editor make a first draft. It should only show your own flight.
3. Check the film strip in the editor. Longer shots should show several thumbnails.
4. Turn on "Only a part" in the Render window and move the mouse over the bar. A preview picture should appear.
5. Pull a hard turn of at least 7 g for 10 seconds or more, then level out. In the replay, listen in the Nose and Cockpit cameras: the pilot should pant, then calm down.
6. Make a video with a wreck's large smoke cloud, a landing and some hard turns.

## Watching a recording
Click the "Debrief replays" button in the main menu, or press F9 in the main menu or in a single-player mission on the same map. Then pick a recording. It opens paused.

**Multiplayer:** Debrief records while you play, even if you joined someone else's match. Replays freeze time, so you can't open them during a multiplayer match. Leave the match first, then watch from the main menu. Each player can make their own recording, and the mod adds nothing to the match itself.

| Key | What it does |
| --- | --- |
| F9 | Open or close Debrief |
| Space, R | Play or pause, play in reverse |
| Left, Right (+Shift) | Jump 10 seconds (1 second) |
| , and . | Step back or forward one frame (1/30 of a second). Hold to keep going |
| Up, Down | Faster, slower (0.1x to 16x) |
| X | Back to normal speed (1x) |
| N | Next kill |
| Tab | Next aircraft |
| C | Switch between Cinematic and Tactical |
| V | Camera and director settings |
| 1 2 3 4 5 6 7 8 9 | Chase, Nose, Flyby, Free, Wing, Front, Cockpit, TV and Canopy camera. Tactical only has Chase and Free |
| P | Pair camera: keeps two aircraft in the picture |
| K | Custom camera: one of your own, fixed to the aircraft |
| 0 | Turn the director on or off |
| B | Ride along with whatever the followed aircraft fires, then return to it |
| J | Show the followed aircraft's current target from the same angle, then return to it |
| I | Turn Impact view on or off. It shows a hit through the TV camera, or from a spot that the target flies past |
| G | Point the Chase camera at the current target, or straight ahead again |
| F | Choose who to follow in Cinematic |
| F3 | Set a bookmark, in flight or in the replay |
| Right mouse button, wheel | Look around, zoom |
| WASD, Q, E | Move the Free camera (Shift is faster) |
| [ and ] | Roll the Free camera |
| Wheel with the Free camera | Zoom |
| Right mouse button + wheel with the Free camera | Change how fast it flies. The scale is on the right |
| O | Open the editor, in Cinematic |
| R | In the editor: start or stop recording |
| Ctrl+Z, Ctrl+Y | In the editor: undo, redo |
| M, L, T | Map, name labels (all, aircraft only, off), flight trails. Labels and trails are only in Tactical |
| H | Hide everything for a clean picture |

### Managing your recordings
- **One mission is one recording,** no matter how often you stop to watch it. Missions shorter than 5 seconds are not kept.
- **Sorting:** the list is sorted by day. Restarts of the same mission within half an hour are grouped together.
- **"Tacview"** saves a copy that opens in the real Tacview. These copies are never deleted automatically.
- **"Rename"** changes the name but keeps the date. **"Delete"** asks once more, then removes the recording for good.
- **"Lock"** moves a recording to **Saved Recordings** and protects it from automatic deletion.
- **Automatic deletion:** when the game starts, Debrief deletes unlocked recordings that are more than 30 days old. The list warns you during the last week, and the log names every deleted file. Use the button at the bottom of the list to change the number of days or turn this off.
- **Versions:** the list shows which version made each recording, in red if it isn't the one you have. Older recordings still open, but recordings made with 0.17.0 or later need 0.17.0 or later. If a file can't be opened, the list says so and there is no "Watch" button.

## Making a cinematic
Open a recording in Cinematic and press O, or click the "Editor" button. A toolbar and a film strip appear above the main timeline. There are three ways to start:

- **Record.** Press R or the red button and let the replay run. Every time you switch cameras, a new shot begins. Press R again to stop.
- **Pick a moment.** Choose from a list of kills, crashes and ejections. Click one to add it as a shot.
- **Make a first draft for me.** Debrief puts the best moments together, and you change whatever you don't like.

Then work on your shots:

1. **Select a shot** by clicking its picture on the strip. Drag it to move it, or drag its ends to make it shorter or longer.
2. **"Camera"** shows all the cameras you can use for this shot. Click one to switch to it.
3. **"Movement"** makes the camera travel. "Fly along" keeps it beside an aircraft, "Turn with it" also turns when the aircraft does, and "Sweep the scene" moves from one view to another. Debrief takes you to the end of the shot, where you move the camera to its final position and press "Show it". Under "On the way" you can add points in between, each with its own position, view, zoom and roll.
4. **"Speed"** makes a shot slower or faster. To change the speed in the middle of a shot, click the line to add a point, then drag it up or down.
5. **The "Recording" and "Cinematic" switch** changes between the whole recording and your film.
6. **"Undo"** or Ctrl+Z takes back the last change, and Ctrl+Y brings it back. For a reminder of these steps, open the menu with your film's name and choose "Help".

Your film saves automatically. To watch it later, open the "Cinematics" page of the Debrief menu. The camera keys are off while a film plays, so you can't end it by accident. Esc goes back one step.

A cinematic is a small file that needs its recording to play. To share one, send both files. The cinematic goes into `Debrief Replays/Cinematics`. Films from older versions, which were called edits, are moved there automatically.

## Making a video
1. Press "Render" in the editor, or next to a cinematic on the "Cinematics" page of the main menu.
2. Choose the size, frame rate, quality and look. Under "Only in videos" are the effects that normal replays don't have: realistic vapor, Mach cones, smoke and flames, and sharper textures.
3. Choose a folder if you like. Otherwise, videos are saved in `Debrief Replays/Videos`.
4. To render just part of the film, use "Only a part".
5. Check the time estimate at the bottom right. "Measure" renders short trials all over the film and then says between which times the render will most likely take. Without it, the time comes from the videos made on your computer so far. A film that takes longer than about four minutes is measured by itself when you start it.
6. Press "Start rendering" and leave the game open. Debrief first records the sound at normal speed, which you won't hear, and then renders the film frame by frame. "Stop" cancels the render. A long video that was stopped or crashed can be continued from its last backup.

## Known gaps in 0.19.1

**Recordings**
- Recordings contain what your computer receives. If you join someone else's match, that is only what the host sends you.
- Older recordings know less than new ones, so Debrief estimates or leaves out what is missing:
  - Before 0.17.0: moving parts of modded aircraft and weapons.
  - Before 0.12.0: when bay doors and cargo ramps were open.
  - Before 0.10.0: the full list of selected targets. These recordings only know one, plus any with a missile on the way.
  - Before 0.9.3: laser beams of aircraft.
  - Before 0.9.2: the moment a missile lost its target.
  - Before 0.9.0: exact explosions and collapsed buildings. Nuclear damage is worked out with the game's own rules.
  - Before 0.7.9: turret angles, selected weapons, fuel and flares.
  - Before 0.5.0: selected targets. The replay uses the target of the missile in the air, or of the last shot.
- In multiplayer, other players' positions arrive with small errors, and their missiles appear late. Debrief corrects both during playback, but the recording and the Tacview export keep the original data.
- Kill credit is worked out from flight paths. Gun kills and crashes show as "destroyed" without naming a killer.
- If you copy a recording file, the note that warns you about a long recording may be missing.

**Mods**
- Smoke, light and sound that a mod creates with its own code are not recorded.
- Debrief tracks up to 255 parts per unit.

**Aircraft and the world**
- Individual liveries are not recorded. Aircraft wear the paint of another aircraft of the same type in the mission, or the default paint if there isn't one.
- An aircraft that rearms with different weapons keeps showing its first ones.
- Recordings don't say when canopies or hangar doors moved, so Debrief works it out. A canopy may stay closed when a pilot gets out at an air base, and a hangar door that opened for nobody stays shut.
- Cargo only appears if it was unloaded during the recording.
- A map building that was destroyed in the recording still appears if it is standing in the mission you watch from.
- In a crash, the game lets the middle part of a broken aircraft slide on for hundreds of meters. Debrief slows it down to match the other pieces and adds an explosion at the impact. The recording and the Tacview export keep what the game did.

**Cockpit and Nose**
- The cockpit display is a copy of the game's flat version (F8 switches between two in the game). It has no nozzle or rotor readings. Heat, thrust and RPM are estimated from the throttle, and mass from the airframe, fuel and remaining weapons.
- If the display can't be copied, Debrief draws its own and the log says why. Videos always use the one that Debrief draws.
- Enemy markers, radar dots, radar pings, alarms and missile seeker views are estimates based on positions, distance and line of sight. They may not match the flight exactly.
- Gunsights don't account for the drag of the rounds, so the lead circle can be slightly off at long range.
- The cockpit voice doesn't warn about rotor speed or about a helicopter sinking into its own downwash.
- The target camera shows one target at a time and has no landing view. It costs some frame rate, and you can turn it off under "Camera & director".
- The pilot's breathing is worked out from the recorded turns.
- The game has no screen for the back seat of the T/A-30 or the VT-7. In the T/A-30, Debrief adds one that shows the same as the front screen.

**Cameras**
- The TV camera doesn't film aircraft above the clouds when there are more than a few. For flights longer than 20 seconds, it shows the launch and the last 5 to 8 seconds, with the aircraft in between. Where it can't see anything, such as inside a hangar, another camera takes over.
- Impact view uses a standing camera instead of the TV camera when the target is more than 18,000 ft above the ground.
- The director only uses a custom camera on the type of aircraft it was made for.
- The position of the Canopy camera is estimated from the size of the aircraft's parts. To help with checking it, Debrief saves one picture per aircraft in `Debrief Replays`, in a folder named "Canopy pictures" and the version, the first time you pause a replay. You can delete that folder.

**Sound**
- There are no radio messages.
- Up to 32 sounds play at once, the most important first. In a very large battle, quiet ones are left out.
- An aircraft with several kinds of guns uses the sound of the first one.
- Wind, the crackle of a distant afterburner and the roar of a missile's booster are made by Debrief, because the game has no sounds that fit.

**Editor and videos**
- New shots on the film strip show an empty frame for a moment, because their pictures are only made while nothing is playing.
- The video renderer is a first version and has no music.
- The game draws its clouds at the size of your screen, so they look softer than everything else in a 4K video.
- Burning wrecks and explosions swirl a little less than missile smoke when an aircraft flies through them.
- Realistic vapor depends on speed, load, angle of attack and altitude, but the recording doesn't know how humid the air was.

**Settings**
- After the first start, you'll find all settings in `BepInEx/config/debrief.replay.cfg`. The brightness of the cabin lamp, for example, is `CabinLight`.
- Cloud quality follows the game's own graphics settings.
- Videos are drawn and put together by the graphics card. When it cannot do a part of that, or makes a different picture, the processor does it, which is slower, and the log says why. `GraphicsCard = false` in the settings file leaves all of it but the drawing to the processor.

The game also has its own Tacview recorder, which you can find in its settings. It makes files for the real Tacview and has nothing to do with this mod.

## Building it from source
Install the .NET 8 SDK, run `./fetch-libs.sh` once, then run `dotnet build Debrief.csproj -c Release`. The shaders are packed already, in `src/Shaders`. After changing one in `shaders/Assets`, run `./build-shaders.sh`, which needs the game's version of Unity (6000.3.28f1). To run the tests, use `dotnet run --project tests -c Release`. Most of the code that talks to the game is in `src/Mod/GameBridge.cs`.

## Credits
- **Breathing sounds:** the breaths and the background noise inside the mask were cut and stitched together by AI from real, declassified military recordings in the public record.
- **Nuclear Replay** by Talamander (0BSD license): the first list of game class names came from its [documentation and source](https://github.com/Talamander/nuclear-replay). No code was copied.
- **Nuclear Option:** the aircraft, the world and most of the sounds you see and hear in a replay are the game's own.
- **AI:** Claude, by Anthropic.
