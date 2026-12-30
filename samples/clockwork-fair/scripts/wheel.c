/* The big wheel, at the end of the game. */
#include "ggs.h"

/* One quarter of the wheel is drawn, in two positions. The other quarters are its mirror images. */
static const unsigned int views[2][9] = {
  { TILE_INDOORS_WHEEL_A1, TILE_INDOORS_WHEEL_A2, TILE_INDOORS_WHEEL_A3,
    TILE_INDOORS_WHEEL_A4, TILE_INDOORS_WHEEL_A5, TILE_INDOORS_WHEEL_A6,
    TILE_INDOORS_WHEEL_A7, TILE_INDOORS_WHEEL_A8, TILE_INDOORS_WHEEL_A9 },
  { TILE_INDOORS_WHEEL_B1, TILE_INDOORS_WHEEL_B2, TILE_INDOORS_WHEEL_B3,
    TILE_INDOORS_WHEEL_B4, TILE_INDOORS_WHEEL_B5, TILE_INDOORS_WHEEL_B6,
    TILE_INDOORS_WHEEL_B7, TILE_INDOORS_WHEEL_B8, TILE_INDOORS_WHEEL_B9 },
};

static void draw(unsigned char view) {
  unsigned char x, y;
  for (y = 0; y != 3; y++)
    for (x = 0; x != 3; x++) {
      unsigned int tile = views[view][y * 3 + x];
      ggs_set_tile(9 + x, 9 + y, tile, 1);
      ggs_set_tile(14 - x, 9 + y, tile ^ TILE_FLIPPED_X, 1);
      ggs_set_tile(9 + x, 14 - y, tile ^ TILE_FLIPPED_Y, 1);
      ggs_set_tile(14 - x, 14 - y, tile ^ TILE_FLIPPED_X ^ TILE_FLIPPED_Y, 1);
    }
}

/* Paper falls on any piece of open floor. */
static void confetti(void) {
  unsigned char x = 1 + ggs_random() % 22, y = 3 + ggs_random() % 18;
  if (!ggs_is_solid(x, y)) ggs_set_tile(x, y, TILE_INDOORS_CONFETTI, 0);
}

/* Slowly at first, then faster. */
void turn_wheel(void) {
  unsigned char i, n, pause = 24;
  for (i = 0; i != 32; i++) {
    draw(i & 1);
    if (!(i & 3)) ggs_play_sound(SOUND_BLIP);
    for (n = 0; n != 4; n++) confetti();
    ggs_wait(pause);
    if (pause > 6) pause -= 2;
  }
}
