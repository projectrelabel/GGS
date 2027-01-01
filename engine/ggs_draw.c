/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: the camera, and everything that is drawn with sprites. */
#include "ggs_inside.h"

#if ggs_looks
unsigned char looking, look_x, look_y;   /* an event looks at a place other than the player's, in tiles */
#define LOOK_AT(n) ((n) ? ((unsigned int)(n) << 3) - 4 : 0)   /* the middle of the tile in the middle of the picture */
#define LOOK_X (looking ? LOOK_AT(look_x) : PLAYER_AT)
#define LOOK_Y (looking ? LOOK_AT(look_y) : ggs_state.y)
#else
#define LOOK_X PLAYER_AT
#define LOOK_Y ggs_state.y
#endif

void place_camera(void) {
  unsigned int centre;
  camera_x = 0;
  camera_y = 0;
#if ggs_has_long
  camera_left = 0;
#endif
  if (room_w > VIEW_W) {
    centre = (unsigned int)LOOK_X + PLAYER_SIZE / 2;
    if (centre > VIEW_W / 2) {
      centre -= VIEW_W / 2;
      if (centre > room_w - VIEW_W) centre = room_w - VIEW_W;
      camera_x = (unsigned char)centre;
#if ggs_has_long
      camera_left = centre;
#endif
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
void apply_scroll(void) {
  int scroll_y = (int)camera_y - (int)origin_y - VIEW_Y;
  if (scroll_y < 0) scroll_y += 224;          /* the map wraps every 28 rows */
  SMS_setBGScrollX((unsigned char)(VIEW_X + origin_x - camera_x));
  SMS_setBGScrollY((unsigned char)scroll_y);
}

/* Each room has only the pictures it needs. The player's come first and are always there. The others
   stay where they are from room to room if they can, and only those that are missing are loaded. */
unsigned char picture_tile[ggs_picture_count];
static unsigned char pictures_held[ggs_picture_slots];   /* 1 more than the picture in each place, or 0 */
static void hold_picture(unsigned char place, unsigned char picture) {
  const ggs_picture_set *set;
  if (picture == GGS_NO_PICTURE) return;
  picture_tile[picture] = place << 2;
#if !ggs_scripts_load_tiles
  if (pictures_held[place] == (unsigned char)(picture + 1)) return;
#endif
  pictures_held[place] = picture + 1;
  set = &ggs_picture_sets[picture >> 5];
  SMS_mapROMBank(set->bank);
  SMS_loadTiles(set->tiles + ((unsigned int)(picture & 31) << 7), SPRITE_TILE_BASE + ((unsigned int)place << 2), 128);
}
void load_pictures(void) {
  unsigned char i;
  const unsigned char *p = here->pictures;
  for (i = 0; i != ggs_pictures_always; i++) hold_picture(i, i);
  for (i = 0; i != here->picture_count; i++) hold_picture(ggs_pictures_always + i, *p++);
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
  look_tile[kind] = picture_tile[ggs_object_frames[ticks]];
}
void find_looks(void) {
  unsigned char kind;
  for (kind = 0; kind != ggs_kind_count; kind++) {
    kind_flags[kind] = ggs_object_kinds[kind].flags;
    kind_touch[kind] = ggs_object_kinds[kind].touch;
    find_look(kind);
  }
}
static void find_next_look(void) {
  unsigned char kind;
  for (kind = ggs_state.ticks & 15; kind < ggs_kind_count; kind += 16) find_look(kind);
}

/* Where the object being drawn is, counted from 15 pixels outside the top left of the view. */
static unsigned char at_x, at_y, at_tile;
#if ggs_has_long && !defined(TARGET_GG)
static unsigned char at_part;                /* only its right half is in the picture */
#endif

static void draw_there(void) {
  unsigned char x = at_x, y = at_y + draw_y;
#ifdef TARGET_GG
  /* The console's picture is wider than what Game Gear shows, so a half that is outside is left out. */
  if (x < 8) { x += draw_x + 8; SMS_addSprite(x, y, (unsigned char)(at_tile + 2)); return; }
  if (x >= VIEW_W + 7) { x += draw_x; SMS_addSprite(x, y, at_tile); return; }
#endif
  x += draw_x;
#if ggs_has_long && !defined(TARGET_GG)
  if (at_part) { SMS_addSprite(x + 8, y, (unsigned char)(at_tile + 2)); return; }
#endif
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
#if ggs_has_long && !defined(TARGET_GG)
  /* At the sides of the picture a byte does not tell which of the two it is. */
  if (long_room && (unsigned char)(at_x + 16) < 48) {
    int x = from_picture(o);
    if (x < -7 || x > 255) return;
    at_part = x < 0;
  } else at_part = 0;
#endif
  p++;
  this_doing = *p;
#if ggs_rest_count
  if (this_doing & GGS_RESTS) return;
#endif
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
    at_tile = picture_tile[ggs_object_frames[this_way]];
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
  for (i = live_count; i; i--, o++) {
    if (!IN_PICTURE(o)) continue;
#if ggs_rest_count
    if (o->doing & GGS_RESTS) continue;
#endif
    if (o->y > ggs_state.y) draw_object(o);
    else *later++ = o;
  }
  return later;
}
#if ggs_hud_count
/* Up to two counts in each top corner, one above the other. Each corner has its own six tiles: a
   picture, tens and units, and the same for the count below, in the pairs that tall sprites use. */
#define HUD_TILE (SPRITE_TILE_BASE + ggs_picture_slots * 4)
#define HUD_BLANK 10
#if ggs_has_long && !defined(TARGET_GG)
#define HUD_LEFT (long_room ? VIEW_X + 12 : VIEW_X + 4)      /* the first 8 pixels are blank there */
#else
#define HUD_LEFT (VIEW_X + 4)
#endif
#define HUD_SLOTS ((ggs_hud_count + 1) & ~1)
static unsigned char hud_shown[HUD_SLOTS];

static void hud_load(unsigned char item, unsigned char column, unsigned char picture) {
  SMS_loadTiles(ggs_hud_tiles + ((unsigned int)picture << 5), HUD_TILE + (item >> 1) * 6 + (column << 1) + (item & 1), 32);
}

void start_hud(void) {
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
  n = (unsigned char)(ggs_picture_slots * 4);
  SMS_addSprite(HUD_LEFT, VIEW_Y + 4, n);
  n += 2;
  SMS_addSprite(HUD_LEFT + 8, VIEW_Y + 4, n);
  n += 2;
  if (hud_wide[0]) SMS_addSprite(HUD_LEFT + 16, VIEW_Y + 4, n);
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

#if ggs_has_side
#define STRIDE (player_walks == 2 || (ggs_state.ticks & 8) ? 1 : 0)       /* in the air the feet are apart */
#else
#define STRIDE ((ggs_state.ticks >> 3) & 1)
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
void draw_player(void) {
  unsigned char x = (unsigned char)(VIEW_X + origin_x + ggs_state.x - camera_x);
  unsigned char y = (unsigned char)(VIEW_Y + origin_y + ggs_state.y - camera_y);
  unsigned char frame = ggs_player_frames[ggs_state.facing * 2 + (player_walks ? STRIDE : 0)];
  unsigned char tile = frame << 2;
  const ggs_object **o, **end;
#if ggs_has_long
  if (long_room) follow_camera();
#endif
#if ggs_rest_count
  lift_objects();
#endif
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
  if (here->crowded && live_count) {
    unsigned char first = ggs_state.ticks % live_count;
    if (PLAYER_VISIBLE) DRAW_PLAYER();
    draw_from(first, live_count - first);
    draw_from(0, first);
    return;
  }
  end = draw_front();
  if (PLAYER_VISIBLE) DRAW_PLAYER();
  for (o = behind; o != end; o++) draw_object(*o);
}
