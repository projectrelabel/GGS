/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: what its parts share. Scripts use ggs.h instead. The engine runs unchanged on Game Gear
   and Master System; only the visible window differs. It is in several parts so that they can be
   compiled side by side, and so that a change to a game compiles only those that it matters to. */
#ifndef GGS_INSIDE_H
#define GGS_INSIDE_H
/* What a game does not use is left out by comparing constants, which is no mistake. */
#pragma disable_warning 110
#pragma disable_warning 126
#include <string.h>
#include "ggs.h"
#include "PSGlib.h"

/* These names are the engine's own. With this in front, a script can use the same ones. */
#define here ggs__here
#define room_w ggs__room_w
#define room_h ggs__room_h
#define origin_x ggs__origin_x
#define origin_y ggs__origin_y
#define camera_x ggs__camera_x
#define camera_y ggs__camera_y
#define player_walks ggs__player_walks
#define screen_dark ggs__screen_dark
#define next_room ggs__next_room
#define next_x ggs__next_x
#define next_y ggs__next_y
#define next_screen ggs__next_screen
#define random_state ggs__random_state
#define entry_x ggs__entry_x
#define entry_y ggs__entry_y
#define player_shown ggs__player_shown
#define vars_before ggs__vars_before
#define gone ggs__gone
#define gone_before ggs__gone_before
#define fight ggs__fight
#define fighting ggs__fighting
#define shots ggs__shots
#define reload ggs__reload
#define swing ggs__swing
#define weapon_x ggs__weapon_x
#define weapon_y ggs__weapon_y
#define weapon_shown ggs__weapon_shown
#define sound_off ggs__sound_off
#define song_now ggs__song_now
#define shade ggs__shade
#define feet_x ggs__feet_x
#define feet_y ggs__feet_y
#define looking ggs__looking
#define look_x ggs__look_x
#define look_y ggs__look_y
#define ways_now ggs__ways_now
#define ways_old ggs__ways_old
#define ways_wanted ggs__ways_wanted
#define new_game ggs__new_game
#define try_again ggs__try_again
#define sound_frame ggs__sound_frame
#define load_palettes ggs__load_palettes
#define fade_out ggs__fade_out
#define frame ggs__frame
#define set_gone ggs__set_gone
#define open_room ggs__open_room
#define enter_room ggs__enter_room
#define place_camera ggs__place_camera
#define apply_scroll ggs__apply_scroll
#define find_looks ggs__find_looks
#define load_pictures ggs__load_pictures
#define picture_tile ggs__picture_tile
#define start_hud ggs__start_hud
#define draw_player ggs__draw_player
#define open_ways ggs__open_ways
#define solid_at ggs__solid_at
#define object_fits ggs__object_fits
#define find_ways ggs__find_ways
#define walk ggs__walk
#define decide ggs__decide
#define move_objects ggs__move_objects
#define move_player ggs__move_player
#define fight_objects ggs__fight_objects
#define fly_shots ggs__fly_shots
#define attack_frame ggs__attack_frame
#define start_attack ggs__start_attack
#define touch_objects ggs__touch_objects
#define check_exits ggs__check_exits
#define letter_tile ggs__letter_tile
#define run_screen ggs__run_screen
#define idle_frame ggs__idle_frame
#define push ggs__push
#define side_view ggs__side_view
#define live_count ggs__live_count
#define kind_flags ggs__kind_flags
#define kind_touch ggs__kind_touch
#define wall_row ggs__wall_row
#define long_room ggs__long_room
#define ring_px ggs__ring_px
#define camera_left ggs__camera_left
#define pages ggs__pages
#define who ggs__who
#define stored ggs__stored
#define stored_page ggs__stored_page
#define player_from ggs__player_from
#define from_picture ggs__from_picture
#define column_of ggs__column_of
#define stands_on_columns ggs__stands_on_columns
#define turn_page ggs__turn_page
#define put_column ggs__put_column
#define fill_columns ggs__fill_columns
#define wake_things ggs__wake_things
#define start_long ggs__start_long
#define follow_camera ggs__follow_camera
#define slot_of ggs__slot_of
#define place_thing ggs__place_thing
#define change_column ggs__change_column
#define touches ggs__touches
#define hit ggs__hit
#define keep_place ggs__keep_place
#define keep_long ggs__keep_long
#define bring_long ggs__bring_long
#define fall ggs__fall
#define fell_out ggs__fell_out
#define start_side ggs__start_side
#define start_jump ggs__start_jump
#define move_side ggs__move_side
#define fall_out ggs__fall_out
#define stomp ggs__stomp
#define let_fall ggs__let_fall
#define decide_side ggs__decide_side
#define start_rests ggs__start_rests
#define rest_objects ggs__rest_objects
#define lift_objects ggs__lift_objects
#define finish_lifts ggs__finish_lifts
#define end_rests ggs__end_rests
#define change_under_rest ggs__change_under_rest
#define screen_now ggs__screen_now
#define card_left ggs__card_left
#define run_card ggs__run_card

/* The Game Gear shows the middle of the Master System's 256x192 frame. */
#ifdef TARGET_GG
#define VIEW_X 48
#define VIEW_Y 24
#define VIEW_W 160
#define VIEW_H 144
#define LOAD_BG_PALETTE GG_loadBGPalette
#define LOAD_SPRITE_PALETTE GG_loadSpritePalette
#define DIM_BG_PALETTE GG_loadBGPaletteHalfBrightness
#define DIM_SPRITE_PALETTE GG_loadSpritePaletteHalfBrightness
#define SHADE_BG_PALETTE GG_loadBGPaletteafterColorSubtraction
#define SHADE_SPRITE_PALETTE GG_loadSpritePaletteafterColorSubtraction
#else
#define VIEW_X 0
#define VIEW_Y 0
#define VIEW_W 256
#define VIEW_H 192
#define LOAD_BG_PALETTE SMS_loadBGPalette
#define LOAD_SPRITE_PALETTE SMS_loadSpritePalette
#define DIM_BG_PALETTE SMS_loadBGPaletteHalfBrightness
#define DIM_SPRITE_PALETTE SMS_loadSpritePaletteHalfBrightness
#define SHADE_BG_PALETTE SMS_loadBGPaletteafterColorSubtraction
#define SHADE_SPRITE_PALETTE SMS_loadSpritePaletteafterColorSubtraction
#endif

#define SPRITE_TILE_BASE 256
#define LETTER_TILE (SPRITE_TILE_BASE - ggs_letter_count)
extern const unsigned char devkitSMS_font__tiles__1bpp[768];   /* from SMSlib */
#define PLAYER_SIZE 16
/* Only the feet collide, so the head can overlap a wall behind it. */
#define BODY_LEFT 3
#define BODY_RIGHT 12
#define BODY_TOP 8
#define BODY_BOTTOM 15

/* Places are at most 240, so how far apart two are fits in a byte, and one comparison tells
   whether that is from -LOW to HIGH - 1. The engine asks this many times in every frame. */
#define NEAR(a, b, low, high) ((unsigned char)((a) - (b) + (low)) < (low) + (high))

/* ---- ggs_main.c */

extern const ggs_room *here;                 /* the room that is open */
extern unsigned int room_w, room_h, origin_x, origin_y;
extern unsigned char camera_x, camera_y, player_walks, player_shown, screen_dark;
extern unsigned char ggs_walls[32 * 28];
extern unsigned char *wall_row[28];           /* where each row of them begins, because multiplying takes long */
/* Of each kind, what is asked about every object in every frame. Finding it in ggs_object_kinds takes long. */
extern unsigned char kind_flags[ggs_kind_count], kind_touch[ggs_kind_count];
extern unsigned char live_count;             /* how many of ggs_objects are in use */
extern unsigned char next_room, next_x, next_y, entry_x, entry_y;
extern unsigned int random_state;
extern unsigned char vars_before[];
#if ggs_gone_count
extern unsigned char gone[], gone_before[];
#endif
#if ggs_screen_count
extern unsigned char next_screen;
#endif
#if ggs_has_fights
/* For each object: the hits it took, the frames until it can be hit again, and 1 more than the way it is still to be knocked. */
typedef struct { unsigned char hits[GGS_MAX_OBJECTS], daze[GGS_MAX_OBJECTS], knock[GGS_MAX_OBJECTS]; } fight_t;
#define DAZE_FRAMES 32
#define FALL_FRAMES 16
extern fight_t fight;
extern unsigned char fighting;
#endif
#if ggs_has_shots
/* Something flying. The first belongs to the player, and the others to whatever shoots. */
typedef struct {
  unsigned char x, y, way;
  unsigned char left;           /* frames to go, or 0 when there is none */
  unsigned char tile, from;     /* its picture, and the object that shot it */
} ggs_shot;
#define SHOTS 3
extern ggs_shot shots[SHOTS];
#if ggs_has_shooters
extern unsigned char reload[GGS_MAX_OBJECTS];
#endif
#endif
#if ggs_has_attack
#define SWING_FRAMES 12
extern unsigned char swing;
#if !ggs_attack_throws
extern unsigned char weapon_x, weapon_y, weapon_shown;
#endif
#endif
void new_game(void);
void try_again(void);

/* ---- ggs_sound.c */

extern unsigned char sound_off;
#if ggs_has_sound
extern unsigned char song_now;
void sound_frame(void);
#endif

/* ---- ggs_room.c */

#if ggs_fades
extern unsigned char shade;
void fade_out(void);
#endif
extern unsigned char feet_x, feet_y;
void load_palettes(void);
void frame(void);
void open_room(unsigned char index, unsigned char tile_x, unsigned char tile_y, unsigned char music);
void enter_room(void);
void keep_place(unsigned char x, unsigned char y);
#if ggs_gone_count
void set_gone(unsigned char i);
#endif

/* ---- ggs_draw.c */

#if ggs_looks
extern unsigned char looking, look_x, look_y;
#endif
void place_camera(void);
void apply_scroll(void);
extern unsigned char picture_tile[];          /* where each picture is among the sprites' tiles, if the room has it */
void load_pictures(void);
void find_looks(void);
void draw_player(void);                      /* and everything else that is a sprite */
#if ggs_hud_count
void start_hud(void);
#endif

/* ---- ggs_side.c */

#if ggs_has_side
#define IN_SIDE_ROOM side_view
#define IS_WALL(w) ((w) & GGS_WALL)          /* ledges stop nothing that moves across */
extern signed char fall;
extern unsigned char side_view;              /* the room that is open is seen from the side */
void start_side(void);
void start_jump(void);
void move_side(unsigned int keys);
void fall_out(void);
unsigned char stomp(unsigned char i);
unsigned char let_fall(unsigned char i);
unsigned char decide_side(unsigned char i);
#else
#define IN_SIDE_ROOM 0
#define IS_WALL(w) (w)
#endif

/* ---- ggs_long.c */

#if ggs_has_long
#define IN_LONG_ROOM long_room
#define THING(i) who[i]                       /* its number in the project */
#define SLOT_OF(id) slot_of(id)
extern unsigned char long_room, ring_px, pages[], who[], stored_page[];
extern unsigned int camera_left;
extern ggs_object stored[];
int player_from(const ggs_object *o);        /* how far to the right of it the player is */
int from_picture(const ggs_object *o);
unsigned char column_of(const ggs_object *o);
unsigned char stands_on_columns(unsigned char i, unsigned char x);
void turn_page(const ggs_object *o, unsigned char way);
void put_column(void);
void fill_columns(void);
void wake_things(void);
void start_long(void);
void follow_camera(void);
unsigned char slot_of(unsigned char id);
void keep_long(unsigned char *to);
void bring_long(const unsigned char *from);
void place_thing(unsigned char id, unsigned char x);
unsigned char change_column(unsigned char x, unsigned char y, unsigned int tile, unsigned char solid);
/* Something 16 pixels wide is on columns that the console has now. */
#define ON_COLUMNS(x) ((unsigned char)((x) - ring_px) <= 240)
#define PLAYER_AT ((unsigned int)ggs_state.page << 8 | ggs_state.x)
#define PLAYER_COLUMN ((unsigned char)(PLAYER_AT >> 3))
#define OBJECT_COLUMN(o) (long_room ? column_of(o) : (unsigned char)((o)->x >> 3))
#else
#define IN_LONG_ROOM 0
#define THING(i) (i)
#define SLOT_OF(id) (id)
#define PLAYER_AT ((unsigned int)ggs_state.x)
#define PLAYER_COLUMN ((unsigned char)(ggs_state.x >> 3))
#define OBJECT_COLUMN(o) ((unsigned char)((o)->x >> 3))
#endif
/* The Master System's picture is so wide that something at one side of it seems to be beside the player at the
   other, since places go round. Asked last, because it is seldom needed. */
#if ggs_has_long && !defined(TARGET_GG)
#define REALLY_NEAR(o) (!long_room || (unsigned int)(player_from(o) + 128) < 256)
#else
#define REALLY_NEAR(o) 1
#endif

/* ---- ggs_rest.c */

#if ggs_rest_count
void start_rests(void);
void rest_objects(void);
void lift_objects(void);
void finish_lifts(void);
void end_rests(void);
unsigned char change_under_rest(unsigned char x, unsigned char y, unsigned int tile);
#endif

/* ---- ggs_move.c */

unsigned char solid_at(unsigned char px, unsigned char py);
unsigned char object_fits(unsigned char self, unsigned char x, unsigned char y);
void move_objects(unsigned char play);
void move_player(unsigned int keys);
void push(unsigned char i, unsigned char way);

/* ---- ggs_follow.c */

#if ggs_finds_ways
extern unsigned char ways_now, ways_old, ways_wanted;
void open_ways(void);
void find_ways(void);
#endif
#if ggs_has_movers
unsigned char walk(unsigned char i, unsigned char way);
void decide(unsigned char i);
#endif

/* ---- ggs_meet.c */

#if ggs_has_fights
unsigned char hit(unsigned char i, unsigned char way, unsigned char strength);
void fight_objects(void);
#endif
#if ggs_has_shooters
void fly_shots(void);
#endif
#if ggs_has_attack
void attack_frame(void);
void start_attack(void);
#endif
#if ggs_has_touch
void touch_objects(void);
#endif
void check_exits(void);
unsigned char touches(unsigned char i);      /* as ggs_player_touches, but for a place in ggs_objects */

/* ---- ggs_words.c */

void idle_frame(void);
#if ggs_letter_count
unsigned int letter_tile(char c);
#endif

/* ---- ggs_screens.c */

#if ggs_screen_count
/* These are in a bank. They show the screen that is in screen_now. */
extern unsigned char screen_now, card_left;
void run_screen(void);
void run_card(void);                         /* leaves 1 in card_left if the player chose to leave the room */
#endif

#endif
