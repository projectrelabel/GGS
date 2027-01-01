/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: words on screen, and scenes in which things walk or the picture moves. */
#include "ggs_inside.h"

/* Objects finish sliding, but the player stands still. */
void idle_frame(void) {
  player_walks = 0;
  move_objects(0);
  place_camera();
  draw_player();
  frame();
}

#if ggs_walks_player
void ggs_walk_player(unsigned char to, unsigned char y) {
  unsigned int x = (unsigned int)to << 3;
  y <<= 3;
  while (PLAYER_AT != x || ggs_state.y != y) {
    if (PLAYER_AT < x) { ggs_state.facing = 3; if (!++ggs_state.x) ggs_state.page++; }
    else if (PLAYER_AT > x) { ggs_state.facing = 2; if (!ggs_state.x--) ggs_state.page--; }
    else if (ggs_state.y < y) { ggs_state.facing = 0; ggs_state.y++; }
    else { ggs_state.facing = 1; ggs_state.y--; }
    move_objects(0);
    player_walks = 1;
    place_camera();
    draw_player();
    frame();
  }
  idle_frame();
}
#endif

#if ggs_walks_objects
void ggs_walk_object(unsigned char object, unsigned char x, unsigned char y) {
  ggs_object *o;
#if ggs_has_long
  if (long_room && slot_of(object) == 255) {  /* it is far away, so nobody sees it walk */
    ggs_move_object(object, x, y);
    return;
  }
#endif
  o = ggs_object_at(object);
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
    player_walks = 0;
    place_camera();
    draw_player();
    frame();
  }
  o->doing &= ~GGS_WALKING;
  idle_frame();
}
#endif

#if ggs_looks
#if ggs_has_long
#define PICTURE_LEFT (long_room ? camera_left : camera_x)
#else
#define PICTURE_LEFT camera_x
#endif
static unsigned int towards(unsigned int from, unsigned int to) {
  if (from < to) return to - from > 2 ? from + 2 : to;
  return from - to > 2 ? from - 2 : to;
}
static void pan(void) {
  unsigned char y, there;
  unsigned int x;
  do {
    x = PICTURE_LEFT;
    y = camera_y;
    player_walks = 0;
    move_objects(0);
    place_camera();
    x = towards(x, PICTURE_LEFT);
    y = towards(y, camera_y);
    there = x == PICTURE_LEFT && y == camera_y;
#if ggs_has_long
    camera_left = x;
    if (long_room) follow_camera();
#endif
    camera_x = x;
    camera_y = y;
    draw_player();
    frame();
  } while (!there);
}
void ggs_look_at(unsigned char x, unsigned char y) {
  look_x = x;
  look_y = y;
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
  SMS_saveROMBank();
  SMS_mapROMBank(bank);
  strcpy(fetched, words);
  SMS_restoreROMBank();
  return fetched;
}
#if ggs_asks
static char fetched_answers[ggs_longest_answers];
const char *ggs_fetch_answers(unsigned char bank, const char *answers) {
  SMS_saveROMBank();
  SMS_mapROMBank(bank);
  strcpy(fetched_answers, answers);
  SMS_restoreROMBank();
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

unsigned int letter_tile(char c) {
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
  unsigned char n, i, empty, colour = ggs_tilesets[here->tileset].behind;
  SMS_saveROMBank();
  for (n = 0; n != 4; n++, from += 32) {
    SMS_mapROMBank(ggs_portrait_bank);
    memcpy(rows, from, 32);
    SMS_restoreROMBank();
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
