/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: long levels. The console's screen map has 32 columns, and so have the walls that the engine
   keeps. In a long level both go round: each new column replaces the one that is furthest behind. All places
   stay single bytes that start again every 256 pixels, and a page beside each says how often they did. So the
   rest of the engine works as in any other room, as long as it only compares what is near. */
#include "ggs_inside.h"

#if ggs_has_long
unsigned char long_room;
unsigned char ring_px;                        /* where the columns begin, in pixels that go round */
static unsigned char ring_left;               /* the same in tiles, counted from the start of the level */
unsigned int camera_left;                     /* where the picture begins, in pixels from the start of the level */
static unsigned char seen_left;               /* the column of the picture for which things were last woken */

/* Things near the picture are in ggs_objects. The others sleep here, where nothing has to look at them. */
unsigned char pages[GGS_MAX_OBJECTS], who[GGS_MAX_OBJECTS];
ggs_object stored[ggs_long_objects];
unsigned char stored_page[ggs_long_objects];
static unsigned char slot_now[ggs_long_objects];
#define ASLEEP 255

/* Tiles that an event changed, for when their column comes back. */
#define MOST_CHANGES 32
typedef struct { unsigned char x, y; unsigned int tile; } change_t;
static change_t changes[MOST_CHANGES];
static unsigned char change_count;

static unsigned int column[28];
static unsigned char column_waits = 255;      /* where this column has to go in the screen map, or 255 */

/* How far into the level something is, in pixels. */
#define PLAYER_AT ((unsigned int)ggs_state.page << 8 | ggs_state.x)
#define OBJECT_AT(i) ((unsigned int)pages[i] << 8 | ggs_objects[i].x)

int player_from(const ggs_object *o) {
  unsigned char i = o - ggs_objects;
  return (int)PLAYER_AT - (int)OBJECT_AT(i);
}

int from_picture(const ggs_object *o) {
  unsigned char i = o - ggs_objects;
  return (int)OBJECT_AT(i) - (int)camera_left;
}

unsigned char column_of(const ggs_object *o) {
  unsigned char i = o - ggs_objects;
  return OBJECT_AT(i) >> 3;
}

/* Whether both columns that a thing would stand in, if it were at x, are among those the console has. Pixels go round
   after 32 columns, and a thing can be awake a little outside of them, so this has to be counted in columns of the level. */
unsigned char stands_on_columns(unsigned char i, unsigned char x) {
  unsigned char now = ggs_objects[i].x;
  return (unsigned char)((unsigned char)(OBJECT_AT(i) >> 3) + (unsigned char)((signed char)((x & 0xF8) - (now & 0xF8)) >> 3) - ring_left) < 31;
}

/* Called when a place went round, which is seldom. */
void turn_page(const ggs_object *o, unsigned char way) {
  unsigned char i = o - ggs_objects;
  if (way == 2) pages[i]--; else pages[i]++;
}

/* ---- The columns */

/* Copies a column of the level to where the walls are, and keeps its tiles for when the screen is not being drawn. */
static void fetch_column(unsigned char x) {
  const unsigned int *from = here->map + (unsigned int)x * here->height;
  unsigned int *to = column;
  unsigned char *wall = ggs_walls + (x & 31);
  const change_t *c = changes;
  unsigned char y;
  unsigned int n;
  SMS_saveROMBank();
  SMS_mapROMBank(here->bank);
  for (y = here->height; y; y--) {
    n = *from++;
    *to++ = n;
    *wall = (unsigned char)(n >> 8) >> 5;
    wall += 32;
  }
  SMS_restoreROMBank();
  for (y = change_count; y; y--, c++) {
    if (c->x != x) continue;
    column[c->y] = c->tile;
    ggs_walls[((unsigned int)c->y << 5) + (x & 31)] = (unsigned char)(c->tile >> 8) >> 5;
  }
  column_waits = x & 31;
}

/* Comes while the screen is not being drawn. */
void put_column(void) {
  if (column_waits == 255) return;
  SMS_loadTileMapColumn(column_waits, 0, column, here->height);
  column_waits = 255;
}

/* Where the columns should begin, for the picture to be inside them. */
static unsigned char best_left(void) {
  unsigned char most = here->width - 32;
#ifdef TARGET_GG
  unsigned char left = camera_left >> 3;
  left = left < 6 ? 0 : left - 6;
#else
  /* All 32 are in the picture. With a part of a column at each side it would take 33, but the console
     can leave the first 8 pixels blank, and there one is exchanged for the other. */
  unsigned char left = (camera_left + 7) >> 3;
#endif
  return left > most ? most : left;
}

void fill_columns(void) {
  unsigned char i;
  ring_left = best_left();
  ring_px = ring_left << 3;
  for (i = 0; i != 32; i++) { fetch_column(ring_left + i); put_column(); }
}

/* ---- Things */

static void wake(unsigned char id) {
  unsigned char i = live_count;
  if (i == GGS_MAX_OBJECTS) return;           /* when something else leaves, its turn comes */
  live_count++;
  ggs_objects[i] = stored[id];
  pages[i] = stored_page[id];
  who[i] = id;
  slot_now[id] = i;
#if ggs_has_fights
  fight.hits[i] = fight.daze[i] = fight.knock[i] = 0;
#endif
#if ggs_has_shooters
  reload[i] = 4;
#endif
}

static void put_to_sleep(unsigned char i) {
  unsigned char id = who[i], last = live_count - 1;
#if ggs_has_shooters
  ggs_shot *s;
#endif
  stored[id] = ggs_objects[i];
  stored[id].doing &= ~GGS_WALKING;
  stored_page[id] = pages[i];
  slot_now[id] = ASLEEP;
  live_count = last;
#if ggs_has_shooters
  for (s = shots + 1; s != shots + SHOTS; s++) {
    if (s->from == i) s->left = 0;
    else if (s->from == last) s->from = i;
  }
#endif
  if (i != last) {                            /* the last one moves into the gap */
    ggs_objects[i] = ggs_objects[last];
    pages[i] = pages[last];
    who[i] = who[last];
    slot_now[who[i]] = i;
#if ggs_has_fights
    fight.hits[i] = fight.hits[last];
    fight.daze[i] = fight.daze[last];
    fight.knock[i] = fight.knock[last];
#endif
#if ggs_has_shooters
    reload[i] = reload[last];
#endif
  }
  ggs_objects[last].hidden = 1;
}

/* Things wake before they can be seen, and sleep a little further out, so that none goes to and fro. */
#ifdef TARGET_GG
#define WAKE_LEFT 6
#define WAKE_WIDE 32
#else
#define WAKE_LEFT 2
#define WAKE_WIDE 35
#endif
void wake_things(void) {
  unsigned char i, left = (camera_left >> 3) - WAKE_LEFT, *page = stored_page;
  const ggs_object *o;
  seen_left = camera_left >> 3;
  for (i = live_count; i--;) {
    o = &ggs_objects[i];
    if (o->steps) continue;
#if ggs_has_fights
    if (fight.daze[i]) continue;
#endif
    if (o->hidden || (unsigned char)(column_of(o) + 1 - left) >= WAKE_WIDE + 2) put_to_sleep(i);
  }
  for (i = 0, o = stored; i != here->object_count; i++, o++, page++) {
    if (o->hidden) continue;
    if ((unsigned char)((unsigned char)(*page << 5 | o->x >> 3) - left) >= WAKE_WIDE) continue;
    if (slot_now[i] == ASLEEP) wake(i);
  }
}

/* As the level opens: everything is where the project has it, and asleep. */
void start_long(void) {
  const ggs_placed *p = here->objects;
  ggs_object *o = stored;
  unsigned char i;
  live_count = 0;
  change_count = 0;
  column_waits = 255;
  memset(stored, 0, sizeof(stored));
  for (i = 0; i != here->object_count; i++, p++, o++) {
    o->kind = p->kind;
    o->x = p->x << 3;
    o->y = p->y << 3;
    stored_page[i] = p->x >> 5;
    slot_now[i] = ASLEEP;
  }
}

/* Comes after the camera has moved. A player who walks needs a column every few frames at most. If a script
   has put the player somewhere else, all of them are fetched at once. */
void follow_camera(void) {
  unsigned char want = best_left(), x = want - ring_left;
  if (x) {
    if (x > 4 && x < 252) {
      SMS_displayOff();
      fill_columns();
      screen_dark = 1;
    } else if (column_waits == 255) {
      if (x < 128) { ring_left++; x = ring_left + 31; }
      else { ring_left--; x = ring_left; }
      ring_px = ring_left << 3;
      fetch_column(x);
    }
  }
  if ((unsigned char)(camera_left >> 3) != seen_left) wake_things();
}

#if ggs_card_count
/* A chapter screen can show another long level, so everything about this one is put where the screen keeps its map. */
void keep_long(unsigned char *to) {
  while (live_count) put_to_sleep(live_count - 1);
  memcpy(to, stored, sizeof(stored));
  memcpy(to + sizeof(stored), stored_page, sizeof(stored_page));
  to += sizeof(stored) + sizeof(stored_page);
  *to++ = change_count;
  memcpy(to, changes, sizeof(changes));
}

void bring_long(const unsigned char *from) {
  while (live_count) put_to_sleep(live_count - 1);
  memcpy(stored, from, sizeof(stored));
  memcpy(stored_page, from + sizeof(stored), sizeof(stored_page));
  from += sizeof(stored) + sizeof(stored_page);
  change_count = *from++;
  memcpy(changes, from, sizeof(changes));
  place_camera();
  fill_columns();
  wake_things();
}
#endif

/* ---- For events and scripts, which number things as the project does */

unsigned char slot_of(unsigned char id) { return long_room ? slot_now[id] : id; }

ggs_object *ggs_object_at(unsigned char id) {
  unsigned char i = slot_of(id);
  return i == ASLEEP ? &stored[id] : &ggs_objects[i];
}

/* Puts something at a place in tiles, awake or not. */
void place_thing(unsigned char id, unsigned char x) {
  unsigned char i = slot_of(id);
  if (i == ASLEEP) stored_page[id] = x >> 5; else pages[i] = x >> 5;
}

unsigned char ggs_object_column(unsigned char id) {
  unsigned char i = slot_of(id);
  if (i == ASLEEP) return stored_page[id] << 5 | stored[id].x >> 3;
  return column_of(&ggs_objects[i]);
}

/* Returns 1 if the column is one of those the console has now. */
unsigned char change_column(unsigned char x, unsigned char y, unsigned int tile, unsigned char solid) {
  change_t *c = changes;
  unsigned char i;
  for (i = change_count; i; i--, c++) if (c->x == x && c->y == y) break;
  if (!i && change_count == MOST_CHANGES) { c = changes; }     /* the first ones are forgotten */
  else if (!i) change_count++;
  c->x = x;
  c->y = y;
  c->tile = tile & 0x1FFF | (unsigned int)solid << 13;
  if ((unsigned char)(x - ring_left) >= 32) return 0;
  if (column_waits == (x & 31)) column[y] = c->tile;
  return 1;
}
#endif
