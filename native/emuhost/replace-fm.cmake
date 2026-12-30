# Gearsystem's YM2413 code carries non-commercial terms. Remove it before
# anything is compiled and put our silent replacement in its place.
file(REMOVE_RECURSE "${CORE}/src/audio/emu2413")
file(COPY "${STUB}/emu2413.c" "${STUB}/emu2413.h" DESTINATION "${CORE}/src/audio/emu2413")
