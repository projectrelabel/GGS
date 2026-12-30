/* The nine lights in the arcade. Each press changes a light and the ones beside it. */
#include "ggs.h"

static unsigned char lit[9];

/* A light is four tiles: one drawn tile and its mirror images. */
static void draw(unsigned char n) {
  unsigned char x = 7 + (n % 3) * 2, y = 7 + (n / 3) * 2;
  unsigned int tile = lit[n] ? TILE_INDOORS_LIGHT_ON : TILE_INDOORS_LIGHT;
  ggs_set_tile(x, y, tile, 0);
  ggs_set_tile(x + 1, y, tile ^ TILE_FLIPPED_X, 0);
  ggs_set_tile(x, y + 1, tile ^ TILE_FLIPPED_Y, 0);
  ggs_set_tile(x + 1, y + 1, tile ^ TILE_FLIPPED_X ^ TILE_FLIPPED_Y, 0);
}

static void change(unsigned char n) {
  lit[n] ^= 1;
  if (n % 3) lit[n - 1] ^= 1;
  if (n % 3 != 2) lit[n + 1] ^= 1;
  if (n > 2) lit[n - 3] ^= 1;
  if (n < 6) lit[n + 3] ^= 1;
}

/* Run this when the room starts. The same three presses that mix up the lights also solve them. */
void start_lights(void) {
  unsigned char i;
  for (i = 0; i != 9; i++) lit[i] = 1;
  if (!VAR_LIGHTS_WON) {
    change(0);
    change(4);
    change(8);
  }
  for (i = 0; i != 9; i++) draw(i);
}

/* Run this when the player presses button 1 on the lights. */
void press_light(void) {
  unsigned char i, count = 0;
  /* The middle of the player's feet, counted in lights from the corner of the first one. */
  change((ggs_state.y + 12 - 56) / 16 * 3 + (ggs_state.x + 8 - 56) / 16);
  ggs_play_sound(SOUND_BLIP);
  for (i = 0; i != 9; i++) {
    draw(i);
    count += lit[i];
  }
  if (count == 9) VAR_LIGHTS_WON = 1;
}
