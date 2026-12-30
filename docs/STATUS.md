# Status

## M1 Proof: done

Works, checked by automated tests in an emulator:
- `ggs build` turns a project folder into a `.gg` and a `.sms`. Both start, show the right picture, move the player, stop at walls, use doors on every edge, scroll, and pause.
- ROMs have the right size, header and checksum, and match devkitSMS's own tool byte for byte.
- The same project always gives the same ROM.
- Mistakes in project files name the file and usually the line.

Does not exist yet: the desktop app, sound, saves, events, C scripts.

Not tested: real hardware. No claim is made about it.
