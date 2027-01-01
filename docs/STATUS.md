# Status

## M1 Proof: done

Works, checked by automated tests in an emulator:
- `ggs build` turns a project folder into a `.gg` and a `.sms`. Both start, show the right picture, move the player, stop at walls, use doors on every edge, scroll, and pause.
- ROMs have the right size, header and checksum, and match devkitSMS's own tool byte for byte.
- The same project always gives the same ROM.
- Mistakes in project files name the file and usually the line.

## M2 First playable: done

Works, checked by tests that use the real window with mouse and keys, and by looking at screenshots:
- New projects open as a playable game. Open, save, undo and redo, and unsaved work comes back after a crash.
- Room editor: paint, fill, rectangle, erase, select, copy and paste stamps, flip, collision, zoom and pan. The painting tools also work from the keyboard.
- Exits and the player's start: draw, move, and choose where an exit leads.
- Reference image: opacity, scale, position, crop, lock, hide, snap, over or under. It never reaches the ROM.
- Room strip and full map: move rooms, connect them, play from any of them.
- Play (F5) and Play from this room (F6) build in the background and run the game in its own window.
- Problems are explained and lead back to their room.
- Search with Ctrl+K, six themes, one that follows the system, and one made from the user's own colours, all checked for 4.5:1 text contrast, 100 to 200% scale, two densities, dockable panels.

## M3 Creation: done

Works, checked by tests that use the real window and build the result. Other tests run crates, events, dialogue and scripts in an emulator on both consoles:
- Sprites and tiles: pencil, line, rectangle, fill, pick, erase, flip, shift, copy. Animations with mirrored steps and a live preview. Colours for each console, side by side.
- Picture import: choose tiles, a new set or a sprite, see the reduced colours first, and keep repeated or mirrored tiles only once.
- Objects such as a pushable crate, and areas, placed in rooms with no code. New kinds of object can be made and drawn.
- Events: When, If and Then with 9 triggers, 4 conditions and 12 actions, variables, and dialogue. Each event is read back in plain words.
- C scripts in their own files, which only ever hold what the user typed. Mistakes lead to the right line. The C made from events can be read.
- Hardware budget, always in view. Tests check that it equals the real build. It names the room or sprite to change when something is close to a limit.

Limits by design, for now:
- Sprites are 16x16, and all of them share the player's 16 colours.
- Objects go back to their places whenever a room is entered, so a pushing puzzle can always be started again.

Known limits:
- 60 frames a second while painting is not confirmed. On the test machine, which has no graphics card, a brush step takes about 10 ms plus about 17 ms for the test display itself. It needs a check on a Windows PC.
- Dragging panels, and choosing, dropping or pasting a reference picture through the desktop, have been built but not tried on a real desktop.

## M4 Complete: done

Works, checked by tests that use the real window, and by running games in an emulator on both consoles:
- Music in a four-channel tracker: piano keys to click, letters to type, instruments with a drawn volume shape, copy and paste, patterns in any order, and a loop.
- Sound effects made from nine settings or eight starting points. Every change is heard at once.
- VGM, VGZ and PSG files come in as music or sounds.
- Events and scripts play sounds, change the music and save. Each room can choose its music.
- Saved games use the cartridge's memory and keep two copies, so losing power in the middle of a save goes back to the one before.
- Play: watch and change variables, freeze, run one frame, and stop when a chosen rule or script function runs.
- Play on both consoles at once, side by side.
- Export writes the ROMs, a build report with size, mapper, save type, checksum and SHA-256, and a checklist for real hardware. The command line does the same with `ggs export`.

Limits by design, for now:
- The game stops at a whole rule or function, not at a line of C. The compiler moves lines around, so a line could not be trusted.
- A sound effect borrows the music's third tone, or its noise, while it plays.

Known limits:
- Sound was checked by measuring it, never by ear. The library that plays it was tried on Linux, writing to a file. It has not been heard on a Windows PC.

## M5 Demo and polish: done, apart from checks that need a person

Works, checked by automated tests:
- Tidewick Annex, five rooms with music, sounds, saving and three C scripts. A test plays it from start to end in an emulator on both consoles. Button 2 puts any room back, so no puzzle can be spoiled for good.
- The welcome screen opens your own copy of it.
- A user guide inside the studio, on F1.
- A Windows installer. The automated build installs it on Windows, builds the demo with the installed copy, and starts the studio.
- New for events and scripts: "an object stops moving", and names for tiles, areas and kinds of object in C.

How the demo was made: its files are in the studio's own project format and open, edit and build there. They were written directly, with small programs for the pictures, not drawn by hand in the studio's editors.

Limits:
- The installer is not signed, so Windows may warn about it. It updates itself from GitHub releases. That needs the repository, or at least its releases, to be public.
- There is no installer for macOS or Linux.

## Version 0.3.0: done

Works, checked by tests that play games in an emulator on both consoles, and by tests that use the real window:
- Objects that wander, walk a drawn path, or follow the player, at three speeds. Eight at once keep to 60 frames a second in the emulator.
- Touching an object can pick it up, hurt the player, or open it for a key. What is taken stays gone, also in a saved game.
- Health and up to four counts on screen.
- Ready-made enemy, coin, key, locked door and heart.
- Title, game over and ending screens, with Continue for saved games. The preview in the studio matches the emulator dot for dot.
- What's new, shown once after an update.
- Glass buttons in see-through themes.

Projects are now saved in format 2. GGS 0.2.0 cannot open them, and says to update. Older projects open in 0.3.0, and the original is kept.

Limits by design, for now:
- Enemies walk around nothing: one that follows the player goes straight for them and can be stopped by a wall.
- Counts on screen are drawn as sprites. Where more than eight sprites meet on a line, objects take turns and flicker, but the player is always drawn.

## Needs a person

- Real consoles. Nothing is claimed about them. The checks are in [HARDWARE_TEST.md](HARDWARE_TEST.md).
- Listening to the music and sounds.
- Whether painting feels smooth on a Windows PC.
- Whether someone new can make a room with a crate and play it in ten minutes. The steps are in the guide.

## Version 0.16.0: not released yet

Works, checked by tests that use the real window with mouse and keys:
- Every menu, list, question mark and right-click menu of every section is opened at four window sizes, text sizes and themes, and must show what it holds. Every button of every section is pressed once. Those that start a program, ask for a file or measure are left out, and have tests of their own where that is possible.
- Side panels become tabs in a narrow window. Nothing scrolls sideways at 900x600, at 150% in 1280x680, or at 200% in 1440x900.
- The Build page says whether the game is ready, and each problem has one button.
- The full map shows every room when it opens, and zooms from 20% to 150%.
- Things are dragged into folders, out of them, and into a new one.

Limits: a panel that was put together with another one, or in a window of its own, does not become a tab. A lesson or a low window leaves less height, and then the window can still scroll down.

## Version 0.15.0: released

Works, checked by tests that use the real window with mouse and keys:
- Layers above the room, and tools on one line with the rest under More, at four window sizes and scales.
- Rules fold to one line. Rules and actions are dragged, or moved with the arrow keys.
- A place in an event is chosen by a click in its room, in one undo step.
- Folders and a filter for sprites, sets of tiles, events, music and sounds. A folder is kept as `folder` in the file of each thing in it.
- Advice about the hardware shows where it can be followed.

Limits: a project with folders does not open in GGS 0.14.0 or older. Things are put in folders from a menu. They can be dragged there from 0.16.0 on.

## Version 0.14.0: released

Known fault, fixed in 0.15.0: the list under the name of what is open, in the bar at the top, comes up empty.

Works, checked by tests that use the real window with mouse and keys:
- The top bar: Save, undo history, back and forward, a list behind the name of what is open, a count of all problems, more ways to play, recent projects and a help menu.
- At every width from 900 to 1920, at 100, 150 and 200% scale, with a long project name and an update waiting, nothing in it overlaps or is cut off.
- The search finds everything that can be opened.

Not checked: on a real Windows desktop, and with the side buttons of a real mouse.

## Version 0.13.0: done

Works, checked by tests in an emulator on both consoles, and in the real window for the editor:
- Long levels, up to 240 tiles wide. A test walks the whole width both ways and compares the picture with the level. Objects outside about 37 columns rest. A long level takes about as long for each frame as an ordinary room.
- The long level in Clockwork Fair is played from end to end by a test.
- Checkpoints, in rooms of every kind.
- The jump preview. Tests compare it with the real game frame by frame, for every walking speed and jump height, beside walls, under ceilings and on ledges.
- The speed of each room, from a mark that the engine sets when its work for a frame is done. A test slows one room down on purpose, and it is found.
- Rooms with many enemies are faster than in 0.12.0. Measured in an empty room of 32 by 28 tiles, in frames of every 100: twelve wandering enemies went from 94 to 100 on a Game Gear and from 80 to 96 on a Master System. Eight that follow, shoot and can be beaten went from 87 to 99 and from 92 to 99.
- Every room of Clockwork Fair keeps up on both consoles while the player walks about. The speed check found that the Midway did not on a Master System, so it has one duck fewer.
- F11 hides all panels. Shift+F1 lists the keys.
- An old fault is gone: after a chapter screen, ledges in the room became walls.

Limits by design, for now:
- Long levels scroll sideways only, and only when seen from the side. 240 columns and not 256, so that a column number always fits in one byte with space to spare.
- On a Master System the left 8 pixels are blank in a long level.
- A long level remembers 32 changed tiles. Older changes are forgotten once they are out of the picture.
- Clockwork Fair, which uses everything, fills 96% of the fixed 32 KB for code. The engine for long levels is 2.4 KB of it. Games leave out what they do not use: the Platform starter fills 58%.
- The speed check plays by itself, to and fro. It does not find the worst moment of every fight.
- Older versions of GGS cannot build a game with a long level or a checkpoint.

## Version 0.12.0: done

Works, checked by tests in an emulator on both consoles, and in the real window for the editor:
- Each room loads its own sprites. The limit of 192 sprite tiles counts for the fullest room, and the budget names it. Clockwork Fair went from 176 to 112.
- Events, screens and C scripts are kept in cartridge banks. The fixed 32 KB hold the engine and what calls the rest. Clockwork Fair went from 95% of it to 73% before the other changes here. A script stays in the fixed space if it changes banks, uses interrupts or assembly, or if all scripts together are over 16 KB. Breakpoints know which bank they are in.
- Crates that rest are drawn as background tiles, in rooms where too many sprites could meet on a line. Six crates in the player's row are seen in every frame. A game where that cannot happen does without, and keeps the space.
- Rooms seen from the side: jumping, falling, ledges, lifts, falling crates, enemies that turn at edges, and landing on enemies. The Platform starter and the roofs of Clockwork Fair can be played through on both consoles.
- Groups of tiles can be joining walls, kept as `joins` in the set's `.json` file. The example is read for what stands beside each tile, so nothing has to be assigned by hand.

Limits by design, for now:
- No ladders, slopes, water or platforms that fall. The player has no picture of its own for a jump: it is the second step of walking.
- Crates in rooms seen from the side always count as sprites in the budget, because any number can fall at once.
- A joining wall changes only what is next to the change, and only when you paint. Events that change a tile do not pick corners.
- Older versions of GGS ignore the view from the side, ledges, jumping and joining, and lose them when they save.

## Version 0.11.0: done

- Problems are found while the user works, and marked on the section where they are solved. What only a build finds is marked after a build.
- The undo history lists up to 500 changes and is not saved with the project.
- Groups of tiles are kept in the set's `.json` file as `groups`. Older versions of GGS ignore them, and lose them when they save.
- "Where is it used?" looks in rooms, events, kinds of object, screens, people and scripts. In scripts it looks for the name as a word.
- An old fault is gone: the first stroke after a project was opened stopped after one tile, and the next changes joined it in one undo step.
- `pack.ps1` did not work in PowerShell with the option added in 0.10.1, so 0.10.1 was never released. Its changes are in this version.

## Version 0.10.1: not released by itself

- Sections that have not been opened are built while the user does nothing (`Views/Readiness.cs`). On Clockwork Fair, on a Linux test machine, the first click on Events went from 1.3 seconds to 0.1, and on the others from about 0.25 to 0.1.
- The Windows package is compiled ahead of time. On Linux that halved the time to the first window, from 1.4 to 0.7 seconds. Not measured on Windows.
- Screens no longer checks the whole game each time it is opened.

## Version 0.10.0: done

- The room map folds outside Rooms, by section. Where it was moved to another side or taken out of the window, it does not fold.
- Messages come up at the bottom, left of the side panel. A message can hold one thing to do.
- A right-click in a room opens a menu, as do Shift+F10 and the menu key. Alt+click picks up a tile. In Sprites and tiles, a right-click still takes a colour.
- Icons beside sections, tools and common buttons. In a narrow editor the tools are words alone.
- The welcome screen shows up to seven recent games, the starters and the examples by picture. They are read in the background.
- The side panel in Rooms starts with what is chosen.
- From the mockups, not made yet: pictures of screens, the checklist under Build, hiding all panels, the sheet of keys.

## Version 0.9.2: done

- GGS draws the top of its main, play, guide and porting windows, in the theme. In the main window it is one bar with the header. The Windows title bar is a choice in Preferences.
- Windows is told which parts are the title bar and the window buttons, which is what snapping and its choice of layouts need. Tests check what each place is.
- Dragging, maximise, restore and close were tried in the real app on Linux with a window manager. There this is turned on only for the trial.
- **Not tried** on a real Windows desktop: snapping, the choice of layouts over maximise, and the edges of a maximised window.
- Panels that are pulled out keep the themed top that they had. Two or more in one pulled-out window have the Windows title bar.

## Version 0.9.1: done

- Windows open no larger than the screen. Before, the main window was 1440 by 900 whatever the screen, so on a laptop, or with Windows at 125% or 150%, its lower part was out of reach.
- A test opens every dialog and section at five sizes of window and text, and fails if a control is cut off or covered.
- Version history, and Esc closes dialogs.
- **Not tried** on a real Windows desktop. The sizes of screens are simulated.

## Version 0.9.0: done

Works, checked by tests that use the real window, and by tests that play the games in an emulator on both consoles:
- The engine is ten C files instead of one. They are compiled side by side, and each only when something it uses has changed. On the computer used for development, a first build of Clockwork Fair for one console takes 15 seconds instead of 26, and a build after adding a variable 4 instead of 26.
- The parts that run most are optimised harder. The same button presses were played on the old and the new engine in 11 games and rooms on both consoles. The games ran alike, frame for frame, until a room change, which is quicker now. The new engine dropped fewer frames everywhere.
- A room that uses the same tiles as the one before it no longer loads them again.
- A button pressed during a slow frame now counts.
- The player can walk at four speeds. Tests check walls, doors on every side and crates at each of them.
- Copy and paste for objects, areas, events and rules.
- Playing from a spot in the room, keeping a moment and going back to it, and running four times as fast.
- Keys and controller buttons of your own.
- Renaming sprites and sets of tiles, with everything that uses them.
- Saving by itself, if it is turned on.

Good to know:
- The faster engine is slightly larger: about 400 bytes of the 32 KB for code in Clockwork Fair.
- A controller's shoulder triggers cannot be chosen, only its buttons.
- Copies stay inside a project, because another project has other tiles, kinds and rooms.
- On a European Master System, which shows 50 frames a second, games still run about a sixth slower.
- **Not tried with a real controller**, on a real Windows desktop, or on a real console.

## Version 0.8.0: done

Works, checked by tests that use the real window, and by tests that play the games in an emulator on both consoles:
- A first game in eleven steps. A test goes through all of them in the real window, checks that each step points at something on screen, and builds the result without a warning. It is remembered with its project.
- Four more games to start a project from: an empty room, an adventure, a puzzle and an action game. The last three are played from the title to the ending on both consoles, and all their rooms run at full speed.
- The previous picture, shown faintly while drawing sprites and moving tiles.
- Game controllers. Tests use simulated controllers: found when plugged in, read, used to walk in a running game, and unplugged.
- Connecting rooms opens walls of up to four tiles, and a new room keeps a border of 2 by 2 blocks.
- Mended: opening a project while another was open could change the music of its first room. Lists that change can no longer edit anything by themselves.
- Mended: the hardware budget asked for problems to be fixed while it was only still being measured.

Good to know:
- The lesson looks at the project, not at how it was made. Work that happens to match a step counts.
- **Not tried with a real controller**, on a real Windows desktop, or on a real console.

## Version 0.7.0: done

Works, checked by tests that use the real window, and by tests that play the games in an emulator on both consoles:
- The player can swing or throw, with a chosen button, picture and sound, and a variable that is needed or used up.
- Objects take hits, are pushed back, leave something behind, and come back or stay beaten, also in a saved game.
- Followers find their way round walls and solid objects. Guards go back to their path. Shooters fire only with a clear line.
- Three new parts for events: an object is beaten, any of a kind is beaten, and none of a kind are left.
- Tiles that move through up to eight pictures, up to 16 in a set, at three speeds.
- Scenes: events walk and turn the player and objects, and look at another part of a large room.
- Eleven ready-made events. Each was added three times to a game that was not prepared for it, and built without a warning.
- The engine spends less time in each frame on drawing, doorways and counts. Every room of both example games now runs at 97 of 100 frames or better on both consoles. Before, only the Game Gear was checked, and the Midway of Clockwork Fair ran at 89 on the Master System.
- What events say is stored outside the space for code. That freed 2.4 KB in Clockwork Fair.
- Clockwork Fair has a new ride, the Tin gallery, which uses all of these. Water and lamps now move, and the Midway has two scenes. It can still be finished on both consoles.

Good to know:
- Eight guards with every ability at once run at close to full speed.
- At most two enemy shots fly at once, and one thing thrown by the player.
- There is one attack in a game, not one for each weapon.
- Enemies in games made before now find their way round walls too, once the games are built again.
- The first build after a change to objects or settings takes longer than before: about 17 seconds in place of 12 for Clockwork Fair on the test machine. Changing words does not cause this.
- Tiles that move stand still in the room editor and as decoration on a screen.
- Walks in a scene go straight, also through walls.
- Looking at a place does nothing where the whole room fits on the screen, as most rooms do on the Master System.
- The kinds of object change their pictures one after another, a frame apart, and no longer all at once.
- A project that uses the new settings does not open in an older GGS.
- Not tried on a real console. The new sounds have not been judged by ear.

## Version 0.6.0: done

Works, checked by tests that use the real window, and by comparing the preview with the emulator's picture on both consoles:
- People with a name, a portrait and a voice. Words appear at one of three speeds, and a mark blinks when there is more to read.
- Questions with two to four answers, each with its own actions. The room comes back exactly as it was.
- Rooms and screens fade out and in, or cut, as the project says.
- Sections of the side panels fold, and stay folded after a restart.
- Clockwork Fair uses all of these, and can still be finished on both consoles.

Good to know:
- Games made before now fade as well, once they are built again. Their words appear as fast as before.
- A portrait uses the player's 16 colours, as every sprite does.
- A project that uses people, questions or the new settings does not open in an older GGS.
- A question inside another one works only under the last answer.
- Not tried on a real console. How the voices sound has not been judged by ear.

## Version 0.5.0: done

Works, checked by tests that use the real window, and by comparing the preview with the emulator's picture dot for dot on both consoles:
- Every screen can have a frame, its own colours and up to 12 ornaments, built in or from the project's sprites. Ornaments are placed with the mouse or the arrow keys.
- Chapter screens, as many as wanted: story pages, and lists with stars and locks. After one, the room comes back exactly as it was.
- Clockwork Fair uses both, and can still be finished on both consoles.

Good to know:
- Decorations are still pictures. They do not move.
- A decorated screen shares the 256 background tiles with the room behind it. GGS says so when a screen needs too many.
- Not tried on a real console.

## Version 0.4.0: done

Works, checked by tests with made-up pictures, by tests that use the real window, and by running ported title screens in an emulator on both consoles and comparing every dot:
- Port a screenshot: finds the size of the game's pixels, also when it is not a whole number or the picture is blurred, evens out the light, finds the colours, and shares similar tiles to stay within the limit.
- The result becomes a title screen, a room, tiles or a sprite. More screenshots can share one set of tiles.
- A screen with no heading and words shows all of its room.

Limits by design, for now:
- It ports pictures, not games. How a game plays still has to be made with objects and events.
- A photo from an angle, or of a curved screen, is not straightened.
- One screenshot at a time. It does not join several into one large map, or find the frames of an animation.
- All of a picture shares 16 colours.

Known limits:
- Dropping a file on the window, and pasting from the Windows clipboard, have been built but not tried on a real desktop.

## Version 0.3.1: done

Works, checked by automated tests:
- Clockwork Fair, a second example in six rooms. One test plays it from its title to its ending in an emulator on both consoles. Another fails if the studio has an event, movement, pace, touch action, kind of sound or screen that the game does not use.
- The welcome screen opens both examples.
- The engine does its work for every object in much less time. The busiest room of Clockwork Fair ran at half speed before. A test now checks that every room of both examples keeps up.
- "Sprites on a line" counts row by row, and knows where walls keep objects.

Not checked: how the new music and sounds sound to a person, and the game on real consoles.
