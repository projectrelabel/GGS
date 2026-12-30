/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: rooms, player movement, exits and pause.
   Runs unchanged on Game Gear and Master System; only the visible window differs. */
#include <string.h>
#include "ggs.h"
#include "PSGlib.h"

/* The Game Gear shows the middle of the Master System's 256x192 frame. */
#ifdef TARGET_GG
#define VIEW_X 48
#define VIEW_Y 24
#define VIEW_W 160
#define VIEW_H 144
#define LOAD_BG_PALETTE GG_loadBGPalette
#define LOAD_SPRITE_PALETTE GG_loadSpritePalette
#define DIM_BG_PALETTE GG_loadBGPaletteHalfBrightness
#define DIM_SPRITE_PALETTE GG_loadSpritePaletteHalfBrightness
#else
#define VIEW_X 0
#define VIEW_Y 0
#define VIEW_W 256
#define VIEW_H 192
#define LOAD_BG_PALETTE SMS_loadBGPalette
#define LOAD_SPRITE_PALETTE SMS_loadSpritePalette
#define DIM_BG_PALETTE SMS_loadBGPaletteHalfBrightness
#define DIM_SPRITE_PALETTE SMS_loadSpritePaletteHalfBrightness
#endif

#define SPRITE_TILE_BASE 256
#define LETTER_TILE (SPRITE_TILE_BASE - ggs_letter_count)
extern const unsigned char devkitSMS_font__tiles__1bpp[768];   /* from SMSlib */
#define PLAYER_SIZE 16
/* Only the feet collide, so the head can overlap a wall behind it. */
#define BODY_LEFT 3
#define BODY_RIGHT 12
#define BODY_TOP 8
#define BODY_BOTTOM 15

ggs_state_t ggs_state;
ggs_object ggs_objects[GGS_MAX_OBJECTS];

static const ggs_room *room;
static unsigned int room_w, room_h;          /* pixels */
static unsigned int origin_x, origin_y;      /* centring inside the view */
static unsigned char camera_x, camera_y;
static unsigned char moving;
unsigned char ggs_walls[32 * 28];            /* a copy, so that events can change it */
static unsigned char dark = 1;               /* the picture is off while a room loads */

unsigned char ggs_leaving;
unsigned int ggs_pressed;
static unsigned char next_room, next_x, next_y;
static unsigned int random_state = 0xACE1;

/* ---- Sound */

static unsigned char sound_off;              /* the interrupt leaves the third memory slot alone */

#if ggs_has_sound
static unsigned char song_bank, sound_bank, song_now = GGS_SILENCE;

/* Called by the interrupt, so that music keeps time while a room loads or words are on screen. */
static void sound_frame(void) {
  if (sound_off) return;
  SMS_saveROMBank();
  SMS_mapROMBank(song_bank);
  PSGFrame();
  SMS_mapROMBank(sound_bank);
  PSGSFXFrame();
  SMS_restoreROMBank();
}

void ggs_play_music(unsigned char song) {
  const ggs_song *s = &ggs_songs[song];
  if (song == song_now && PSGGetStatus() == PSG_PLAYING) return;
  sound_off = 1;
  song_now = song;
  song_bank = s->bank;
  if (s->repeats) PSGPlay((void *)s->tune);
  else PSGPlayNoRepeat((void *)s->tune);
  sound_off = 0;
}

void ggs_stop_music(void) {
  sound_off = 1;
  song_now = GGS_SILENCE;
  PSGStop();
  sound_off = 0;
}

void ggs_play_sound(unsigned char sound) {
  const ggs_sound *s = &ggs_sounds[sound];
  sound_off = 1;
  sound_bank = s->bank;
  PSGSFXPlay((void *)s->tune, s->channels);
  sound_off = 0;
}
#endif

/* ---- Saving */

#if ggs_saves
/* Two copies in the cartridge's own memory. Each save replaces the older one and marks it as
   good last of all, so switching off half way through leaves the newer one to go back to. */
typedef struct {
  unsigned int mark;
  unsigned int sum;
  unsigned char turn;                        /* counts up with every save */
  unsigned char room, x, y;
  unsigned char vars[ggs_var_count];
} save_slot;
#define SLOT(n) ((save_slot *)(SMS_SRAM + ((n) ? 512 : 0)))
#define NO_SLOT 2
static unsigned char entry_x, entry_y;       /* where the player came into this room */

static unsigned int sum_of(const save_slot *s) {
  const unsigned char *p = &s->turn;
  unsigned int n = sizeof(save_slot) - 4, a = 0x5A, b = 0;
  for (; n; n--) { a += *p++; b += a; }
  return a ^ (b << 7) ^ b;
}

/* While this memory is switched in, the music's data is not, so the sound waits. */
static void open_saves(void) { sound_off = 1; SMS_enableSRAM(); }
static void close_saves(void) { SMS_disableSRAM(); sound_off = ggs_state.paused; }

static unsigned char good(unsigned char n) { return SLOT(n)->mark == ggs_save_mark && SLOT(n)->sum == sum_of(SLOT(n)); }

static unsigned char newest(void) {
  unsigned char first = good(0), second = good(1);
  if (first && second) return (unsigned char)(SLOT(1)->turn - SLOT(0)->turn) == 1;
  return first ? 0 : second ? 1 : NO_SLOT;
}

void ggs_save(void) {
  unsigned char last, turn = 0;
  save_slot *s;
  open_saves();
  last = newest();
  if (last != NO_SLOT) turn = SLOT(last)->turn + 1;
  s = SLOT(last == 0);
  s->mark = 0;
  s->turn = turn;
  s->room = ggs_state.room;
  s->x = entry_x;
  s->y = entry_y;
  memcpy(s->vars, ggs_vars, ggs_var_count);
  s->sum = sum_of(s);
  s->mark = ggs_save_mark;
  close_saves();
}

unsigned char ggs_has_save(void) {
  unsigned char n;
  open_saves();
  n = newest();
  close_saves();
  return n != NO_SLOT;
}

unsigned char ggs_load(void) {
  unsigned char n;
  open_saves();
  n = newest();
  if (n != NO_SLOT) {
    memcpy(ggs_vars, SLOT(n)->vars, ggs_var_count);
    ggs_go_to(SLOT(n)->room, SLOT(n)->x, SLOT(n)->y);
  }
  close_saves();
  return n != NO_SLOT;
}

void ggs_erase_save(void) {
  open_saves();
  SLOT(0)->mark = 0;
  SLOT(1)->mark = 0;
  close_saves();
}
#endif

static void load_palettes(void) {
  LOAD_BG_PALETTE(ggs_tilesets[room->tileset].palette);
  LOAD_SPRITE_PALETTE(ggs_player_palette);
}

static void place_camera(void) {
  unsigned int centre;
  camera_x = 0;
  camera_y = 0;
  if (room_w > VIEW_W) {
    centre = (unsigned int)ggs_state.x + PLAYER_SIZE / 2;
    if (centre > VIEW_W / 2) {
      centre -= VIEW_W / 2;
      if (centre > room_w - VIEW_W) centre = room_w - VIEW_W;
      camera_x = (unsigned char)centre;
    }
  }
  if (room_h > VIEW_H) {
    centre = (unsigned int)ggs_state.y + PLAYER_SIZE / 2;
    if (centre > VIEW_H / 2) {
      centre -= VIEW_H / 2;
      if (centre > room_h - VIEW_H) centre = room_h - VIEW_H;
      camera_y = (unsigned char)centre;
    }
  }
}

/* The room always sits at the top left of the 32x28 screen map. Hardware
   scrolling centres it, or follows the player when it is larger than the view. */
static void apply_scroll(void) {
  int scroll_y = (int)camera_y - (int)origin_y - VIEW_Y;
  if (scroll_y < 0) scroll_y += 224;          /* the map wraps every 28 rows */
  SMS_setBGScrollX((unsigned char)(VIEW_X + origin_x - camera_x));
  SMS_setBGScrollY((unsigned char)scroll_y);
}

/* A sprite may hang over the top edge, where its row wraps round to just above the
   picture. It cannot hang over the left edge of the Master System's frame, so there
   the half that would is left out. Earlier sprites are drawn in front of later ones. */
#define SPRITE_MIN_X (VIEW_X ? VIEW_X - 7 : 0)
#define SPRITE_MIN_Y (VIEW_Y - 15)

static void draw_object(const ggs_object *o) {
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  unsigned char frame = k->first_frame;
  unsigned char tile;
  int x = (int)(VIEW_X + origin_x) + o->x - camera_x;
  int y = (int)(VIEW_Y + origin_y) + o->y - camera_y;
  if (y < SPRITE_MIN_Y || y >= VIEW_Y + VIEW_H) return;
  if (k->frame_count > 1) frame += (ggs_state.ticks >> 4) % k->frame_count;
  tile = ggs_object_frames[frame] << 2;
  if (x >= SPRITE_MIN_X && x < VIEW_X + VIEW_W) SMS_addSprite((unsigned char)x, (unsigned char)y, tile);
  x += 8;
  if (x >= SPRITE_MIN_X && x < VIEW_X + VIEW_W) SMS_addSprite((unsigned char)x, (unsigned char)y, tile + 2);
}

static void draw_player(void) {
  unsigned char x = (unsigned char)(VIEW_X + origin_x + ggs_state.x - camera_x);
  unsigned char y = (unsigned char)(VIEW_Y + origin_y + ggs_state.y - camera_y);
  unsigned char frame = ggs_player_frames[ggs_state.facing * 2 + (moving ? ((ggs_state.ticks >> 3) & 1) : 0)];
  unsigned char tile = frame << 2;
  unsigned char i;
  SMS_initSprites();
  /* Whatever stands lower on the screen is nearer. */
  for (i = 0; i != room->object_count; i++) if (!ggs_objects[i].hidden && ggs_objects[i].y > ggs_state.y) draw_object(&ggs_objects[i]);
  SMS_addSprite(x, y, tile);
  SMS_addSprite(x + 8, y, tile + 2);
  for (i = 0; i != room->object_count; i++) if (!ggs_objects[i].hidden && ggs_objects[i].y <= ggs_state.y) draw_object(&ggs_objects[i]);
}

/* One frame of the game: everything that must happen while the screen is not being drawn. */
static void frame(void) {
  SMS_waitForVBlank();
  SMS_copySpritestoSAT();
  apply_scroll();
  if (dark) {
    SMS_displayOn();
    dark = 0;
    ggs_state.ready = 0xA5;
  }
  ggs_state.ticks++;
  ggs_pressed = SMS_getKeysPressed();
  if (ggs_pressed) random_state ^= ggs_state.ticks | 0x100;   /* nobody presses on the same frame twice */
  if (!random_state) random_state = 0xACE1;
}

static void enter_room(unsigned char index, unsigned char tile_x, unsigned char tile_y) {
  const ggs_tileset *set;
  const unsigned int *row;
  unsigned char y;

  room = &ggs_rooms[index];
  set = &ggs_tilesets[room->tileset];
  room_w = (unsigned int)room->width << 3;
  room_h = (unsigned int)room->height << 3;
  origin_x = room_w < VIEW_W ? ((VIEW_W - room_w) >> 1) & 0xF8 : 0;
  origin_y = room_h < VIEW_H ? ((VIEW_H - room_h) >> 1) & 0xF8 : 0;
  ggs_state.room = index;
  ggs_state.x = tile_x << 3;
  ggs_state.y = tile_y << 3;
  moving = 0;
#if ggs_saves
  entry_x = tile_x;
  entry_y = tile_y;
#endif
#if ggs_has_sound
  if (room->music == GGS_SILENCE) ggs_stop_music();
  else if (room->music != GGS_KEEP_MUSIC) ggs_play_music(room->music);
#endif
  for (y = 0; y != room->object_count; y++) {
    ggs_objects[y].kind = room->objects[y].kind;
    ggs_objects[y].x = room->objects[y].x << 3;
    ggs_objects[y].y = room->objects[y].y << 3;
    ggs_objects[y].steps = 0;
    ggs_objects[y].hidden = 0;
  }
  for (; y != GGS_MAX_OBJECTS; y++) ggs_objects[y].hidden = 1;   /* so that scripts can look at all of them */

  SMS_displayOff();
  dark = 1;
  SMS_mapROMBank(set->bank);
  SMS_loadTiles(set->tiles, 0, set->tile_bytes);
#if ggs_letter_count
  for (y = 0; y != ggs_letter_count; y++)
    SMS_load1bppTiles(devkitSMS_font__tiles__1bpp + ((unsigned int)(ggs_letters[y] - 32) << 3), LETTER_TILE + y, 8, set->dark, set->light);
#endif
  SMS_VRAMmemsetW(SMS_PNTAddress, 0, 32 * 28 * 2);
  SMS_mapROMBank(room->bank);
  memcpy(ggs_walls, room->solid, (unsigned int)room->width * room->height);
  row = room->map;
  for (y = 0; y != room->height; y++) {
    SMS_loadTileMap(0, y, row, room->width << 1);
    row += room->width;
  }
  load_palettes();
  place_camera();
  draw_player();
  ggs_events_enter();
}

static unsigned char solid_at(unsigned char px, unsigned char py) {
  return ggs_walls[(unsigned int)(py >> 3) * room->width + (px >> 3)];
}

static unsigned char wall(unsigned char x, unsigned char y) {
  return solid_at(x + BODY_LEFT, y + BODY_TOP) || solid_at(x + BODY_RIGHT, y + BODY_TOP)
      || solid_at(x + BODY_LEFT, y + BODY_BOTTOM) || solid_at(x + BODY_RIGHT, y + BODY_BOTTOM);
}

/* Room for a whole object at this place: no solid tile, exit, or other solid object. */
static unsigned char object_fits(unsigned char self, unsigned char x, unsigned char y) {
  unsigned char i, tx = x >> 3, ty = y >> 3;
  const ggs_exit *e = room->exits;
  const ggs_object *o = ggs_objects;
  if (x + 16u > room_w || y + 16u > room_h) return 0;
  if (solid_at(x, y) || solid_at(x + 8, y) || solid_at(x, y + 8) || solid_at(x + 8, y + 8)) return 0;
  for (i = room->exit_count; i; i--, e++)     /* an object in a doorway could trap the player */
    if (tx < e->x + e->w && tx + 2 > e->x && ty < e->y + e->h && ty + 2 > e->y) return 0;
  for (i = 0; i != room->object_count; i++, o++)
    if (i != self && !o->hidden && (ggs_object_kinds[o->kind].flags & GGS_SOLID)
        && x < o->x + 16u && x + 16u > o->x && y < o->y + 16u && y + 16u > o->y) return 0;
  return 1;
}

/* Start sliding an object one tile, if there is room. */
static void push(unsigned char i, unsigned char way) {
  ggs_object *o = &ggs_objects[i];
  unsigned char x = o->x, y = o->y;
  if (o->steps || !(ggs_object_kinds[o->kind].flags & GGS_PUSHABLE)) return;
  switch (way) {
    case 0: y += 8; break;
    case 1: if (y < 8) return; y -= 8; break;
    case 2: if (x < 8) return; x -= 8; break;
    default: x += 8; break;
  }
  if (!object_fits(i, x, y)) return;
  o->way = way;
  o->steps = 8;
}

static void move_objects(void) {
  unsigned char i;
  ggs_object *o = ggs_objects;
  for (i = room->object_count; i; i--, o++) {
    if (!o->steps) continue;
    o->steps--;
    switch (o->way) {
      case 0: o->y++; break;
      case 1: o->y--; break;
      case 2: o->x--; break;
      default: o->x++; break;
    }
  }
}

/* Walking into an object pushes it, if it can be pushed. */
static unsigned char blocked(unsigned char x, unsigned char y) {
  unsigned char i;
  const ggs_object *o = ggs_objects;
  if (wall(x, y)) return 1;
  for (i = 0; i != room->object_count; i++, o++)
    if (!o->hidden && (ggs_object_kinds[o->kind].flags & GGS_SOLID)
        && x + BODY_LEFT < o->x + 16u && x + BODY_RIGHT >= o->x && y + BODY_TOP < o->y + 16u && y + BODY_BOTTOM >= o->y) {
      push(i, ggs_state.facing);
      return 1;
    }
  return 0;
}

static void move_player(unsigned int keys) {
  moving = 0;
  if (keys & PORT_A_KEY_LEFT) {
    ggs_state.facing = 2; moving = 1;
    if (ggs_state.x && !blocked(ggs_state.x - 1, ggs_state.y)) ggs_state.x--;
  } else if (keys & PORT_A_KEY_RIGHT) {
    ggs_state.facing = 3; moving = 1;
    if (ggs_state.x + PLAYER_SIZE < room_w && !blocked(ggs_state.x + 1, ggs_state.y)) ggs_state.x++;
  }
  if (keys & PORT_A_KEY_UP) {
    ggs_state.facing = 1; moving = 1;
    if (ggs_state.y && !blocked(ggs_state.x, ggs_state.y - 1)) ggs_state.y--;
  } else if (keys & PORT_A_KEY_DOWN) {
    ggs_state.facing = 0; moving = 1;
    if (ggs_state.y + PLAYER_SIZE < room_h && !blocked(ggs_state.x, ggs_state.y + 1)) ggs_state.y++;
  }
}

/* ---- For events and scripts */

/* The middle of the feet decides where the player is, but it can never reach the first
   column or row, so being pressed against the left or top edge counts as being there. */
static unsigned char foot_x(void) { return ggs_state.x ? (ggs_state.x + PLAYER_SIZE / 2) >> 3 : 0; }
static unsigned char foot_y(void) { return ggs_state.y ? (ggs_state.y + 12) >> 3 : 0; }

static unsigned char inside(unsigned char at_x, unsigned char at_y, unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  return at_x >= x && at_x < x + w && at_y >= y && at_y < y + h;
}

unsigned char ggs_player_in(unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  return inside(foot_x(), foot_y(), x, y, w, h);
}

/* An object is on an area when its middle is. */
unsigned char ggs_object_in(unsigned char object, unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  const ggs_object *o = &ggs_objects[object];
  if (o->hidden) return 0;
  return inside((o->x + 8u) >> 3, (o->y + 8u) >> 3, x, y, w, h)
      || inside((o->x + 7u) >> 3, (o->y + 7u) >> 3, x, y, w, h);
}

unsigned char ggs_player_faces(unsigned char object) {
  const ggs_object *o = &ggs_objects[object];
  int x = (int)ggs_state.x + PLAYER_SIZE / 2, y = (int)ggs_state.y + 12;
  if (o->hidden) return 0;
  switch (ggs_state.facing) {
    case 0: y += 12; break;
    case 1: y -= 12; break;
    case 2: x -= 12; break;
    default: x += 12; break;
  }
  return x >= o->x && x < o->x + 16 && y >= o->y && y < o->y + 16;
}

unsigned char ggs_random(void) {
  random_state ^= random_state << 7;
  random_state ^= random_state >> 9;
  random_state ^= random_state << 8;
  return (unsigned char)random_state;
}

void ggs_go_to(unsigned char to, unsigned char x, unsigned char y) {
  next_room = to;
  next_x = x;
  next_y = y;
  ggs_leaving = 1;
}

/* The arrival place is still in next_x and next_y from when the player came in. */
void ggs_restart_room(void) { ggs_leaving = 1; }

void ggs_set_tile(unsigned char x, unsigned char y, unsigned int tile, unsigned char is_solid) {
  if (x >= room->width || y >= room->height) return;
  SMS_setTileatXY(x, y, tile);
  ggs_walls[(unsigned int)y * room->width + x] = is_solid;
}

unsigned char ggs_is_solid(unsigned char x, unsigned char y) {
  return x >= room->width || y >= room->height || ggs_walls[(unsigned int)y * room->width + x];
}

void ggs_move_object(unsigned char object, unsigned char x, unsigned char y) {
  ggs_objects[object].x = x << 3;
  ggs_objects[object].y = y << 3;
  ggs_objects[object].steps = 0;
}

void ggs_show_object(unsigned char object, unsigned char shown) { ggs_objects[object].hidden = !shown; }

/* Objects finish sliding, but the player stands still. */
static void idle_frame(void) {
  moving = 0;
  move_objects();
  place_camera();
  draw_player();
  frame();
}

void ggs_wait(unsigned int frames) {
  for (; frames; frames--) idle_frame();
  ggs_pressed = 0;
}

#if ggs_letter_count
/* The words box: 20 by 4 tiles at the bottom of the picture, with two lines of 18 letters.
   It is drawn into the screen map in front of all sprites, then the map is put back. */
#define BOX_W 20
#define BOX_H 4
#define LINE_LENGTH 18
static unsigned int under_box[BOX_W * BOX_H];
static unsigned char box_x, box_y;

static unsigned int letter_tile(char c) {
  unsigned char i;
  for (i = 0; i != ggs_letter_count; i++) if (ggs_letters[i] == (unsigned char)c) return (LETTER_TILE + i) | TILE_PRIORITY;
  return LETTER_TILE | TILE_PRIORITY;         /* the first letter is always the space */
}

static void put_letter(unsigned char column, unsigned char line, char c) {
  unsigned char y = box_y + 1 + line;
  if (y >= 28) y -= 28;
  SMS_setTileatXY((box_x + 1 + column) & 31, y, letter_tile(c));
}

static void box(unsigned char open) {
  unsigned char row, column, x, y = box_y;
  unsigned int *cell = under_box;
  const unsigned int space = LETTER_TILE | TILE_PRIORITY;
  for (row = 0; row != BOX_H; row++) {
    for (column = 0; column != BOX_W; column++, cell++) {
      x = (box_x + column) & 31;
      if (open) {
        SMS_saveTileMapArea(x, y, cell, 1, 1);
        SMS_setTileatXY(x, y, space);
      } else SMS_setTileatXY(x, y, *cell);
    }
    if (++y == 28) y = 0;
  }
}

static void wait_for_button(void) {
  do idle_frame(); while (!(ggs_pressed & GGS_BUTTON_1));
}

void ggs_say(const char *words) {
  unsigned char column = 0, line = 0, length;
  const char *c;
  idle_frame();                               /* settle the camera before measuring where the box goes */
  box_x = ((camera_x + 256 - origin_x + (VIEW_W - BOX_W * 8) / 2 + 7) >> 3) & 31;
  box_y = (unsigned char)(((camera_y + 224 - origin_y + VIEW_H - BOX_H * 8) >> 3) % 28);
  box(1);
  while (*words) {
    for (length = 0, c = words; *c && *c != ' ' && *c != '\n'; c++) length++;
    if (*words == '\n' || (column && length <= LINE_LENGTH && column + length > LINE_LENGTH) || column == LINE_LENGTH) {
      column = 0;
      line++;
      if (*words == '\n' || *words == ' ') words++;
      if (line == 2) {
        wait_for_button();
        for (line = 0; line != 2; line++) for (column = 0; column != LINE_LENGTH; column++) put_letter(column, line, ' ');
        line = 0;
        column = 0;
      }
      continue;
    }
    if (*words == ' ') {
      if (column) column++;
      words++;
      continue;
    }
    for (; length && column != LINE_LENGTH; length--) {
      put_letter(column++, line, *words++);
      idle_frame();
    }
  }
  wait_for_button();
  box(0);
  ggs_pressed = 0;                            /* the press that closed the box means nothing else */
}
#endif

static void check_exits(void) {
  unsigned char i;
  const ggs_exit *e = room->exits;
  for (i = room->exit_count; i; i--, e++) {
    if (ggs_player_in(e->x, e->y, e->w, e->h)) {
      ggs_go_to(e->room, e->to_x, e->to_y);
      return;
    }
  }
}

/* Start is an ordinary button on Game Gear. On Master System, Pause is a button on
   the console that interrupts the CPU, and SMSlib records that it happened. */
static unsigned char pause_pressed(void) {
#ifdef TARGET_GG
  return (ggs_pressed & GG_KEY_START) != 0;
#else
  if (!SMS_queryPauseRequested()) return 0;
  SMS_resetPauseRequest();
  return 1;
#endif
}

void main(void) {
  SMS_useFirstHalfTilesforSprites(0);
  SMS_setSpriteMode(SPRITEMODE_TALL);
  SMS_setBackdropColor(0);
  SMS_displayOff();
  SMS_mapROMBank(ggs_sprite_bank);
  SMS_loadTiles(ggs_sprite_tiles, SPRITE_TILE_BASE, ggs_sprite_tile_bytes);
  memcpy(ggs_vars, ggs_var_starts, ggs_var_count);
#if ggs_has_sound
  SMS_setFrameInterruptHandler(sound_frame);
#endif
  ggs_go_to(ggs_start_room, ggs_start_x, ggs_start_y);

  for (;;) {
    if (ggs_leaving) {
      ggs_leaving = 0;
      enter_room(next_room, next_x, next_y);
      if (ggs_leaving) continue;              /* its events sent the player straight on */
      place_camera();
      draw_player();
    }
    frame();

    if (pause_pressed()) {
      ggs_state.paused ^= 1;
      if (ggs_state.paused) {
        DIM_BG_PALETTE(ggs_tilesets[room->tileset].palette);
        DIM_SPRITE_PALETTE(ggs_player_palette);
#if ggs_has_sound
        sound_off = 1;
        PSGSilenceChannels();
#endif
      } else {
        load_palettes();
#if ggs_has_sound
        PSGRestoreVolumes();
        sound_off = 0;
#endif
      }
    }
    if (ggs_state.paused) continue;

    move_objects();
    move_player(SMS_getKeysStatus());
    check_exits();
    if (!ggs_leaving) ggs_events_frame();
    if (ggs_leaving) continue;
    place_camera();
    draw_player();
  }
}
