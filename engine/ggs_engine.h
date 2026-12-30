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
  unsigned char kind;
  unsigned char way;            /* direction it is sliding, as for facing */
  unsigned char steps;          /* pixels left to slide */
} ggs_object;

typedef struct {
  unsigned char bank;
  const unsigned char *tiles;
  unsigned int tile_bytes;
  const void *palette;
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
} ggs_room;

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

#endif
