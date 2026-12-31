/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: music, sounds and saved games. */
#include "ggs_inside.h"

/* ---- Sound */

unsigned char sound_off;              /* the interrupt leaves the third memory slot alone */

#if ggs_has_sound
unsigned char song_bank, sound_bank, song_now = GGS_SILENCE;

/* Called by the interrupt, so that music keeps time while a room loads or words are on screen. */
void sound_frame(void) {
  if (sound_off) return;
  SMS_saveROMBank();
  SMS_mapROMBank(song_bank);
  PSGFrame();
  SMS_mapROMBank(sound_bank);
  PSGSFXFrame();
  SMS_restoreROMBank();
}

void ggs_play_music(unsigned char song) {
  const ggs_song *s = &ggs_songs[song];
  if (song == song_now && PSGGetStatus() == PSG_PLAYING) return;
  sound_off = 1;
  song_now = song;
  song_bank = s->bank;
  if (s->repeats) PSGPlay((void *)s->tune);
  else PSGPlayNoRepeat((void *)s->tune);
  sound_off = 0;
}

void ggs_stop_music(void) {
  sound_off = 1;
  song_now = GGS_SILENCE;
  PSGStop();
  sound_off = 0;
}

void ggs_play_sound(unsigned char sound) {
  const ggs_sound *s = &ggs_sounds[sound];
  sound_off = 1;
  sound_bank = s->bank;
  PSGSFXPlay((void *)s->tune, s->channels);
  sound_off = 0;
}
#endif

/* ---- Saving */

#if ggs_saves
/* Two copies in the cartridge's own memory. Each save replaces the older one and marks it as
   good last of all, so switching off half way through leaves the newer one to go back to. */
typedef struct {
  unsigned int mark;
  unsigned int sum;
  unsigned char turn;                        /* counts up with every save */
  unsigned char room, x, y;
  unsigned char vars[ggs_var_count];
#if ggs_gone_count
  unsigned char gone[ggs_gone_count];
#endif
} save_slot;
#define SLOT(n) ((save_slot *)(SMS_SRAM + ((n) ? (sizeof(save_slot) > 512 ? 1024 : 512) : 0)))
#define NO_SLOT 2
static unsigned int sum_of(const save_slot *s) {
  const unsigned char *p = &s->turn;
  unsigned int n = sizeof(save_slot) - 4, a = 0x5A, b = 0;
  for (; n; n--) { a += *p++; b += a; }
  return a ^ (b << 7) ^ b;
}

/* While this memory is switched in, the music's data is not, so the sound waits. */
static void open_saves(void) { sound_off = 1; SMS_enableSRAM(); }
static void close_saves(void) { SMS_disableSRAM(); sound_off = ggs_state.paused; }

static unsigned char good(unsigned char n) { return SLOT(n)->mark == ggs_save_mark && SLOT(n)->sum == sum_of(SLOT(n)); }

static unsigned char newest(void) {
  unsigned char first = good(0), second = good(1);
  if (first && second) return (unsigned char)(SLOT(1)->turn - SLOT(0)->turn) == 1;
  return first ? 0 : second ? 1 : NO_SLOT;
}

void ggs_save(void) {
  unsigned char last, turn = 0;
  save_slot *s;
  open_saves();
  last = newest();
  if (last != NO_SLOT) turn = SLOT(last)->turn + 1;
  s = SLOT(last == 0);
  s->mark = 0;
  s->turn = turn;
  s->room = ggs_state.room;
  s->x = entry_x;
  s->y = entry_y;
  memcpy(s->vars, ggs_vars, ggs_var_count);
#if ggs_gone_count
  memcpy(s->gone, gone, ggs_gone_count);
#endif
  s->sum = sum_of(s);
  s->mark = ggs_save_mark;
  close_saves();
}

unsigned char ggs_has_save(void) {
  unsigned char n;
  open_saves();
  n = newest();
  close_saves();
  return n != NO_SLOT;
}

unsigned char ggs_load(void) {
  unsigned char n;
  open_saves();
  n = newest();
  if (n != NO_SLOT) {
    memcpy(ggs_vars, SLOT(n)->vars, ggs_var_count);
#if ggs_gone_count
    memcpy(gone, SLOT(n)->gone, ggs_gone_count);
#endif
    ggs_go_to(SLOT(n)->room, SLOT(n)->x, SLOT(n)->y);
  }
  close_saves();
  return n != NO_SLOT;
}

void ggs_erase_save(void) {
  open_saves();
  SLOT(0)->mark = 0;
  SLOT(1)->mark = 0;
  close_saves();
}
#endif
