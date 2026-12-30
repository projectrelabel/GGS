# Plan: Game Gear and Master System studio

Status: **approved on 30 December 2026.** Answers and later changes are in section 13. Progress is in [STATUS.md](STATUS.md).
Checked on 30 December 2026. "Tested" means I ran it. "Documented" means I read it in the project's own docs.

## 1. Decisions I need from you

| # | Question | My recommendation |
|---|---|---|
| 1 | Which emulator approach? | Embed the Gearsystem core in a small separate helper program (section 5) |
| 2 | Which operating systems, and which first? | Tell me what you use. I will build and test on Linux here and keep Windows and macOS buildable, but I cannot launch those builds in this environment |
| 3 | Will the app be sold, free, or open source? | Any of these can work with option 1, but the emulator helper must be published as GPLv3 source |
| 4 | What is the app called? | Pick a name without "Sega" or "Game Gear" in it. Until then the code uses `Studio` |
| 5 | Where does the code live? | A GitHub repository. This environment is temporary, so unpushed commits can be lost |

Section 9 lists smaller choices where the brief and the mockup disagree. I will use the defaults there unless you object.

## 2. What I checked

### This machine

I am running in a cloud container, not on your computer, so this says nothing about your own setup.

| Item | Result |
|---|---|
| OS | Ubuntu 24.04.5, x64, 4 cores, 15 GB RAM |
| Already here | gcc 13.3, make, cmake, git 2.43, Python 3.13, Node, Xvfb |
| Missing, now installed | .NET SDK 10.0.116 |
| Missing, unpacked for testing only | SDCC 4.5.0 and 4.6.0 |

### Tests run before writing this plan

| Test | Result |
|---|---|
| One C program built as `.gg` and `.sms`, with SDCC 4.5.0 and 4.6.0 | All four ROMs built |
| ROMs read data from bank 2 through the Sega mapper | Correct value in all four |
| ROMs boot in Gearsystem and respond to Right being held | Sprite moved 20 pixels in 20 frames in all four |
| Header checksum recalculated independently | Matches in all four |
| Emulator picture size | 160x144 and 256x192 |
| Prebuilt SMSlib | Works, but the linker warns about mismatched calling-convention options |
| SMSlib rebuilt from source with the pinned compiler | Warnings gone |
| Gearsystem with its FM sound chip code replaced by a stub | Builds, and runs all four ROMs |
| Every UI package in the brief restored in one .NET 10 project | Builds with 0 warnings, no known vulnerable packages |

**Not tested yet:** whether the UI libraries look right and theme together on screen, sound, cartridge saves, breakpoints, and anything on Windows, macOS or real hardware.

## 3. Pinned versions

| Component | Version | Licence |
|---|---|---|
| .NET | 10 LTS, supported to 14 November 2028 | MIT |
| Avalonia, Desktop, Headless | 12.2.2 | MIT |
| Semi.Avalonia | 12.2.0 | MIT |
| Semi.Avalonia.Dock | 12.0.0.2 | Licence file in package, to record |
| Semi.Avalonia.AvaloniaEdit | 12.0.0 | Licence file in package, to record |
| Irihi.Ursa, Irihi.Ursa.Themes.Semi | 2.3.2 | MIT |
| Dock.Avalonia, Model.Mvvm, Serializer.SystemTextJson | 12.2.0 | MIT |
| Avalonia.AvaloniaEdit | 12.0.0 | MIT |
| NodeEditorAvalonia (candidate) | 12.2.0 | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| xunit.v3 | 3.2.2 | To record |
| SDCC | 4.6.0 | GPL, with a linking exception in the runtime start-up code |
| devkitSMS / SMSlib | commit `57927e3` | Public domain; start-up code is GPLv2 with a linking exception |
| PSGlib | the copy in devkitSMS `57927e3` | Public domain |
| Gearsystem | commit `5df4bb3`, with the FM code replaced | GPLv3 |
| Lucide icons | Latest at M2 | ISC |
| Saira, Inter, JetBrains Mono | Files recorded by hash at M2 | SIL OFL 1.1 |

Notes:

- **xunit.v3 stays below 4.0.** `Avalonia.Headless.XUnit` 12.2.2 requires `>= 3.2.2, < 4.0.0`.
- **The Semi theme for Dock is the main UI risk.** It was built against Dock 12.0 and we would run it with Dock 12.2. It compiles; the M2 spike must show it renders. Fallback: pin Dock to 12.0.0.2, or write our own Dock styles on our tokens.
- **Avalonia 12 removed the free `Avalonia.Diagnostics` inspector.** Its replacement needs a paid plan, so I will rely on the component gallery and automated screenshots.
- **Avalonia's build step tried to contact a telemetry server** during my test. I will turn that off in the repository.

## 4. Architecture

```
Studio.App  ───────►  Studio.Core  ◄───────  Studio.Cli
   │                      ▲                     │
   ├──►  Studio.Compiler ─┤  ◄──────────────────┤
   │        │             │                     │
   │        └─ runs SDCC  │                     │
   └──►  Studio.Emulation ┘  ◄──────────────────┘
            │
            └─ talks to  emuhost  (separate GPLv3 program)
```

| Project | Responsibility | Must not |
|---|---|---|
| `Studio.Core` | Project model, hardware rules, tile and palette conversion, budgets, commands with undo, migrations | Reference Avalonia, or start processes |
| `Studio.Compiler` | Code generation, bank layout, running SDCC, ROM writing, error mapping, export report | Reference Avalonia |
| `Studio.Emulation` | Starts `emuhost`; sends input; receives picture, memory and debug events | Link to the emulator |
| `Studio.App` | Avalonia interface | Contain build or hardware logic |
| `Studio.Cli` | `build`, `run`, `check`, `migrate` | Behave differently from the app's build |
| `Studio.Tests` | Unit, build, emulator and screenshot tests | |
| `native/emuhost` | Small C++ program around the Gearsystem core | Be linked into the app |

Rules that hold throughout:

- **Every edit is a command** with do and undo. Undo, autosave and the "unsaved" marker all come from that one history. A paint stroke is one command.
- **Autosave** writes to a recovery folder, never over the user's files. Saves write a temporary file, then rename it.
- **Builds run on a snapshot** of the project, off the UI thread, and can be cancelled.
- **The tile canvas is one custom-drawn control.** It keeps a cached bitmap of the room and redraws only the cells that changed.
- **All colours, spacing, type and motion live in one token file.** A test fails the build if a hard-coded colour appears in any other style file.

## 5. Emulator recommendation

| | A. libretro core loaded inside the app | B. Launch an external emulator | C. Core in our own helper process (recommended) |
|---|---|---|---|
| Play inside the studio window | Yes | No | Yes |
| Play from current room, automated tests | Yes | Depends on the emulator | Yes |
| Breakpoints | No: not part of the libretro interface | Only in its own window | Yes: we can call Gearsystem's debugger directly |
| An emulator crash takes down the editor | Yes | No | No |
| User must install something | No | Yes | No |
| Licence effect on the app | Strongest: GPL code in the same process | Least | Limited to the helper, in my reading |

**Cores considered**

| Core | Licence | Verdict |
|---|---|---|
| Gearsystem | GPLv3, but see below | Use, with one file replaced |
| Genesis Plus GX | Forbids sale and commercial use | Reject |
| SMS Plus GX | GPLv2 text plus an MIT notice | Fallback only; provenance would need a proper review |

**A licence problem to know about.** Gearsystem is GPLv3, but its FM sound chip code (YM2413) comes from Genesis Plus GX and carries that project's non-commercial terms. I would not ship that mixture. The FM chip is an add-on we do not target, so I replaced the file with a silent stub and confirmed the core still builds and runs our ROMs.

**What this means for you**

- `emuhost` is released as GPLv3 with full source, including the stub change.
- The app talks to it only through pipes and a shared picture buffer. Separate programs are generally treated as separate works under the GPL, but that is not guaranteed. **If you plan to sell the app, have a lawyer confirm this.**
- Games made with the studio are not affected: SMSlib and PSGlib are public domain, and the start-up code has a linking exception.
- A "Run in another emulator" setting will also exist, for a second opinion on accuracy.

**Sound output** will be played by `emuhost`, since Avalonia has no audio support. The audio library is not chosen yet; I will propose one with its licence before M2 ends.

## 6. Project format

```
tidewick-annex/
  project.json          name, targets, start room, version, save type
  rooms/coat-room.json  size, tile rows, collision rows, objects, exits
  map.json              room positions on the map
  tiles/annex.png       indexed PNG, plus annex.json for names and flags
  sprites/crate.png     plus crate.json for frames and animation
  palettes/annex.json   separate Game Gear and Master System colours
  events/crate.json     When / If / Then
  sound/valve.json      music/theme.json
  scripts/tide.c        user code: never written by the studio
  references/           tracing images: never read by the compiler
  .ggs/                 generated C, build output, recovery (Git-ignored)
```

- **Versioned:** every JSON file has a `format` number. Each migration goes up one step and has its own test. The studio backs up before migrating and refuses files from a newer version.
- **Git-friendly:** stable key order, one tile row per line, and names used as identifiers so that differences are readable.
- **References stay out of the ROM:** the compiler's input type has no field for them. A test builds with and without a reference and compares the ROM bytes.

## 7. Build pipeline

1. **Check** the project and report problems by room, asset or event.
2. **Convert** art to tiles, merging duplicates. Background tiles can be flipped by the hardware; sprites cannot, so mirrored sprites are stored as extra tiles.
3. **Generate** readable C into `.ggs/generated/`.
4. **Lay out banks.** Banks 0 and 1 hold engine and event code. Banks 2 upwards hold data, seen through slot 2. If code passes 32 KB, room events move to switchable code banks.
5. **Compile** in parallel with SDCC, reusing unchanged files.
6. **Link**, then **write the ROM** in C#: size padded to a power of two, header, checksum.
7. **Report** size, mapper, save type, budgets and SHA-256.

Choices behind this:

- **Our own ROM writer instead of `makesms`.** The supplied binaries cover Windows and Linux only. Tests will compare our output with `makesms` byte for byte.
- **Errors link back to their source.** Generated C will carry line markers that name the event, and the studio turns SDCC's message into a link. I still need to prove that SDCC keeps these markers; that is an early M1 task.
- **Same input, same ROM.** The date in the header comes from project settings, not the clock.
- **SDCC is downloaded, not bundled.** On first run the studio offers to fetch 4.6.0 from SourceForge and checks its SHA-256, or uses an existing copy after checking its version. The unpacked Linux build is 275 MB.

## 8. Hardware rules

These go into one file, `HardwareProfile`, with a test for each value.

| Rule | Game Gear | Master System | Source |
|---|---|---|---|
| Visible area | 160x144, offset 48,24 within the 256x192 frame | 256x192 | Size: emulator test. Offset: emulator source |
| Colours | 4096, 2 bytes each | 64, 1 byte each | SMS Power |
| Palettes | 2 of 16 | 2 of 16 | SMS Power |
| Sprites | 64, 8 per scanline | Same | SMS Power |
| Work RAM | 8 KB; the top 16 bytes overlap the mapper registers | Same | SMS Power |
| CPU clock | 3.58 MHz | 3.58 MHz NTSC, 3.55 MHz PAL | SMS Power (NTSC and PAL systems) |
| Pause | Start button, read like any other button | Console button that interrupts the CPU | SMS Power, SMSlib |
| Sound | Stereo switch per channel | Mono | SMS Power |

Your brief's figures hold up. Details that affect the design:

- **448 tiles, not 512, are normally free.** The screen map and sprite table use the rest. Your mockup already shows 448.
- **Sprites can only use 256 of those tiles at a time.**
- **Sprite colour 0 is transparent**, leaving 15 usable colours.
- **A 16-pixel-wide character uses 2 of the 8 sprites on a line**, so only four fit side by side. The engine will draw resting crates as background tiles and use sprites only while they move.
- **Off-screen and fully transparent sprites still count** towards the 8 per line, so the budget panel must count them.
- **PAL Master Systems run at 50 frames per second**, so games play slower there. Default: design for 60 and state this in the export report.
- **Export Master Systems check the header and checksum** at start-up, so these must be right.

**Games for both consoles.** The Game Gear shows the middle of the same frame the Master System draws. A 20x18 tile room therefore works on both: it fills the Game Gear and sits centred with a border on the Master System. Each room can instead have its own Master System layout. Palettes are stored per console, with a suggested conversion the user can edit.

**Room size.** Up to 32x28 tiles, which fits in video memory at once. Rooms larger than the screen scroll. Bigger rooms need tile streaming and are out of scope unless you ask.

**Saves.** Battery-backed cartridge RAM, two copies with checksums, so losing power mid-save does not destroy the older one. The export report will say the cartridge needs save RAM.

## 9. Mockup and brief: where they differ

The brief says mockup D already uses the token values. Mostly it does, but not everywhere.

| Difference | Default I will use |
|---|---|
| The mockup has seven colours missing from your table: `#1C1D20` `#17181A` `#393B40` `#34363C` `#6B7080` `#5A5E68` `#B9D0FF` | Add named tokens: input, canvas, hover, track, connector, dashed line, accent text |
| The mockup marks the Paint tool in grey; the brief says Selection marks the current tool | Follow the brief: Selection |
| Some gaps in the mockup are 10, 14 and 18px | Snap to your scale: 8, 12, 16 |
| Muted text on Selection is only 3.64:1 | Always use "On selection" there (8.35:1) |
| Tiles are shown as colour alone | Real tile art, plus names in tooltips and for screen readers |
| Collision is both a tool and a layer | One state: choosing either activates the collision layer |
| One mockup cell holds a whole crate, but a cell is 8x8 pixels | Paint in 8x8 cells; characters and crates default to 16x16 and snap to a 2x2 cell grid |

**Reduced motion:** I found no reduced-motion setting in the Avalonia 12 pages I read. The studio will have its own switch, and will read the system setting on each OS where I can confirm how.

**Room map:** I will try NodeEditorAvalonia in the M2 spike. I expect to write a custom control, because the strip and the full map should share one renderer for thumbnails.

## 10. Milestones and how each is proven

| Milestone | Finished when |
|---|---|
| **M1 Proof** | `ggs build` turns a hand-written project into both ROMs. Automated tests boot each one, press buttons and read memory. Error line markers proven. `THIRD_PARTY.md` started |
| **M2 First playable** | UI spike passes, or I bring you a replacement. Gallery reviewed in both themes before any features. Shell matches mockup D side by side. Paint a room, trace a reference, press Play, walk around |
| **M3 Creation** | Art tools, events and C scripts work together: a pushable crate made with no code. Budget panel agrees with the real build |
| **M4 Complete** | Sound tools, saves that survive a restart, breakpoints and variable watch, both-console preview, export report |
| **M5 Demo and polish** | Tidewick Annex can be finished on both consoles by an automated playthrough. Installer, user guide, `HARDWARE_TEST.md` |

After each: run tests, launch the app, review screenshots, fix, commit, and report what works and what does not. Unfinished features stay disabled and labelled.

**Checks I cannot do alone**

- The ten-minute new-user goal needs a real person. I can only confirm the steps are few and work.
- 60 fps painting can be measured here only without a graphics card, so it needs a check on your machine.
- Real hardware needs your flash cart. I will not claim compatibility before you report results.

## 11. Main risks

| Risk | Likelihood | Response |
|---|---|---|
| Dock and its Semi theme clash at run time | Medium | Spike first; two fallbacks in section 3 |
| Restyling four libraries through one token file takes longer than expected | High | Gallery first; hide library features we do not need |
| Generated code outgrows the 32 KB fixed area | Medium | Compact event format; switchable code banks; budget warning |
| Some cartridge boards cannot switch code banks | Medium | Export report names the mapper features used |
| Breakpoints on C lines are imprecise, because SDCC rearranges code | Medium | Break on events and functions first; line-level only if reliable |
| Demo hits 8 sprites per line | Medium | Resting crates drawn as background; checked by the budget panel |
| Demo puzzles can trap the player | Low | Reset always available in every room, plus a solver test on the small puzzle rooms |
| Windows or macOS problems found late | High without a test machine | Build for all three automatically from M1; ask you to try each milestone |
| Scope: this is several tools in one | High | Milestones stay in order, and I raise cuts with you instead of quietly thinning features |

## 12. Sources

- SMS Power: [ROM header](https://www.smspower.org/Development/ROMHeader), [mappers](https://www.smspower.org/Development/Mappers), [palette](https://www.smspower.org/Development/Palette), [sprites](https://www.smspower.org/Development/Sprites), [clock rate](https://www.smspower.org/Development/ClockRate), [Pause button](https://www.smspower.org/Development/PauseButton), [VDP notes](https://www.smspower.org/uploads/Development/msvdp-20021112.txt), [hardware notes](https://www.smspower.org/uploads/Development/smstech-20021112.txt)
- [devkitSMS](https://github.com/sverx/devkitSMS), [PSGlib](https://github.com/sverx/PSGlib), [SDCC 4.6.0](https://sourceforge.net/projects/sdcc/files/)
- [Gearsystem](https://github.com/drhelius/Gearsystem) and its [third-party list](https://github.com/drhelius/Gearsystem/blob/master/THIRD_PARTY.md), [Genesis Plus GX licence](https://github.com/ekeeke/Genesis-Plus-GX/blob/master/LICENSE.txt)
- Avalonia: [version 12 breaking changes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes), [headless testing](https://docs.avaloniaui.net/docs/testing/setting-up-the-headless-platform)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy), [.NET 8 and 9 end of support](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/)

## 13. Answers and later decisions

| Question | Decision |
|---|---|
| Emulator | Gearsystem in a separate helper program, `ggs-emuhost` (approved) |
| Operating system | Windows first (your answer). Linux is also tested, because development happens there |
| Licence | Open source (your answer). I chose GPL-3.0-or-later for the whole repository, the same as the emulator helper |
| Name | GGS (your answer) |
| ROM writer | Our own in C#, checked byte for byte against devkitSMS's `makesms` |
| Undo | Each edit makes a new unchanging copy of the project that shares everything that did not change. Undo goes back to an earlier copy, so no tool needs its own undo code |
| Work folder | `.ggs/` in the project, safe to delete |
| ROM date | Comes from the project, not the clock, so the same project always gives the same ROM |
| Room size | Up to 32x28 tiles (256x224). Larger rooms would need map streaming, which is not planned |
| Dock and code editor themes | The Semi versions are not open source, so GGS uses the MIT ones, restyled through `Theme/Tokens.axaml` |
