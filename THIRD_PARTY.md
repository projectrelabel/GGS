# Third-party software

GGS itself is GPL-3.0-or-later (see `LICENSE`).

## In this repository

| Component | Version | Licence | Where |
|---|---|---|---|
| SMSlib (devkitSMS) | commit `57927e3` | Public domain (Unlicense); ZX7 and aPLib routines noted in its files | `third_party/devkitSMS/SMSlib` |
| crt0_sms.s (devkitSMS, from SDCC) | commit `57927e3` | GPL-2.0-or-later with a linking exception | `third_party/devkitSMS/crt0` |

**Games you make are yours.** SMSlib is public domain, and the start-up code's exception lets you
link it into a program under any licence. The GGS engine in `engine/` is compiled into every game,
so it has its own permission notice at the top of each file: use it in any game, under any terms.

## Downloaded when building or on first use

| Component | Version | Licence | Notes |
|---|---|---|---|
| Gearsystem | commit `5df4bb3` | GPL-3.0 | Compiled into the separate `ggs-emuhost` program. Its YM2413 (FM sound) file has non-commercial terms, so it is removed before compiling and replaced by a silent stub. FM sound is therefore not emulated |
| miniz (in Gearsystem) | as above | MIT | |
| SDCC | 4.6.0 | GPL-2.0 and others | Downloaded from SourceForge by `ggs toolchain install` and checked by SHA-256. Not redistributed |
| xunit.v3, Microsoft.NET.Test.Sdk | see `Directory.Packages.props` | Apache-2.0, MIT | Tests only |
