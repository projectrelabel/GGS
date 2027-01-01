/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: things that can be pushed are part of the background while they rest. The console draws only
   eight sprites on a line, and a row of crates would use them all up. */
#include "ggs_inside.h"

#if ggs_rest_count
/* Each has four tiles of its own, because the floor shows through its corners. */
static unsigned char rest_place[GGS_MAX_OBJECTS];      /* which four, or NO_PLACE */
#define NO_PLACE 255
static unsigned char rest_x[ggs_rest_count], rest_y[ggs_rest_count], rest_kind[ggs_rest_count];
static unsigned char lifting[ggs_rest_count];          /* it is a sprite again, and the floor still has to come back */
static unsigned int under_rest[ggs_rest_count][4];     /* the screen map there: top left, top right, bottom left, bottom right */
#define GGS_IDLE (GGS_STILL | GGS_LEFT)              /* these make no difference to how it looks */
static unsigned char some_lift, rest_total;            /* how many in this room have a place */
static unsigned char rows[32], floor_rows[32];

static const unsigned char pixel[8] = { 128, 64, 32, 16, 8, 4, 2, 1 };

/* Where the picture in rows is see-through, puts the floor, in the nearest colours that sprites have. Returns 0 if there is none near. */
static unsigned char put_floor(unsigned int entry) {
  const ggs_tileset *set = &ggs_tilesets[here->tileset];
  unsigned char row, i, empty, colour, bit, *to = rows;
  const unsigned char *from;
  unsigned int tile = entry & 0x1FF;
#if ggs_moving_tiles
  for (i = 0; i != set->moving_count; i++) if (set->moving[i].tile == (unsigned char)tile) return 0;
#endif
  SMS_mapROMBank(set->bank);
  memcpy(floor_rows, set->tiles + (tile << 5), 32);
  for (row = 0; row != 8; row++, to += 4) {
    empty = ~(to[0] | to[1] | to[2] | to[3]);
    if (!empty) continue;
    from = &floor_rows[(unsigned char)((entry & TILE_FLIPPED_Y ? 7 - row : row) << 2)];
    for (i = 0; i != 8; i++) {
      bit = pixel[i];
      if (!(empty & bit)) continue;
      if (entry & TILE_FLIPPED_X) bit = pixel[7 - i];
      colour = 0;
      if (from[0] & bit) colour = 1;
      if (from[1] & bit) colour |= 2;
      if (from[2] & bit) colour |= 4;
      if (from[3] & bit) colour |= 8;
      colour = set->near[colour];
      if (colour == GGS_NOT_NEAR) return 0;
      bit = pixel[i];
      if (colour & 1) to[0] |= bit;
      if (colour & 2) to[1] |= bit;
      if (colour & 4) to[2] |= bit;
      if (colour & 8) to[3] |= bit;
    }
  }
  return 1;
}

static void put_rest(unsigned char place, const unsigned int *map) {
  unsigned char x = rest_x[place] >> 3, y = rest_y[place] >> 3;
  SMS_loadTileMap(x, y, map, 4);
  SMS_loadTileMap(x, y + 1, map + 2, 4);
}

static unsigned char settle(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  unsigned char place = rest_place[i], n, picture, *row;
  unsigned int *under = under_rest[place], map[4], tile = ggs_rest_tile + ((unsigned int)place << 2);
  const ggs_picture_set *set;
  const unsigned char *from;
  SMS_saveROMBank();
  rest_x[place] = o->x;
  rest_y[place] = o->y;
  rest_kind[place] = o->kind;
  SMS_saveTileMapArea(o->x >> 3, o->y >> 3, under, 2, 2);
  picture = ggs_object_frames[ggs_object_kinds[o->kind].first_frame];
  set = &ggs_picture_sets[picture >> 5];
  from = set->tiles + ((unsigned int)(picture & 31) << 7);
  for (n = 0; n != 4; n++, from += 32, tile++) {   /* the left half from top to bottom, then the right */
    unsigned char at = (n & 1) << 1 | n >> 1;
    SMS_mapROMBank(set->bank);
    memcpy(rows, from, 32);
    if (under[at] & TILE_PRIORITY) break;
    for (row = rows; row != rows + 32; row += 4) if ((row[0] | row[1] | row[2] | row[3]) != 255) break;
    if (row != rows + 32 && !put_floor(under[at])) break;
    SMS_loadTiles(rows, tile, 32);
    map[at] = tile | TILE_USE_SPRITE_PALETTE;
  }
  SMS_restoreROMBank();
  if (n != 4) {                               /* not on this floor, so it is not tried again until it moves */
    rest_kind[place] = GGS_NO_KIND;
    return 0;
  }
  put_rest(place, map);
  o->doing |= GGS_RESTS;
  return 1;
}

static unsigned char can_settle(unsigned char i) {
  const ggs_object *o = &ggs_objects[i];
  unsigned char place = rest_place[i];
  if (place == NO_PLACE || lifting[place] || o->hidden || o->steps || (o->doing & ~GGS_IDLE) || (o->x | o->y) & 7) return 0;
  if (!(ggs_object_kinds[o->kind].flags & GGS_CAN_REST)) return 0;
  return rest_kind[place] != GGS_NO_KIND || rest_x[place] != o->x || rest_y[place] != o->y;
}

/* One in a frame, because it takes a while. */
void rest_objects(void) {
  unsigned char i;
  if (!rest_total) return;
  for (i = 0; i != here->object_count; i++) if (can_settle(i)) { settle(i); return; }
}

/* As a room opens, all at once. */
void start_rests(void) {
  unsigned char i, place = 0;
  memset(lifting, 0, sizeof(lifting));
  memset(rest_kind, 0, sizeof(rest_kind));
  some_lift = 0;
  for (i = 0; i != GGS_MAX_OBJECTS; i++) {
    rest_place[i] = NO_PLACE;
    if (ggs_state.screen || i >= here->object_count || place == ggs_rest_count) continue;
    if (!(ggs_object_kinds[ggs_objects[i].kind].flags & GGS_CAN_REST)) continue;
    rest_place[i] = place++;
    if (can_settle(i)) settle(i);
  }
  rest_total = place;
}

static void lift(unsigned char i) {
  ggs_objects[i].doing &= ~GGS_RESTS;
  lifting[rest_place[i]] = 1;
  some_lift = 1;
}

/* Whatever began to move, or was moved, is a sprite from the next picture on. */
void lift_objects(void) {
  unsigned char i, place;
  const ggs_object *o = ggs_objects;
  if (!rest_total) return;
  for (i = 0; i != here->object_count; i++, o++) {
    if (!(o->doing & GGS_RESTS)) continue;
    place = rest_place[i];
    if (o->steps || o->hidden || (o->doing & ~GGS_IDLE) != GGS_RESTS || o->x != rest_x[place] || o->y != rest_y[place] || o->kind != rest_kind[place]) lift(i);
  }
}

/* The sprite is on screen now, so the floor can come back. */
void finish_lifts(void) {
  unsigned char place;
  if (!some_lift) return;
  some_lift = 0;
  for (place = 0; place != ggs_rest_count; place++) if (lifting[place]) { lifting[place] = 0; put_rest(place, under_rest[place]); }
}

/* Before the map is copied or changed by something else. */
void end_rests(void) {
  unsigned char i;
  for (i = 0; i != here->object_count; i++) if (ggs_objects[i].doing & GGS_RESTS) lift(i);
  finish_lifts();
}

/* A tile below something that rests is kept until it moves away. Returns 1 if there is such a thing. */
unsigned char change_under_rest(unsigned char x, unsigned char y, unsigned int tile) {
  unsigned char i, place, dx, dy, found = 0;
  for (i = 0; i != here->object_count; i++) {
    place = rest_place[i];
    if (place == NO_PLACE || !(ggs_objects[i].doing & GGS_RESTS) && !lifting[place]) continue;
    dx = x - (rest_x[place] >> 3);
    dy = y - (rest_y[place] >> 3);
    if (dx > 1 || dy > 1) continue;
    under_rest[place][dy << 1 | dx] = tile;
    if (!lifting[place]) lift(i);
    found = 1;
  }
  return found;
}
#endif
