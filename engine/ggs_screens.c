/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: the title, game over and ending, and chapter screens. This part is in a bank of its own. */
#include "ggs_inside.h"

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
void run_screen(void) {
  unsigned char index = screen_now;
  const ggs_screen *s = &ggs_screens[index];
  const ggs_tileset *set;
  unsigned char i, count = 0, chosen = 0, wait = 30, redraw = 1, width, n;
  unsigned char back_room = ggs_state.room, back_x = entry_x, back_y = entry_y;

  player_shown = 0;
  ggs_state.screen = index + 1;
  open_room(s->room, 0, 0, s->music);
  set = &ggs_tilesets[here->tileset];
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
   leaves the top bits of the map alone, so two of them remember which tiles are solid. */
#define WALL_SHIFT 5                          /* of the upper byte: two bits, for walls and for ledges */
static unsigned int under_card[ggs_card_cells];
static ggs_object objects_before[GGS_MAX_OBJECTS];
#if ggs_has_fights
static fight_t fight_before;
#endif

void run_card(void) {
  const ggs_screen *s = &ggs_screens[screen_now];
  unsigned char back = ggs_state.room, x = ggs_state.x, y = ggs_state.y, hurt = ggs_state.hurt, row;
  unsigned int cells = (unsigned int)here->width * here->height, i;
  unsigned int *map = under_card;
#if ggs_has_long
  unsigned char page = ggs_state.page, was_long = long_room;
#endif
#if ggs_has_sound
  unsigned char song = song_now;
#endif

#if ggs_fades
  fade_out();
#endif
  SMS_displayOff();
  screen_dark = 1;
#if ggs_rest_count
  end_rests();                                /* so that the map is that of the room alone */
#endif
#if ggs_has_long
  if (was_long) keep_long((unsigned char *)under_card);
  else {
#endif
  for (row = 0; row != here->height; row++, map += here->width) SMS_saveTileMapArea(0, row, map, here->width, 1);
  for (i = 0; i != cells; i++) under_card[i] = under_card[i] & 0x1FFF | (unsigned int)ggs_walls[i] << 8 + WALL_SHIFT;
#if ggs_has_long
  }
#endif
  memcpy(objects_before, ggs_objects, sizeof(ggs_objects));
#if ggs_has_fights
  fight_before = fight;
#endif

  run_screen();
  ggs_state.room = back;
#if ggs_has_entries
  if (s->entry_count && s->entries[entry_chosen].goes != GGS_ENTRY_ON) {
    const ggs_entry *e = &s->entries[entry_chosen];
    if (e->goes == GGS_ENTRY_TITLE) ggs_show_title();
    else ggs_go_to(e->room, e->x, e->y);
    card_left = 1;
    return;
  }
#endif
  card_left = 0;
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
#if ggs_has_long
  if (was_long) {
    ggs_state.page = page;
    bring_long((const unsigned char *)under_card);
    return;
  }
#endif
  memcpy(ggs_objects, objects_before, sizeof(ggs_objects));
#if ggs_has_fights
  fight = fight_before;
#endif
  for (i = 0; i != cells; i++) {
    ggs_walls[i] = (unsigned char)(under_card[i] >> 8) >> WALL_SHIFT;
    under_card[i] &= 0x1FFF;
  }
#if ggs_finds_ways
  if (ways_wanted) open_ways();
#endif
  for (row = 0, map = under_card; row != here->height; row++, map += here->width) SMS_loadTileMap(0, row, map, here->width << 1);
}
#endif
