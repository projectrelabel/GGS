# Third-party software

GGS itself is GPL-3.0-or-later (see `LICENSE`).

## In this repository

| Component | Version | Licence | Where |
|---|---|---|---|
| PSGlib (devkitSMS) | commit `57927e3` | Public domain (Unlicense) | `third_party/devkitSMS/PSGlib` |
| SMSlib (devkitSMS) | commit `57927e3` | Public domain (Unlicense); ZX7 and aPLib routines noted in its files | `third_party/devkitSMS/SMSlib` |
| Inter | 4.1 | SIL OFL 1.1 | `src/Ggs.App/Assets/Fonts` |
| Saira | commit on 30 Dec 2026 | SIL OFL 1.1 | `src/Ggs.App/Assets/Fonts` |
| JetBrains Mono | 2.304 | SIL OFL 1.1 | `src/Ggs.App/Assets/Fonts` |
| Lucide icons | commit `2be8263` | ISC (some icons MIT, from Feather) | `src/Ggs.App/Theme/Icons.axaml`, converted to path data |
| crt0_sms.s (devkitSMS, from SDCC) | commit `57927e3` | GPL-2.0-or-later with a linking exception | `third_party/devkitSMS/crt0` |

**Games you make are yours.** SMSlib and PSGlib are public domain, and the start-up code's exception lets you
link it into a program under any licence. The GGS engine in `engine/` is compiled into every game,
so it has its own permission notice at the top of each file: use it in any game, under any terms.

## Downloaded when building or on first use

| Component | Version | Licence | Notes |
|---|---|---|---|
| Gearsystem | commit `5df4bb3` | GPL-3.0 | Compiled into the separate `ggs-emuhost` program. Its YM2413 (FM sound) file has non-commercial terms, so it is removed before compiling and replaced by a silent stub. FM sound is therefore not emulated |
| miniz (in Gearsystem) | as above | MIT | |
| SDCC | 4.6.0 | GPL-2.0 and others | Downloaded from SourceForge by `ggs toolchain install` and checked by SHA-256. Not redistributed |
| Avalonia | 12.2.2 | MIT | Includes SkiaSharp, HarfBuzzSharp (MIT) and ANGLE (BSD-3-Clause) |
| Semi.Avalonia | 12.2.0 | MIT | Base theme |
| Irihi.Ursa, Irihi.Ursa.Themes.Semi | 2.3.2 | MIT | |
| Dock.Avalonia and its Fluent theme | 12.2.0 | MIT | |
| Avalonia.AvaloniaEdit | 12.0.0 | MIT | |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | |
| Velopack | 1.2.161 | MIT | Makes the installer, and finds and installs updates. The installed app also holds its `Update.exe` |
| Silk.NET.OpenAL | 2.23.0 | MIT | Connects GGS to OpenAL Soft |
| OpenAL Soft (in Silk.NET.OpenAL.Soft.Native) | 1.23.1 | LGPL-2.0-or-later | Plays sound. A separate library file beside GGS, which you may replace with your own build |
| ppy.SDL3-CS | 2026.1217.0 | MIT | Connects GGS to SDL |
| SDL 3 (in ppy.SDL3-CS) | 3 | Zlib | Reads game controllers. A separate library file beside GGS |
| xunit.v3, Microsoft.NET.Test.Sdk | see `Directory.Packages.props` | Apache-2.0, MIT | Tests only |

## Left out on purpose

`Semi.Avalonia.Dock` and `Semi.Avalonia.AvaloniaEdit` are free but not open source, which does not fit a GPL
program. GGS uses the MIT themes that come with Dock and AvaloniaEdit, restyled from our own tokens.
