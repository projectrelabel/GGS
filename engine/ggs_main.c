/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: starting, the order of things in a frame, and what events and scripts can change. */
#include "ggs_inside.h"

ggs_state_t ggs_state;
ggs_object ggs_objects[GGS_MAX_OBJECTS];

const ggs_room *here;
unsigned int room_w, room_h;          /* pixels */
unsigned int origin_x, origin_y;      /* centring inside the view */
unsigned char camera_x, camera_y;
unsigned char player_walks;
unsigned char ggs_walls[32 * 28];            /* a copy, so that events can change it */
unsigned char *wall_row[28];
unsigned char live_count;
unsigned char kind_flags[ggs_kind_count], kind_touch[ggs_kind_count];
unsigned char screen_dark = 1;               /* the picture is off while a room loads */

unsigned char ggs_leaving;
unsigned int ggs_pressed;
unsigned char next_room, next_x, next_y;
unsigned int random_state = 0xACE1;
unsigned char entry_x, entry_y;       /* where the player came into this room */
unsigned char player_shown = 1;

/* The game as it was when the player came into this room, for trying again. */
unsigned char vars_before[ggs_var_count];
#if ggs_gone_count
unsigned char gone[ggs_gone_count];   /* a bit for each object of the game */
unsigned char gone_before[ggs_gone_count];
#endif
#if ggs_screen_count
unsigned char next_screen = GGS_NO_SCREEN;
#endif

#if ggs_has_fights
fight_t fight;
unsigned char fighting;               /* whether any of them was hit a moment ago */
unsigned char ggs_beaten = 255, ggs_beaten_kind = 255;
#endif

#if ggs_has_shots
ggs_shot shots[SHOTS];
#if ggs_has_shooters
unsigned char reload[GGS_MAX_OBJECTS];   /* turns, of eight frames, until it can shoot again */
#endif
#endif

#if ggs_has_attack
unsigned char swing;                  /* frames left of an attack */
#if !ggs_attack_throws
unsigned char weapon_x, weapon_y, weapon_shown;
#endif
#endif

/* Events, scripts and screens are kept in banks, because the first 32 KB are soon full. While they run,
   their bank is in the third slot. So everything else that uses the slot has to put back what was there. */
void ggs_far(unsigned char bank, void (*run)(void)) {
  SMS_saveROMBank();
  SMS_mapROMBank(bank);
  run();
  SMS_restoreROMBank();
}

#if ggs_screen_count
unsigned char screen_now, card_left;
static void show_screen(unsigned char screen) {
  screen_now = screen;
  ggs_far(GGS_BANK(ggs_bank_of_screens), run_screen);
}
#if ggs_card_count
unsigned char ggs_show_card(unsigned char card) {
  screen_now = ggs_first_card + card;
  ggs_far(GGS_BANK(ggs_bank_of_screens), run_card);
  return card_left;
}
#endif
#endif

#if !ggs_has_long
ggs_object *ggs_object_at(unsigned char object) { return &ggs_objects[object]; }
unsigned char ggs_object_column(unsigned char object) { return ggs_objects[object].x >> 3; }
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
  ggs_object *o = ggs_object_at(object);
  if (moves) o->doing &= ~GGS_STILL;
  else o->doing |= GGS_STILL;
}

void new_game(void) {
  memcpy(ggs_vars, ggs_var_starts, ggs_var_count);
#if ggs_gone_count
  memset(gone, 0, ggs_gone_count);
#endif
  ggs_go_to(ggs_start_room, ggs_start_x, ggs_start_y);
}

/* Back to where the player came into this room, with everything as it was then but full health. */
void try_again(void) {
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

/* From where the player came in, or from the last checkpoint. */
void ggs_restart_room(void) { ggs_go_to(ggs_state.room, entry_x, entry_y); }

void ggs_set_tile(unsigned char x, unsigned char y, unsigned int tile, unsigned char is_solid) {
  if (x >= here->width || y >= here->height) return;
#if ggs_has_long
  if (long_room) {
    if (!change_column(x, y, tile, is_solid)) return;
    x &= 31;
  }
#endif
#if ggs_rest_count
  if (!change_under_rest(x, y, tile))
#endif
  SMS_setTileatXY(x, y, tile);
  wall_row[y][x] = is_solid;
#if ggs_finds_ways
  ways_old = 1;
#endif
}

unsigned char ggs_is_solid(unsigned char x, unsigned char y) {
  if (x >= here->width || y >= here->height) return 1;
#if ggs_has_long
  if (long_room) {                            /* it may be far from what the console has now */
    unsigned int n;
    if (ON_COLUMNS(x << 3) && (unsigned char)(x - PLAYER_COLUMN + 16) < 32) return IS_WALL(wall_row[y][x & 31]);
    SMS_saveROMBank();
    SMS_mapROMBank(here->bank);
    n = here->map[(unsigned int)x * here->height + y];
    SMS_restoreROMBank();
    return IS_WALL((unsigned char)(n >> 8) >> 5);
  }
#endif
  return IS_WALL(wall_row[y][x]);
}

void ggs_move_object(unsigned char object, unsigned char x, unsigned char y) {
  ggs_object *o = ggs_object_at(object);
  o->x = x << 3;
  o->y = y << 3;
  o->steps = 0;
#if ggs_has_long
  if (long_room) { place_thing(object, x); wake_things(); }
#endif
}

void ggs_show_object(unsigned char object, unsigned char shown) {
  ggs_object *o = ggs_object_at(object);
#if ggs_has_fights
  if (shown && o->hidden && (o->doing & GGS_LEFT)) {   /* it is back as it was, not as what it left */
    o->kind = here->objects[object].kind;
    o->doing &= ~GGS_LEFT;
  }
#endif
  o->hidden = !shown;
#if ggs_has_long
  if (long_room) wake_things();
#endif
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
        show_screen(screen);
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
        DIM_BG_PALETTE(ggs_tilesets[here->tileset].palette);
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
#endif
#if ggs_has_side
    if (side_view) {
#if ggs_has_long && ggs_looks
      if (!long_room || !looking)             /* the walls round the player may not be there */
#endif
      move_side(SMS_getKeysStatus());
    }
    else
#endif
#if ggs_has_attack && !ggs_attack_throws
    move_player(swing ? 0 : SMS_getKeysStatus());   /* both feet on the ground */
#else
    move_player(SMS_getKeysStatus());
#endif
    check_exits();
#if ggs_has_side
    if (side_view && !ggs_leaving) fall_out();
#endif
    if (!ggs_leaving) ggs_events_frame();
#if ggs_has_touch
    if (!ggs_leaving) touch_objects();
#endif
#if ggs_has_health
    if (!ggs_health && !ggs_leaving) ggs_end_game();
#endif
#if ggs_has_side
    if (!ggs_leaving && side_view) start_jump();
#endif
#if ggs_has_attack
    if (!ggs_leaving) start_attack();
#endif
    if (ggs_leaving) continue;
#if ggs_rest_count
    rest_objects();
#endif
    place_camera();
    draw_player();
    /* For the speed meter. The work began as line 192 was reached, and may take until it comes round again. */
    ggs_state.line = SMS_getVCount();
  }
}
