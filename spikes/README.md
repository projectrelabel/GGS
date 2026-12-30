# Spikes

Throwaway code behind the "Tests run" table in `docs/PLAN.md`. Not part of the product.

- `boot-proof/main.c`, `bank2.c`: test ROM for both consoles. Built with SDCC and devkitSMS `57927e3`.
- `boot-proof/host.c`: loads a ROM in a libretro core, holds Right, then checks memory and saves a picture.
- `boot-proof/no-fm-stub/`: silent replacement for the files of the same name in Gearsystem `5df4bb3`, under `src/audio/emu2413/`.
- `ui-restore/`: checks that the UI packages restore and compile together. It does not show a window.
