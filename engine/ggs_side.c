/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: rooms seen from the side, where the player jumps and everything without wings falls. */
#include "ggs_inside.h"

#if ggs_has_side
/* Speeds are in sixteenths of a pixel for each frame. */
unsigned char side_view;
signed char fall;                     /* down, or up if it is below 0 */
unsigned char fell_out;               /* the player is at the bottom of the room, with nothing below */
static unsigned char part;            /* sixteenths that have not made a pixel yet */
static unsigned char ground_wait;     /* frames for which the player can still jump after leaving the ground */
static unsigned char press_wait;      /* and for which a press of the button still counts */
#define GRAVITY 4
#define MOST_FALL 64
#define SHORT_JUMP 24                 /* what is left of a jump once the button is let go */
#define BODY_HEAD 2
#define ANY_FLOOR (GGS_WALL | GGS_LEDGE)

void start_side(void) {
  fall = 0;
  part = ground_wait = press_wait = fell_out = 0;
  if (ggs_state.facing < 2) ggs_state.facing = 3;
}

/* Comes after the events, so that a press that did something else is no jump as well. */
void start_jump(void) {
  if (ggs_pressed & ggs_jump_button) press_wait = 6;
  else if (press_wait) press_wait--;
}

/* Whether a row of tiles has a wall or a ledge anywhere across the player. */
static unsigned char row_has(unsigned char y, unsigned char what) {
  unsigned char x = ggs_state.x;
  const unsigned char *w;
  if (y >= room_h) return 0;
  w = wall_row[y >> 3];
  return (w[(unsigned char)(x + BODY_LEFT) >> 3] | w[(unsigned char)(x + 8) >> 3] | w[(unsigned char)(x + BODY_RIGHT) >> 3]) & what;
}

/* The top of the highest solid object whose top is from one place to another, below the player. Returns 255 if there is none. */
static unsigned char top_between(unsigned char from, unsigned char far) {
  const ggs_object *o = ggs_objects;
  unsigned char i, top = 255;
  for (i = live_count; i; i--, o++) {
    if ((unsigned char)(o->y - from) > far) continue;
    if (!NEAR(ggs_state.x, o->x, 12, 13)) continue;
    if (o->hidden || !(kind_flags[o->kind] & GGS_SOLID) || !REALLY_NEAR(o)) continue;
    if (o->y < top) top = o->y;
  }
  return top;
}

static unsigned char side_blocked(unsigned char x, unsigned char way) {
  unsigned char i, y = ggs_state.y, edge = way == 2 ? x + BODY_LEFT : x + BODY_RIGHT;
  const ggs_object *o = ggs_objects;
  if (solid_at(edge, y + BODY_HEAD) || solid_at(edge, y + 9) || solid_at(edge, y + 15)) return 1;
  for (i = 0; i != live_count; i++, o++) {
    if (!NEAR(x, o->x, 12, 13)) continue;
    if (!NEAR(y, o->y, 15, 14)) continue;
    if (o->hidden || !(kind_flags[o->kind] & GGS_SOLID) || !REALLY_NEAR(o)) continue;
    if (ground_wait) push(i, way);
    return 1;
  }
  return 0;
}

static void rise(unsigned char far) {
  unsigned char y = ggs_state.y, to, i;
  const ggs_object *o = ggs_objects;
  if (far > y) { far = y; fall = 0; }
  to = y - far;
  if ((unsigned char)(to + BODY_HEAD) >> 3 != (unsigned char)(y + BODY_HEAD) >> 3 && row_has(to + BODY_HEAD, GGS_WALL)) {
    to = (((unsigned char)(to + BODY_HEAD) >> 3) + 1 << 3) - BODY_HEAD;
    fall = 0;
  }
  for (i = live_count; i; i--, o++) {
    if ((unsigned char)(y + BODY_HEAD - 16 - o->y) >= (unsigned char)(y - to)) continue;
    if (!NEAR(ggs_state.x, o->x, 12, 13)) continue;
    if (o->hidden || !(kind_flags[o->kind] & GGS_SOLID) || !REALLY_NEAR(o)) continue;
    to = o->y + 16 - BODY_HEAD;
    fall = 0;
  }
  ggs_state.y = to;
}

static void drop(unsigned char far) {
  unsigned char y = ggs_state.y, top = top_between(y + PLAYER_SIZE, far), row = (unsigned char)(y + 15 + far) & 0xF8;
  if (row != ((unsigned char)(y + 15) & 0xF8) && row < top && row_has(row, ANY_FLOOR)) top = row;
  if (top != 255) {
    ggs_state.y = top - PLAYER_SIZE;
    fall = 0;
    part = 0;
    return;
  }
  y += far;
  if (y + PLAYER_SIZE >= room_h) { y = room_h - PLAYER_SIZE; fell_out = 1; }
  ggs_state.y = y;
}

void move_side(unsigned int keys) {
  unsigned char far = ggs_player_step, feet = ggs_state.y + PLAYER_SIZE, n, ground = 0;
  player_walks = 0;
  if (keys & PORT_A_KEY_LEFT) {
    ggs_state.facing = 2; player_walks = 1;
    for (; far && PLAYER_AT && !side_blocked(ggs_state.x - 1, 2); far--) {
      if (!ggs_state.x) ggs_state.page--;
      ggs_state.x--;
    }
  } else if (keys & PORT_A_KEY_RIGHT) {
    ggs_state.facing = 3; player_walks = 1;
    for (; far && PLAYER_AT + PLAYER_SIZE < room_w && !side_blocked(ggs_state.x + 1, 3); far--) if (!++ggs_state.x) ggs_state.page++;
  }
  if (fall >= 0) {
    n = feet & 7 ? 0 : row_has(feet, ANY_FLOOR);
    if (n || top_between(feet, 0) != 255) ground = 1;
    if (n == GGS_LEDGE && (ggs_pressed & PORT_A_KEY_DOWN) && top_between(feet, 0) == 255) { ground = 0; ground_wait = 0; ggs_state.y++; }
  }
  if (ground) { fall = 0; part = 0; ground_wait = 5; }
  if (ground_wait) {
    if (press_wait) {
      fall = -ggs_jump_speed;
      press_wait = ground_wait = ground = 0;
#ifdef ggs_jump_sound
      ggs_play_sound(ggs_jump_sound);
#endif
    } else ground_wait--;
  }
  if (ground) return;
  player_walks = 2;
  if (fall < 0) {
    if (!(keys & ggs_jump_button) && fall < -SHORT_JUMP) fall = -SHORT_JUMP;
    part += (unsigned char)-fall;
    n = part >> 4;
    part &= 15;
    if (n) rise(n);
  } else {
    part += (unsigned char)fall;
    n = part >> 4;
    part &= 15;
    if (n) drop(n);
  }
  if (fall < MOST_FALL) fall += GRAVITY;
}

/* Out of the bottom of the room: back to where the player came in, with one less health if there is any. */
void fall_out(void) {
  if (!fell_out) return;
  fell_out = 0;
#if ggs_has_health
  if (ggs_health < 2) { ggs_health = 0; ggs_end_game(); return; }
  ggs_health--;
#endif
  ggs_go_to(ggs_state.room, entry_x, entry_y);
}

#if ggs_has_fights
/* Landing on something that can be beaten is a hit, and the player bounces off. */
unsigned char stomp(unsigned char i) {
  const ggs_object *o = &ggs_objects[i];
  if (fall <= 0 || !ggs_object_kinds[o->kind].strength || ggs_state.y + 8 > o->y) return 0;
  if (!hit(i, 0, 1)) return 0;
  fall = -48;
  part = 0;
  return 1;
}
#endif

/* ---- Things */

#if ggs_has_long
#define CAN_STAND(i, x) stands_on_columns(i, x)
#else
#define CAN_STAND(i, x) 1
#endif

/* What is below a thing at a place: 0 for nothing, 1 for something below a part of it, 2 if it stands on all of it. */
static unsigned char floor_under(unsigned char self, unsigned char x, unsigned char y) {
  unsigned char i, n, row = (y >> 3) + 2;
  const unsigned char *w;
  const ggs_object *o = ggs_objects;
  if (row >= here->height) return 2;
  w = wall_row[row];
  i = x >> 3;
  n = w[i] ? 1 : 0;
  if (w[(unsigned char)(i + 1) & 31]) n++;
  if (n == 2) return 2;
  y += 16;
  for (i = 0; i != live_count; i++, o++) {
    if (o->y != y || i == self || o->hidden) continue;
    if (!NEAR(x, o->x, 15, 16) || !(kind_flags[o->kind] & GGS_SOLID)) continue;
    return 2;
  }
  return n;
}

/* Begins to fall by a tile if nothing is below. */
unsigned char let_fall(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  if (IN_LONG_ROOM && !CAN_STAND(i, o->x)) return 0;
  if (floor_under(i, o->x, o->y) || !object_fits(i, o->x, o->y + 8)) return 0;
  o->way = 0;
  o->steps = 8;
  return 1;
}

#if ggs_has_movers
static unsigned char step_along(unsigned char i, unsigned char way) {
  ggs_object *o = &ggs_objects[i];
  unsigned char x = way == 2 ? o->x - 8 : o->x + 8;
  if (IN_LONG_ROOM) { if (!CAN_STAND(i, x)) return 0; }
  else if (way == 2 && !o->x) return 0;
  return floor_under(i, x, o->y) == 2 && walk(i, way);
}

/* Those that wander go to and fro, and turn at walls and edges. Returns 0 for those that follow a path, which can be in the air. */
unsigned char decide_side(unsigned char i) {
  ggs_object *o = &ggs_objects[i];
  const ggs_object_kind *k = &ggs_object_kinds[o->kind];
  unsigned char moves = k->moves, x = o->x, y = o->y, way;
  if (moves == GGS_MOVES_PATH) return 0;
  if (moves == GGS_MOVES_CHASE || moves == GGS_MOVES_GUARD) {
    unsigned char right = ggs_state.x > x;
    way = right ? ggs_state.x - x : x - ggs_state.x;
#if ggs_has_long
    if (long_room) {
      int far = player_from(o);
      right = far > 0;
      if (!right) far = -far;
      way = far > 255 ? 255 : far;
    }
#endif
    if (player_shown && way >> 3 <= k->sight && NEAR(ggs_state.y, y, 48, 32)) {
      if (!let_fall(i) && way > 7) step_along(i, right ? 3 : 2);
      return 1;
    }
    if (moves == GGS_MOVES_GUARD) return 0;
  }
  if (let_fall(i) || moves != GGS_MOVES_WANDER) return 1;
  way = o->way < 2 ? 3 : o->way;
  if (!step_along(i, way) && !step_along(i, way ^ 1)) o->way = way;
  return 1;
}
#endif
#endif
