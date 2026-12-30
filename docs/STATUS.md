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

Not ready, and switched off in the app: sprites, events, music, code.

Known limits:
- 60 frames a second while painting is not confirmed. On the test machine, which has no graphics card, a brush step takes about 14 ms plus about 16 ms for the test display itself. It needs a check on a Windows PC.
- Dragging panels, and choosing, dropping or pasting a reference picture through the desktop, have been built but not tried on a real desktop.

## Not tested

Real hardware. No claim is made about it.
