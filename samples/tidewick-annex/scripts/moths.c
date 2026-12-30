/* The end of the night: three moths leave the wall and fly to the bright window. */
#include "ggs.h"

#define LEFT ggs_objects[OBJECT_MOTH_LOFT_MOTH_LEFT]
#define RIGHT ggs_objects[OBJECT_MOTH_LOFT_MOTH_RIGHT]

static const unsigned char perch[3] = {14, 8, 2};   /* the column where each one sleeps */

static void place(unsigned char x, unsigned char y) {
  LEFT.x = x;
  RIGHT.x = x + 16;
  LEFT.y = RIGHT.y = y;
  ggs_wait(1);
}

void free_moths(void) {
  unsigned char n, i, x, y;
  ggs_state.x = 168;              /* the caretaker stands under the window, looking up */
  ggs_state.y = 48;
  ggs_state.facing = 1;
  ggs_wait(30);
  for (n = 0; n != 3; n++) {
    x = perch[n];
    for (i = 0; i != 4; i++) {
      ggs_set_tile(x + i, 1, TILE_ANNEX_BRICK, 1);
      ggs_set_tile(x + i, 2, TILE_ANNEX_BRICK, 1);
    }
    x <<= 3;
    y = 8;
    ggs_show_object(OBJECT_MOTH_LOFT_MOTH_LEFT, 1);
    ggs_show_object(OBJECT_MOTH_LOFT_MOTH_RIGHT, 1);
    for (; y != 28; y++) {        /* down from the wall */
      place(x, y);
      if (!(y & 15)) ggs_play_sound(SOUND_WINGS);
    }
    for (; x != 160; x++) {       /* across the room, rising and falling */
      i = x & 31;
      place(x, y + ((i < 16 ? i : 31 - i) >> 1));
      if (!i) ggs_play_sound(SOUND_WINGS);
    }
    for (; y != 6; y--) place(x, y);   /* and up to the window */
    ggs_show_object(OBJECT_MOTH_LOFT_MOTH_LEFT, 0);
    ggs_show_object(OBJECT_MOTH_LOFT_MOTH_RIGHT, 0);
    ggs_wait(20);
  }
}
