/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: what happens when things meet: areas, touching, fights, shots and ways out. */
#include "ggs_inside.h"

/* ---- For events and scripts */

/* The middle of the feet decides where the player is, but it can never reach the first
   column or row, so being pressed against the left or top edge counts as being there. */
static unsigned char foot_x(void) { return PLAYER_AT ? (PLAYER_AT + PLAYER_SIZE / 2) >> 3 : 0; }
static unsigned char foot_y(void) { return ggs_state.y ? (ggs_state.y + 12) >> 3 : 0; }

static unsigned char inside(unsigned char at_x, unsigned char at_y, unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  return at_x >= x && at_x < x + w && at_y >= y && at_y < y + h;
}

unsigned char ggs_player_in(unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  return inside(foot_x(), foot_y(), x, y, w, h);
}

/* An object is on an area when its middle is. */
unsigned char ggs_object_in(unsigned char object, unsigned char x, unsigned char y, unsigned char w, unsigned char h) {
  const ggs_object *o = ggs_object_at(object);
  if (o->hidden) return 0;
#if ggs_has_long
  if (long_room) {
    unsigned char left = ggs_object_column(object);
    return inside(left + 1, (o->y + 8u) >> 3, x, y, w, h) || inside(o->x & 7 ? left + 1 : left, (o->y + 7u) >> 3, x, y, w, h);
  }
#endif
  return inside((o->x + 8u) >> 3, (o->y + 8u) >> 3, x, y, w, h)
      || inside((o->x + 7u) >> 3, (o->y + 7u) >> 3, x, y, w, h);
}

unsigned char ggs_player_faces(unsigned char object) {
  const ggs_object *o = ggs_object_at(object);
  int x = (int)ggs_state.x + PLAYER_SIZE / 2, y = (int)ggs_state.y + 12;
  if (o->hidden) return 0;
#if ggs_has_long
  if (long_room) {                            /* counted from the thing, and then put back beside it */
    unsigned char i = slot_of(object);
    if (i == 255) return 0;
    x = player_from(o) + o->x + PLAYER_SIZE / 2;
  }
#endif
  switch (ggs_state.facing) {
    case 0: y += 12; break;
    case 1: y -= 12; break;
    case 2: x -= 12; break;
    default: x += 12; break;
  }
  return x >= o->x && x < o->x + 16 && y >= o->y && y < o->y + 16;
}

unsigned char ggs_player_touches(unsigned char object) {
  unsigned char i = SLOT_OF(object);
  return i != 255 && touches(i);
}

unsigned char touches(unsigned char object) {
  const ggs_object *o = &ggs_objects[object];
#if ggs_has_side
  if (side_view) {                           /* all of the player is at the same depth as the things */
    if (o->hidden || !REALLY_NEAR(o)) return 0;
    if (kind_flags[o->kind] & GGS_SOLID) return NEAR(ggs_state.x, o->x, 13, 14) && NEAR(ggs_state.y, o->y, 16, 15);
    return NEAR(ggs_state.x, o->x, 9, 10) && NEAR(ggs_state.y, o->y, 12, 13);
  }
#endif
  if (!NEAR(ggs_state.x, o->x, 13, 14) || !NEAR(ggs_state.y, o->y, 16, 9) || o->hidden) return 0;
  if (kind_flags[o->kind] & GGS_SOLID) return 1;
  /* What can be walked through has to be properly met, not just brushed. */
  return NEAR(ggs_state.x, o->x, 9, 10) && NEAR(ggs_state.y, o->y, 12, 5);
}

unsigned char ggs_player_touches_any(unsigned char kind) {
  const ggs_object *o = ggs_objects;
  unsigned char i, count = live_count;
  for (i = 0; i != count; i++, o++) if (o->kind == kind && touches(i)) return 1;
  return 0;
}

#if ggs_counts_kinds
unsigned char ggs_count_kind(unsigned char kind) {
  unsigned char i, n = 0;
  const ggs_object *o = ggs_objects;
  for (i = live_count; i; i--, o++) if (o->kind == kind && !o->hidden) n++;
#if ggs_has_long
  if (long_room) for (i = 0, o = stored; i != here->object_count; i++, o++) if (o->kind == kind && !o->hidden && slot_of(i) == 255) n++;
#endif
  return n;
}
#endif

#define HURT_FRAMES 90

#if ggs_has_fights
/* ---- Fights */

unsigned char ggs_hit_object(unsigned char object, unsigned char way, unsigned char strength) {
  unsigned char i = SLOT_OF(object);
  return i != 255 && hit(i, way, strength);
}

unsigned char hit(unsigned char object, unsigned char way, unsigned char strength) {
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
    unsigned char back = 8 - o->steps, x = o->x, y = o->y;       /* never past a page, which begins where a step does */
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
void fight_objects(void) {
  unsigned char i, n;
  ggs_object *o = ggs_objects;
  const ggs_object_kind *k;
  ggs_beaten = ggs_beaten_kind = 255;
  if (!fighting) return;
  fighting = 0;
  for (i = 0; i != live_count; i++, o++) {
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
      ggs_beaten = THING(i);
      ggs_beaten_kind = o->kind;
#if ggs_gone_count
      if ((k->flags & GGS_STAYS_BEATEN) && !(o->doing & GGS_LEFT)) set_gone(THING(i));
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
    case 2: if (x < speed && !IN_LONG_ROOM) return 0; x -= speed; break;
    default: x += speed; if (!IN_LONG_ROOM && x + 16u > room_w) return 0; break;
  }
#if ggs_has_long
  if (long_room && !ON_COLUMNS(x)) return 0;
#endif
  s->x = x;
  s->y = y;
  return !solid_at(x + 8, y + 8);
}

#if ggs_has_shooters
/* Shots fly on alternate frames, one or two of them in each, and stop at solid things. */
void fly_shots(void) {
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
  for (i = 0; i != live_count; i++, o++) {
    if (!NEAR(x, o->x, 11, 12) || !NEAR(y, o->y, 11, 12)) continue;
    if (i == s->from || o->hidden || !(kind_flags[o->kind] & GGS_SOLID)) continue;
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
  for (i = 0; i != live_count; i++, o++) {
    if (!NEAR(x, o->x, 13, 14)) continue;
    if (!NEAR(y, o->y, 13, 14)) continue;
    if (o->hidden || !REALLY_NEAR(o)) continue;
    if (hit(i, way, ggs_attack_strength) || (kind_flags[o->kind] & GGS_SOLID)) stopped = 1;
  }
  return stopped;
}

void attack_frame(void) {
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
    case 2: if (PLAYER_AT < 14) return; x -= 14; break;
    default: if (x > 240 && !IN_LONG_ROOM) return; x += 14; break;
  }
  weapon_x = x;
  weapon_y = y;
  weapon_shown = 1;
  strike(x, y, way);
#endif
}

/* Comes after the events, so that a press that did something else does not attack as well. */
void start_attack(void) {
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
#if ggs_has_checkpoints
    case GGS_TOUCH_CHECKPOINT: {
      const ggs_object *o = &ggs_objects[i];
      unsigned char x = OBJECT_COLUMN(o), y = o->y >> 3;
      ggs_objects[i].kind = k->leaves == GGS_NO_KIND ? o->kind : k->leaves;
      if (entry_x == x && entry_y == y) return;       /* the player has just come back to it */
      keep_place(x, y);
#if ggs_has_sound
      if (k->sound != GGS_NO_SOUND) ggs_play_sound(k->sound);
#endif
      return;
    }
#endif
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
    if (k->remembered && !(ggs_objects[i].doing & GGS_LEFT)) set_gone(THING(i));   /* that would be what left it */
#endif
  }
#if ggs_has_sound
  if (k->sound != GGS_NO_SOUND) ggs_play_sound(k->sound);
#endif
}

#if ggs_has_side
#define FAR_BELOW 17
#else
#define FAR_BELOW 9
#endif
void touch_objects(void) {
  unsigned char i;
  const ggs_object *o = ggs_objects;
  for (i = 0; i != live_count; i++, o++) {
    if (!NEAR(ggs_state.y, o->y, 16, FAR_BELOW)) continue;       /* most are far away */
    if (!NEAR(ggs_state.x, o->x, 13, 14)) continue;
#if ggs_has_fights
    if (o->doing & GGS_DAZED) continue;
#endif
#if ggs_has_side && ggs_has_fights
    if (side_view && kind_touch[o->kind] == GGS_TOUCH_HURT && touches(i) && stomp(i)) continue;
#endif
    if (ggs_state.hurt && kind_touch[o->kind] == GGS_TOUCH_HURT) continue;
    if (touches(i)) touch(i);
  }
}
#endif

void check_exits(void) {
  unsigned char i, x = foot_x(), y = foot_y();
  const ggs_exit *e = here->exits;
  if (x == feet_x && y == feet_y) return;     /* there was no way out here a frame ago */
  feet_x = x;
  feet_y = y;
  for (i = here->exit_count; i; i--, e++) {
    if (x < e->x || y < e->y) continue;
    if (x >= (unsigned char)(e->x + e->w) || y >= (unsigned char)(e->y + e->h)) continue;
    ggs_go_to(e->room, e->to_x, e->to_y);
    return;
  }
}
