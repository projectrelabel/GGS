# GGS

A desktop studio for making Sega Game Gear and Master System games. In development. **Nothing has been tested on a real console yet:** see [docs/HARDWARE_TEST.md](docs/HARDWARE_TEST.md).

What works today is listed in [docs/STATUS.md](docs/STATUS.md). The plan is in [docs/PLAN.md](docs/PLAN.md).

GGS is not connected with or endorsed by Sega.

## Install it on Windows

There is no public release yet. Each automated build of `main` makes an installer: open the newest run under Actions and download **GGS-for-Windows**. Or make one with `./pack.ps1`.

The installer is not signed, so Windows may warn that it does not know the publisher. It installs for you only and asks for no permission. The first build then downloads the C compiler, SDCC, and Windows may ask for permission for that.

Press F1 in the studio for the [user guide](docs/GUIDE.md). The finished example game, Tidewick Annex, opens from the welcome screen.

## Build it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), CMake and a C++ compiler
(on Windows, Visual Studio Build Tools with "Desktop development with C++").

```
cmake -S native/emuhost -B native/emuhost/build
cmake --build native/emuhost/build --config Release
dotnet build Ggs.slnx
dotnet run --project src/Ggs.Cli -- toolchain install
dotnet test Ggs.slnx
```

`toolchain install` downloads the C compiler SDCC 4.6.0 from SourceForge and checks it. To use your own copy, set `GGS_SDCC` to its folder.

Start the studio with `dotnet run --project src/Ggs.App`. Add a project folder to open it, or `-- --gallery` to see every control.

Avalonia, the UI library, sends anonymous statistics when code that uses it is compiled. To [opt out](https://github.com/AvaloniaUI/Avalonia/wiki/Telemetry), set the environment variable `AVALONIA_TELEMETRY_OPTOUT` to `1`. GGS itself collects nothing.

## Make a ROM from the command line

```
dotnet run --project src/Ggs.Cli -- build samples/first-steps
```

The `.gg` and `.sms` files go to `samples/first-steps/.ggs/out`.

## Folders

| Folder | What it holds |
|---|---|
| `src/Ggs.Core` | Hardware rules, project format, art conversion |
| `src/Ggs.Compiler` | Project to C to ROM |
| `src/Ggs.Emulation` | Talks to the emulator helper |
| `src/Ggs.App` | The studio |
| `src/Ggs.Cli` | The `ggs` command |
| `engine` | C code that runs inside every game |
| `native/emuhost` | The emulator helper (Gearsystem) |
| `samples` | Example projects |

To write finished ROMs with a build report and a hardware checklist, use `export` in place of `build`. They go to an `export` folder in the project, or where `--out` says.

Licence: GPL-3.0-or-later. Other software used is in [THIRD_PARTY.md](THIRD_PARTY.md).
