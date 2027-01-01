# Hardware test

**No GGS game has been tested on a real console yet.** Everything so far was tested in an emulator. This page is the list of checks to do by hand. Until it is filled in, GGS makes no claim about real hardware.

## What you need

- A Game Gear, a Master System, or both.
- A flash cartridge for each, such as an EverDrive, that supports the Sega mapper and 8 KB of save memory.
- The ROMs of the example games: `dotnet run --project src/Ggs.Cli -- export samples/tidewick-annex`, and the same with `samples/clockwork-fair`. They go to `export` in the game's folder.

Write down the console's model, its region, and the flash cartridge. A Master System sold in Europe usually runs at 50 Hz, which makes the game about 17% slower. That is expected.

A Game Gear can also run a Master System ROM through some cartridges. Test the `.gg` file on the Game Gear first.

## Checks

Do each one on both consoles. Write pass, fail, or what you saw.

| | Check | Game Gear | Master System |
|---|---|---|---|
| 1 | The game starts from power on, ten times out of ten | | |
| 2 | The first room appears whole, with no wrong tiles or colours | | |
| 3 | Words appear one letter at a time, and the picture under them comes back whole | | |
| 4 | The player walks smoothly in four directions, with no tearing or shaking | | |
| 5 | Buttons 1 and 2 each do their own thing | | |
| 6 | Start (Game Gear) or Pause (on the Master System console) freezes and dims the game, and again carries on | | |
| 7 | Rooms wider than the screen scroll with no wrong tiles at the edges. The pump room, lamp gallery and moth loft do this on a Game Gear | | |
| 8 | Doors lead to the right room, with no flash of wrong tiles | | |
| 9 | Crates slide without flicker | | |
| 10 | Turning a wheel moves the water row by row, with no stray tiles | | |
| 11 | Turning a mirror redraws the light with no stray tiles. **Do this 20 times.** The game reads and writes video memory while the picture is drawn, which an emulator may forgive and a console may not | | |
| 12 | Music plays at a steady speed, also while words are appearing | | |
| 13 | Sounds play over the music, and the music comes back | | |
| 14 | Pausing silences the music, and it comes back | | |
| 15 | Switch off in the pump room and on again. The game starts there | | |
| 16 | Leave it switched off for a day. The save is still there | | |
| 17 | Finish the game. The moths fly across, and it goes back to the start | | |
| 18 | Leave it running for an hour. Nothing has changed or stopped | | |

With a game made from the **Puzzle** and the **Platform** starters, or the roofs and the workshop of Clockwork Fair:

| | Check | Game Gear | Master System |
|---|---|---|---|
| 21 | Push a crate and let it rest, 20 times. It changes from a sprite to background without a blink, and leaves no wrong tiles behind | | |
| 22 | Jumps are smooth, and as high each time. The player lands on ledges and never sinks into the floor | | |
| 23 | A lift carries the player without shaking | | |
| 24 | Walk through the long level of Clockwork Fair, Skyline, both ways. No wrong tiles come in at the sides, and the picture never jumps | | |
| 25 | Enemies come in at the sides of a long level without a flash in the wrong place | | |

On a Master System, also check:

| | Check | Result |
|---|---|---|
| 19 | A console with a BIOS accepts the ROM (no "software error") | |
| 20 | The game plays at a sensible speed on a 50 Hz console | |

## Reporting

For anything that fails, note the check's number, the console, the cartridge, what you did just before, and a photo if you can. The build report beside the ROM has its checksum, which says exactly which build it was.
