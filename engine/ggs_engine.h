/* Part of GGS. You may use, change and share this file in any game, under any terms,
   without credit. It comes with no warranty. */
/* GGS engine: types shared by the engine and the generated game data. */
#ifndef GGS_ENGINE_H
#define GGS_ENGINE_H

typedef struct {
  unsigned char x, y, w, h;     /* area in tiles */
  unsigned char room;           /* index into ggs_rooms */
  unsigned char to_x, to_y;     /* arrival position in tiles */
} ggs_exit;

#define GGS_MAX_OBJECTS 16
#define GGS_SOLID 1
#define GGS_PUSHABLE 2
#define GGS_FACES 4             /* two frames each for down, up, left and right, as the player has */
#define GGS_STAYS_BEATEN 8      /* once beaten, it is gone for good */
#define GGS_CAN_REST 16         /* it has one picture, and is part of the background until it is pushed */
#define GGS_NO_SOUND 255
#define GGS_NO_SHOT 255
#define GGS_NO_KIND 255
#define GGS_MOVES_NONE 0
#define GGS_MOVES_WANDER 1
#define GGS_MOVES_PATH 2
#define GGS_MOVES_CHASE 3
#define GGS_MOVES_GUARD 4       /* its path, until it sees the player */
#define GGS_MOVES_STAND 5       /* shoots, but stays where it is */
#define GGS_TOUCH_NONE 0
#define GGS_TOUCH_COLLECT 1
#define GGS_TOUCH_HURT 2
#define GGS_TOUCH_UNLOCK 3
#define GGS_TOUCH_CHECKPOINT 4  /* the player starts again from here */

typedef struct {
  unsigned char flags;          /* GGS_SOLID, GGS_PUSHABLE, GGS_FACES, GGS_STAYS_BEATEN */
  unsigned char first_frame;    /* index into ggs_object_frames */
  unsigned char frame_count;
  unsigned char moves;          /* one of GGS_MOVES_ */
  unsigned char pace;           /* moves on every frame, or 1 in 2 (1), or 1 in 4 (3) */
  unsigned char sight;          /* in tiles, for those that follow the player */
  unsigned char touch;          /* one of GGS_TOUCH_ */
  unsigned char counter;        /* the variable a touch changes, and by how much */
  unsigned char amount;
  unsigned char sound;
  unsigned char remembered;     /* once taken or opened, it is gone for good */
  unsigned char strength;       /* hits that beat it, or 0 if nothing does */
  unsigned char leaves;         /* the kind it turns into when beaten, or GGS_NO_KIND */
  unsigned char beaten_sound;
  unsigned char shot;           /* the picture of what it shoots, or GGS_NO_SHOT */
  unsigned char shot_sound;     /* 16 bytes in all, which are quick to count in */
} ggs_object_kind;

typedef struct {
  unsigned char kind;           /* index into ggs_object_kinds */
  unsigned char x, y;           /* starting place in tiles */
  unsigned char stops;          /* places it walks to before it comes back here */
  const unsigned char *path;    /* x and y of each */
} ggs_placed;

typedef struct {
  unsigned char x, y;           /* place in pixels, top left */
  unsigned char kind;           /* scripts may change it, using the KIND_ names */
  unsigned char way;            /* direction it is sliding, as for facing */
  unsigned char steps;          /* pixels left to slide */
  unsigned char hidden;
  unsigned char stop;           /* which place on its path it is going to */
  unsigned char doing;          /* GGS_WALKING, GGS_STILL */
#define GGS_WALKING 1
#define GGS_STILL 2             /* an event told it not to move */
#define GGS_DAZED 4             /* it was hit a moment ago. The two highest bits are the way it looked then */
#define GGS_LEFT 8              /* something else was beaten and left this behind */
#define GGS_UNSEEN 16           /* blinking */
#define GGS_RESTS 32            /* it is part of the background for now */
} ggs_object;

typedef struct {
  unsigned char tile, count;
  unsigned char pace;           /* 0 slow, 1 normal, 2 fast */
  const unsigned char *pictures;
} ggs_moving;

typedef struct {
  unsigned char bank;
  const unsigned char *tiles;
  unsigned int tile_bytes;
  const void *palette;
  unsigned char dark, light;    /* palette entries for the words box */
  unsigned char behind;         /* and the entry of the sprites' palette nearest to it, for portraits */
  const unsigned char *near;    /* for each of its colours, the entry of the sprites' palette that looks the same, or GGS_NOT_NEAR */
#define GGS_NOT_NEAR 255
  unsigned char moving_count;   /* tiles whose pictures change */
  unsigned char moving_bank;
  const ggs_moving *moving;
} ggs_tileset;

typedef struct {
  unsigned char width, height;  /* in tiles, at most 32 x 28, or 240 x 28 if it is long */
  unsigned char tileset;
  unsigned char bank;           /* holds both map and solid */
  const unsigned int *map;      /* row by row. In a long level, column by column, with what is solid in the top bits */
  const unsigned char *solid;   /* one byte per tile: 0 if it is open, or one of these: */
#define GGS_WALL 1
#define GGS_LEDGE 2             /* in rooms seen from the side: it can be stood on, and jumped through from below */
  unsigned char exit_count;
  const ggs_exit *exits;
  unsigned char object_count;
  const ggs_placed *objects;
  unsigned char music;          /* a song, or one of these: */
#define GGS_SILENCE 254
#define GGS_KEEP_MUSIC 255
  unsigned int first_object;    /* how many objects the rooms before this one have */
  unsigned char crowded;        /* more sprites could be in a row than the console draws */
  unsigned char side;           /* it is seen from the side: the player jumps, and things fall */
  unsigned char picture_count;  /* those it needs besides the player's, each with its place */
  const unsigned char *pictures;
} ggs_room;

typedef struct {
  unsigned char bank;
  const unsigned char *tiles;   /* 32 pictures of four tiles, or as many as are left */
} ggs_picture_set;
#define GGS_NO_PICTURE 255

typedef struct {
  unsigned char bank;
  const unsigned char *tune;    /* in PSGlib's format */
  unsigned char repeats;
} ggs_song;

typedef struct {
  unsigned char bank;
  const unsigned char *tune;
  unsigned char channels;       /* PSGlib's SFX_CHANNEL bits */
} ggs_sound;

typedef struct {
  const char *name;
  unsigned char portrait;       /* a picture in ggs_portraits, or GGS_NO_PORTRAIT */
#define GGS_NO_PORTRAIT 255
  unsigned char voice;          /* a sound, or GGS_NO_SOUND */
} ggs_speaker;
#define GGS_NOBODY 255

typedef struct {
  unsigned char counter;        /* a variable */
  unsigned char picture;        /* a tile in ggs_hud_tiles */
} ggs_hud_item;

typedef struct {
  const char *open, *shut;      /* its words, and those it has while it is locked */
  unsigned char done, needs;    /* variables, or GGS_NO_VAR */
#define GGS_NO_VAR 255
  unsigned char goes;           /* one of these: */
#define GGS_ENTRY_ROOM 0
#define GGS_ENTRY_ON 1
#define GGS_ENTRY_TITLE 2
  unsigned char room, x, y;
} ggs_entry;

typedef struct {
  unsigned char room, plain;    /* the room behind the words, or a plain colour */
  unsigned char music;
  unsigned char choice_panel;   /* whether the choices need a plain block behind them */
  unsigned char panel_row, panel_end, panel_width;   /* the block behind the words, if it is not in the room's picture */
  unsigned char heading_row;
  const char *heading[2];
  unsigned char words_row, words_count;
  const char *const *words;
  unsigned char choice_row;
  const char *choices[2];
  unsigned char entry_count, entry_width;
  const ggs_entry *entries;
} ggs_screen;
#define GGS_NO_SCREEN 255

/* Everything a debugger or test needs to see, in one place. */
typedef struct {
  unsigned char ready;          /* 0xA5 once the first room is on screen */
  unsigned char room;
  unsigned char x, y;           /* player position in pixels, top left */
  unsigned char facing;         /* 0 down, 1 up, 2 left, 3 right */
  unsigned char paused;
  unsigned char ticks;
  unsigned char screen;         /* 0 while playing, or 1 more than the number in ggs_screens */
  unsigned char hurt;           /* frames for which the player cannot be hurt again */
  unsigned char page;           /* in a long level: x starts again every 256 pixels, and this is how often it did */
  unsigned char line;           /* how long the work for this frame took, in lines of the picture: see ggs_main.c */
} ggs_state_t;

extern ggs_state_t ggs_state;
extern ggs_object ggs_objects[GGS_MAX_OBJECTS];   /* those of the current room, in the order it lists them */
/* In a long level only those near the picture are there, in any order. This finds one by its OBJECT_ name, and is right in every room. */
ggs_object *ggs_object_at(unsigned char object);
unsigned char ggs_object_column(unsigned char object);      /* how far to the right it is, in tiles */

/* ---- What events and your own scripts can use. Places are in tiles. */

extern unsigned char ggs_vars[];        /* use the VAR_ names from ggs_data.h */
extern unsigned char ggs_leaving;       /* set once a room change is due; it happens after the event ends */
extern unsigned int ggs_pressed;        /* buttons that went down this frame */
#define GGS_BUTTON_1 PORT_A_KEY_1
#define GGS_BUTTON_2 PORT_A_KEY_2

unsigned char ggs_player_in(unsigned char x, unsigned char y, unsigned char w, unsigned char h);
unsigned char ggs_object_in(unsigned char object, unsigned char x, unsigned char y, unsigned char w, unsigned char h);
unsigned char ggs_player_faces(unsigned char object);
unsigned char ggs_player_touches(unsigned char object);     /* beside a solid object, or on another one */
unsigned char ggs_player_touches_any(unsigned char kind);    /* use the KIND_ names */
/* What was beaten in this frame, or 255: its number in the room, and its kind before it left anything. */
extern unsigned char ggs_beaten, ggs_beaten_kind;
unsigned char ggs_count_kind(unsigned char kind);            /* how many of a kind can be seen in the room */
/* Hits an object, which is knocked the way given, as for facing. Returns 0 if that does nothing to it. */
unsigned char ggs_hit_object(unsigned char object, unsigned char way, unsigned char strength);
unsigned char ggs_random(void);         /* 0 to 255 */

void ggs_say(const char *words);        /* wraps, and waits for button 1 after every two lines */
void ggs_speak(unsigned char who, const char *words);   /* the same, spoken by someone: use the SPEAKER_ names */
/* Says the words, then waits for a choice. The answers are up to four, on lines of their own: "Yes\nNo".
   Returns 1 for the first, 2 for the second and so on. Without a name to show, who is GGS_NOBODY. */
unsigned char ggs_ask(unsigned char who, const char *words, const char *answers);
void ggs_wait(unsigned int frames);     /* 60 frames are a second */
void ggs_set_tile(unsigned char x, unsigned char y, unsigned int tile, unsigned char solid);
unsigned char ggs_is_solid(unsigned char x, unsigned char y);   /* a tile that stops the player */
void ggs_move_object(unsigned char object, unsigned char x, unsigned char y);
void ggs_show_object(unsigned char object, unsigned char shown);
void ggs_let_object_move(unsigned char object, unsigned char moves);
/* These end when the walk does. It goes across first, then up or down, and nothing stops it. */
void ggs_walk_object(unsigned char object, unsigned char x, unsigned char y);
void ggs_walk_player(unsigned char x, unsigned char y);
void ggs_look_at(unsigned char x, unsigned char y);   /* moves the picture in a large room, until ggs_look_back */
void ggs_look_back(void);
void ggs_go_to(unsigned char room, unsigned char x, unsigned char y);
void ggs_restart_room(void);
/* Shows a chapter screen, using the CARD_ names, and then goes on where the game was. Returns 1 if the
   player chose something that leaves the room, so that the event or script can end at once. */
unsigned char ggs_show_card(unsigned char card);

void ggs_play_music(unsigned char song);    /* use the SONG_ names; one that is already playing carries on */
void ggs_stop_music(void);
void ggs_play_sound(unsigned char sound);   /* use the SOUND_ names */

/* The screens around the game. Without a title or ending screen the game starts again; without a
   game over screen, the player goes straight back to where they came into the room. */
void ggs_show_title(void);
void ggs_end_game(void);
void ggs_show_ending(void);

/* A saved game keeps the variables, what was taken or opened, and the room. It starts again where the player came in. */
void ggs_save(void);
unsigned char ggs_has_save(void);
unsigned char ggs_load(void);               /* 0 if there is nothing to go back to; otherwise as ggs_go_to */
void ggs_erase_save(void);

/* Made from the project's events. What they say is kept in a bank, and copied to where the engine can read it. */
/* Runs something that is kept in a bank, and then goes back to the bank that was there before. */
void ggs_far(unsigned char bank, void (*run)(void));
const char *ggs_fetch(unsigned char bank, const char *words);
const char *ggs_fetch_answers(unsigned char bank, const char *answers);
void ggs_events_enter(void);
void ggs_events_frame(void);

#endif
