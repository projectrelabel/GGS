/* The beam of light in the lamp gallery and the moth loft.

   A beam is two tiles wide. It starts at the lamp and goes from square to square, turning
   at mirrors, until something stops it. A mirror is one of two kinds of object, one for
   each way it can lean. Turning it changes its kind. */
#include "ggs.h"

#define LONGEST 48
static unsigned char length;                 /* squares lit now */
static unsigned char at_x[LONGEST], at_y[LONGEST];
static unsigned int under[LONGEST][4];       /* the tiles that the beam covers */

static unsigned char in_loft(void) { return ggs_state.room == ROOM_MOTH_LOFT; }

/* Light passes over water, but not through walls. */
static unsigned char stopped_by_wall(unsigned char x, unsigned char y) {
  return ggs_is_solid(x, y) && SMS_getTileatXY(x, y) != TILE_ANNEX_WATER;
}

/* The first object that is in this square, or 255. */
static unsigned char object_at(unsigned char x, unsigned char y) {
  unsigned char i, count = in_loft() ? OBJECT_MOTH_LOFT_CRATE + 1 : OBJECT_LAMP_GALLERY_CRATE + 1;
  const ggs_object *o = ggs_objects;
  x <<= 3;
  y <<= 3;
  for (i = 0; i != count; i++, o++)
    if (!o->hidden && o->x < x + 16u && o->x + 16u > x && o->y < y + 16u && o->y + 16u > y) return i;
  return 255;
}

static void draw(unsigned char x, unsigned char y, unsigned char upright) {
  unsigned int *tiles = under[length];
  tiles[0] = SMS_getTileatXY(x, y);
  tiles[1] = SMS_getTileatXY(x + 1, y);
  tiles[2] = SMS_getTileatXY(x, y + 1);
  tiles[3] = SMS_getTileatXY(x + 1, y + 1);
  if (upright) {
    SMS_setTileatXY(x, y, TILE_ANNEX_BEAM_SIDE);
    SMS_setTileatXY(x + 1, y, TILE_ANNEX_BEAM_SIDE ^ TILE_FLIPPED_X);
    SMS_setTileatXY(x, y + 1, TILE_ANNEX_BEAM_SIDE);
    SMS_setTileatXY(x + 1, y + 1, TILE_ANNEX_BEAM_SIDE ^ TILE_FLIPPED_X);
  } else {
    SMS_setTileatXY(x, y, TILE_ANNEX_BEAM_TOP);
    SMS_setTileatXY(x + 1, y, TILE_ANNEX_BEAM_TOP);
    SMS_setTileatXY(x, y + 1, TILE_ANNEX_BEAM_TOP ^ TILE_FLIPPED_Y);
    SMS_setTileatXY(x + 1, y + 1, TILE_ANNEX_BEAM_TOP ^ TILE_FLIPPED_Y);
  }
  at_x[length] = x;
  at_y[length] = y;
  length++;
}

/* The lens or the window, dark or bright. */
static void show_goal(void) {
  if (in_loft()) {
    unsigned int tile = VAR_LIT ? TILE_ANNEX_WINDOW_LIT : TILE_ANNEX_WINDOW;
    ggs_set_tile(21, 1, tile, 1);
    ggs_set_tile(22, 1, tile ^ TILE_FLIPPED_X, 1);
    ggs_set_tile(21, 2, tile ^ TILE_FLIPPED_Y, 1);
    ggs_set_tile(22, 2, tile ^ TILE_FLIPPED_X ^ TILE_FLIPPED_Y, 1);
  } else {
    unsigned int tile = (VAR_LIT ? TILE_ANNEX_LENS_LIT : TILE_ANNEX_LENS) ^ TILE_FLIPPED_X;
    ggs_set_tile(23, 9, tile, 1);
    ggs_set_tile(23, 10, tile ^ TILE_FLIPPED_Y, 1);
  }
}

/* Put back what was there, last square first in case the beam crossed itself. */
void light_out(void) {
  const unsigned int *tiles;
  unsigned char x, y;
  while (length) {
    length--;
    tiles = under[length];
    x = at_x[length];
    y = at_y[length];
    SMS_setTileatXY(x, y, tiles[0]);
    SMS_setTileatXY(x + 1, y, tiles[1]);
    SMS_setTileatXY(x, y + 1, tiles[2]);
    SMS_setTileatXY(x + 1, y + 1, tiles[3]);
  }
}

/* Follow the light again from the lamp. */
void light(void) {
  unsigned char x = 1, y, way = 3, i, was_lit = VAR_LIT;
  light_out();
  VAR_LIT = 0;
  if (in_loft()) {
    y = 9;
    /* The floating mirror comes up with the water, unless the crate is in the way. */
    ggs_show_object(OBJECT_MOTH_LOFT_FLOAT, 0);
    if (VAR_TIDE && object_at(13, 9) == 255) ggs_show_object(OBJECT_MOTH_LOFT_FLOAT, 1);
  } else y = 5;

  if (!in_loft() || VAR_WEIGHT)
    while (length != LONGEST && !stopped_by_wall(x, y)) {
      i = object_at(x, y);
      if (i != 255) {
        i = ggs_objects[i].kind;
        if (i != KIND_MIRROR && i != KIND_MIRROR_BACK && i != KIND_FLOAT_MIRROR) break;
        /* Ways are 0 down, 1 up, 2 left, 3 right. Leaning like / swaps up with right and down with left. */
        way = i == KIND_MIRROR ? way ^ 2 : 3 - way;
      } else draw(x, y, way < 2);
      switch (way) {
        case 0: y += 2; break;
        case 1: y -= 2; break;
        case 2: x -= 2; break;
        default: x += 2; break;
      }
    }

  if (in_loft()) VAR_LIT = x == 21 && y == 1;
  else VAR_LIT = x == 23 && y == 9;
  if (VAR_LIT != was_lit) show_goal();
}

/* Run this when a room starts. */
void start_light(void) {
  length = 0;
  VAR_LIT = 0;
  light();
}

/* Turn the mirror that the player faces, if there is one. */
void turn_mirror(void) {
  unsigned char i;
  ggs_object *o = ggs_objects;
  for (i = 0; i != GGS_MAX_OBJECTS; i++, o++)
    if ((o->kind == KIND_MIRROR || o->kind == KIND_MIRROR_BACK) && ggs_player_faces(i)) {
      o->kind = o->kind == KIND_MIRROR ? KIND_MIRROR_BACK : KIND_MIRROR;
      ggs_play_sound(SOUND_MIRROR);
      light();
      return;
    }
}
