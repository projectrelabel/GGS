/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: opening a room, fading, and the work done while the screen is not being drawn. */
#include "ggs_inside.h"

void load_palettes(void) {
  LOAD_BG_PALETTE(ggs_tilesets[here->tileset].palette);
  LOAD_SPRITE_PALETTE(ggs_player_palette);
}

#if ggs_fades
/* The picture goes dark in steps, and comes back the same way while the game already runs. */
#ifdef TARGET_GG
#define DARKEST 5
#define SHADE_FRAMES 2
#define SHADE(n) ((unsigned int)(n) * 0x333)
#else
#define DARKEST 3
#define SHADE_FRAMES 3
#define SHADE(n) ((unsigned char)((n) * 0x15))
#endif
unsigned char shade, shade_wait;

static void show_shade(void) {
  if (!shade) { load_palettes(); return; }
  SHADE_BG_PALETTE(ggs_tilesets[here->tileset].palette, SHADE(shade));
  SHADE_SPRITE_PALETTE(ggs_player_palette, SHADE(shade));
}

void fade_out(void) {
  unsigned char i;
  if (screen_dark) return;
  while (shade != DARKEST) {
    for (i = 0; i != SHADE_FRAMES; i++) SMS_waitForVBlank();
    shade++;
    show_shade();
  }
}
#endif

#if ggs_moving_tiles
/* Tiles whose pictures change. Each has its own place among the tiles, and the next picture is
   copied over it. A picture stays for 8, 16 or 32 frames. Two tiles have their turn in each frame,
   so that the work is spread out, and in most frames there is none. */
static const unsigned char pace_rests[3] = { 0x18, 0x08, 0 };
static unsigned char pace_clock, moving_picture[ggs_moving_tiles];
static void start_moving(void) {
  memset(moving_picture, 0, sizeof(moving_picture));
  pace_clock = 0;
}
static void move_tiles(void) {
  const ggs_tileset *set;
  const ggs_moving *m;
  unsigned char i, last, picture;
  if (ggs_state.paused) return;
  pace_clock++;
  i = (pace_clock & 7) << 1;
  if (i >= ggs_moving_tiles) return;
  set = &ggs_tilesets[here->tileset];
  last = i + 2;
  for (; i != last; i++) {
    if (i >= set->moving_count) return;
    m = &set->moving[i];
    if (pace_clock & pace_rests[m->pace]) continue;
    picture = moving_picture[i] + 1;
    if (picture == m->count) picture = 0;
    moving_picture[i] = picture;
    SMS_saveROMBank();
    SMS_mapROMBank(set->moving_bank);
    SMS_loadTiles(m->pictures + ((unsigned int)picture << 5), m->tile, 32);
    SMS_restoreROMBank();
  }
}
#endif

/* One frame of the game: everything that must happen while the screen is not being drawn. */
static unsigned int keys_before;
void frame(void) {
  unsigned int keys;
  SMS_waitForVBlank();
  SMS_copySpritestoSAT();
  apply_scroll();
#if ggs_has_long
  put_column();
#endif
#if ggs_rest_count
  finish_lifts();
#endif
#if ggs_moving_tiles
  move_tiles();
#endif
  if (screen_dark) {
    SMS_displayOn();
    screen_dark = 0;
#if !ggs_fades
    ggs_state.ready = 0xA5;
#endif
  }
#if ggs_fades
  if (shade && !--shade_wait) {
    shade_wait = SHADE_FRAMES;
    shade--;
    show_shade();
    if (!shade) ggs_state.ready = 0xA5;
  }
#endif
  ggs_state.ticks++;
  /* Against the last frame of the game, not the last picture: a press during a slow frame still counts. */
  keys = SMS_getKeysStatus();
  ggs_pressed = keys & ~keys_before;
  keys_before = keys;
  if (ggs_pressed) random_state ^= ggs_state.ticks | 0x100;   /* nobody presses on the same frame twice */
  if (!random_state) random_state = 0xACE1;
}

#if ggs_gone_count
static const unsigned char bits[8] = { 1, 2, 4, 8, 16, 32, 64, 128 };
static unsigned char is_gone(unsigned char i) {
  unsigned int n = here->first_object + i;
  return gone[n >> 3] & bits[n & 7];
}
void set_gone(unsigned char i) {
  unsigned int n = here->first_object + i;
  gone[n >> 3] |= bits[n & 7];
}
#endif


/* Puts a room and its objects on the screen map, with the player at a place in tiles. */
static unsigned char loaded_set = 255;         /* whose tiles and letters the console has */
unsigned char feet_x, feet_y;           /* where ways out were last looked for */
void open_room(unsigned char index, unsigned char tile_x, unsigned char tile_y, unsigned char music) {
  const ggs_tileset *set;
  const unsigned int *row;
  unsigned char y, *walls = ggs_walls;
  SMS_saveROMBank();

#if ggs_fades
  fade_out();
#endif
  here = &ggs_rooms[index];
  set = &ggs_tilesets[here->tileset];
  room_w = (unsigned int)here->width << 3;
  room_h = (unsigned int)here->height << 3;
  origin_x = room_w < VIEW_W ? ((VIEW_W - room_w) >> 1) & 0xF8 : 0;
  origin_y = room_h < VIEW_H ? ((VIEW_H - room_h) >> 1) & 0xF8 : 0;
  ggs_state.room = index;
  ggs_state.x = tile_x << 3;
#if ggs_has_long
  long_room = here->width > 32;
  ggs_state.page = tile_x >> 5;
#endif
  for (y = 0; y != here->height; y++, walls += IN_LONG_ROOM ? 32 : here->width) wall_row[y] = walls;
  live_count = here->object_count;
  ggs_state.y = tile_y << 3;
  ggs_state.hurt = 0;
  player_walks = 0;
  feet_x = 255;
#if ggs_has_side
  side_view = here->side;
  if (side_view) start_side();
#endif
#if ggs_looks
  looking = 0;
#endif
#if ggs_has_sound
  if (music == GGS_SILENCE) ggs_stop_music();
  else if (music != GGS_KEEP_MUSIC) ggs_play_music(music);
#else
  (void)music;
#endif
#if ggs_has_fights
  memset(&fight, 0, sizeof(fight));
  fighting = 1;
#endif
#if ggs_has_shots
  memset(shots, 0, sizeof(shots));
#if ggs_has_shooters
  memset(reload, 8, sizeof(reload));            /* about a second to look round first */
#endif
#endif
#if ggs_has_attack
  swing = 0;
#if !ggs_attack_throws
  weapon_shown = 0;
#endif
#endif
  memset(ggs_objects, 0, sizeof(ggs_objects));
#if ggs_finds_ways
  ways_wanted = ways_now = 0;
#endif
#if ggs_has_long
  for (y = 0; y != GGS_MAX_OBJECTS; y++) { who[y] = y; pages[y] = 0; }
  if (long_room) {
    start_long();
#if ggs_gone_count
    for (y = 0; y != here->object_count; y++) if (is_gone(y)) stored[y].hidden = 1;
#endif
  }
#endif
  for (y = 0; y != live_count; y++) {
#if ggs_finds_ways
    unsigned char moves = ggs_object_kinds[here->objects[y].kind].moves;
    if (!IN_SIDE_ROOM && (moves == GGS_MOVES_CHASE || moves == GGS_MOVES_GUARD)) ways_wanted = 1;
#endif
    ggs_objects[y].kind = here->objects[y].kind;
    ggs_objects[y].x = here->objects[y].x << 3;
    ggs_objects[y].y = here->objects[y].y << 3;
#if ggs_gone_count
    if (is_gone(y)) ggs_objects[y].hidden = 1;
#endif
  }
  for (; y != GGS_MAX_OBJECTS; y++) ggs_objects[y].hidden = 1;   /* so that scripts can look at all of them */

  SMS_displayOff();
  screen_dark = 1;
#if !ggs_scripts_load_tiles
  if (loaded_set != here->tileset)            /* this is most of the work of opening a room */
#endif
  {
    loaded_set = here->tileset;
#if ggs_moving_tiles
    start_moving();
#endif
    SMS_mapROMBank(set->bank);
    SMS_loadTiles(set->tiles, 0, set->tile_bytes);
#if ggs_letter_count
    for (y = 0; y != ggs_letter_count; y++)
      SMS_load1bppTiles(devkitSMS_font__tiles__1bpp + ((unsigned int)(ggs_letters[y] - 32) << 3), LETTER_TILE + y, 8, set->dark, set->light);
#endif
  }
  load_pictures();
  find_looks();
  SMS_VRAMmemsetW(SMS_PNTAddress, 0, 32 * 28 * 2);
#if ggs_has_long
#ifndef TARGET_GG
  /* The first column hides where one tile of the level is exchanged for another. */
  if (long_room) SMS_VDPturnOnFeature(VDPFEATURE_LEFTCOLBLANK);
  else SMS_VDPturnOffFeature(VDPFEATURE_LEFTCOLBLANK);
#endif
  if (long_room) {
    place_camera();
    fill_columns();
    wake_things();
  } else {
#endif
  SMS_mapROMBank(here->bank);
  memcpy(ggs_walls, here->solid, (unsigned int)here->width * here->height);
#if ggs_finds_ways
  if (ways_wanted) open_ways();
#endif
  row = here->map;
  for (y = 0; y != here->height; y++) {
    SMS_loadTileMap(0, y, row, here->width << 1);
    row += here->width;
  }
#if ggs_has_long
  }
#endif
#if ggs_rest_count
  start_rests();
#endif
#if ggs_fades
  shade = DARKEST;
  shade_wait = SHADE_FRAMES;
  show_shade();
#else
  load_palettes();
#endif
  SMS_restoreROMBank();
}

/* Where the player starts again in this room, with everything as it is now. */
void keep_place(unsigned char x, unsigned char y) {
  entry_x = x;
  entry_y = y;
  memcpy(vars_before, ggs_vars, ggs_var_count);
#if ggs_gone_count
  memcpy(gone_before, gone, ggs_gone_count);
#endif
}

void enter_room(void) {
  keep_place(next_x, next_y);
  open_room(next_room, next_x, next_y, ggs_rooms[next_room].music);
  place_camera();
  draw_player();
  ggs_events_enter();
}
