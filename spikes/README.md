# Spikes

Throwaway code behind the "Tests run" table in `docs/PLAN.md`. Not part of the product.

- `boot-proof/main.c`, `bank2.c`: test ROM for both consoles. Built with SDCC and devkitSMS `57927e3`.
- `boot-proof/host.c`: loads a ROM in a libretro core, holds Right, then checks memory and saves a picture.
- The silent FM replacement now lives in `native/emuhost/no-fm/`.
- `ui-restore/`: checks that the UI packages restore and compile together. It does not show a window.
