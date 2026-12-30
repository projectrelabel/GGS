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

typedef struct {
  unsigned char flags;          /* GGS_SOLID, GGS_PUSHABLE */
  unsigned char first_frame;    /* index into ggs_object_frames */
  unsigned char frame_count;
} ggs_object_kind;

typedef struct {
  unsigned char kind;           /* index into ggs_object_kinds */
  unsigned char x, y;           /* starting place in tiles */
} ggs_placed;

typedef struct {
  unsigned char x, y;           /* place in pixels, top left */
  unsigned char kind;           /* scripts may change it, using the KIND_ names */
  unsigned char way;            /* direction it is sliding, as for facing */
  unsigned char steps;          /* pixels left to slide */
  unsigned char hidden;
} ggs_object;

typedef struct {
  unsigned char bank;
  const unsigned char *tiles;
  unsigned int tile_bytes;
  const void *palette;
  unsigned char dark, light;    /* palette entries for the words box */
} ggs_tileset;

typedef struct {
  unsigned char width, height;  /* in tiles, at most 32 x 28 */
  unsigned char tileset;
  unsigned char bank;           /* holds both map and solid */
  const unsigned int *map;
  const unsigned char *solid;   /* one byte per tile, 0 = open */
  unsigned char exit_count;
  const ggs_exit *exits;
  unsigned char object_count;
  const ggs_placed *objects;
  unsigned char music;          /* a song, or one of these: */
#define GGS_SILENCE 254
#define GGS_KEEP_MUSIC 255
} ggs_room;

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

/* Everything a debugger or test needs to see, in one place. */
typedef struct {
  unsigned char ready;          /* 0xA5 once the first room is on screen */
  unsigned char room;
  unsigned char x, y;           /* player position in pixels, top left */
  unsigned char facing;         /* 0 down, 1 up, 2 left, 3 right */
  unsigned char paused;
  unsigned char ticks;
} ggs_state_t;

extern ggs_state_t ggs_state;
extern ggs_object ggs_objects[GGS_MAX_OBJECTS];   /* those of the current room, in the order it lists them */

/* ---- What events and your own scripts can use. Places are in tiles. */

extern unsigned char ggs_vars[];        /* use the VAR_ names from ggs_data.h */
extern unsigned char ggs_leaving;       /* set once a room change is due; it happens after the event ends */
extern unsigned int ggs_pressed;        /* buttons that went down this frame */
#define GGS_BUTTON_1 PORT_A_KEY_1
#define GGS_BUTTON_2 PORT_A_KEY_2

unsigned char ggs_player_in(unsigned char x, unsigned char y, unsigned char w, unsigned char h);
unsigned char ggs_object_in(unsigned char object, unsigned char x, unsigned char y, unsigned char w, unsigned char h);
unsigned char ggs_player_faces(unsigned char object);
unsigned char ggs_random(void);         /* 0 to 255 */

void ggs_say(const char *words);        /* wraps, and waits for button 1 after every two lines */
void ggs_wait(unsigned int frames);     /* 60 frames are a second */
void ggs_set_tile(unsigned char x, unsigned char y, unsigned int tile, unsigned char solid);
unsigned char ggs_is_solid(unsigned char x, unsigned char y);   /* a tile that stops the player */
void ggs_move_object(unsigned char object, unsigned char x, unsigned char y);
void ggs_show_object(unsigned char object, unsigned char shown);
void ggs_go_to(unsigned char room, unsigned char x, unsigned char y);
void ggs_restart_room(void);

void ggs_play_music(unsigned char song);    /* use the SONG_ names; one that is already playing carries on */
void ggs_stop_music(void);
void ggs_play_sound(unsigned char sound);   /* use the SOUND_ names */

/* A saved game keeps the variables and the room. It starts again where the player came in. */
void ggs_save(void);
unsigned char ggs_has_save(void);
unsigned char ggs_load(void);               /* 0 if there is nothing to go back to; otherwise as ggs_go_to */
void ggs_erase_save(void);

/* Made from the project's events. */
void ggs_events_enter(void);
void ggs_events_frame(void);

#endif
