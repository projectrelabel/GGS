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
- Play (F5) and Play from this room (F6) build in the background and run the game in its own window, without sound.
- Problems are explained and lead back to their room.
- Search with Ctrl+K, dark and light themes, 100 to 200% scale, two densities, dockable panels.

## M3 Creation: done

Works, checked by tests that use the real window and build the result. Other tests run crates, events, dialogue and scripts in an emulator on both consoles:
- Sprites and tiles: pencil, line, rectangle, fill, pick, erase, flip, shift, copy. Animations with mirrored steps and a live preview. Colours for each console, side by side.
- Picture import: choose tiles, a new set or a sprite, see the reduced colours first, and keep repeated or mirrored tiles only once.
- Objects such as a pushable crate, and areas, placed in rooms with no code. New kinds of object can be made and drawn.
- Events: When, If and Then with 9 triggers, 4 conditions and 12 actions, variables, and dialogue. Each event is read back in plain words.
- C scripts in their own files, which only ever hold what the user typed. Mistakes lead to the right line. The C made from events can be read.
- Hardware budget, always in view. Tests check that it equals the real build. It names the room or sprite to change when something is close to a limit.

Not ready, and switched off in the app: music. Events cannot play sounds or save yet.

Limits by design, for now:
- Sprites are 16x16, and all of them share the player's 16 colours.
- Objects go back to their places whenever a room is entered, so a pushing puzzle can always be started again.
- Crates are drawn as sprites even while they rest. The plan was to draw resting ones as background tiles. Until then a row holds the player and three crates, and the budget warns about more.

Known limits:
- 60 frames a second while painting is not confirmed. On the test machine, which has no graphics card, a brush step takes about 10 ms plus about 17 ms for the test display itself. It needs a check on a Windows PC.
- Dragging panels, and choosing, dropping or pasting a reference picture through the desktop, have been built but not tried on a real desktop.

## Not tested

Real hardware. No claim is made about it.
