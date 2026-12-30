/* The tide in the pump room and the moth loft. Both rooms are drawn at high water. */
#include "ggs.h"

void light(void);        /* in light.c */
void light_out(void);

/* One row every few frames, so that the water can be seen to move. */
static void flood(unsigned char x, unsigned char y, unsigned char w, unsigned char h, unsigned int tile, unsigned char solid) {
  unsigned char i;
  for (; h; h--, y++) {
    for (i = 0; i != w; i++) ggs_set_tile(x + i, y, tile, solid);
    ggs_wait(2);
  }
}

void turn_tide(void) {
  unsigned char loft = ggs_state.room == ROOM_MOTH_LOFT;
  VAR_TIDE ^= 1;
  if (loft) {
    light_out();
    if (VAR_TIDE) flood(AREA_MOTH_LOFT_DITCH, TILE_ANNEX_WATER, 1);
    else flood(AREA_MOTH_LOFT_DITCH, TILE_ANNEX_DITCH, 0);
    light();
  } else if (VAR_TIDE) {
    flood(AREA_PUMP_ROOM_DITCH, TILE_ANNEX_WATER, 1);
    flood(AREA_PUMP_ROOM_FLOAT, TILE_ANNEX_FLOAT, 0);
  } else {
    flood(AREA_PUMP_ROOM_DITCH, TILE_ANNEX_DITCH, 0);
    flood(AREA_PUMP_ROOM_FLOAT, TILE_ANNEX_FLOAT_SUNK, 1);
  }
}
