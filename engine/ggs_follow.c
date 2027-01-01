/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: where things go: along a path, about the room, or after the player. */
#include "ggs_inside.h"

#if ggs_finds_ways
/* The way to the player from every place that a thing can stand on, for whatever follows. It spreads
   out from the player's place, a few tiles in each frame, and starts again when it is done. */
#define WAYS_BLOCKED 0x80                    /* no thing fits here */
#define WAYS_WHEN 0x7C                       /* the round in which this place was reached */
static unsigned char ways[32 * 29 + 1];      /* one row and one place more, before the first */
#define WAYS_FIRST 33
static unsigned char *ways_queue[128];
unsigned char ways_now;
static unsigned char ways_head, ways_tail, ways_before, ways_wait;
unsigned char ways_old;               /* a wall has come or gone since they were found */
unsigned char ways_wanted;            /* something here follows the player. If not, all of this is skipped */

void open_ways(void) {
  unsigned char x, y, w = here->width;
  const unsigned char *a = ggs_walls, *b = ggs_walls + w;
  unsigned char *to;
  const ggs_exit *e = here->exits;
  memset(ways, WAYS_BLOCKED, sizeof(ways));
  to = ways + 1 + w;
  for (y = here->height - 1; y; y--) {
    for (x = w - 1; x; x--, a++, b++, to++) if (!a[0] && !a[1] && !b[0] && !b[1]) *to = 0;
    a++; b++; to++;
  }
  for (x = here->exit_count; x; x--, e++) {   /* things keep out of doorways */
    unsigned char left = e->x ? e->x - 1 : 0, wide = e->x + e->w - left;
    for (y = e->y ? e->y - 1 : 0; y != e->y + e->h; y++) memset(ways + 1 + (unsigned int)w * (y + 1) + left, WAYS_BLOCKED, wide);
  }
  ways_head = ways_tail = ways_now = ways_before = ways_wait = ways_old = 0;
}
#endif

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

void find_ways(void) {
  unsigned char n;
  unsigned int at;
  if (!ways_wanted) return;
  if (ways_old) { open_ways(); return; }
  if (ways_head == ways_tail) {
    const ggs_object *o = ggs_objects;
    if (ways_wait) { ways_wait--; return; }
    ways_wait = 8;
    ways_width = here->width;
    ways_before = ways_now;
    ways_now = ways_now == WAYS_WHEN ? 4 : ways_now + 4;
    /* What stands in the way for now counts as reached already, so that nothing goes through it. */
    for (n = live_count; n; n--, o++) {
      unsigned char i;
      if (o->hidden || !(kind_flags[o->kind] & GGS_SOLID)) continue;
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
  for (n = live_count > 4 ? 2 : 5; n && ways_head != ways_tail; n--) {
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
unsigned char walk(unsigned char i, unsigned char way) {
  ggs_object *o = &ggs_objects[i];
  unsigned char x = o->x, y = o->y;
  switch (way) {
    case 0: y += 8; break;
    case 1: if (y < 8) return 0; y -= 8; break;
    case 2: if (x < 8 && !IN_LONG_ROOM) return 0; x -= 8; break;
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
  unsigned char x = OBJECT_COLUMN(o), y = o->y >> 3;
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
  unsigned char way_x, way_y;
  if (!player_shown) return 0;
  if (s->left && (++s)->left) return 0;
  if (NEAR(ggs_state.y, y, 8, 9)) {
    way = ggs_state.x > x ? 3 : 2;
    far = way == 3 ? ggs_state.x - x : x - ggs_state.x;
  } else if (NEAR(ggs_state.x, x, 8, 9)) {
    way = ggs_state.y > y ? 0 : 1;
    far = way ? y - ggs_state.y : ggs_state.y - y;
  } else return 0;
#if ggs_has_long
  if (long_room && way > 1) {
    int away = player_from(o);
    way = away > 0 ? 3 : 2;
    if (away < 0) away = -away;
    if (away > 232) return 0;
    far = away;
  }
#endif
  far >>= 3;
  if (far > k->sight) return 0;
  way_x = x + 8;
  way_y = y + 8;
  for (; far; far--) {
    switch (way) {
      case 0: way_y += 8; break;
      case 1: way_y -= 8; break;
      case 2: way_x -= 8; break;
      default: way_x += 8; break;
    }
    if (solid_at(way_x, way_y)) return 0;
  }
  o->way = way;
  s->x = x; s->y = y; s->way = way;
  s->left = 90;
  s->tile = picture_tile[k->shot];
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
  const ggs_placed *p = &here->objects[THING(i)];
  unsigned char tx = p->x, ty = p->y;
  if (!p->stops) return;
  if (o->stop < p->stops) {
    tx = p->path[(unsigned char)(o->stop << 1)];
    ty = p->path[(unsigned char)(o->stop << 1) + 1];
  }
  if (tx == OBJECT_COLUMN(o) && ty == o->y >> 3) {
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
void decide(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  o->doing &= ~GGS_WALKING;
  if (o->doing & GGS_STILL) return;
#if ggs_has_long
  if (long_room && !stands_on_columns(i, o->x)) return;   /* the walls beside it are not there yet */
#endif
#if ggs_has_shooters
  if (k->shot != GGS_NO_SHOT && !reload[i] && shoot(i)) return;
#endif
#if ggs_has_side
  if (side_view && decide_side(i)) return;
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
    case GGS_MOVES_GUARD: if (!IN_SIDE_ROOM && follow(i, k->sight)) break;   /* or else its path */
#endif
    case GGS_MOVES_PATH: walk_path(i); break;
  }
}
#endif
