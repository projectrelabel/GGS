/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: rooms, player movement, exits and pause.
   Runs unchanged on Game Gear and Master System; only the visible window differs. */
#include "SMSlib.h"
#include "ggs_engine.h"
#include "ggs_data.h"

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
  for (i = 0; i != room->object_count; i++) if (ggs_objects[i].y > ggs_state.y) draw_object(&ggs_objects[i]);
  SMS_addSprite(x, y, tile);
  SMS_addSprite(x + 8, y, tile + 2);
  for (i = 0; i != room->object_count; i++) if (ggs_objects[i].y <= ggs_state.y) draw_object(&ggs_objects[i]);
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
  for (y = 0; y != room->object_count; y++) {
    ggs_objects[y].kind = room->objects[y].kind;
    ggs_objects[y].x = room->objects[y].x << 3;
    ggs_objects[y].y = room->objects[y].y << 3;
    ggs_objects[y].steps = 0;
  }

  SMS_displayOff();
  SMS_mapROMBank(set->bank);
  SMS_loadTiles(set->tiles, 0, set->tile_bytes);
  SMS_VRAMmemsetW(SMS_PNTAddress, 0, 32 * 28 * 2);
  SMS_mapROMBank(room->bank);                 /* stays mapped for collision */
  row = room->map;
  for (y = 0; y != room->height; y++) {
    SMS_loadTileMap(0, y, row, room->width << 1);
    row += room->width;
  }
  load_palettes();
  place_camera();
  draw_player();
  SMS_waitForVBlank();
  SMS_copySpritestoSAT();
  apply_scroll();
  SMS_displayOn();
}

static unsigned char solid_at(unsigned char px, unsigned char py) {
  return room->solid[(unsigned int)(py >> 3) * room->width + (px >> 3)];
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
    if (i != self && (ggs_object_kinds[o->kind].flags & GGS_SOLID)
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
    if ((ggs_object_kinds[o->kind].flags & GGS_SOLID)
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

static void check_exits(void) {
  /* The middle of the feet decides, but it can never reach the first column or
     row, so being pressed against the left or top edge counts as being there. */
  unsigned char tx = ggs_state.x ? (ggs_state.x + PLAYER_SIZE / 2) >> 3 : 0;
  unsigned char ty = ggs_state.y ? (ggs_state.y + 12) >> 3 : 0;
  unsigned char i;
  const ggs_exit *e = room->exits;
  for (i = room->exit_count; i; i--, e++) {
    if (tx >= e->x && tx < e->x + e->w && ty >= e->y && ty < e->y + e->h) {
      enter_room(e->room, e->to_x, e->to_y);
      return;
    }
  }
}

/* Start is an ordinary button on Game Gear. On Master System, Pause is a button on
   the console that interrupts the CPU, and SMSlib records that it happened. */
static unsigned char pause_pressed(void) {
#ifdef TARGET_GG
  return (SMS_getKeysPressed() & GG_KEY_START) != 0;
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
  enter_room(ggs_start_room, ggs_start_x, ggs_start_y);
  ggs_state.ready = 0xA5;

  for (;;) {
    SMS_waitForVBlank();
    SMS_copySpritestoSAT();
    apply_scroll();
    ggs_state.ticks++;

    if (pause_pressed()) {
      ggs_state.paused ^= 1;
      if (ggs_state.paused) {
        DIM_BG_PALETTE(ggs_tilesets[room->tileset].palette);
        DIM_SPRITE_PALETTE(ggs_player_palette);
      } else {
        load_palettes();
      }
    }
    if (ggs_state.paused) continue;

    move_objects();
    move_player(SMS_getKeysStatus());
    check_exits();
    place_camera();
    draw_player();
  }
}
