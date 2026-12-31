/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: rooms, player movement, exits and pause.
   Runs unchanged on Game Gear and Master System; only the visible window differs. */
/* What a game does not use is left out by comparing constants, which is no mistake. */
#pragma disable_warning 110
#pragma disable_warning 126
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
#define SHADE_BG_PALETTE GG_loadBGPaletteafterColorSubtraction
#define SHADE_SPRITE_PALETTE GG_loadSpritePaletteafterColorSubtraction
#else
#define VIEW_X 0
#define VIEW_Y 0
#define VIEW_W 256
#define VIEW_H 192
#define LOAD_BG_PALETTE SMS_loadBGPalette
#define LOAD_SPRITE_PALETTE SMS_loadSpritePalette
#define DIM_BG_PALETTE SMS_loadBGPaletteHalfBrightness
#define DIM_SPRITE_PALETTE SMS_loadSpritePaletteHalfBrightness
#define SHADE_BG_PALETTE SMS_loadBGPaletteafterColorSubtraction
#define SHADE_SPRITE_PALETTE SMS_loadSpritePaletteafterColorSubtraction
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
static unsigned char entry_x, entry_y;       /* where the player came into this room */
static unsigned char player_shown = 1;

/* The game as it was when the player came into this room, for trying again. */
static unsigned char vars_before[ggs_var_count];
#if ggs_gone_count
static unsigned char gone[ggs_gone_count];   /* a bit for each object of the game */
static unsigned char gone_before[ggs_gone_count];
#endif
#if ggs_screen_count
static unsigned char next_screen = GGS_NO_SCREEN;
#endif

#if ggs_has_fights
/* For each object: the hits it took, the frames until it can be hit again, and 1 more than the way it is still to be knocked. */
typedef struct { unsigned char hits[GGS_MAX_OBJECTS], daze[GGS_MAX_OBJECTS], knock[GGS_MAX_OBJECTS]; } fight_t;
static fight_t fight;
static unsigned char fighting;               /* whether any of them was hit a moment ago */
unsigned char ggs_beaten = 255, ggs_beaten_kind = 255;
#define DAZE_FRAMES 32
#define FALL_FRAMES 16
#endif

#if ggs_has_shots
/* Something flying. The first belongs to the player, and the others to whatever shoots. */
typedef struct {
  unsigned char x, y, way;
  unsigned char left;           /* frames to go, or 0 when there is none */
  unsigned char tile, from;     /* its picture, and the object that shot it */
} ggs_shot;
#define SHOTS 3
static ggs_shot shots[SHOTS];
#if ggs_has_shooters
static unsigned char reload[GGS_MAX_OBJECTS];   /* turns, of eight frames, until it can shoot again */
#endif
#endif

#if ggs_has_attack
static unsigned char swing;                  /* frames left of an attack */
#if !ggs_attack_throws
static unsigned char weapon_x, weapon_y, weapon_shown;
#endif
#define SWING_FRAMES 12
#endif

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
#if ggs_gone_count
  unsigned char gone[ggs_gone_count];
#endif
} save_slot;
#define SLOT(n) ((save_slot *)(SMS_SRAM + ((n) ? (sizeof(save_slot) > 512 ? 1024 : 512) : 0)))
#define NO_SLOT 2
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
#if ggs_gone_count
  memcpy(s->gone, gone, ggs_gone_count);
#endif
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
#if ggs_gone_count
    memcpy(gone, SLOT(n)->gone, ggs_gone_count);
#endif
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
static unsigned char shade, shade_wait;

static void show_shade(void) {
  if (!shade) { load_palettes(); return; }
  SHADE_BG_PALETTE(ggs_tilesets[room->tileset].palette, SHADE(shade));
  SHADE_SPRITE_PALETTE(ggs_player_palette, SHADE(shade));
}

static void fade_out(void) {
  unsigned char i;
  if (dark) return;
  while (shade != DARKEST) {
    for (i = 0; i != SHADE_FRAMES; i++) SMS_waitForVBlank();
    shade++;
    show_shade();
  }
}
#endif

#if ggs_looks
static unsigned char looking, look_x, look_y;   /* an event looks at a place other than the player's */
#define LOOK_X (looking ? look_x : ggs_state.x)
#define LOOK_Y (looking ? look_y : ggs_state.y)
#else
#define LOOK_X ggs_state.x
#define LOOK_Y ggs_state.y
#endif

static void place_camera(void) {
  unsigned int centre;
  camera_x = 0;
  camera_y = 0;
  if (room_w > VIEW_W) {
    centre = (unsigned int)LOOK_X + PLAYER_SIZE / 2;
    if (centre > VIEW_W / 2) {
      centre -= VIEW_W / 2;
      if (centre > room_w - VIEW_W) centre = room_w - VIEW_W;
      camera_x = (unsigned char)centre;
    }
  }
  if (room_h > VIEW_H) {
    centre = (unsigned int)LOOK_Y + PLAYER_SIZE / 2;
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
static unsigned char draw_x, draw_y;         /* 15 pixels outside the top left of the view, among the sprites */

/* The compiler does badly with many values at once, so this and the other work that is done for
   every object in every frame is in small steps on single bytes. */
static unsigned char past_x, past_y;           /* added to a place, to get where it is in the picture */
/* What each kind looks like now: its picture, or where its pictures begin if it faces somewhere.
   Pictures change every 16 frames. The kinds do so one after another, so that no frame has to look
   all of them up. */
static unsigned char look_tile[ggs_kind_count], look_faces[ggs_kind_count];
static void find_look(unsigned char kind) {
  const ggs_object_kind *k = &ggs_object_kinds[kind];
  unsigned char ticks = ggs_state.ticks >> 4, count = k->frame_count, first = k->first_frame;
  look_faces[kind] = k->flags & GGS_FACES;
  if (k->flags & GGS_FACES) {
    look_tile[kind] = first;
    return;
  }
  if (count == 2) ticks &= 1;
  else if (count == 1) ticks = 0;
  else ticks %= count;
  ticks += first;
  look_tile[kind] = ggs_object_frames[ticks] << 2;
}
static void find_looks(void) {
  unsigned char kind;
  for (kind = 0; kind != ggs_kind_count; kind++) find_look(kind);
}
static void find_next_look(void) {
  unsigned char kind;
  for (kind = ggs_state.ticks & 15; kind < ggs_kind_count; kind += 16) find_look(kind);
}

/* Where the object being drawn is, counted from 15 pixels outside the top left of the view. */
static unsigned char at_x, at_y, at_tile;

static void draw_there(void) {
  unsigned char x = at_x, y = at_y + draw_y;
#ifdef TARGET_GG
  /* The console's picture is wider than what Game Gear shows, so a half that is outside is left out. */
  if (x < 8) { x += draw_x + 8; SMS_addSprite(x, y, (unsigned char)(at_tile + 2)); return; }
  if (x >= VIEW_W + 7) { x += draw_x; SMS_addSprite(x, y, at_tile); return; }
#endif
  x += draw_x;
  SMS_addTwoAdjoiningSprites(x, y, at_tile);
}

/* The object is read from its first byte to its last, in the order of ggs_object: that way the
   compiler has only one place to keep in mind. */
static unsigned char this_kind, this_way, this_doing;
static void draw_object(const ggs_object *o) {
  const unsigned char *p = &o->x;
  at_x = *p++ + past_x;
  at_y = *p++ + past_y;
  if (at_y >= VIEW_H + 15) return;
#ifdef TARGET_GG
  if (at_x >= VIEW_W + 15) return;
#endif
  this_kind = *p++;
  this_way = *p++;
  p++;
  if (*p++) return;                           /* hidden */
  p++;
  this_doing = *p;
#if ggs_has_fights
  if (this_doing & GGS_UNSEEN) return;
#endif
  at_tile = look_tile[this_kind];
  if (look_faces[this_kind]) {
    this_way <<= 1;
#if ggs_has_fights
    if (this_doing & GGS_DAZED) this_way = (this_doing >> 6) << 1;
    else
#endif
    if ((this_doing & GGS_WALKING) && (ggs_state.ticks & 8)) this_way++;
    this_way += at_tile;
    at_tile = ggs_object_frames[this_way] << 2;
  }
  draw_there();
}

#if ggs_has_shots || ggs_has_attack || ggs_looks
static void draw_picture(unsigned char x, unsigned char y, unsigned char tile) {
  at_y = y + 15 - camera_y;
  if (at_y >= VIEW_H + 15) return;
  at_x = x + 15 - camera_x;
#ifdef TARGET_GG
  if (at_x >= VIEW_W + 15) return;
#endif
  at_tile = tile;
  draw_there();
}
#endif

#if ggs_has_shots || ggs_has_attack
/* What is swung, thrown or shot. */
static void draw_weapons(void) {
#if ggs_has_shots
  const ggs_shot *s = shots;
  unsigned char i;
#endif
  if (ggs_state.screen) return;
#if ggs_has_attack && !ggs_attack_throws
  if (weapon_shown) draw_picture(weapon_x, weapon_y, ggs_weapon_frames[ggs_state.facing] << 2);
#endif
#if ggs_has_shots
  for (i = SHOTS; i; i--, s++) if (s->left) draw_picture(s->x, s->y, s->tile);
#endif
}
#endif

/* Whatever stands lower on the screen is nearer: those below the player, or the rest. */
/* In a large room most objects are out of the picture. They are left out here, with as little work as
   possible, because this is done for every object in every frame. */
#ifdef TARGET_GG
#define IN_PICTURE(o) ((unsigned char)((o)->y + past_y) < VIEW_H + 15 && (unsigned char)((o)->x + past_x) < VIEW_W + 15 && !(o)->hidden)
#else
#define IN_PICTURE(o) ((unsigned char)((o)->y + past_y) < VIEW_H + 15 && !(o)->hidden)
#endif
static const ggs_object *behind[GGS_MAX_OBJECTS];
/* Draws what is in front of the player, and gives the end of the list of the others. */
static const ggs_object **draw_front(void) {
  const ggs_object *o = ggs_objects;
  const ggs_object **later = behind;
  unsigned char i;
  for (i = room->object_count; i; i--, o++) {
    if (!IN_PICTURE(o)) continue;
    if (o->y > ggs_state.y) draw_object(o);
    else *later++ = o;
  }
  return later;
}
#if ggs_hud_count
/* Up to two counts in each top corner, one above the other. Each corner has its own six tiles: a
   picture, tens and units, and the same for the count below, in the pairs that tall sprites use. */
#define HUD_TILE (SPRITE_TILE_BASE + ggs_sprite_tile_bytes / 32)
#define HUD_BLANK 10
#define HUD_SLOTS ((ggs_hud_count + 1) & ~1)
static unsigned char hud_shown[HUD_SLOTS];

static void hud_load(unsigned char item, unsigned char column, unsigned char picture) {
  SMS_loadTiles(ggs_hud_tiles + ((unsigned int)picture << 5), HUD_TILE + (item >> 1) * 6 + (column << 1) + (item & 1), 32);
}

static void start_hud(void) {
  unsigned char i;
  for (i = 0; i != HUD_SLOTS; i++) { hud_load(i, 0, HUD_BLANK); hud_load(i, 2, HUD_BLANK); }
  for (i = 0; i != ggs_hud_total; i++) {
    hud_shown[i] = 255;
    hud_load(i, 0, ggs_hud[i].picture);
  }
  if (ggs_hud_count & 1) hud_load(ggs_hud_count, 1, HUD_BLANK);
}

/* The counts seldom change, so most frames only look whether one has. */
static unsigned char hud_wide[2];
static void draw_hud(void) {
  const ggs_hud_item *item = ggs_hud;
  unsigned char *shown = hud_shown;
  unsigned char i, n;
  for (i = 0; i != ggs_hud_total; i++, item++, shown++) {
    n = ggs_vars[item->counter];
    if (n > 99) n = 99;
    if (n == *shown) continue;
    *shown = n;
    hud_load(i, 1, n > 9 ? n / 10 : n);
    hud_load(i, 2, n > 9 ? n % 10 : HUD_BLANK);
    n = i & 2;
    hud_wide[i >> 1] = hud_shown[n] > 9 || hud_shown[n + 1] > 9;
  }
  n = (unsigned char)(ggs_sprite_tile_bytes / 32);
  SMS_addSprite(VIEW_X + 4, VIEW_Y + 4, n);
  n += 2;
  SMS_addSprite(VIEW_X + 12, VIEW_Y + 4, n);
  n += 2;
  if (hud_wide[0]) SMS_addSprite(VIEW_X + 20, VIEW_Y + 4, n);
#if ggs_hud_count > 2
  i = (unsigned char)(VIEW_X + VIEW_W - 20);
  if (hud_wide[1]) i = (unsigned char)(VIEW_X + VIEW_W - 28);
  n += 2;
  SMS_addSprite(i, VIEW_Y + 4, n);
  i += 8;
  n += 2;
  SMS_addSprite(i, VIEW_Y + 4, n);
  i += 8;
  n += 2;
  if (hud_wide[1]) SMS_addSprite(i, VIEW_Y + 4, n);
#endif
}
#endif

#define PLAYER_VISIBLE (player_shown && !(ggs_state.hurt & 4))

static void draw_from(unsigned char i, unsigned char count) {
  const ggs_object *o = &ggs_objects[i];
  for (; count; count--, o++) draw_object(o);
}

#if ggs_looks
/* Whoever is looked away from can be out of the picture. */
#define DRAW_PLAYER() do { if (looking) draw_picture(ggs_state.x, ggs_state.y, tile); else SMS_addTwoAdjoiningSprites(x, y, tile); } while (0)
#else
#define DRAW_PLAYER() SMS_addTwoAdjoiningSprites(x, y, tile)
#endif
static void draw_player(void) {
  unsigned char x = (unsigned char)(VIEW_X + origin_x + ggs_state.x - camera_x);
  unsigned char y = (unsigned char)(VIEW_Y + origin_y + ggs_state.y - camera_y);
  unsigned char frame = ggs_player_frames[ggs_state.facing * 2 + (moving ? ((ggs_state.ticks >> 3) & 1) : 0)];
  unsigned char tile = frame << 2;
  const ggs_object **o, **end;
  past_x = 15 - camera_x;
  past_y = 15 - camera_y;
  find_next_look();
  draw_x = (unsigned char)(VIEW_X + origin_x - 15);
  draw_y = (unsigned char)(VIEW_Y + origin_y - 15);
  SMS_initSprites();
#if ggs_hud_count
  if (!ggs_state.screen) draw_hud();
#endif
#if ggs_has_shots || ggs_has_attack
  draw_weapons();
#endif
  /* The console draws only eight sprites on a line, and leaves out the last ones. Where that
     could happen the player goes first, and the others take turns, so that nothing is unseen. */
  if (room->crowded && room->object_count) {
    unsigned char first = ggs_state.ticks % room->object_count;
    if (PLAYER_VISIBLE) DRAW_PLAYER();
    draw_from(first, room->object_count - first);
    draw_from(0, first);
    return;
  }
  end = draw_front();
  if (PLAYER_VISIBLE) DRAW_PLAYER();
  for (o = behind; o != end; o++) draw_object(*o);
}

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
  set = &ggs_tilesets[room->tileset];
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
static void frame(void) {
  SMS_waitForVBlank();
  SMS_copySpritestoSAT();
  apply_scroll();
#if ggs_moving_tiles
  move_tiles();
#endif
  if (dark) {
    SMS_displayOn();
    dark = 0;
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
  ggs_pressed = SMS_getKeysPressed();
  if (ggs_pressed) random_state ^= ggs_state.ticks | 0x100;   /* nobody presses on the same frame twice */
  if (!random_state) random_state = 0xACE1;
}

#if ggs_gone_count
static const unsigned char bits[8] = { 1, 2, 4, 8, 16, 32, 64, 128 };
static unsigned char is_gone(unsigned char i) {
  unsigned int n = room->first_object + i;
  return gone[n >> 3] & bits[n & 7];
}
static void set_gone(unsigned char i) {
  unsigned int n = room->first_object + i;
  gone[n >> 3] |= bits[n & 7];
}
#endif

#if ggs_finds_ways
/* The way to the player from every place that a thing can stand on, for whatever follows. It spreads
   out from the player's place, a few tiles in each frame, and starts again when it is done. */
#define WAYS_BLOCKED 0x80                    /* no thing fits here */
#define WAYS_WHEN 0x7C                       /* the round in which this place was reached */
static unsigned char ways[32 * 29 + 1];      /* one row and one place more, before the first */
#define WAYS_FIRST 33
static unsigned char *ways_queue[128];
static unsigned char ways_head, ways_tail, ways_now, ways_before, ways_wait;
static unsigned char ways_old;               /* a wall has come or gone since they were found */
static unsigned char ways_wanted;            /* something here follows the player. If not, all of this is skipped */

static void open_ways(void) {
  unsigned char x, y, w = room->width;
  const unsigned char *a = ggs_walls, *b = ggs_walls + w;
  unsigned char *to;
  const ggs_exit *e = room->exits;
  memset(ways, WAYS_BLOCKED, sizeof(ways));
  to = ways + 1 + w;
  for (y = room->height - 1; y; y--) {
    for (x = w - 1; x; x--, a++, b++, to++) if (!a[0] && !a[1] && !b[0] && !b[1]) *to = 0;
    a++; b++; to++;
  }
  for (x = room->exit_count; x; x--, e++) {   /* things keep out of doorways */
    unsigned char left = e->x ? e->x - 1 : 0, wide = e->x + e->w - left;
    for (y = e->y ? e->y - 1 : 0; y != e->y + e->h; y++) memset(ways + 1 + (unsigned int)w * (y + 1) + left, WAYS_BLOCKED, wide);
  }
  ways_head = ways_tail = ways_now = ways_before = ways_wait = ways_old = 0;
}
#endif

/* Puts a room and its objects on the screen map, with the player at a place in tiles. */
static unsigned char feet_x, feet_y;           /* where ways out were last looked for */
static void open_room(unsigned char index, unsigned char tile_x, unsigned char tile_y, unsigned char music) {
  const ggs_tileset *set;
  const unsigned int *row;
  unsigned char y;

#if ggs_fades
  fade_out();
#endif
  room = &ggs_rooms[index];
  set = &ggs_tilesets[room->tileset];
  room_w = (unsigned int)room->width << 3;
  room_h = (unsigned int)room->height << 3;
  origin_x = room_w < VIEW_W ? ((VIEW_W - room_w) >> 1) & 0xF8 : 0;
  origin_y = room_h < VIEW_H ? ((VIEW_H - room_h) >> 1) & 0xF8 : 0;
  ggs_state.room = index;
  ggs_state.x = tile_x << 3;
  ggs_state.y = tile_y << 3;
  ggs_state.hurt = 0;
  moving = 0;
  feet_x = 255;
  find_looks();
#if ggs_looks
  looking = 0;
#endif
#if ggs_moving_tiles
  start_moving();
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
  for (y = 0; y != room->object_count; y++) {
#if ggs_finds_ways
    unsigned char moves = ggs_object_kinds[room->objects[y].kind].moves;
    if (moves == GGS_MOVES_CHASE || moves == GGS_MOVES_GUARD) ways_wanted = 1;
#endif
    ggs_objects[y].kind = room->objects[y].kind;
    ggs_objects[y].x = room->objects[y].x << 3;
    ggs_objects[y].y = room->objects[y].y << 3;
#if ggs_gone_count
    if (is_gone(y)) ggs_objects[y].hidden = 1;
#endif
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
#if ggs_finds_ways
  if (ways_wanted) open_ways();
#endif
  row = room->map;
  for (y = 0; y != room->height; y++) {
    SMS_loadTileMap(0, y, row, room->width << 1);
    row += room->width;
  }
#if ggs_fades
  shade = DARKEST;
  shade_wait = SHADE_FRAMES;
  show_shade();
#else
  load_palettes();
#endif
}

static void enter_room(void) {
  entry_x = next_x;
  entry_y = next_y;
  memcpy(vars_before, ggs_vars, ggs_var_count);
#if ggs_gone_count
  memcpy(gone_before, gone, ggs_gone_count);
#endif
  open_room(next_room, next_x, next_y, ggs_rooms[next_room].music);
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

/* Places are at most 240, so how far apart two are fits in a byte, and one comparison tells
   whether that is from -LOW to HIGH - 1. The engine asks this many times in every frame. */
#define NEAR(a, b, low, high) ((unsigned char)((a) - (b) + (low)) < (low) + (high))

/* Room for a whole object at this place: no solid tile, exit, or other solid object. */
static unsigned char object_fits(unsigned char self, unsigned char x, unsigned char y) {
  unsigned char i, tx = x >> 3, ty = y >> 3, right, below;
  const unsigned char *w;
  const ggs_exit *e = room->exits;
  const ggs_object *o = ggs_objects;
  if (x + 16u > room_w || y + 16u > room_h) return 0;
  w = &ggs_walls[(unsigned int)ty * room->width + tx];     /* always on whole tiles */
  if (w[0] || w[1]) return 0;
  w += room->width;
  if (w[0] || w[1]) return 0;
  /* From here on in single bytes and few steps: a room can hold sixteen objects, and all of this
     has to fit into the frame in which something decides where to go. */
  right = tx + 2;
  below = ty + 2;
  for (i = room->exit_count; i; i--, e++) {   /* an object in a doorway could trap the player */
    if (e->x >= right || e->y >= below) continue;
    if (tx < (unsigned char)(e->x + e->w) && ty < (unsigned char)(e->y + e->h)) return 0;
  }
  right = x + 23;
  below = y + 23;
  for (i = 0; i != room->object_count; i++, o++) {
    unsigned char ox, oy;
    if ((unsigned char)(right - o->x) >= 47) continue;
    if ((unsigned char)(below - o->y) >= 47) continue;
    ox = o->x;
    oy = o->y;
    if (i == self || o->hidden || !(ggs_object_kinds[o->kind].flags & GGS_SOLID)) continue;
    if (NEAR(x, ox, 15, 16) && NEAR(y, oy, 15, 16)) return 0;
    if (!o->steps) continue;
    switch (o->way) {                         /* where it will be is taken too */
      case 0: oy += o->steps; break;
      case 1: oy -= o->steps; break;
      case 2: ox -= o->steps; break;
      default: ox += o->steps; break;
    }
    if (NEAR(x, ox, 15, 16) && NEAR(y, oy, 15, 16)) return 0;
  }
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

/* Solid things never step onto the player, who could not get out again. */
#define ON_PLAYER(x, y) (player_shown && NEAR(ggs_state.x, x, 12, 13) && NEAR(ggs_state.y, y, 15, 8))

#if ggs_has_movers
static const ggs_object_kind *mover_kind;     /* of the object that is being moved */
#endif

static void slide(ggs_object *o) {
  unsigned char x = o->x, y = o->y;
  switch (o->way) {
    case 0: y++; break;
    case 1: y--; break;
    case 2: x--; break;
    default: x++; break;
  }
#if ggs_has_movers
  if ((mover_kind->flags & GGS_SOLID) && ON_PLAYER(x, y) && mover_kind->moves) {
    o->doing &= ~GGS_WALKING;
    return;
  }
#endif
  o->x = x;
  o->y = y;
  o->steps--;
}

#if ggs_finds_ways
static unsigned int ways_width;
static unsigned int place_in_ways(unsigned char x, unsigned char y) { return 1 + ways_width * (y + 1) + x; }

/* The next place to spread to, and how to mark it: small steps on single bytes, as this is done often. */
static unsigned char ways_mark;
static void ways_reach(unsigned char *to) {
  unsigned char c = *to;
  if (c & WAYS_BLOCKED) return;
  if ((c & WAYS_WHEN) == ways_now) return;
  *to = ways_mark;
  ways_queue[ways_tail] = to;
  ways_tail = (ways_tail + 1) & 127;
}

static void find_ways(void) {
  unsigned char n;
  unsigned int at;
  if (!ways_wanted) return;
  if (ways_old) { open_ways(); return; }
  if (ways_head == ways_tail) {
    const ggs_object *o = ggs_objects;
    if (ways_wait) { ways_wait--; return; }
    ways_wait = 8;
    ways_width = room->width;
    ways_before = ways_now;
    ways_now = ways_now == WAYS_WHEN ? 4 : ways_now + 4;
    /* What stands in the way for now counts as reached already, so that nothing goes through it. */
    for (n = room->object_count; n; n--, o++) {
      unsigned char i;
      if (o->hidden || !(ggs_object_kinds[o->kind].flags & GGS_SOLID)) continue;
      i = ggs_object_kinds[o->kind].moves;
      if (i != GGS_MOVES_NONE && i != GGS_MOVES_STAND) continue;
      at = place_in_ways(o->x >> 3, o->y >> 3) - ways_width - 1;
      for (i = 0; i != 3; i++, at += ways_width) {
        if (!(ways[at] & WAYS_BLOCKED)) ways[at] = ways_now;
        if (!(ways[at + 1] & WAYS_BLOCKED)) ways[at + 1] = ways_now;
        if (!(ways[at + 2] & WAYS_BLOCKED)) ways[at + 2] = ways_now;
      }
    }
    ways_queue[ways_tail] = ways + place_in_ways((ggs_state.x + 4) >> 3, (ggs_state.y + 4) >> 3);
    ways_tail = (ways_tail + 1) & 127;
    return;
  }
  for (n = room->object_count > 4 ? 2 : 5; n && ways_head != ways_tail; n--) {
    unsigned char *p = ways_queue[ways_head];
    ways_head = (ways_head + 1) & 127;
    ways_mark = ways_now;     ways_reach(p - ways_width);
    ways_mark++;              ways_reach(p + ways_width);
    ways_mark++;              ways_reach(p + 1);
    ways_mark++;              ways_reach(p - 1);
  }
}
#endif

#if ggs_has_movers
/* Start walking one tile, if there is room. */
static unsigned char walk(unsigned char i, unsigned char way) {
  ggs_object *o = &ggs_objects[i];
  unsigned char x = o->x, y = o->y;
  switch (way) {
    case 0: y += 8; break;
    case 1: if (y < 8) return 0; y -= 8; break;
    case 2: if (x < 8) return 0; x -= 8; break;
    default: x += 8; break;
  }
  if (!object_fits(i, x, y)) return 0;
  o->way = way;
  o->steps = 8;
  o->doing |= GGS_WALKING;
  return 1;
}

/* One tile nearer to a place, given in tiles. If the first way is blocked, try the other. */
static unsigned char walk_to(unsigned char i, unsigned char tx, unsigned char ty, unsigned char across_first) {
  const ggs_object *o = &ggs_objects[i];
  unsigned char x = o->x >> 3, y = o->y >> 3;
  unsigned char dx = tx > x ? tx - x : x - tx, dy = ty > y ? ty - y : y - ty;
  unsigned char across = tx > x ? 3 : 2, down = ty > y ? 0 : 1;
  if (dx && (across_first || dx >= dy)) {
    return walk(i, across) || (dy && walk(i, down));
  }
  return !dy || walk(i, down) || (dx && walk(i, across));
}

#if ggs_has_shooters
/* Shoots if the player stands straight ahead in one of the four ways, near enough and with no wall between. */
static unsigned char shoot(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  ggs_shot *s = &shots[1];
  unsigned char way, far, x = o->x, y = o->y;
  const unsigned char *w;
  signed char step;
  if (!player_shown) return 0;
  if (s->left && (++s)->left) return 0;
  if (NEAR(ggs_state.y, y, 8, 9)) {
    way = ggs_state.x > x ? 3 : 2;
    far = way == 3 ? ggs_state.x - x : x - ggs_state.x;
  } else if (NEAR(ggs_state.x, x, 8, 9)) {
    way = ggs_state.y > y ? 0 : 1;
    far = way ? y - ggs_state.y : ggs_state.y - y;
  } else return 0;
  far >>= 3;
  if (far > k->sight) return 0;
  step = way == 3 ? 1 : way == 2 ? -1 : way ? -(signed char)room->width : (signed char)room->width;
  w = &ggs_walls[(unsigned int)((unsigned char)(y + 8) >> 3) * room->width + ((unsigned char)(x + 8) >> 3)];
  for (; far; far--) { w += step; if (*w) return 0; }
  o->way = way;
  s->x = x; s->y = y; s->way = way;
  s->left = 90;
  s->tile = k->shot << 2;
  s->from = i;
  reload[i] = 10 + (ggs_random() & 7);
#if ggs_has_sound
  if (k->shot_sound != GGS_NO_SOUND) ggs_play_sound(k->shot_sound);
#endif
  return 1;
}
#endif

/* Along its path, to the next stop. */
static void walk_path(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  const ggs_placed *p = &room->objects[i];
  unsigned char tx = p->x, ty = p->y;
  if (!p->stops) return;
  if (o->stop < p->stops) {
    tx = p->path[(unsigned char)(o->stop << 1)];
    ty = p->path[(unsigned char)(o->stop << 1) + 1];
  }
  if (tx == o->x >> 3 && ty == o->y >> 3) {
    if (o->stop++ == p->stops) o->stop = 0;
    if (o->stop < p->stops) {
      tx = p->path[(unsigned char)(o->stop << 1)];
      ty = p->path[(unsigned char)(o->stop << 1) + 1];
    } else { tx = p->x; ty = p->y; }
  }
#if ggs_finds_ways || ggs_has_fights
  /* What was led or knocked away from its path may have to look for a way back. */
  if (!walk_to(i, tx, ty, 1) && (ggs_object_kinds[o->kind].strength || ggs_object_kinds[o->kind].moves == GGS_MOVES_GUARD)) walk(i, ggs_random() & 3);
#else
  walk_to(i, tx, ty, 1);
#endif
}

#if ggs_finds_ways
/* Goes after the player if near enough. Returns 0 if not. */
static unsigned char follow(unsigned char i, unsigned char sight) {
  const ggs_object *o = &ggs_objects[i];
  unsigned char tx = (ggs_state.x + 4) >> 3, ty = (ggs_state.y + 4) >> 3, x = o->x >> 3, y = o->y >> 3, c;
  if (!player_shown) return 0;
  if ((tx > x ? tx - x : x - tx) > sight || (ty > y ? ty - y : y - ty) > sight) return 0;
  if (tx == x && ty == y) return 1;
  if (!ways_wanted) ways_wanted = ways_old = 1;   /* it was no follower when the room was opened */
  if (ways_now) {
    c = ways[place_in_ways(x, y)];
    if (((c & WAYS_WHEN) == ways_now || (c & WAYS_WHEN) == ways_before && ways_before) && walk(i, c & 3)) return 1;
  }
  walk_to(i, tx, ty, 0);                      /* no way there, or something moves about in it */
  return 1;
}
#endif

/* What an object does next. Each decides on its own frame in eight, so that the work is spread
   out, and a step takes eight frames or a multiple, so it is always its turn when one ends. */
static void decide(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  o->doing &= ~GGS_WALKING;
  if (o->doing & GGS_STILL) return;
#if ggs_has_shooters
  if (k->shot != GGS_NO_SHOT && !reload[i] && shoot(i)) return;
#endif
  switch (k->moves) {
    case GGS_MOVES_WANDER: {
      unsigned char n = ggs_random();
      if (n < 40) return;                     /* a short rest */
      if (n < 90 || !walk(i, o->way)) walk(i, n & 3);
      break;
    }
#if ggs_finds_ways
    case GGS_MOVES_CHASE: follow(i, k->sight); break;
    case GGS_MOVES_GUARD: if (follow(i, k->sight)) break;   /* or else its path */
#endif
    case GGS_MOVES_PATH: walk_path(i); break;
  }
}
#endif

#if ggs_has_movers
static void move_object(ggs_object *o, unsigned char i, unsigned char play) {
  unsigned char turn = ggs_state.ticks + i;
#if ggs_has_shooters
  if (!(turn & 7) && play && reload[i]) reload[i]--;
#endif
#if ggs_has_fights
  if (o->doing & GGS_DAZED) {                 /* it does nothing but fly back */
    if (!o->steps && fight.knock[i]) { walk(i, fight.knock[i] - 1); fight.knock[i] = 0; o->doing &= ~GGS_WALKING; }
    if (o->steps) slide(o);
    if (o->steps) slide(o);
    return;
  }
#endif
  if (!o->steps && !(turn & 7)) {
    if (play) decide(i);
    else o->doing &= ~GGS_WALKING;
  }
  if (o->steps && !(turn & mover_kind->pace)) slide(o);
}
#endif

/* While words are on screen, steps are finished but no new ones begin. */
static void move_objects(unsigned char play) {
  unsigned char i, count = room->object_count;
#if ggs_has_movers
  unsigned char kind = 255;
#endif
  ggs_object *o = ggs_objects;
#if ggs_finds_ways
  if (play) find_ways();
#endif
  for (i = 0; i != count; i++, o++) {
#if ggs_has_movers
    if (o->kind != kind) {                    /* finding it takes a while, and the same kinds are often together */
      kind = o->kind;
      mover_kind = &ggs_object_kinds[kind];
    }
    if (mover_kind->moves) {
      if (!o->hidden) { move_object(o, i, play); continue; }
    }
#endif
    if (o->steps) slide(o);
  }
#if !ggs_has_movers
  (void)play;
#endif
}

/* Walking into an object pushes it, if it can be pushed. */
static unsigned char blocked(unsigned char x, unsigned char y) {
  unsigned char i;
  const ggs_object *o = ggs_objects;
  if (wall(x, y)) return 1;
  for (i = 0; i != room->object_count; i++, o++) {
    if (!NEAR(x, o->x, 12, 13)) continue;
    if (!NEAR(y, o->y, 15, 8)) continue;
    if (o->hidden || !(ggs_object_kinds[o->kind].flags & GGS_SOLID)) continue;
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

unsigned char ggs_player_touches(unsigned char object) {
  const ggs_object *o = &ggs_objects[object];
  if (!NEAR(ggs_state.x, o->x, 13, 14) || !NEAR(ggs_state.y, o->y, 16, 9) || o->hidden) return 0;
  if (ggs_object_kinds[o->kind].flags & GGS_SOLID) return 1;
  /* What can be walked through has to be properly met, not just brushed. */
  return NEAR(ggs_state.x, o->x, 9, 10) && NEAR(ggs_state.y, o->y, 12, 5);
}

unsigned char ggs_player_touches_any(unsigned char kind) {
  const ggs_object *o = ggs_objects;
  unsigned char i, count = room->object_count;
  for (i = 0; i != count; i++, o++) if (o->kind == kind && ggs_player_touches(i)) return 1;
  return 0;
}

#if ggs_counts_kinds
unsigned char ggs_count_kind(unsigned char kind) {
  unsigned char i, n = 0;
  const ggs_object *o = ggs_objects;
  for (i = room->object_count; i; i--, o++) if (o->kind == kind && !o->hidden) n++;
  return n;
}
#endif

#define HURT_FRAMES 90

#if ggs_has_fights
/* ---- Fights */

unsigned char ggs_hit_object(unsigned char object, unsigned char way, unsigned char strength) {
  ggs_object *o = &ggs_objects[object];
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  if (o->hidden || !k->strength || fight.daze[object]) return 0;
  o->doing = o->doing & 0x3F & ~GGS_WALKING | GGS_DAZED | o->way << 6;
  fight.hits[object] += strength;
  fighting = 1;
  if (fight.hits[object] >= k->strength) {
    fight.daze[object] = FALL_FRAMES;
#if ggs_has_sound
    if (k->beaten_sound != GGS_NO_SOUND) ggs_play_sound(k->beaten_sound);
#endif
    return 1;
  }
  fight.daze[object] = DAZE_FRAMES;
#if ggs_has_movers
  if (k->moves == GGS_MOVES_NONE || k->moves == GGS_MOVES_STAND) return 1;
  fight.knock[object] = way + 1;
  if (o->steps && o->way == (way ^ 1)) {      /* it was coming this way, so back to where it stepped from */
    unsigned char back = 8 - o->steps, x = o->x, y = o->y;
    switch (way) {
      case 0: y += back; break;
      case 1: y -= back; break;
      case 2: x -= back; break;
      default: x += back; break;
    }
    if (object_fits(object, x, y)) { o->way = way; o->steps = back; }
  }
#else
  (void)way;
#endif
  return 1;
}

/* Those that were hit blink until they can be hit again, or until they are beaten. */
static void fight_objects(void) {
  unsigned char i, n;
  ggs_object *o = ggs_objects;
  const ggs_object_kind *k;
  ggs_beaten = ggs_beaten_kind = 255;
  if (!fighting) return;
  fighting = 0;
  for (i = 0; i != room->object_count; i++, o++) {
    n = fight.daze[i];
    if (!n) continue;
    fighting = 1;
    if (n != 1) {
      fight.daze[i] = --n;
      if (n & 2) o->doing |= GGS_UNSEEN; else o->doing &= ~GGS_UNSEEN;
      continue;
    }
    k = &ggs_object_kinds[o->kind];
    if (fight.hits[i] >= k->strength) {
      if (ggs_beaten != 255) continue;        /* one in each frame, so that events hear of them all */
      ggs_beaten = i;
      ggs_beaten_kind = o->kind;
#if ggs_gone_count
      if ((k->flags & GGS_STAYS_BEATEN) && !(o->doing & GGS_LEFT)) set_gone(i);
#endif
      fight.hits[i] = 0;
      if (k->leaves == GGS_NO_KIND) o->hidden = 1;
      else { o->kind = k->leaves; o->doing |= GGS_LEFT; }
    }
    fight.daze[i] = 0;
    fight.knock[i] = 0;
    o->doing &= ~(GGS_UNSEEN | GGS_DAZED);
  }
}
#endif

#if ggs_has_shots
/* Moves by some pixels. Returns 0 when it meets a wall or the edge of the room. */
static unsigned char fly(ggs_shot *s, unsigned char speed) {
  unsigned char x = s->x, y = s->y;
  if (!--s->left) return 0;
  switch (s->way) {
    case 0: y += speed; if (y + 16u > room_h) return 0; break;
    case 1: if (y < speed) return 0; y -= speed; break;
    case 2: if (x < speed) return 0; x -= speed; break;
    default: x += speed; if (x + 16u > room_w) return 0; break;
  }
  s->x = x;
  s->y = y;
  return !solid_at(x + 8, y + 8);
}

#if ggs_has_shooters
/* Shots fly on alternate frames, one or two of them in each, and stop at solid things. */
static void fly_shots(void) {
  ggs_shot *s = &shots[1 + (ggs_state.ticks & 1)];
  const ggs_object *o = ggs_objects;
  const ggs_object_kind *k;
  unsigned char i, x, y;
  if (!s->left) return;
  if (!fly(s, 4)) { s->left = 0; return; }
  x = s->x;
  y = s->y;
  k = &ggs_object_kinds[ggs_objects[s->from].kind];
  if (NEAR(x, ggs_state.x, 9, 10) && NEAR(y, ggs_state.y, 9, 10)) {
    s->left = 0;
    if (ggs_state.hurt) return;
    ggs_state.hurt = HURT_FRAMES;
    i = k->touch == GGS_TOUCH_HURT ? k->amount : 1;
    ggs_health = ggs_health < i ? 0 : ggs_health - i;
#if ggs_has_sound
    if (k->touch == GGS_TOUCH_HURT && k->sound != GGS_NO_SOUND) ggs_play_sound(k->sound);
#endif
    return;
  }
  for (i = 0; i != room->object_count; i++, o++) {
    if (!NEAR(x, o->x, 11, 12) || !NEAR(y, o->y, 11, 12)) continue;
    if (i == s->from || o->hidden || !(ggs_object_kinds[o->kind].flags & GGS_SOLID)) continue;
    s->left = 0;
    return;
  }
}
#endif
#endif

#if ggs_has_attack
/* What the player's weapon meets at a place. Returns 1 if that would stop something thrown. */
static unsigned char strike(unsigned char x, unsigned char y, unsigned char way) {
  unsigned char i, stopped = 0;
  const ggs_object *o = ggs_objects;
  for (i = 0; i != room->object_count; i++, o++) {
    if (!NEAR(x, o->x, 13, 14)) continue;
    if (!NEAR(y, o->y, 13, 14)) continue;
    if (o->hidden) continue;
    if (ggs_hit_object(i, way, ggs_attack_strength) || (ggs_object_kinds[o->kind].flags & GGS_SOLID)) stopped = 1;
  }
  return stopped;
}

static void attack_frame(void) {
#if ggs_attack_throws
  if (swing) swing--;
  if (!shots[0].left) return;
  if (!fly(&shots[0], 3)) { shots[0].left = 0; return; }
  if (ggs_state.ticks & 1) return;            /* it moves so little that every other frame is enough */
  if (strike(shots[0].x, shots[0].y, shots[0].way)) shots[0].left = 0;
#else
  unsigned char x = ggs_state.x, y = ggs_state.y, way = ggs_state.facing;
  weapon_shown = 0;
  if (!swing) return;
  swing--;
  switch (way) {
    case 0: y += 14; break;
    case 1: if (y < 14) return; y -= 14; break;
    case 2: if (x < 14) return; x -= 14; break;
    default: if (x > 240) return; x += 14; break;
  }
  weapon_x = x;
  weapon_y = y;
  weapon_shown = 1;
  strike(x, y, way);
#endif
}

/* Comes after the events, so that a press that did something else does not attack as well. */
static void start_attack(void) {
  if (swing || !(ggs_pressed & ggs_attack_button)) return;
#if ggs_attack_throws
  if (shots[0].left) return;
#endif
#ifdef ggs_attack_needs
  if (!ggs_attack_needs) return;
#if ggs_attack_uses_up
  ggs_attack_needs--;
#endif
#endif
  swing = SWING_FRAMES;
#if ggs_attack_throws
  shots[0].x = ggs_state.x;
  shots[0].y = ggs_state.y;
  shots[0].way = ggs_state.facing;
  shots[0].tile = ggs_weapon_frames[ggs_state.facing] << 2;
  shots[0].left = 70;
#endif
#ifdef ggs_attack_sound
  ggs_play_sound(ggs_attack_sound);
#endif
}
#endif

#if ggs_has_touch
/* What objects do by themselves when the player meets them. */
static void touch(unsigned char i) {
  unsigned char n, *counter;
  const ggs_object_kind *k = &ggs_object_kinds[ggs_objects[i].kind];
  if (!k->touch) return;
  counter = &ggs_vars[k->counter];
  n = *counter;
  switch (k->touch) {
    case GGS_TOUCH_COLLECT:
      n = n > (unsigned char)(255 - k->amount) ? 255 : n + k->amount;
#if ggs_has_health
      if (k->counter == ggs_health_var && n > ggs_health_full) n = ggs_health_full;
#endif
      break;
    case GGS_TOUCH_HURT:
      if (ggs_state.hurt) return;
      ggs_state.hurt = HURT_FRAMES;
      n = n < k->amount ? 0 : n - k->amount;
      break;
    default:                                /* locked */
      if (n < k->amount) return;
      n -= k->amount;
  }
  *counter = n;
  if (k->touch != GGS_TOUCH_HURT) {
    ggs_objects[i].hidden = 1;
#if ggs_gone_count
    if (k->remembered && !(ggs_objects[i].doing & GGS_LEFT)) set_gone(i);   /* that would be what left it */
#endif
  }
#if ggs_has_sound
  if (k->sound != GGS_NO_SOUND) ggs_play_sound(k->sound);
#endif
}

static void touch_objects(void) {
  unsigned char i;
  const ggs_object *o = ggs_objects;
  for (i = 0; i != room->object_count; i++, o++) {
    if (!NEAR(ggs_state.y, o->y, 16, 9)) continue;       /* most are far away */
    if (!NEAR(ggs_state.x, o->x, 13, 14)) continue;
#if ggs_has_fights
    if (o->doing & GGS_DAZED) continue;
#endif
    if (ggs_state.hurt && ggs_object_kinds[o->kind].touch == GGS_TOUCH_HURT) continue;
    if (ggs_player_touches(i)) touch(i);
  }
}
#endif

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

void ggs_let_object_move(unsigned char object, unsigned char moves) {
  if (moves) ggs_objects[object].doing &= ~GGS_STILL;
  else ggs_objects[object].doing |= GGS_STILL;
}

static void new_game(void) {
  memcpy(ggs_vars, ggs_var_starts, ggs_var_count);
#if ggs_gone_count
  memset(gone, 0, ggs_gone_count);
#endif
  ggs_go_to(ggs_start_room, ggs_start_x, ggs_start_y);
}

/* Back to where the player came into this room, with everything as it was then but full health. */
static void try_again(void) {
  memcpy(ggs_vars, vars_before, ggs_var_count);
#if ggs_gone_count
  memcpy(gone, gone_before, ggs_gone_count);
#endif
#if ggs_has_health
  ggs_health = ggs_health_full;
#endif
  ggs_go_to(ggs_state.room, entry_x, entry_y);
}

#if ggs_screen_count
static void to_screen(unsigned char screen) { next_screen = screen; ggs_leaving = 1; }
#endif

void ggs_show_title(void) {
#if GGS_TITLE != GGS_NO_SCREEN
  to_screen(GGS_TITLE);
#else
  new_game();
#endif
}

void ggs_end_game(void) {
#if GGS_GAME_OVER != GGS_NO_SCREEN
  to_screen(GGS_GAME_OVER);
#else
  try_again();
#endif
}

void ggs_show_ending(void) {
#if GGS_ENDING != GGS_NO_SCREEN
  to_screen(GGS_ENDING);
#else
  ggs_show_title();
#endif
}

/* The arrival place is still in next_x and next_y from when the player came in. */
void ggs_restart_room(void) { ggs_leaving = 1; }

void ggs_set_tile(unsigned char x, unsigned char y, unsigned int tile, unsigned char is_solid) {
  if (x >= room->width || y >= room->height) return;
  SMS_setTileatXY(x, y, tile);
  ggs_walls[(unsigned int)y * room->width + x] = is_solid;
#if ggs_finds_ways
  ways_old = 1;
#endif
}

unsigned char ggs_is_solid(unsigned char x, unsigned char y) {
  return x >= room->width || y >= room->height || ggs_walls[(unsigned int)y * room->width + x];
}

void ggs_move_object(unsigned char object, unsigned char x, unsigned char y) {
  ggs_objects[object].x = x << 3;
  ggs_objects[object].y = y << 3;
  ggs_objects[object].steps = 0;
}

void ggs_show_object(unsigned char object, unsigned char shown) {
  ggs_object *o = &ggs_objects[object];
#if ggs_has_fights
  if (shown && o->hidden && (o->doing & GGS_LEFT)) {   /* it is back as it was, not as what it left */
    o->kind = room->objects[object].kind;
    o->doing &= ~GGS_LEFT;
  }
#endif
  o->hidden = !shown;
}

/* Objects finish sliding, but the player stands still. */
static void idle_frame(void) {
  moving = 0;
  move_objects(0);
  place_camera();
  draw_player();
  frame();
}

#if ggs_walks_player
void ggs_walk_player(unsigned char x, unsigned char y) {
  x <<= 3;
  y <<= 3;
  while (ggs_state.x != x || ggs_state.y != y) {
    if (ggs_state.x < x) { ggs_state.facing = 3; ggs_state.x++; }
    else if (ggs_state.x > x) { ggs_state.facing = 2; ggs_state.x--; }
    else if (ggs_state.y < y) { ggs_state.facing = 0; ggs_state.y++; }
    else { ggs_state.facing = 1; ggs_state.y--; }
    move_objects(0);
    moving = 1;
    place_camera();
    draw_player();
    frame();
  }
  idle_frame();
}
#endif

#if ggs_walks_objects
void ggs_walk_object(unsigned char object, unsigned char x, unsigned char y) {
  ggs_object *o = &ggs_objects[object];
  x <<= 3;
  y <<= 3;
  o->steps = 0;
  while (o->x != x || o->y != y) {
    if (o->x < x) { o->way = 3; o->x++; }
    else if (o->x > x) { o->way = 2; o->x--; }
    else if (o->y < y) { o->way = 0; o->y++; }
    else { o->way = 1; o->y--; }
    move_objects(0);
    o->doing |= GGS_WALKING;
    moving = 0;
    place_camera();
    draw_player();
    frame();
  }
  o->doing &= ~GGS_WALKING;
  idle_frame();
}
#endif

#if ggs_looks
static unsigned char towards(unsigned char from, unsigned char to) {
  if (from < to) return to - from > 2 ? from + 2 : to;
  return from - to > 2 ? from - 2 : to;
}
static void pan(void) {
  unsigned char x, y, there;
  do {
    x = camera_x;
    y = camera_y;
    moving = 0;
    move_objects(0);
    place_camera();
    x = towards(x, camera_x);
    y = towards(y, camera_y);
    there = x == camera_x && y == camera_y;
    camera_x = x;
    camera_y = y;
    draw_player();
    frame();
  } while (!there);
}
void ggs_look_at(unsigned char x, unsigned char y) {
  look_x = x ? (x << 3) - 4 : 0;              /* the middle of the tile in the middle of the picture */
  look_y = y ? (y << 3) - 4 : 0;
  looking = 1;
  pan();
}
void ggs_look_back(void) {
  if (!looking) return;
  looking = 0;
  pan();
}
#endif

void ggs_wait(unsigned int frames) {
  for (; frames; frames--) idle_frame();
  ggs_pressed = 0;
}

#if ggs_letter_count
#ifdef ggs_longest_said
static char fetched[ggs_longest_said];
const char *ggs_fetch(unsigned char bank, const char *words) {
  SMS_mapROMBank(bank);
  strcpy(fetched, words);
  return fetched;
}
#if ggs_asks
static char fetched_answers[ggs_longest_answers];
const char *ggs_fetch_answers(unsigned char bank, const char *answers) {
  SMS_mapROMBank(bank);
  strcpy(fetched_answers, answers);
  return fetched_answers;
}
#endif
#endif

/* The words box: 20 by 4 tiles at the bottom of the picture, with two lines of 18 letters. A name goes
   in one more row above it, a portrait to the left of the words, and answers in a box of their own
   above. All are drawn into the screen map in front of all sprites, then the map is put back. */
#define BOX_W 20
#define BOX_H 4
#define BOX_LINES 2
#define LINE_LENGTH 18
#define PORTRAIT_LINE_LENGTH 15
static unsigned int under_box[BOX_W * BOX_H];
static unsigned char box_x, box_y;
static unsigned char text_column, line_length;
static unsigned char frames_said;

static unsigned int letter_tile(char c) {
  unsigned char i;
  for (i = 0; i != ggs_letter_count; i++) if (ggs_letters[i] == (unsigned char)c) return (LETTER_TILE + i) | TILE_PRIORITY;
  return LETTER_TILE | TILE_PRIORITY;         /* the first letter is always the space */
}

/* Rows are counted from 8 above the box, so that they are never below 0. The map wraps round. */
#define BOX_ROW 8
static void box_tile(unsigned char column, unsigned char row, unsigned int tile) {
  unsigned char y = box_y + 28 - BOX_ROW + row;
  while (y >= 28) y -= 28;
  SMS_setTileatXY((box_x + column) & 31, y, tile);
}

static void box_words(unsigned char column, unsigned char row, const char *words) {
  while (*words && *words != '\n') box_tile(column++, row, letter_tile(*words++));
}

/* Covers part of the map with a plain block and keeps what was there, or puts it back. */
static void block(unsigned char column, unsigned char row, unsigned char width, unsigned char height, unsigned int *kept, unsigned char open) {
  unsigned char x, y;
  for (; height; height--, row++) {
    y = box_y + 28 - BOX_ROW + row;
    while (y >= 28) y -= 28;
    for (x = 0; x != width; x++, kept++) {
      if (open) {
        SMS_saveTileMapArea((box_x + column + x) & 31, y, kept, 1, 1);
        SMS_setTileatXY((box_x + column + x) & 31, y, LETTER_TILE | TILE_PRIORITY);
      } else SMS_setTileatXY((box_x + column + x) & 31, y, *kept);
    }
  }
}

/* A mark in the corner blinks while the game waits for the player to read. */
static void wait_for_button(void) {
  do {
    idle_frame();
    box_tile(BOX_W - 2, BOX_ROW + BOX_H - 1, letter_tile(ggs_state.ticks & 16 ? '>' : ' '));
  } while (!(ggs_pressed & GGS_BUTTON_1));
  box_tile(BOX_W - 2, BOX_ROW + BOX_H - 1, letter_tile(' '));
}

/* Writes the words, a page at a time. Button 1 writes the rest of a page at once. The last page stays. */
static void write_words(const char *words, unsigned char voice) {
  unsigned char column = 0, line = 0, length, i, hurry = 0;
  const char *c;
#if !(ggs_has_sound && ggs_speaker_count)
  (void)voice;
#endif
  frames_said = 0;
  while (*words) {
    for (length = 0, c = words; *c && *c != ' ' && *c != '\n'; c++) length++;
    if (*words == '\n' || (column && length <= line_length && column + length > line_length) || column == line_length) {
      column = 0;
      line++;
      if (*words == '\n' || *words == ' ') words++;
      if (line == BOX_LINES) {
        wait_for_button();
        for (line = 0; line != BOX_LINES; line++) for (column = 0; column != line_length; column++) box_tile(text_column + column, BOX_ROW + 1 + line, letter_tile(' '));
        line = 0;
        column = 0;
        hurry = 0;
        frames_said = 0;
      }
      continue;
    }
    if (*words == ' ') {
      if (column) column++;
      words++;
      continue;
    }
    for (; length && column != line_length; length--) {
      box_tile(text_column + column++, BOX_ROW + 1 + line, letter_tile(*words++));
#if ggs_has_sound && ggs_speaker_count
      if (!frames_said && !hurry && voice != GGS_NO_SOUND) ggs_play_sound(voice);
#endif
      for (i = 0; i != ggs_letter_frames && !hurry; i++) {
        idle_frame();
        if (++frames_said == 6) frames_said = 0;
        if (ggs_pressed & GGS_BUTTON_1) hurry = 1;
      }
    }
  }
}

#if ggs_has_portraits
#define PORTRAIT_TILE (LETTER_TILE - 4)
/* The pictures are the sprites' own. Where they are see-through, the box shows. */
static void put_portrait(unsigned char picture) {
  static unsigned char rows[32];
  const unsigned char *from = ggs_portraits + ((unsigned int)picture << 7);
  unsigned char n, i, empty, colour = ggs_tilesets[room->tileset].behind;
  for (n = 0; n != 4; n++, from += 32) {
    SMS_mapROMBank(ggs_portrait_bank);
    memcpy(rows, from, 32);
    for (i = 0; i != 32; i += 4) {
      empty = ~(rows[i] | rows[i + 1] | rows[i + 2] | rows[i + 3]);
      if (colour & 1) rows[i] |= empty;
      if (colour & 2) rows[i + 1] |= empty;
      if (colour & 4) rows[i + 2] |= empty;
      if (colour & 8) rows[i + 3] |= empty;
    }
    SMS_loadTiles(rows, PORTRAIT_TILE + n, 32);
    box_tile(1 + (n >> 1), BOX_ROW + 1 + (n & 1), (PORTRAIT_TILE + n) | TILE_PRIORITY | TILE_USE_SPRITE_PALETTE);
  }
}
#endif

#if ggs_speaker_count
static unsigned int under_name[14];
#endif

static void open_box(unsigned char who, const char *words) {
  unsigned char voice = GGS_NO_SOUND;
  idle_frame();                               /* settle the camera before measuring where the box goes */
  box_x = ((camera_x + 256 - origin_x + (VIEW_W - BOX_W * 8) / 2 + 7) >> 3) & 31;
  box_y = (unsigned char)(((camera_y + 224 - origin_y + VIEW_H - BOX_H * 8) >> 3) % 28);
  text_column = 1;
  line_length = LINE_LENGTH;
  block(0, BOX_ROW, BOX_W, BOX_H, under_box, 1);
#if ggs_speaker_count
  if (who != GGS_NOBODY) {
    const ggs_speaker *s = &ggs_speakers[who];
    voice = s->voice;
    block(0, BOX_ROW - 1, strlen(s->name) + 2, 1, under_name, 1);
    box_words(1, BOX_ROW - 1, s->name);
#if ggs_has_portraits
    if (s->portrait != GGS_NO_PORTRAIT) {
      put_portrait(s->portrait);
      text_column = BOX_W - 1 - PORTRAIT_LINE_LENGTH;
      line_length = PORTRAIT_LINE_LENGTH;
    }
#endif
  }
#else
  (void)who;
#endif
  write_words(words, voice);
}

static void close_box(unsigned char who) {
#if ggs_speaker_count
  if (who != GGS_NOBODY) block(0, BOX_ROW - 1, strlen(ggs_speakers[who].name) + 2, 1, under_name, 0);
#else
  (void)who;
#endif
  block(0, BOX_ROW, BOX_W, BOX_H, under_box, 0);
  ggs_pressed = 0;                            /* the press that closed the box means nothing else */
}

void ggs_speak(unsigned char who, const char *words) {
  open_box(who, words);
  wait_for_button();
  close_box(who);
}

void ggs_say(const char *words) { ggs_speak(GGS_NOBODY, words); }

#if ggs_asks
#define MOST_ANSWERS 4
#define LONGEST_ANSWER 12
static unsigned int under_answers[(LONGEST_ANSWER + 3) * (MOST_ANSWERS + 2)];

unsigned char ggs_ask(unsigned char who, const char *words, const char *answers) {
  unsigned char count = 0, width = 0, length, i, chosen = 0, column, top, wait = 15;
  const char *a = answers;
  open_box(who, words);
  do {                                        /* how many there are, and how long */
    for (length = 0; *a && *a != '\n'; a++) length++;
    if (length > width) width = length;
    count++;
  } while (*a++ && count != MOST_ANSWERS);
  if (width > LONGEST_ANSWER) width = LONGEST_ANSWER;
  column = BOX_W - 3 - width;
  top = BOX_ROW - 3 - count;
  block(column, top, width + 3, count + 2, under_answers, 1);
  for (i = 0, a = answers; i != count; i++) {
    for (length = 0; *a && *a != '\n'; a++) if (length != width) box_tile(column + 2 + length++, top + 1 + i, letter_tile(*a));
    a++;
  }
  for (;;) {
    box_tile(column + 1, top + 1 + chosen, letter_tile('>'));
    idle_frame();
    if (wait) { wait--; continue; }           /* a press that hurried the words is not an answer */
    if (ggs_pressed & GGS_BUTTON_1) break;
    if (ggs_pressed & (PORT_A_KEY_UP | PORT_A_KEY_DOWN)) {
      box_tile(column + 1, top + 1 + chosen, letter_tile(' '));
      if (ggs_pressed & PORT_A_KEY_UP) chosen = chosen ? chosen - 1 : count - 1;
      else if (++chosen == count) chosen = 0;
    }
  }
  block(column, top, width + 3, count + 2, under_answers, 0);
  close_box(who);
  return chosen + 1;
}
#endif
#endif

#if ggs_screen_count
/* ---- The title, game over and ending: words over a room, or over a plain colour */

#ifdef TARGET_GG
#define SCREEN_TOP 0
#else
#define SCREEN_TOP 3
#endif
static unsigned char large_used[20], large_count;

static void screen_tile(unsigned char column, unsigned char row, unsigned int tile) {
  unsigned char y = row + SCREEN_TOP + 28 - (unsigned char)(origin_y >> 3);
  if (y >= 28) y -= 28;
  SMS_setTileatXY((column + 32 - (unsigned char)(origin_x >> 3)) & 31, y, tile);
}

/* A letter at twice its size, made when it is first needed. */
static unsigned int large_letter(char c, const ggs_tileset *set) {
  static unsigned char rows[32];
  const unsigned char *from = devkitSMS_font__tiles__1bpp + ((unsigned int)(c - 32) << 3);
  unsigned char i, n, bits_left, wide;
  unsigned int first;
  for (i = 0; i != large_count; i++) if (large_used[i] == (unsigned char)c) break;
  first = LETTER_TILE - 4 - ((unsigned int)i << 2);
  if (i != large_count) return first;
  large_used[large_count++] = c;
  for (i = 0; i != 16; i++) {                 /* the left half, then the right */
    bits_left = i & 8 ? from[i & 7] << 4 : from[i & 7];
    for (n = 4, wide = 0; n; n--, bits_left <<= 1) wide = (wide << 2) | (bits_left & 0x80 ? 3 : 0);
    rows[i << 1] = wide;
    rows[(i << 1) + 1] = wide;
  }
  SMS_load1bppTiles(rows, first, 32, set->dark, set->light);
  return first;
}

static void put_heading(const char *words, unsigned char row, const ggs_tileset *set) {
  unsigned char column = VIEW_W / 16 - strlen(words);
  unsigned int tile;
  for (; *words; words++, column += 2) {
    if (*words == ' ') tile = 0;
    else tile = large_letter(*words, set) | TILE_PRIORITY;
    screen_tile(column, row, tile ? tile : LETTER_TILE | TILE_PRIORITY);
    screen_tile(column, row + 1, tile ? tile + 1 : LETTER_TILE | TILE_PRIORITY);
    screen_tile(column + 1, row, tile ? tile + 2 : LETTER_TILE | TILE_PRIORITY);
    screen_tile(column + 1, row + 1, tile ? tile + 3 : LETTER_TILE | TILE_PRIORITY);
  }
}

static void put_from(unsigned char column, unsigned char row, const char *words) {
  while (*words) screen_tile(column++, row, letter_tile(*words++));
}

static void put_words(const char *words, unsigned char row) {
  put_from(VIEW_W / 16 - ((unsigned char)strlen(words) + 1) / 2, row, words);
}

static void put_choice(const char *words, unsigned char row, unsigned char width, unsigned char marked) {
  unsigned char column = VIEW_W / 16 + 1 - (width + 1) / 2;
  screen_tile(column - 2, row, letter_tile(marked ? '>' : ' '));
  put_from(column, row, words);
}

/* A plain block behind words, with a tile to spare all round. */
static void put_panel(unsigned char row, unsigned char end, unsigned char width) {
  unsigned char column, first;
  if (width & 1) width++;
  if (width > VIEW_W / 8) width = VIEW_W / 8;
  first = VIEW_W / 16 - width / 2;
  for (; row != end; row++) for (column = 0; column != width; column++) screen_tile(first + column, row, letter_tile(' '));
}

#if ggs_has_entries
static unsigned char shut(const ggs_entry *e) { return e->needs != GGS_NO_VAR && !ggs_vars[e->needs]; }
static unsigned char done(const ggs_entry *e) { return e->done != GGS_NO_VAR && ggs_vars[e->done]; }

static void put_entry(const ggs_entry *e, unsigned char row, unsigned char width) {
  unsigned char column = VIEW_W / 16 - (width + 3) / 2;
  screen_tile(column + 1, row, letter_tile(done(e) ? '*' : ' '));
  put_from(column + 2, row, shut(e) ? e->shut : e->open);
}
#endif

#if ggs_card_count
static unsigned char entry_chosen;
#endif

/* Shows a screen until the player chooses, then sets where to go next. */
static void run_screen(unsigned char index) {
  const ggs_screen *s = &ggs_screens[index];
  const ggs_tileset *set;
  unsigned char i, count = 0, chosen = 0, wait = 30, redraw = 1, width, n;
  unsigned char back_room = ggs_state.room, back_x = entry_x, back_y = entry_y;

  player_shown = 0;
  ggs_state.screen = index + 1;
  open_room(s->room, 0, 0, s->music);
  set = &ggs_tilesets[room->tileset];
  if (s->plain) {
    for (i = 0; i != GGS_MAX_OBJECTS; i++) ggs_objects[i].hidden = 1;
    origin_x = 0;
    origin_y = 0;
    SMS_VRAMmemsetW(SMS_PNTAddress, LETTER_TILE, 32 * 28 * 2);
  }
  camera_x = 0;
  camera_y = 0;
  large_count = 0;
  if (s->panel_width) put_panel(s->panel_row, s->panel_end, s->panel_width);   /* with no words, all of the room shows */
  for (i = 0; i != 2; i++) if (s->heading[i]) put_heading(s->heading[i], s->heading_row + i * 2, set);
  for (i = 0; i != s->words_count; i++) put_words(s->words[i], s->words_row + i);
  while (count != 2 && s->choices[count]) count++;
#if ggs_saves
  if (index == GGS_TITLE && count == 2) {
    if (ggs_has_save()) chosen = 1;           /* most people who have a saved game want it */
    else count = 1;
  }
#else
  if (index == GGS_TITLE) count = 1;
#endif
  for (i = 0, width = 0; i != count; i++) if ((n = strlen(s->choices[i])) > width) width = n;
  if (count && s->choice_panel) put_panel(s->choice_row - 1, s->choice_row + count * 2, width + 6);
#if ggs_has_entries
  /* It starts on the first that is open and not done yet, or else on the first that is open. */
  if (s->entry_count) {
    while (shut(&s->entries[chosen])) chosen++;
    for (i = 0; i != s->entry_count; i++) if (!shut(&s->entries[i]) && !done(&s->entries[i])) { chosen = i; break; }
    for (i = 0; i != s->entry_count; i++) put_entry(&s->entries[i], s->choice_row + i, s->entry_width);
    width = VIEW_W / 16 - (s->entry_width + 3) / 2;       /* from here on, the column of the marker */
    screen_tile(width, s->choice_row + chosen, letter_tile('>'));
  }
#endif
  for (;;) {
    if (redraw) {
      for (i = 0; i != count; i++) put_choice(s->choices[i], s->choice_row + i * 2, width, i == chosen);
    }
    redraw = 0;
    move_objects(1);
    draw_player();
    frame();
    if (wait) { wait--; continue; }           /* so that a button still held from the game chooses nothing */
    if (count == 2 && (ggs_pressed & (PORT_A_KEY_UP | PORT_A_KEY_DOWN))) {
      chosen ^= 1;
      redraw = 1;
    }
#if ggs_has_entries
    if (s->entry_count > 1 && (ggs_pressed & (PORT_A_KEY_UP | PORT_A_KEY_DOWN))) {
      /* Only the marker is drawn again, so that no quick press is missed. */
      screen_tile(width, s->choice_row + chosen, letter_tile(' '));
      do {
        if (ggs_pressed & PORT_A_KEY_UP) chosen = chosen ? chosen - 1 : s->entry_count - 1;
        else if (++chosen == s->entry_count) chosen = 0;
      } while (shut(&s->entries[chosen]));
      screen_tile(width, s->choice_row + chosen, letter_tile('>'));
    }
#endif
#ifdef TARGET_GG
    if (ggs_pressed & (GGS_BUTTON_1 | GGS_BUTTON_2 | GG_KEY_START)) break;
#else
    if (ggs_pressed & (GGS_BUTTON_1 | GGS_BUTTON_2)) break;
#endif
  }
#ifndef TARGET_GG
  SMS_resetPauseRequest();
#endif
  ggs_pressed = 0;
  player_shown = 1;
  ggs_state.screen = 0;
#if ggs_card_count
#if ggs_first_card
  if (index >= ggs_first_card)
#endif
  {
    entry_chosen = chosen;
    return;
  }
#endif
  if (index == GGS_TITLE) {
#if ggs_saves
    if (chosen && ggs_load()) return;
#endif
    new_game();
  } else if (index == GGS_GAME_OVER) {
    ggs_state.room = back_room;
    entry_x = back_x;
    entry_y = back_y;
    if (chosen) ggs_show_title();
    else try_again();
  } else ggs_show_title();
}
#endif

#if ggs_card_count
/* The room as it was, because events may have changed tiles and moved objects. The console
   leaves the top bits of the map alone, so one of them remembers which tiles are solid. */
#define WALL_BIT 0x8000
static unsigned int under_card[ggs_card_cells];
static ggs_object objects_before[GGS_MAX_OBJECTS];
#if ggs_has_fights
static fight_t fight_before;
#endif

unsigned char ggs_show_card(unsigned char card) {
  const ggs_screen *s = &ggs_screens[ggs_first_card + card];
  unsigned char back = ggs_state.room, x = ggs_state.x, y = ggs_state.y, hurt = ggs_state.hurt, row;
  unsigned int cells = (unsigned int)room->width * room->height, i;
  unsigned int *map = under_card;
#if ggs_has_sound
  unsigned char song = song_now;
#endif

#if ggs_fades
  fade_out();
#endif
  SMS_displayOff();
  dark = 1;
  for (row = 0; row != room->height; row++, map += room->width) SMS_saveTileMapArea(0, row, map, room->width, 1);
  for (i = 0; i != cells; i++) under_card[i] = under_card[i] & 0x1FFF | (ggs_walls[i] ? WALL_BIT : 0);
  memcpy(objects_before, ggs_objects, sizeof(ggs_objects));
#if ggs_has_fights
  fight_before = fight;
#endif

  run_screen(ggs_first_card + card);
  ggs_state.room = back;
#if ggs_has_entries
  if (s->entry_count && s->entries[entry_chosen].goes != GGS_ENTRY_ON) {
    const ggs_entry *e = &s->entries[entry_chosen];
    if (e->goes == GGS_ENTRY_TITLE) ggs_show_title();
    else ggs_go_to(e->room, e->x, e->y);
    return 1;
  }
#endif
#if ggs_has_sound
  if (s->music != GGS_KEEP_MUSIC) {
    if (song == GGS_SILENCE) ggs_stop_music();
    else ggs_play_music(song);
  }
#endif
  open_room(back, 0, 0, GGS_KEEP_MUSIC);
  ggs_state.x = x;
  ggs_state.y = y;
  ggs_state.hurt = hurt;
  memcpy(ggs_objects, objects_before, sizeof(ggs_objects));
#if ggs_has_fights
  fight = fight_before;
#endif
  for (i = 0; i != cells; i++) {
    ggs_walls[i] = under_card[i] & WALL_BIT ? 1 : 0;
    under_card[i] &= 0x1FFF;
  }
#if ggs_finds_ways
  if (ways_wanted) open_ways();
#endif
  for (row = 0, map = under_card; row != room->height; row++, map += room->width) SMS_loadTileMap(0, row, map, room->width << 1);
  return 0;
}
#endif

static void check_exits(void) {
  unsigned char i, x = foot_x(), y = foot_y();
  const ggs_exit *e = room->exits;
  if (x == feet_x && y == feet_y) return;     /* there was no way out here a frame ago */
  feet_x = x;
  feet_y = y;
  for (i = room->exit_count; i; i--, e++) {
    if (x < e->x || y < e->y) continue;
    if (x >= (unsigned char)(e->x + e->w) || y >= (unsigned char)(e->y + e->h)) continue;
    ggs_go_to(e->room, e->to_x, e->to_y);
    return;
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
#if ggs_hud_count
  start_hud();
#endif
#if ggs_has_sound
  SMS_setFrameInterruptHandler(sound_frame);
#endif
  memcpy(ggs_vars, ggs_var_starts, ggs_var_count);
  ggs_show_title();

  for (;;) {
    if (ggs_leaving) {
      ggs_leaving = 0;
#if ggs_screen_count
      if (next_screen != GGS_NO_SCREEN) {
        unsigned char screen = next_screen;
        next_screen = GGS_NO_SCREEN;
        run_screen(screen);
        continue;
      }
#endif
      enter_room();
      if (ggs_leaving) continue;              /* its events sent the player straight on */
      place_camera();
      draw_player();
    }
    frame();

    if (pause_pressed()) {
      ggs_state.paused ^= 1;
      if (ggs_state.paused) {
#if ggs_fades
        shade = 0;
#endif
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

    if (ggs_state.hurt) ggs_state.hurt--;
    move_objects(1);
#if ggs_has_fights
    fight_objects();
#endif
#if ggs_has_shooters
    fly_shots();
#endif
#if ggs_has_attack
    attack_frame();
#if ggs_attack_throws
    move_player(SMS_getKeysStatus());
#else
    move_player(swing ? 0 : SMS_getKeysStatus());   /* both feet on the ground */
#endif
#else
    move_player(SMS_getKeysStatus());
#endif
    check_exits();
    if (!ggs_leaving) ggs_events_frame();
#if ggs_has_touch
    if (!ggs_leaving) touch_objects();
#endif
#if ggs_has_health
    if (!ggs_health && !ggs_leaving) ggs_end_game();
#endif
#if ggs_has_attack
    if (!ggs_leaving) start_attack();
#endif
    if (ggs_leaving) continue;
    place_camera();
    draw_player();
  }
}
