/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: walls, the player's steps, and objects that slide and walk. */
#include "ggs_inside.h"

unsigned char solid_at(unsigned char px, unsigned char py) {
  return IS_WALL(wall_row[py >> 3][px >> 3]);
}

static unsigned char wall(unsigned char x, unsigned char y) {
  return solid_at(x + BODY_LEFT, y + BODY_TOP) || solid_at(x + BODY_RIGHT, y + BODY_TOP)
      || solid_at(x + BODY_LEFT, y + BODY_BOTTOM) || solid_at(x + BODY_RIGHT, y + BODY_BOTTOM);
}

/* Room for a whole object at this place: no solid tile, exit, or other solid object. */
unsigned char object_fits(unsigned char self, unsigned char x, unsigned char y) {
  unsigned char i, tx = x >> 3, ty = y >> 3, right, below;
  const unsigned char *w;
  const ggs_exit *e = here->exits;
  const ggs_object *o = ggs_objects;
  if (y + 16u > room_h) return 0;
#if ggs_has_long
  if (long_room) {
    if (!stands_on_columns(self, x)) return 0;
    right = (tx + 1) & 31;
    w = wall_row[ty];
    if (IS_WALL(w[tx] | w[right])) return 0;
    w = wall_row[ty + 1];
    if (IS_WALL(w[tx] | w[right])) return 0;
    /* From its place among the columns to that in the level, for the ways out. */
    tx = (camera_left >> 3) + (signed char)(((tx - (unsigned char)(camera_left >> 3) + 8) & 31) - 8);
  } else
#endif
  {
    if (x + 16u > room_w) return 0;
    w = wall_row[ty] + tx;                    /* always on whole tiles */
    if (IS_WALL(w[0] | w[1])) return 0;
    w = wall_row[ty + 1] + tx;
    if (IS_WALL(w[0] | w[1])) return 0;
  }
  /* From here on in single bytes and few steps: a room can hold sixteen objects, and all of this
     has to fit into the frame in which something decides where to go. */
  right = tx + 2;
  below = ty + 2;
  for (i = here->exit_count; i; i--, e++) {   /* an object in a doorway could trap the player */
    if (e->x >= right || e->y >= below) continue;
    if (tx < (unsigned char)(e->x + e->w) && ty < (unsigned char)(e->y + e->h)) return 0;
  }
  right = x + 23;
  below = y + 23;
  for (i = 0; i != live_count; i++, o++) {
    unsigned char ox, oy;
    if ((unsigned char)(right - o->x) >= 47) continue;
    if ((unsigned char)(below - o->y) >= 47) continue;
    ox = o->x;
    oy = o->y;
    if (i == self || o->hidden || !(kind_flags[o->kind] & GGS_SOLID)) continue;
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
void push(unsigned char i, unsigned char way) {
  ggs_object *o = &ggs_objects[i];
  unsigned char x = o->x, y = o->y;
  if (o->steps || !(kind_flags[o->kind] & GGS_PUSHABLE)) return;
  switch (way) {
    case 0: y += 8; break;
    case 1: if (y < 8) return; y -= 8; break;
    case 2: if (x < 8 && !IN_LONG_ROOM) return; x -= 8; break;
    default: x += 8; break;
  }
  if (!object_fits(i, x, y)) return;
  o->way = way;
  o->steps = 8;
}

/* Solid things never step onto the player, who could not get out again. */
#define ON_PLAYER(x, y) (player_shown && NEAR(ggs_state.x, x, 12, 13) && NEAR(ggs_state.y, y, 15, 8))

#if ggs_has_side
/* The player rides on whatever is below, and is lifted by it. Returns 0 if the player would be pressed against something. */
static unsigned char carry(const ggs_object *o) {
  unsigned char x = ggs_state.x, y = ggs_state.y;
  if (!player_shown || !REALLY_NEAR(o)) return 1;
  if (fall >= 0 && y + PLAYER_SIZE == o->y && NEAR(x, o->x, 12, 13)) {
    switch (o->way) {
      case 0: y++; break;
      case 1:
        if (!y || solid_at(x + BODY_LEFT, y + 1) || solid_at(x + BODY_RIGHT, y + 1)) return 0;
        y--;
        break;
      case 2: if (!PLAYER_AT || solid_at(x + BODY_LEFT - 1, y + 2) || solid_at(x + BODY_LEFT - 1, y + 15)) return 1; x--; break;
      default: if (PLAYER_AT + PLAYER_SIZE >= room_w || solid_at(x + BODY_RIGHT + 1, y + 2) || solid_at(x + BODY_RIGHT + 1, y + 15)) return 1; x++; break;
    }
#if ggs_has_long
    if (o->way == 2 && x == 255) ggs_state.page--;
    if (o->way == 3 && !x) ggs_state.page++;
#endif
    ggs_state.x = x;
    ggs_state.y = y;
    return 1;
  }
  /* It may not move into the player either. */
  x = o->x; y = o->y;
  switch (o->way) {
    case 0: y++; break;
    case 1: y--; break;
    case 2: x--; break;
    default: x++; break;
  }
  return !(NEAR(ggs_state.x, x, 12, 13) && NEAR(ggs_state.y, y, 15, 14));
}
#endif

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
#if ggs_has_side
  if (side_view && (kind_flags[o->kind] & GGS_SOLID) && !carry(o)) return;
#endif
#if ggs_has_movers
  if (!IN_SIDE_ROOM && (mover_kind->flags & GGS_SOLID) && ON_PLAYER(x, y) && mover_kind->moves) {
    o->doing &= ~GGS_WALKING;
    return;
  }
#endif
#if ggs_has_long
  if (long_room && (x == 255 && o->way == 2 || !x && o->way == 3)) turn_page(o, o->way);
#endif
  o->x = x;
  o->y = y;
  o->steps--;
}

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
#ifdef TARGET_GG
    /* Whatever wanders about rests while it is well outside the picture, which leaves time for the others.
       The Master System shows whole rooms, and in a long level those far away sleep anyway. */
    if (mover_kind->moves == GGS_MOVES_WANDER && !IN_LONG_ROOM
        && ((unsigned char)(o->x - camera_x + 40) >= VIEW_W + 64 || (unsigned char)(o->y - camera_y + 40) >= VIEW_H + 64)) o->doing &= ~GGS_WALKING;
    else
#endif
    if (play) decide(i);
    else o->doing &= ~GGS_WALKING;
  }
#if ggs_has_side
  if (side_view && o->steps && !o->way && mover_kind->moves != GGS_MOVES_PATH) {   /* it falls */
    slide(o);
    if (o->steps) slide(o);
    return;
  }
#endif
  if (o->steps && !(turn & mover_kind->pace)) slide(o);
}
#endif

#if ggs_has_side
/* On its own, so that rooms seen from above lose no time to it. */
static void drop_crates(void) {
  unsigned char i, count = live_count;
  ggs_object *o = ggs_objects;
  for (i = 0; i != count; i++, o++) {
    if (o->hidden || !(kind_flags[o->kind] & GGS_PUSHABLE)) continue;
#if ggs_has_movers
    mover_kind = &ggs_object_kinds[o->kind];
    if (mover_kind->moves) continue;
#endif
    if (!o->steps && !((ggs_state.ticks + i) & 3)) let_fall(i);
    if (o->steps && !o->way) slide(o);
  }
}
#endif

/* While words are on screen, steps are finished but no new ones begin. */
void move_objects(unsigned char play) {
  unsigned char i, count = live_count;
#if ggs_has_movers
  unsigned char kind = 255;
#endif
  ggs_object *o = ggs_objects;
#if ggs_has_side
  if (side_view) drop_crates();
#endif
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
  for (i = 0; i != live_count; i++, o++) {
    if (!NEAR(x, o->x, 12, 13)) continue;
    if (!NEAR(y, o->y, 15, 8)) continue;
    if (o->hidden || !(kind_flags[o->kind] & GGS_SOLID)) continue;
    push(i, ggs_state.facing);
    return 1;
  }
  return 0;
}

#if ggs_player_steady
void move_player(unsigned int keys) {
  player_walks = 0;
  if (keys & PORT_A_KEY_LEFT) {
    ggs_state.facing = 2; player_walks = 1;
    if (ggs_state.x && !blocked(ggs_state.x - 1, ggs_state.y)) ggs_state.x--;
  } else if (keys & PORT_A_KEY_RIGHT) {
    ggs_state.facing = 3; player_walks = 1;
    if (ggs_state.x + PLAYER_SIZE < room_w && !blocked(ggs_state.x + 1, ggs_state.y)) ggs_state.x++;
  }
  if (keys & PORT_A_KEY_UP) {
    ggs_state.facing = 1; player_walks = 1;
    if (ggs_state.y && !blocked(ggs_state.x, ggs_state.y - 1)) ggs_state.y--;
  } else if (keys & PORT_A_KEY_DOWN) {
    ggs_state.facing = 0; player_walks = 1;
    if (ggs_state.y + PLAYER_SIZE < room_h && !blocked(ggs_state.x, ggs_state.y + 1)) ggs_state.y++;
  }
}
#else
/* The whole step at once if there is room for it, or else a single pixel, up to what is in the way. */
static void step_player(unsigned char way, unsigned char far) {
  unsigned char x, y;
  ggs_state.facing = way;
  player_walks = 1;
  for (; far; far--) {
    x = ggs_state.x;
    y = ggs_state.y;
    switch (way) {
      case 0: if (y + PLAYER_SIZE + far > room_h) continue; y += far; break;
      case 1: if (y < far) continue; y -= far; break;
      case 2: if (x < far) continue; x -= far; break;
      default: if (x + PLAYER_SIZE + far > room_w) continue; x += far; break;
    }
    if (blocked(x, y)) continue;
    ggs_state.x = x;
    ggs_state.y = y;
    return;
  }
}

void move_player(unsigned int keys) {
  unsigned char far = ggs_player_step;
  player_walks = 0;
  if (keys & PORT_A_KEY_LEFT) step_player(2, far);
  else if (keys & PORT_A_KEY_RIGHT) step_player(3, far);
  if (keys & PORT_A_KEY_UP) step_player(1, far);
  else if (keys & PORT_A_KEY_DOWN) step_player(0, far);
}
#endif
