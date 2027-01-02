# Debrief changelog and build notes

Debrief is an in-game replay mode for Nuclear Option. It combines film-style replays (Cinematic mode) with Tacview-style analysis (Tactical mode). It was started from scratch in December 2026 as a curiosity project, and the code is written by Claude from one player's flight tests and feedback. See `README.md` for installing, keys and known gaps.

## At a glance

| Version | Date (US Eastern) | Recording format | Main change | Result in the game |
| --- | --- | --- | --- | --- |
| 0.19.1 | 1 Jan 2027 | 13 | Huge recordings open with a much shorter standstill | Not tested in the game yet |
| 0.19.0 | 1 Jan 2027 | 13 | Videos render faster with the graphics card, and smoke outside the picture costs no time | Not tested in the game yet |
| 0.18.4 | 1 Jan 2027 | 13 | Landing smoke swirls in the wake, steady pitch ladder, no flash when a missile hits, clearer words while rendering | Not tested in the game yet |
| 0.18.3 | 31 Dec 2026 | 13 | Two breaths moved from calm flight to medium turns | Not tested in the game yet |
| 0.18.2 | 31 Dec 2026 | 13 | Breathing follows the g better: medium from 3 g, high from about 7 g | Played with: the breathing limits sound right. A video of 19,535 pictures crashed once in the graphics driver, went on from its backup and was finished |
| 0.18.1 | 31 Dec 2026 | 13 | Breaths louder and more even | Not tested in the game yet |
| 0.18.0 | 31 Dec 2026 | 13 | Many more breaths for the pilot, sorted by ear, and panting after hard turns | Not tested in the game yet |
| 0.17.0 | 31 Dec 2026 | 13 | Moving parts of modded aircraft and weapons, rockets that leave their own tubes, a first draft about your own aircraft, more pictures in the editor, distant gunfire, fixes from the test of 0.16.0 | Not tested in the game yet |
| 0.16.1 | 30 Dec 2026 | 12 | Bookmarks in flight cause no error any more, and have a key of their own (F3) | See the test report of 0.16.0 |
| 0.16.0 | 30 Dec 2026 | 12 | Films play back exactly as they were recorded, time of day and weather, camera paths, a camera for two aircraft, bookmarks, part of a film as video | 47 checks were made and 2 failed, others passed with remarks. A gap between aircraft and vapor from below, no scorched ground in a long battle, wingtip trails appeared at full length, large smoke clouds and tire smoke barely stirred, cargo stood in the closed door, the first draft followed anybody |
| 0.15.3 | 30 Dec 2026 | 12 | Long videos are saved in pieces and can go on after a crash, much less work for smoke, wing vapor that breaks up and is shaded | A whole film of 6,744 pictures was made without a crash, 1 to 2 seconds a picture. Vapor could still be seen through the aircraft from below, tire smoke was far too big, films did not play back the way they were recorded, and the engine sounded unsteady at idle |
| 0.15.2 | 30 Dec 2026 | 12 | The editor stays at the end of a new shot, speed scale for the free camera, scorched ground at crashes | Automatic tests without errors. The first long video crashed inside the game engine after 7 hours; all of its pictures could be rescued. Missiles in hard turns had two smoke trails, and vapor over the wings was too bright in shadow |
| 0.15.1 | 29 Dec 2026 | 12 | The Q-4D opens its wings | Played with in multiplayer, no errors. Renaming in the editor and the place of the scrub bar needed a fix |
| 0.15.0 | 29 Dec 2026 | 12 | A new editor above the main timeline: record while switching cameras, film strip, first draft | Not tested in the game yet |
| 0.14.2 | 29 Dec 2026 | 12 | No dark line around aircraft that roll in their own vapor | Automated test only: 205 checks passed, 14 failed. A thin dark line was still there, and a crash camera lost the wreck |
| 0.14.1 | 29 Dec 2026 | 12 | New Mach cones in videos: smooth clouds that belong to the air, flicker and break up | Seen in test videos only: a dark line around rolling aircraft. The rest is tested together with 0.14.2 |
| 0.14.0 | 29 Dec 2026 | 12 | Six looks for the screens, rocket-assisted takeoffs, tire smoke, realistic flames, a shock wave along the ground, vapor without layers, steadier smoke | The Mach cone looked like straws and rolled with the aircraft; the rest is tested together with 0.14.2 |
| 0.13.2 | 29 Dec 2026 | 12 | New smoke in videos with light and shadow of its own, and wakes that wind it up into spirals | Passed most of 22 checks; missile smoke sometimes came as single balls, smoke flickered and aircraft barely moved it, black trail behind ejected aircraft |
| 0.13.1 | 29 Dec 2026 | 12 | New vapor and Mach cones in videos, drawn as real volumes with their own shadows, stronger wake in smoke | Checked in the game with automatic tests only; smoke was still that of the game, with stripes across the trails, and aircraft tore it without winding it up. Later: vapor showed its layers and came through the wing, and moved too slowly |
| 0.13.0 | 29 Dec 2026 | 12 | Renders cinematics to MP4 videos with effects of their own, Track Following, own views and 3D symbols in Tactical, search for units | Checked in the game with automatic tests only; vapor looked like thin glossy layers, smoke hardly moved, Chase sat inside opening parachutes. Later: slow motion on hits did not start, own cameras in the editor could not be moved, the background blur missed distant aircraft, ground vehicles were missing in Top down |
| 0.12.0 | 29 Dec 2026 | 12 | An editor that is easier to follow and harder to break, bay doors and cargo ramps, steady formations in multiplayer, steadier sound, film moves removed | Passed all 12 checks; altitude units overprinted in Nose, dropped cargo jittered and had no parachute, the crash view showed one piece of the wreck only, the CI-22's engine was quiet, the glide had few uses |
| 0.11.0 | 28 Dec 2026 | 11 | A first editor for films of your own, custom cameras in the director, air brakes and wings that move in every picture, a TV camera that gives up on a blocked view | Mostly passed; a stray key closed the editor's film, the glide was confusing, film moves were too jerky to keep, distant explosions looked bad in Nose, sounds cut in and out, formations trembled in multiplayer, wingtip trails left the tips of swing wings, the C-75's cargo doors stood still |
| 0.10.0 | 28 Dec 2026 | 11 | Cameras of your own that stay fixed to an aircraft, smooth large battles, smaller files, kills visible from far away, all selected targets shown, swing wings and air brakes | Mostly passed, large battles were far smoother; air brakes and wings moved in visible steps, a chase-like view although Chase was off, the TV camera stared at a hill for seconds, the T/A-30's back screen was half hidden, distant kills looked bad outside Nose, film moves still felt unpolished |
| 0.9.3 | 28 Dec 2026 | 10 | Cockpit voice, missiles that end where they hit, breathing in Cockpit, marked target in Nose, lasers recorded | Passed, also in a multiplayer match, except the VT-7's back seat, which still had no screen; air brakes snapped open, wings did not swing, distant kills showed almost no fire, freezes and a TV camera below the ground in a very large battle |
| 0.9.2 | 28 Dec 2026 | 10 | Gunsights and selected weapon in Nose and Cockpit, hangar doors, lasers, sounds of wheels and gear, clearer Tactical markers and map | Mostly passed, 15 of 17 checks; Medusa's laser was not recorded, no screen in the VT-7, helmets and roof cut open in the Medusa's cabin, a friend's missile ended behind the aircraft it hit, TV camera in the water at the start of Dustbowl |
| 0.9.1 | 28 Dec 2026 | 9 | Fixes from the first multiplayer match, real breathing, a director that notices when its view is blocked | Passed almost everything, breathing included; false missile alarms, silence behind supersonic jets, hangar doors stood still, no lasers, dark cockpit screens in some Canopy cameras. The multiplayer fixes are still to be tested |
| 0.9.0 | 28 Dec 2026 | 9 | Nuclear explosions with mushroom cloud, shock wave, burnt land and collapsing buildings, forward and in reverse | Mostly passed, also in a first multiplayer match; a guest's recording opened on the wrong map, cameras stayed at the hangar after a respawn, smoke froze in reverse, breathing not good enough, some shots too wide |
| 0.8.4 | 27 Dec 2026 | 8 | Missiles show what their seeker sees, crackling afterburner, new film moves, clear sky in Tactical | Mostly passed; launch smoke still striped, breathing not realistic enough, the Canopy camera trembled and its lamp was too bright, dark corners in the cockpit popped in and out, missile launches louder than jets |
| 0.8.3 | 27 Dec 2026 | 8 | Cockpit warnings, violent afterburner, formations, wide crash views, no more empty sky | Mostly passed; missile smoke still drawn as thin lines, crash view opened too late and ended on an empty field, afterburner too loud and like wind, breath like surf, film moves mostly looked like the chase camera |
| 0.8.2 | 27 Dec 2026 | 8 | Smoother flight and film moves, pilot's breath in the nose camera, haze as in the game | Mostly passed; breathing barely audible, afterburner too tame, crackling with two aircraft taxiing, cameras followed missiles into empty sky, odd missile smoke |
| 0.8.1 | 27 Dec 2026 | 8 | Film moves for the director, crashes that end where they happen, no crackling | Passed; film moves were choppy, sat too far away and came too often, clouds looked poor without haze, odd vapor cones and heat haze, the Canopy camera still jittered a little |
| 0.8.0 | 27 Dec 2026 | 8 | Target camera, Canopy camera, loud explosions and hits, moving canopies | Mostly passed; target camera rolled with the aircraft, one crash looked odd, hit sounds without a hit, some crackling, camera buttons squeezed |
| 0.7.9 | 26 Dec 2026 | 8 | The game's own HUD in the cockpit, turrets and tracks, human TV camera, new sounds | Mostly passed; doubled pitch ladder and flicker in the HUD, the TV camera rarely followed missiles, explosions, gunfire and ambience too quiet, crashes sounded like scraping, debris moved as one clump, some freezes |
| 0.7.8 | 26 Dec 2026 | 7 | Fuller sound, working suspension, looser cameras, colored HUD markers | Mostly passed; explosions all sounded alike, sea and wind sounded like a fan, the TV camera moved too fast and stared at wrecks, and the director showed little else |
| 0.7.7 | 26 Dec 2026 | 7 | TV camera on the ground that follows launches to the target | Passed; TV camera "perfect", but it could film through trees, swung too fast between missiles of a salvo, and sound was too quiet |
| 0.7.6 | 26 Dec 2026 | 7 | Cockpit and gun camera prototypes, moving wheels and nozzles, pins | Passed (tested as part of 0.7.7); haze flickered, and the director's chase view looked the wrong way |
| 0.7.5 | 26 Dec 2026 | 7 | Flares, ejections, burning wrecks, collapsible UI panels | Passed; shot-down missile smoke fades too fast, and the director sometimes films empty sky |
| 0.7.4 | 26 Dec 2026 | 6 | Recorded weather, smarter director | Passed, except water bursts, fuel trucks and wing camera |
| 0.7.3 | 26 Dec 2026 | 5 | Water splashes, knots and Mach | Mostly passed; "Whole battle" stayed on one aircraft |
| 0.7.2 | 26 Dec 2026 | 5 | Impact view, new UI | Passed |
| 0.7.1 | 26 Dec 2026 | 5 | Frame stepping, engine glow fix | Passed (tested as part of 0.7.2) |
| 0.7.0 | 26 Dec 2026 | 5 | Smaller files; lock, rename, clean-up | Passed; engine glow too bright |
| 0.6.1 | 26 Dec 2026 | 4 | "Look at" fixes | Passed |
| 0.6.0 | 26 Dec 2026 | 4 | New map, zoom, unit tabs | Passed; "Look at" could jump to a wrong target |
| 0.5.0 | 26 Dec 2026 | 4 | Main menu replays, file list, "Look at" | Mostly passed; enemies missing from the unit list |
| 0.4.1 | 25 Dec 2026 | 3 | Crash fix | No crashes or errors |
| 0.4.0 | 25 Dec 2026 | 3 | Sound, wrecks, fires, game map | Crashed the game. Do not use |
| 0.3.0 | 25 Dec 2026 | 2 | Cinematic and Tactical modes | Worked, but blurry, with errors and stuck clouds. Do not use |
| 0.2.0 | 25 Dec 2026 | 1 | Corrected against the real game files | First version run in the game. Worked, with basic visuals |
| 0.1.0 | 25 Dec 2026 | 1 | First version | Never run in the game |

**Sharing recordings:** a version opens its own recording format and all older ones, but not newer ones. Everyone watching a recording should have the version that made it, or a later one.

## Versions

### 0.19.1
- **Opening huge recordings:** the game stood still for about 28 seconds with a battle of 4,141 units, and Windows said that it was not responding. Splashes in lakes and the sea, landings and the plan of the director are now worked out beside the game.
- The log says how long each step of opening a recording took.

### 0.19.0
- **Videos are made faster**, and look the same. The graphics card used to wait for the processor most of the time. Now it does nearly all of the work: it puts the pictures together and paints smoke, flames, vapor and Mach cones.
- In the higher qualities several passes of a picture are drawn each time the game's world is brought up to date, instead of one. The camera and everything that flies near it are still at the exact moment of each pass.
- **The time a video takes is measured.** "Measure" in the Render window tries the film out at up to 12 places and says between which times it will most likely be. Longer films are measured by themselves before they begin. While rendering, the time that is left goes by what the pictures really take.
- **Heavy smoke takes about a third of the time to work out**, and looks the same. That goes for smoke torn up by aircraft, its shadows and its layout in the picture.
- **Smoke outside the picture costs next to no time.** It is no longer torn up, shaded and laid out. Smoke whose shadow falls into the picture still is, so what you see is the same.
- **The graphics card is checked first.** Before it helps for the first time, it and the processor make the same small pictures. If they differ, the processor does that part alone, and the log says why.
- The shaders are packed for Vulkan too, besides Direct3D 11 and 12.
- "GraphicsCard" in the settings file, under Render, turns the new way off.
- The log says at the end of a video how much time each part of the work took.
- The work on the graphics card, the measured time estimate and the faster smoke come from a contribution on GitHub (pull request 1).

### 0.18.4
- **Videos:** the smoke of landing tires is wound up by the wake of the aircraft. The air runs along the ground to the sides and curls up there. About a third of the smoke stays together as a bank.
- **Videos:** when a missile with the Nose camera hits, the static starts in the same picture. Before, one picture showed the plain view from inside the target.
- **HUD:** lines of the pitch ladder fade towards the edges and near the compass instead of switching on and off.
- **Render window:** "segments" and "backed up" instead of "pieces" and "saved", with a note on what it means. Another note says that the HUD is missing only from the preview.

### 0.18.3
- Two breaths now play in medium turns instead of calm flight, raised to the loudness of the other medium ones.

### 0.18.2
- **Sound:** the pilot works from about 3 to 6 g, and strains from about 7 g on. Before, straining began at about 4 g.
- **Sound:** only turns of about 7 g or more lead to panting. After a medium turn the pilot goes back to calm breathing.

### 0.18.1
- **Sound:** quiet breaths are louder, and the breaths of each kind are about equally loud. Panting is raised the most.

### 0.18.0
- **Sound:** 112 different breaths instead of 34, sorted by ear into calm, working, high load and panting.
- **Sound:** after a hard turn the pilot pants, then breathes quickly for a while, then calms down. The longer and harder the turn, the longer it takes.

### 0.17.0
- **Mods:** the recorder watches every moving part that the game itself does not control, on modded aircraft, weapons and missiles, and writes down where it is while it moves. The replay moves the same part. Nothing about any single mod is built in. File format 13.
- **Rockets and missiles** slide along their own rail or out of their own tube, and appear where they left it. Drum launchers turn.
- **Vapor:** no gap any more between the aircraft and the vapor from below. Wingtip trails grow behind the wing and linger. All vapor is about 25% faster.
- **Smoke:** aircraft stir large clouds of wrecks where they fly through, and tire smoke again. Flames have twice the detail.
- **Cargo** stands in the hold, waits for the ramp and rolls out.
- **Scorched ground:** the marks nearest to the camera are shown instead of the newest 150, and they are drawn at any distance.
- **First draft:** only what your own aircraft had a part in.
- **Editor:** several pictures along each shot. **Render window:** times at both ends of a part, and a small picture under the mouse.
- **Sound:** gunfire from far away is dull, softer and echoes.
- **Free camera:** the wheel zooms, the wheel with the right mouse button held sets the speed.
- **UI:** the button in the main menu moves out of the way of other mods' buttons, "Recorded conditions" in the Sky window, a note for recordings of 30 minutes or more, and a message in place of the black screen before a render.

### 0.16.1
- A bookmark while flying caused an error, and could hide the buttons of the replay.
- The key for bookmarks is F3. F7 and F8 are used by other mods and by the game.

### 0.16.0
- Editor: a recorded shot plays back exactly as it was seen while recording, with the same place, zoom and rides with missiles. "Angle" at the shot says how long a camera stays where it is, and older films have "As I recorded it".
- Editor: a handle on the timelines to drag them by, and four buttons that jump to the start, the cut before, the cut after and the end.
- Editor: camera paths with several points. Each point has its own place, view, zoom and roll.
- New camera "Pair" (P) that keeps two aircraft in the picture.
- Time of day and weather can be changed for a replay and for a film, also in videos. "Back to recorded" brings back what it really was.
- Bookmarks: F3 while flying or in the replay puts a flag on the timeline.
- Free camera: zoom and speed have a scale each, side by side, and the camera can roll.
- Videos: only a part of a film can be made. The time it will take is worked out with the smoke in it, and says that it is a rough guess.
- Videos: smoke, vapor and Mach cones take the colors of the sun and the sky.
- Videos: vapor can not be seen through the aircraft from below, and moves as fast as the air that flows over the wing says.
- Videos: tire smoke starts at the wheels, is small, and stays for a while.
- Missiles leave from their rails and flares from their dispensers.
- Rocket pods have their paint. They were green.
- Videos: smoke, vapor and Mach cones lie in the shadow of the clouds above them.
- Sound: jets and explosions many kilometers away are quieter, so they no longer disturb the engine you listen to.
- TV camera: aircraft high above do not vanish for a moment while it zooms.
- Render window: titles do not cover each other, shorter texts.

### 0.15.3
- Smoke in videos: worked out a few times for every picture and no longer for each of up to 32 passes. In between only flames move on. The way smoke is made and looks is the same.
- Smoke in videos: shadows are remembered properly when there is a lot of smoke.
- Long videos are saved every 10 minutes ("SaveEvery" in the settings file). After a crash or Stop, the Render window of the same cinematic offers to continue. The pieces are joined without encoding them again.
- Missiles have one smoke trail in hard turns. The smoke of the motor used to be blown along the body of the missile and not along its path.
- Vapor over the wings: a little thinner, in the shadow of the wing when the sun is behind it, never visible through the wing from below, and with the damp and dry patches, flicker and breakup of the Mach cones.
- Sound of videos: time moved in small jerks while the sound was recorded, which made the pitch of things flying past tremble.
- The main menu shows the running version in its corner.

### 0.15.2
Recordings and cinematics keep their format.

- **Fixed:** after a shot is recorded or added in the editor, the scrub bar stays on its last moment. It used to go back to the beginning, so the next shot did not continue the action.
- **Fixed:** a cinematic that gets a new name in the editor stands in the list under that name at once.
- **Added:** a speed scale for the free camera, at the right where the zoom is for other cameras. The speed also shows in the middle of the picture while the wheel turns.
- **Added:** burst fuel tanks scorch the ground in replays, as they do in the game. A crash leaves its dark strip behind, and it goes away again when you rewind.
- **Changed:** while a video records its sound, the instruments of the Nose camera are on the screen. They were in the finished video before, but missing in this first run.
- **Changed:** in videos the target camera is drawn once for every picture instead of many times.

### 0.15.1
A small fix. Recordings and cinematics keep their format, and old recordings show it too.

- **Fixed:** the wings of the Q-4D Hammerhead stayed folded up for the whole replay. It is built that way in the game and opens them in the first two seconds, which Debrief did not know. Its wing tip vapor and lights move along with them.
- **Changed:** Debrief does not start while the mod Particle Effects Overhaul is active. Only one of the two runs at a time until both are finished.

### 0.15.0
Recordings and saved cinematics keep their format.

- **Changed:** the editor is a toolbar and a film strip above the main timeline. The panel at the side is gone. Shots have small pictures, can be dragged to another place, and are trimmed at their ends.
- **Added:** recording. Press R and switch cameras while the replay runs, and every switch begins a new shot.
- **Added:** "Pick a moment", a list of kills, crashes and ejections, and "Make a first draft for me".
- **Added:** menus for the camera, the movement and the speed of a shot. The speed is a line with as many points as you like. Redo with Ctrl+Y.
- **Fixed:** the last of the dark line beside aircraft that roll in their own vapor. The mist behind and in front of the aircraft changed places abruptly at the edge of the painted part, and now they fade into each other.
- **Fixed:** the crash camera stays with the burning wreck. Before, it could follow the many small pieces that fall behind, or turn back to whoever fired when the aircraft broke up some seconds after the hit.

### 0.14.2
Result of the automated test in the game: 205 checks passed, 14 failed. The pictures showed two real faults, both fixed in 0.15.0. Smoke, flames, tire smoke, takeoff rockets, slow motion and the six looks came out as planned.

Only videos change. Recordings keep their format. Everything from 0.14.0 and 0.14.1 that no player has tested yet is tested with this version.

- **Fixed:** a dark, ragged line around aircraft that roll in their own vapor or Mach cone. The mist is painted in two parts, behind the aircraft and in front of it. In a quick roll the outline drifted off the place where the two meet, by up to 4 points of the painting, and only 2 were allowed for. Now it is 8 for most videos and 12 for aircraft that fill the picture or videos in 4K.

### 0.14.1
Only the Mach cones of videos change. Recordings keep their format.

- **Changed:** the Mach cone is a smooth cloud now, after Navy photos and footage of a fast F-22 pass. The streaks that looked like straws are gone.
- **Changed:** the cone belongs to the air. Its shape and patches follow the flight path and the world, so it stays put when the aircraft rolls. Only a gentle lean towards the lifting side of the wing goes along, as in reality.
- **Added:** damp and dry air. Patches of hundreds of metres make a cone come and go, layers a few metres high can leave it only above or only below the aircraft, and small lumps fray it. Everywhere the same rule decides: there is mist where the air gets colder than its dampness allows.
- **Added:** hard turns and quick rolls stir up the air, which tears the cone. The shock that ends it trembles a little.
- **Fixed:** an aircraft with its afterburner on was measured together with the flame. On the FS-12 that made the cone over 40% too large and put its small rear cloud behind the aircraft.
- **Removed:** the small cloud over the cockpit near the speed of sound.
- The same moment always looks the same, also after rewinding and when a video is made again.

### 0.14.0
Recordings keep their format. Takeoff rockets also show in old recordings, tire smoke as well.

- **Added:** six looks for all screens of Debrief: Original, Glass cockpit, Broadcast, Clear glass, Briefing room and Night ops. The cog in the main menu window shows them beside each other.
- **Added:** rocket-assisted takeoffs, with flames, smoke, light and sound.
- **Added:** smoke from the tires at touchdown, on hard ground.
- **Added:** realistic flames in videos, with rolling balls of fire for explosions. They replace the hot air over the ground.
- **Added:** now and then a shot of the TV camera begins out of focus, and the operator turns the ring until it is sharp. "Camera & director" turns it off.
- **Changed:** the shock wave of a nuclear explosion raises a wall of dust that runs along the ground, over hills and valleys. The flat white disc that floated in the air lies on the sea now, as in the game.
- **Changed:** vapor and Mach cones of videos are worked out for every line of sight, and know where the aircraft is. They no longer look like stacked flakes, nothing shows through a wing, and they move twice as fast. The cone is streaked and lets some light through, instead of being one solid white sheet.
- **Changed:** smoke of videos no longer flickers when puffs come and go, fast missiles leave one trail instead of single balls, and aircraft push, tear and thin it much more.
- **Changed:** the crash view looks at the densest part of the wreckage.
- **Changed:** Missile shot in Tactical glides to a new missile. Altitude is gone. Top down, Dogfight, Whole fight and Missile shot show ground units at any distance.
- **Fixed:** slow motion on hits. The game calls an aircraft destroyed some seconds after the hit, and Debrief waited for that. It now works with every camera in Cinematic.
- **Fixed:** "End the shot here" in the editor takes the view of any camera, and plays the result.
- **Fixed:** the chase camera in the editor and in videos looks at the aircraft, not above it.
- **Fixed:** background blur is sharp at the distance of what the camera films, also far away, and a long lens no longer smears it.
- **Fixed:** the ramp opens before cargo leaves, so vehicles no longer pass through the closed door.
- **Fixed:** sounds stop while the replay is paused or the timeline is dragged.
- **Fixed:** no black trail behind an ejected aircraft in Cinematic and in videos.

### 0.13.2
Only videos change. Recordings keep their format.

- **Added:** new smoke for videos, after footage of missile launches, a test crash, flares and wake studies. Every puff is a small cloud that is bright on the side of the sun, dark on the other, and shadowed by the smoke around it. Fresh smoke is lumpy, old smoke falls into threads. It is used for trails, fires, explosions, dust, steam and launches up to about 3 km from the camera. "Realistic smoke" in the render window turns it off.
- **Changed:** aircraft leave two whirls behind their wing tips, as strong as their weight, speed and turn make them. Smoke near them is wound up into spirals, pressed down between the wings and slowly mixed with the air. This also works on smoke that is made behind an aircraft, like that of its own flares.
- **Changed:** fire lights up the smoke around it, but black smoke stays black.
- **Changed:** smoke that is blown at the ground, as behind a missile launcher, spreads out over it and curls up. The game lets it pass through the ground.
- **Changed:** the renderer follows torn smoke from picture to picture instead of working it out anew each time, so long trails do not hold it up.
- **Fixed:** trails of smoke had stripes across them.

### 0.13.1
Only videos change, and the camera for dropped cargo. Recordings keep their format.

- **Changed:** the vapor of videos is made anew, after papers on the physics of condensation and photographs. It is a volume of droplets now instead of thin layers. It lies over the wing where the air pressure is low, and how high it stands follows from how quickly that low pressure fades away from the wing. It shadows itself, glows when it is seen against the sun, and lets the aircraft show through where it is thin.
- **Changed:** on a slow wing the vapor eases off toward the rear edge. Near the speed of sound it reaches back to the shock and is cut off there.
- **Changed:** the cloud at the speed of sound is thin at its slanted front, full at the back, and ends at the shock within a few centimetres. A small second cloud can stand behind the canopy, and another one at the tail.
- **Changed:** the whirls from the wing roots widen toward the rear and burst when the turn is hard. The lines behind the wing tips have soft edges.
- **Changed:** an aircraft that flies through smoke tears a hole into it and drags it along more strongly.
- **Fixed:** the Chase camera no longer sits between the lines of an opening parachute. It films dropped cargo from the side until it has landed.

### 0.13.0
Recordings keep their format, so nothing changes for the ones you have.

- **Added:** a renderer. It turns a cinematic into an MP4 video with sound, from the editor or from the main menu. Sizes from 720p to 4K, 24, 30 or 60 pictures per second, four qualities, six looks, and sliders for motion blur, background blur, glow, grain, dark corners, brightness, contrast, color and warmth. It says how long it will take, lets you choose the folder, and can be stopped. Every picture is made from several passes, which gives real motion blur and smooth edges.
- **Added, only in videos:** vapor that lies on the wings in torn sheets, ropes from the wing roots, thin lines behind the wing tips, and a disc-shaped cloud with a sharp rear edge near the speed of sound. They replace the game's own vapor. Smoke is blown back, pressed down and rolled up when an aircraft flies through it. Hot air over the ground can be switched on, and textures are finer.
- **Changed:** edits are now called cinematics and have a page of their own in the Debrief menu. Old ones are moved along.
- **Changed:** "Make the camera glide" is now "Track Following". It works from every camera and can stay with something that moves: beside it, or turning with it. The old glide from one place to another is still there for landscapes.
- **Changed:** Tactical only has the free and the chase camera, and five views with symbols: Dogfight, Top down, Whole fight, Missile shot and Altitude. The director stays in Cinematic.
- **Added:** aircraft within 15 nautical miles of the camera are small 3D models in Tactical when they are too far away to be seen. They show which way each one flies, and disappear up close.
- **Added:** the director can show hits, crashes and ejections again from two to four angles in all. Off by default, under "Camera & director".
- **Added:** a search box above the list of units.
- **Added:** parachutes on dropped cargo, and cargo in the hold before it leaves.
- **Fixed:** dropped cargo jumped back and forth. It now falls evenly, also in recordings that you already have.
- **Fixed:** after a crash or a hit in the air, the camera opens up to the whole field of wreckage and follows its middle.
- **Fixed:** slow motion on hits only worked while riding a missile. It now works for every kill that is in the picture.
- **Fixed:** the unit beside the altitude in Nose and Cockpit was covered by the scale.
- **Changed:** the CI-22's engine and propeller are louder.

### 0.12.0
Recordings have a new format, so a recording made with this version needs this version or a later one.

- **Changed:** the editor. While a film plays or is only watched, camera and director keys do nothing but show a hint, so a stray key cannot end it. Changing a camera or making it glide are now steps of their own, with a box that says what to do and one button to accept or cancel. Clearer button names, a hint for the button under the mouse, a "Help" page with six steps, a page at the end of the film, and Undo (Ctrl+Z).
- **Added:** the doors of weapon bays and the cargo ramps move. New recordings hold when they were open. In older ones it is worked out from what was fired or dropped.
- **Changed:** Impact view only uses the TV camera, or a standing camera that the target flies past when it is too high for a TV crew. Nuclear explosions keep their own view.
- **Changed:** distant explosions in Nose are redrawn: a short white flash, an uneven fireball, and smoke that drifts. They no longer show in the target camera.
- **Fixed:** other players' aircraft jumped a few metres back and forth in multiplayer recordings, which showed most in formation. This also helps recordings that you already have.
- **Fixed:** the pilot's breath stopped and started again after every stumble of the picture and all through slow motion. It now catches up unheard, and one breath fades into the next.
- **Fixed:** engines cut out when more than 12 units were near. It is now the 20 nearest, and the least audible sounds are left out first. Breath and alarms always keep their place.
- **Fixed:** wingtip trails stay at the tips of wings that swing.
- **Removed:** film moves ("Movie moves"). They were too jerky. An old edit that uses one opens with the TV camera in its place.

### 0.11.0
- **Added:** a first version of an editor, in Cinematic, with the "Editor" button or the O key. Pick moments of a recording, give each its own camera, trim them, put them in any order, split them, and set the speed at the start and at the end of each. Free and custom cameras can move smoothly from one view to another. An edit saves by itself as a small `.edit` file in `Debrief Replays/Edits` and plays from the list of recordings. It needs its recording, so a recording that is used by an edit is not deleted automatically.
- **Added:** the director uses your custom cameras, on the type of aircraft that each was made on. All of them can be turned off under "Camera & director", and each one in its own panel.
- **Changed:** the custom camera panel can be closed. Pressing Custom or Free again brings it back.
- **Changed:** flash, fire and smoke of kills beyond the normal drawing distance only show in the Nose camera.
- **Changed:** film moves are off by default and down to the calm ones: a slow pass, a wide view from the side, and a pull-back from the nose, plus the views past a wingman or back at a hit. They begin and end more softly and are only used in steady flight.
- **Changed:** the VT-7 has no back screen any more, because there is no panel to put it on. The one in the T/A-30 is a single flat screen with a sharper picture.
- **Fixed:** air brakes, swing wings, doors and nozzles moved in 5 to 18 steps a second. They now move in every picture.
- **Fixed:** the wing camera slid behind the aircraft when it kept a target in view, which looked like the chase camera. It now stays beside the aircraft. When a camera has nothing to show, the director no longer falls back on Chase if that is turned off.
- **Fixed:** the TV camera kept filming a hill for seconds after the aircraft went behind it. It now looks for places with a clear view of the whole stretch, may film from a hovering helicopter, moves on when the view is blocked, and hands over to another camera meanwhile.
- **Fixed:** some short freezes at cuts of the director. Places for the TV camera are now found several seconds ahead, a little at a time.
- **Fixed:** a planned shot could change its camera in the middle of a takeoff.

### 0.10.0
The middle number goes up when a version brings new features or a new recording format, the last number when it only fixes and polishes. This one has both of the former.

- **Added:** cameras of your own. In the Free camera, fly up to an aircraft and press "Attach". The camera then stays fixed to it like an action camera on a real jet. Move and turn it, save it under a name, rename it, change it or delete it. Saved cameras work on every aircraft, under "Custom" or with the K key, and are kept in `Debrief Replays/Cameras.txt`.
- **Added:** every target a pilot has selected is marked, not only one. Marks that would touch share one label, such as "SFB-81 Darkreach x2", and each target keeps its own box. Recordings made with this version know all selected targets. Older ones know one, plus those that have a missile on the way.
- **Added:** wings that swing back at high speed.
- **Added:** explosions, fire, smoke trails and falling debris of a kill can be seen from far away, out to about 80 nautical miles for the flash and smoke, also in the Nose camera.
- **Changed:** large battles run smoothly. Mushroom clouds share a fixed amount of work per frame, aircraft models are prepared ahead in small steps, and the cockpit voice and alarms are worked out in the background.
- **Changed:** recordings of large battles are about 30% smaller. A battle of 67 minutes goes from 35 MB to about 25 MB. Older recordings still open.
- **Changed:** the map and its labels reach as far as the whole battle. The game stops drawing at 80 km, which Debrief raises while a replay is open.
- **Changed:** the back seat of the T/A-30 and the VT-7 gets its screen in a new way: Debrief looks for a free, flat place in front of the pilot, and otherwise hangs the screen at arm's length.
- **Fixed:** air brakes and split flaps open and close at their real speed instead of within one frame.
- **Fixed:** tires no longer sink into the deck of a carrier.
- **Fixed:** the picture stopped for up to a fifth of a second whenever a camera turned to a fire that had been burning for minutes, most of all with the TV camera and the director. A zoomed-in camera also no longer works out fires and explosions that are not in its picture.
- **Fixed:** the TV camera could stand below the ground on maps with high mountains.

### 0.9.3
- **Added:** the cockpit voice in Nose and Cockpit, for every aircraft and also in older recordings: stall with its horn, overspeed, raise and lower the gear, low fuel, engine fire and failure. The sounds and limits are the game's own. In Nose all warnings sound as if they come over an intercom.
- **Added:** "TGT" and corner marks at the target in Nose. Below it stands whether a missile would reach it, and how many seconds the missiles on their way still need.
- **Added:** the pilot's breath in the Cockpit camera, quieter than in Nose.
- **Added:** a screen for the back seat of the T/A-30 and the VT-7 in the Canopy camera. The game has none there.
- **Changed:** aircraft flown by players stand at the top of the unit list, right below your own and pinned ones, and first under "Look at".
- **Changed:** tires, landing gear and rattles are louder and duller in Nose and Cockpit.
- **Fixed:** missiles that ended behind the aircraft they hit. A friend's missile is shown late in a match, by up to a hundred metres. The game does tell the exact place of the explosion, so the last seconds of the flight are now moved to end there. This also works for older recordings, from 0.9.0 on.
- **Fixed:** the laser of the EW-25 Medusa was never recorded. In flight the game takes an aircraft apart into loose pieces, and Debrief looked for the laser in the wrong one. New recordings only.
- **Fixed:** the VT-7 had a hole in place of its screen in the Canopy camera.
- **Fixed:** the Canopy camera in the EW-25 cut open helmets, seats and the roof. It now draws things as close as five centimetres and stands a little lower and further back.
- **Fixed:** the TV camera stood in the water at the start of a recording on a ship. The ship was only known a fraction of a second later.
- **Fixed:** the director looks ahead for cameras that stand still, and takes another angle before a hill gets in the way instead of a second after.

### 0.9.2
- **Added:** the Nose camera shows the selected weapon and its sight: a lead circle for guns, a crosshair for turrets, a range scale with "SHOOT" and "OUT OF RANGE" for missiles, and the point of impact with a countdown for bombs. The Cockpit camera shows the game's own symbols for the same.
- **Added:** hangar doors and carrier lifts move, with their sound. No recording says when, so it follows from who appears inside. This also works for older recordings.
- **Added:** high-energy lasers with beam, sparks and sound. New recordings only (format 10).
- **Added:** tires that roll, chirp and scrub, landing gear that folds and locks, and the rattle of the cockpit. Outside they are heard from close by, in Cockpit and Nose always.
- **Added:** once a radar missile has its target, its screen shows where that is expected to go and where both will meet.
- **Added:** "No sound in Tactical mode" under "Camera & director", on by default.
- **Changed:** all heights, speeds and distances follow the units in the game's own settings. The `Imperial` line in the settings file is gone.
- **Changed:** Tactical has name plates in the style of the panels, brighter trails with a dark edge, and marks with a dark rim. Plates no longer cover each other. The map has the same, plus a line for where each aircraft is headed.
- **Changed:** formation shots hold both aircraft and stay much closer. When there is not enough room, the picture moves towards the one it follows.
- **Changed:** calmer breaths in easy flight and while taxiing, no engine whine between them, and a little more volume.
- **Changed:** much less Doppler effect on guns.
- **Changed:** "Ride missiles" and "Follow target" are off whenever a replay opens.
- **Fixed:** missile alarms without a missile. The recording only kept the last target of a missile, so one that had lost its target or flew past still counted. Now it keeps every change. In older recordings, the way the missile flies decides.
- **Fixed:** silence behind a supersonic jet in cameras that fly along. They now hear the jet, with the boom, as soon as they fall behind its wings.
- **Fixed:** cockpit screens were dark in Canopy cameras that stand outside the glass, and the one of the EW-25 Medusa stood too far back.

### 0.9.1
- **Added:** the pilot's breath and the noise inside the mask in the Nose camera come from a real cockpit recording. 36 single breaths were cut out of it, from calm to straining, and are chosen by how hard and how long the aircraft turns. A tired pilot breathes harder for a while. The noise between the breaths is remade from the background of the same recording and grows with speed.
- **Added:** the director takes another angle when land, a house, trees or clouds are in front of what it films for more than one second.
- **Added:** the mod's version for mod managers that read a `meta.json`.
- **Changed:** aircraft that break up are recorded about twice as often for two seconds, and their pieces three to four times as often, from the exact moment they come off. This only helps new recordings. The files still have format 9.
- **Changed:** the director uses the Nose camera and not the Chase camera, unless you choose otherwise. Settings that are already saved stay as they are.
- **Changed:** a formation is only shown as a whole when that does not make the aircraft in it tiny. A small jet beside a large transport now fills the picture.
- **Changed:** the TV camera does not film aircraft above the clouds, and needs a clear view of more of the way.
- **Removed:** the folder for your own breathing sounds.
- **Fixed:** recordings made as a guest in multiplayer carried no map name and opened on Heartland. New ones carry the right map. Existing ones are looked up by the name of the mission.
- **Fixed:** after a player left an aircraft and took another one, the cameras stayed at the hangar. Each aircraft is a unit of its own in the recording, and nothing tied them together. The director shows others until the player is back.
- **Fixed:** fires and their smoke stood still in reverse and jumped along with the Free camera. Unity can only play smoke forwards, so each fire was worked out again a few times a second at best. Now the seconds before the current moment are worked out ahead of time and shown smoothly. The jumps came from the game, which moves its whole world when the camera flies far, while smoke that stands still was not told.
- **Build note:** a tank that floated over the city was a mistake in the test recording for nuclear explosions, not in the map or the mod. The test had put a storage tank on the roof of a tower that then collapsed.

### 0.9.0
- **Added:** nuclear explosions, made of the game's own parts: fireball, mushroom cloud, stem, rings of cloud, shock wave, dust that runs over the ground, holes in the clouds, flash, burnt land, felled trees and scorch marks. All of it is worked out from the time on screen, so it runs backwards, and going back or closing puts the map as it was.
- **Build note:** compared side by side with the game's own explosion, set off in the same place. The stem of the cloud was too thin and was corrected after that test. The game clears away the oldest rubble in a big blast, Debrief keeps all of it.
- **Added:** buildings and houses that collapse, with rising rubble, flying pieces and dust. They stand again on rewind.
- **Added:** the recording holds the exact place, kind and moment of every explosion and every fallen house (format 9). This also works for guests in multiplayer.
- **Added:** a camera for nuclear explosions: kilometres away, low, and long enough for the cloud to rise. The director puts it before everything else. The picture shakes when the shock wave arrives.
- **Added (removed again in 0.9.1):** your own breathing sounds, as WAV files in `Debrief Replays/Sounds`.
- **Changed:** the breathing follows the flow of air through a mask, and no two breaths are the same.
- **Changed:** "Hide clouds in Tactical" is now "Clear view in Tactical" and also takes away haze and heat blur.
- **Changed:** missile launches are quieter, the afterburner is a little louder, and the lamp in large cabins is a dim red one.
- **Fixed:** striped launch smoke. The game places one point of its smoke ribbon every 30 metres, and Debrief placed them by time.
- **Fixed:** the Canopy camera trembled, because the game slid the folder with all models tens of kilometres away and rounding errors grew with it.
- **Fixed:** dark corners in the cockpit popped in and out, because Debrief replaced the game's own setting as soon as there was any strain.
- **Fixed:** a guest's recording could be cut in two when the match sent its mission again. It now goes on.
- **Fixed:** planning the director's film for a very long match took many seconds.

### 0.8.4
- **Added:** riding a missile in the Nose camera shows what its own guidance sees: a TV picture with a target box, a heat picture where engines and flares shine, a radar screen with echoes, a receiver that hears enemy radars, or a steering mark. The disconnect screen is unchanged.
- **Added:** four film moves: a pull-back from the nose, a view from above, a pass under the aircraft, and a long lens that lines up two aircraft in formation.
- **Added:** "Hide clouds in Tactical", on by default.
- **Added:** light and working screens in the cabins of large aircraft, for the Canopy camera. They only run while that camera is in use.
- **Changed:** the afterburner is made of single sharp cracks over a low rumble, is much quieter in total, and can hardly be heard from in front.
- **Changed:** jets without an afterburner are far louder from a distance.
- **Changed:** the pilot's breath sounds like an oxygen mask on an intercom. In Cockpit, sound from outside is muffled, and the aircraft's own sounds stay clear.
- **Changed:** the crash view opens at the first violent blow, for example against a wind turbine, and closes in on the wreck at the end.
- **Changed:** the Nose display has units on its numbers, and names of aircraft no longer cover each other.
- **Changed:** when only a few director angles are ticked, film moves get a larger share. With "Movie moves" alone, nearly every flying shot is one.
- **Fixed:** missile smoke drawn as thin lines, now for the actual cause: the game stretches these puffs by their speed, and smoke that hangs in the air has none.
- **Fixed:** aircraft parked or taxiing next to each other no longer count as a formation.

### 0.8.3
- **Added:** radar pings, missile alarms and the terrain warning in Nose and Cockpit, with flashing warning lights in Cockpit.
- **Added:** the roar of a missile's booster at launch, and the crackle of an afterburner that carries for kilometres.
- **Added:** the director shows aircraft of one side that fly close together as one formation.
- **Changed:** breathing in Nose is always audible and other sound is more muffled. Only Cockpit darkens under G, not Nose.
- **Changed:** TV and Flyby stay close to a missile and let go of it when its smoke ends. The TV crew then waits at the target, or returns to the aircraft.
- **Changed:** at a crash the cameras open up to show wreck, fire and debris, instead of following one piece.
- **Changed:** the sea uses the game's own water sounds and is quieter. The far film move is closer to the aircraft.
- **Changed:** when the followed aircraft has been a wreck for 8 seconds, the director shows the others.
- **Fixed:** too many sounds at once, which most likely caused the crackling with two aircraft taxiing. Now the 32 most important ones play.
- **Fixed:** the Nose camera tumbled when riding a missile, and the Front camera flipped in barrel rolls.
- **Fixed:** missile smoke drawn as thin lines, a vapor cone that looked like a ball, the Darkreach's Canopy camera above the roof, black squares behind two map icons, and numbers of the Nose view hidden by panels in Tactical.

### 0.8.2
- **Added:** the nose camera plays the pilot's breath, strained under G, darkens the picture under load, and sounds slightly muffled.
- **Added:** near a ship the TV camera stands on its deck instead of in the water.
- **Added:** a self-test that plays recordings and saves pictures and a report. It only runs when a request file asks for it.
- **Changed:** film moves are closer and smoother, take at most about a seventh of the time, and are skipped when their path is blocked.
- **Changed:** the TV camera goes back to the aircraft after about half of the hits. Missile rides shorter than 4 seconds are left out, and the impact view is shown instead.
- **Changed:** distant haze is as thick as in the game by default. It was 30%, which made clouds and distance look bare.
- **Changed:** the Canopy camera points almost straight ahead, and sits better in the Darkreach and the EW1. Gunfire and engine crackle are louder.
- **Fixed:** aircraft jerked forward and back when the game had skipped a step while recording. Replays smooth this out, and the file stays as it is.
- **Fixed:** vapor cones pointed the wrong way, engine heat drew over clouds, and cameras rolled along with a tumbling wreck.

### 0.8.1
- **Added:** "Movie moves" for the director: the aircraft slides past the camera, is small in a wide land, is seen from a camera that rises over its back, or is seen from in front with the hit or an incoming missile behind it. Cuts fall on the start of a turn where possible.
- **Added:** one picture per aircraft from its Canopy camera, saved once while a replay is paused, to check all of them.
- **Changed:** the Canopy camera is fixed to the aircraft. In aircraft with a closed cabin it sits between the seats.
- **Changed:** gunfire is about twice as loud and carries further. Loud sounds are turned down smoothly just before they would crackle, one by one and all together.
- **Changed:** the TV camera goes back to the aircraft after a hit more often, with a shorter look at the wreck when time is short.
- **Fixed:** an aircraft that breaks up on the ground is destroyed at the impact, and its middle part no longer slides on far beyond the other pieces.
- **Fixed:** fire on a damaged aircraft no longer sounds like hits, the target camera stays level, and the camera buttons have room for their names.

### 0.8.0
- **Added:** the target camera works on the cockpit screen, and in a corner of the Nose view. It can be turned off.
- **Added:** Canopy camera (9), a wide view from behind the pilot's shoulder. The director uses it too.
- **Added:** heat, mass and thrust on the cockpit screen, canopies that open and close, and sounds of rounds and fragments that hit the followed aircraft.
- **Changed:** explosions, gunfire, crashes and ambience are much louder. Blasts and crashes have a deep blow, and scraping only starts afterwards.
- **Changed:** the TV camera turns a little faster, films a launch in front of it through to the hit, stays at one place for longer, and does not cut between places close together.
- **Changed:** the Front camera is as loose as the wing camera. The nose camera's sound turns to static at the moment it is lost.
- **Fixed:** doubled pitch ladder, flicker and stutter of the cockpit display, debris that moved as one rigid clump, engine sounds that changed in steps, and freezes from smoke and fire after camera cuts.

### 0.7.9
- **Added:** the Cockpit view shows a copy of the game's own head-up display with the selected weapon, and the cockpit screens work.
- **Added:** turrets and tank tracks move. Turret angles, selected weapon, fuel and flares are now recorded; older recordings show an estimate or leave them out.
- **Added:** the nose camera shows static and "DISCONNECTED" after its aircraft, vehicle or missile is destroyed.
- **Changed:** the TV camera turns and zooms no faster than a person can, zooms out slightly before distant hits, and sweeps back to the aircraft afterwards. It follows missiles only with "Ride missiles" on.
- **Changed:** the director mixes its cameras and follows only some missiles. Its chase shots stay level and straight.
- **Changed:** explosions use varied sounds with distance and debris, crashes are heard at the first impact, and vehicles idle. Wind and sea sounds are new.
- **Changed:** "Auto-delete unlocked after 7 days" is now "Keep unlocked recordings: 7 days".
- **Fixed:** the sea stood still, and short freezes when new models, explosions or TV positions were needed.

### 0.7.8
- **Added:** engine sounds of ground vehicles and ships, water, wind, crashes into the ground, and scraping wrecks. All sounds now arrive later the further away they are.
- **Added:** landing gear suspension moves, also in older recordings.
- **Added:** Cockpit and Nose show enemies a radar would likely see. Friendly is blue, enemy is red.
- **Changed:** the wing camera follows more loosely and sinks when the aircraft pulls. Chase sits slightly further back.
- **Changed:** the TV camera swings calmly between missiles of a salvo, may stand on flat roofs, and avoids views through trees. The director uses it for most hits.
- **Changed:** the cockpit head-up display stays within the area of the glass. Heat blur is a little stronger. The main menu button is smaller and sits in a corner that can be chosen.
- **Fixed:** haze flicker, vehicle smoke that vanished, a late burned look, fires that came and went, jerky movement of aircraft that stand or creep, and clipping sound.

### 0.7.7
- **Added:** TV camera (8), a handheld camera on the ground. It picks a spot with a clear view, zooms in on the aircraft, and follows missiles and bombs to the target when the place of the hit can be seen. If not, it returns to the aircraft.
- **Changed:** the director uses the TV camera for about every other launch with a short flight, and now and then in quiet moments.
- **Changed:** smoke, fires and explosions stay visible from further away when the camera is zoomed in.

### 0.7.6
- **Added (prototypes):** Cockpit view (7) with a redrawn head-up display, and a gun camera look with F-16 style symbols for Nose.
- **Added:** wheels turn, nosewheels steer, and thrust vectoring nozzles move, also in older recordings.
- **Added:** a main menu button, a 1x button (X), a pin beside each unit, a "Distant haze" slider, and the version of each recording in the file list.
- **Changed:** recordings open paused in Chase on the player who recorded them. That player's aircraft stays on top of the units list.
- **Changed:** the director puts aircraft before missiles, uses a flyby when nothing is near, and keeps the followed aircraft in the picture. The wing camera sits further back, and impact view pulls back until the shot ends.
- **Changed:** cameras move aside for ground, buildings, trees and other aircraft. "Goes in X days" is now "Auto-deletes in X days".
- **Fixed:** smoke of shot-down missiles hangs in the air instead of vanishing.

### 0.7.5
- **Added:** flares (new recordings only), ejection seats and parachutes, a "Dynamic shot length" option for the director, and an arrow on each Tactical mode UI panel that collapses it to free up screen space.
- **Changed:** the wing camera stays on one side and glides around the aircraft to keep the target in view.
- **Fixed:** missiles shot down before arming now fizzle. They used to play their full warhead blast, which caused the dust clouds over water.
- **Fixed:** destroyed fuel trucks burn, blacken and leave wrecks. A limit of 12 fires had been used up by the first vehicles hit.
- **Fixed:** the camera stays with the aircraft in underground hangars.

### 0.7.4
- **Added:** weather and time of day are recorded. Older recordings use the mission's own settings.
- **Changed:** the director turns towards targets, varies its angles, and films hits on ground vehicles as a flyby. "Whole battle" now cuts between units on both sides.
- **Changed:** darker UI, impact view further back from ground targets, and a cursor that hides with the controls.
- **Fixed:** air bursts face along the missile's path instead of making large rings, and low ones throw up spray. Bombs no longer leave smoke trails.

### 0.7.3
- **Added:** water splashes, which also work in older recordings.
- **Changed:** the director stays with the selected aircraft, with "Whole battle" as an option. Speed is in knots with Mach beside it. Slow motion on hits is off by default.
- **Removed:** the engine glow slider.
- **Fixed:** "Reset sliders" skipped the sound volume.

### 0.7.2
- **Added:** impact view (I), a camera beside the target that shows the hit and follows the wreck.
- **Changed:** redesigned UI.

### 0.7.1
- **Added:** frame-by-frame buttons and keys (comma and period).
- **Fixed:** engine glow is set the way the game sets it, with a slider.

### 0.7.0
- **Added:** ride along with missiles (B) and follow the current target (J), without the director.
- **Added:** lock and rename recordings. **Unlocked recordings are deleted after 30 days, when the game starts.** This can be changed or turned off at the bottom of the file list.
- **Changed:** new recordings are about half the size. One test mission went from about 39 MB to 19 MB per hour.
- **Fixed:** the director no longer drags the camera through the aircraft after a launch.

### 0.6.1
- **Fixed:** "Look at: Current target" only follows targets that were really selected. It used to pick the nearest enemy when there was none.
- **Changed:** the camera swings smoothly between targets, and the aircraft keeps its place on screen while you look around.

### 0.6.0
- **Added:** a sharp map drawn from the real terrain, a wider zoom range with a slider, unit list tabs including Enemies, a trail width slider, and a loading screen for replays opened from the main menu.
- **Changed:** the chase camera starts as Unlocked, trails stay thin up close, and "Look at" returns to its target after you look around by hand.

### 0.5.0
- **Added:** replays open from the main menu, with the map loading by itself.
- **Added:** "Look at" selector (G), three chase camera styles, labels on vehicles and ships, distances in nautical miles, and sonic booms.
- **Changed:** recordings are grouped by day and session, with a delete button. One mission stays one recording, however often you watch it.
- **Changed:** fuller sound using the game's own audio setup, and fires and explosions at their real size.
- **Fixed:** an error in a model or effect no longer closes the replay.

### 0.4.1
- **Fixed:** the 0.4.0 crash. The replay kept using a fire or smoke effect after it had been removed.

### 0.4.0
- **Added:** sound, parts that break off, damage, flames and smoke, the game's own map and icons with zoom and drag, and missiles listed under the aircraft that fired them. F picks what to follow in Cinematic mode.
- **Changed:** smaller muzzle flash, motion blur off by default, and a chase camera that stays level behind missiles.
- **Removed:** the orbit camera and the Sharpness setting. Sharpness had caused the errors and the clouds stuck on screen in 0.3.0.

### 0.3.0
- **Added:** separate Cinematic and Tactical modes (C), camera sliders and director checkboxes (V), and wing tip and front cameras.
- **Added:** full aircraft models, the game's own explosions, weapons on the rails, gun fire, engine glow and heat, and overwing vapor.

### 0.2.0
- **Added:** moving landing gear, rotors and propellers.
- **Fixed:** kills are recorded. 0.1.0 would have missed every one, because the game drops a unit from its list the moment it is destroyed.
- **Fixed:** replay keys and clicks no longer reach the aircraft's controls.

### 0.1.0
- Automatic recording as host or client, and replays in single player with rewind and slow motion.
- Chase, orbit, nose, flyby and free cameras, plus an automatic director.
- Timeline, map, flight trails, readouts, shot list and Tacview export.

## Build notes

- **Type of mod:** a BepInEx 5 plugin in C#, delivered as one file, `Debrief.dll`. It was first checked against Nuclear Option 0.35.3. A game update can break it.
- **Building:** install the .NET 8 SDK, unpack the source zip, run `./fetch-libs.sh` once, then `dotnet build Debrief.csproj -c Release`. The game itself is not needed to build.
- **Testing:** `dotnet run --project tests -c Release` checks the parts that work without the game. How things look and sound can only be judged in the game.
- **Where things are:** `src/Core` holds recording, analysis and file handling. `src/Mod` holds everything shown in the game. All game class names are in `src/Mod/GameBridge.cs`, so look there first after a game update.
- **How replays work:** the mod saves positions and events while you fly, 20 times a second for aircraft and missiles and 4 times for ground units by default. A replay freezes a single player mission on the same map and moves look-alike models along the saved paths. Effects are worked out from the replay time, which is why rewinding works.

**Lessons for anyone changing the code**
- Do not change the game's render scale. It breaks the clouds until a restart (0.3.0).
- Copy the values you need out of a particle effect before removing it. Using it afterwards can crash the game (0.4.0).
- Do not switch off the game's HUD canvases or camera manager. Fade the HUD out instead (0.2.0).
- Raise `FormatVersion` in `src/Core/ReplayFile.cs` when the recording format changes, and keep the older formats readable.

**Credit:** the first list of game class names came from the documentation and source of [Nuclear Replay](https://github.com/Talamander/nuclear-replay) by Talamander (0BSD licence). No code was copied.
