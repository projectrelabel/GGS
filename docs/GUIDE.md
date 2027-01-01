# User guide

GGS makes games for the Sega Game Gear and Master System. You draw rooms, add things to them, and say what happens in plain sentences. Nothing here needs code, but you can write C where you want to.

## Your first game, step by step

Choose **Start** beside "New here?" on the welcome screen, or **Your first game, step by step** in the help menu, the question mark at the top right. You get an empty meadow, and a panel at the top that says what to do next. In eleven steps it gets coins, someone to talk to, a second room, an enemy, a player of your own, a title and an ending.

**Show me** opens the right place and draws a ring round what to use. GGS notices when a step is done, and **Next step** then appears. You can skip a step, go back, or close the panel at any time, and your game stays as it is. If you stop halfway, the same choice opens it again where you were.

## What a new project starts from

**New project** asks what to start from. Each is a small game that can already be played, and all of it can be changed.

- **Two rooms**: plain rooms with a door between them.
- **Empty room**: a meadow, with tiles for grass, water, trees, houses and caves.
- **Adventure**: a village, a forest and a cave, with people to talk to, a shop, a locked door, a secret and a place to save.
- **Puzzle**: four rooms of stones to push onto plates, and gates that open. Button 2 starts a room again.
- **Action**: a sword, blobs that leave coins, something that shoots, gates that open after a fight, and a king to beat.
- **Platform**: hills, a cave and a tower seen from the side, with ledges, a crate, lifts, coins, blobs to land on and a flag to reach.

The name you give the project is also put on the title screen, if the game has one.

## Your first puzzle, in ten minutes

1. On the welcome screen, choose **New project**, give it a name, and choose **Create project**. The game is already playable.
2. Press **Play**, or F5. The first time, GGS asks to download the free C compiler it needs. Choose **Download SDCC**, then press **Play** again.
3. Walk with the arrow keys. The room has a door on the right. Close the play window.
4. Choose **Add a room** in the room map at the bottom. The new room opens for editing, with walls round it.
5. Above the room, choose **Objects**. Under **Add**, choose **Crate**, then click the floor. That crate can be pushed.
6. Under **Add**, choose **Area**, and drag a box of 2 by 2 tiles on the floor. With the area still chosen, type a name such as Plate on the right.
7. Click the crate, then choose **Make an event for it** on the right. It reads: when the crate moves onto the plate, say something. Type the words you want.
8. Go back to **Rooms** and choose **Play from this room**, or press F6. Push the crate onto the plate.

To let the player get to the new room, open the full map with Ctrl+M and drag from a room's dot to another room. This makes a door in both. The map opens with every room in sight. Zoom with its buttons, with + and -, or with Ctrl and the wheel, and press 0 to see all of it again.

## Finding your way

- The bar at the top has, from the left: the project menu, **Save**, undo and redo, back and forward, and the name of what is open. At its right are the problems, if there are any, the search, the console, **Play** and help. In a narrow window some of these make way. Their keys still work.
- Click the name of what is open, such as the room, for a list of the others. Choose one to open it.
- **Back** and **Forward** go through what you had open, in every section, as in a browser. The keys are Alt+Left and Alt+Right, and the side buttons of a mouse do it too.
- The number beside a triangle or a red circle counts the problems in the whole game. Click it for the list, and click a problem to go there.
- Ctrl+K searches everything: rooms, sprites, tiles, kinds of object, events, music, sounds, screens, scripts, and every action by name.
- Ctrl+1 to Ctrl+7 go to Rooms, Sprites, Events, Music, Screens, Code and Build. Point at a section to see its key. Right-click the section bar for **Only icons**, which leaves more space.
- A mark on a section means there is a problem in it: a red circle for one that stops the game from building, a triangle for a warning. Point at it to read the problem, or open the section and choose **1 problem here**, at the bottom left.
- Ctrl+Z undoes and Ctrl+Y does it again. Code has its own undo.
- **Undo history**, the clock beside them, lists your changes, the latest first. Click one to go back to just after it. The later ones stay in the list, so you can go forward again, until you change something new. It holds the last 500 changes, and starts empty each time you open the project.
- **Where is it used?** lists every room, event, screen and script that uses a sprite, tile, kind of object, sound, tune or variable. Click a line to go there. Ctrl+Shift+F does it for what is open. In scripts it finds names as they are written, so check those yourself.
- Ctrl+C and Ctrl+V copy and paste tiles, objects, areas and events within a project.
- Ctrl+S saves. **Save** at the top turns into **Saved**, with a tick, when there is nothing left to save. If GGS closes before you save, it offers to bring the work back next time. With **Save by itself as you work**, in Preferences, GGS saves two seconds after each change instead, and you can still undo.
- The room map lies open under Rooms and is folded to one line elsewhere. **Show** and **Hide**, at its right end, change that, and GGS remembers it for each section.
- In a narrow window, or with large text, the side panels become tabs at the edge. Click a tab, and the panel slides over the editor. It goes away when you click in the editor, press Esc there, or click the tab again. In a wider window the panels are back in their places.
- A question mark beside a title explains what is under it.
- Panels can be dragged to other places. **Put panels back**, in Preferences, undoes that.
- Click the title of a section in a side panel to fold it away, or to open it again. GGS remembers how you left it.
- The top of each window has the colours of the theme. **Top of the window**, in Preferences, brings back the Windows title bar.
- F11 hides all panels, so that only the editor is left. F11 brings them back, and so does the button with the four corners at the top.
- Shift+F1 shows every keyboard shortcut on one sheet.
- Preferences also has larger text, taller controls and less motion.
- **Version history**, in the help menu, tells what every version of GGS brought.

## Themes

Preferences, or Ctrl+comma, has eight choices: Dark, Light, Glass, Arcade, Paper, High contrast, My colours, and Same as system.

**My colours** is yours to change. Pick a background, panels, text and an accent, with sliders or by typing a colour code, and the studio changes as you do. **See-through panels over soft light** gives your colours the look of Glass. **Copy a theme** starts you from another theme, and its **GGS colours** puts back the ones you began with. If a colour would make words hard to read, GGS shows it a little lighter or darker and says so. Your choice is kept as you made it.

## Updates

When GGS starts, it asks its releases page on GitHub for a newer version and fetches one if there is. It sends nothing about you or your games. **Restart to update** then appears at the top. If you leave it, the update is installed when you close GGS, and never while it is open. **Check for updates** is in the project menu, and Preferences can turn off the check at the start. Your projects, settings and compiler are not touched.

The first time a new version opens, it says what changed. **What's new**, in the help menu, shows that again.

## Rooms

The buttons above the room are its layers: **Objects**, **Tiles**, **Collision** and **Reference**. Choose **Tiles** to paint. The tools are Select, Paint, Fill, Rectangle and Erase, with the keys S, B, G, R and E. In a small window, the tools that do not fit are under **More**. Alt+click picks up the tile under the pointer. X and Y flip the tile you paint with.

A **group** is several tiles that belong together, such as a tree or a house. Choose Select, drag over the tiles in the room, and choose **Keep as a group** at the left. From then on, choose it under Groups and click in the room to place the whole. Groups belong to the set of tiles, so every room with that set has them. Changing or deleting a group leaves the rooms as they are.

A **joining wall** picks its own corners and edges. It works for walls, hedges, shores and paths:

1. Draw one in a room, at least 3 by 3 tiles, with all its corners and edges. To have inner corners too, draw a shape that has them, such as a cross.
2. Choose Select, drag over it, and choose **Keep as a joining wall** at the left.
3. Paint with it, or use Fill or Rectangle. Where you erase it or paint something else over it, the ends close up.

If the selection has solid and open tiles, only the solid ones are the wall. If they are all alike, the first tile of the set, which is what Erase leaves, does not count. Where your example has no tile for a place, GGS takes the one that fits best. Untick **Picks its own corners** to place it whole, like any other group.

**Collision** shows where the player cannot walk. Most tiles know this already. Painting here makes an exception for one place.

Under **Objects** you can add:

- **Exits**, which lead to another room. Choose where to on the right.
- **Areas**, which players cannot see. Events use them to know where something happens.
- **Objects**, such as crates, coins and enemies. **New kind of object** makes one that is ready to use, or one of your own.

Right-click anything in the room to edit, copy or delete it, or to make an event for it. Right-click the floor to paste, to put an object there, to start the player there, or to play from there. Shift+F10 opens the same menu from the keyboard.

Copy the chosen object or area with Ctrl+C. Ctrl+V puts a copy under the mouse, in this room or another. An object's path comes along.

The player's starting place is in one room. Drag the player to move it. When the player is chosen, **Walks** on the right sets how fast they walk in the whole game: slow, normal, quick or fast.

**Reference image** lets you trace a sketch or a photo. Drop one on the room. It never goes into the game.

Rooms can be up to 32 by 28 tiles. A Game Gear shows 20 by 18 tiles at a time and a Master System shows 32 by 24, so larger rooms scroll. A room seen from the side can be much wider: see **Long levels** below.

### Rooms seen from the side

Under **Room** at the right, **Seen from** can be **The side**. Then the room works like a platform game:

- The player walks left and right, falls, and jumps with button 1. A short press makes a lower jump.
- **Ledges** can be jumped through from below and stood on. Down lets go of one. In **Sprites**, choose the tile and tick **Is a ledge**.
- Crates fall. The player can push them and stand on them.
- Something solid that walks along a path is a lift. It carries the player.
- Enemies that wander turn back at walls and edges. Those that follow the player stay on their floor too.
- Landing on an enemy that can be beaten counts as a hit. Walking into it hurts. An enemy with 0 hits always hurts.
- Falling out of the bottom of the room takes one health, and the player starts the room again.

In **Screens**, choose **During play**, then **Jumping**, to set the button, the height (2, 4 or 6 tiles) and the sound. If the player also attacks, give the attack another button. A game can have both kinds of room. There are no ladders or slopes yet.

**Jumps**, above the room, shows what the player can reach. Click it or press J, then point at the floor: lines show the highest and the farthest jump, and the floor is marked wherever the player can land. It is worked out the same way as in the game. Lifts and other things that move are left out, because they may be elsewhere.

### Long levels

A room seen from the side can be up to 240 tiles wide, which is twelve screens of a Game Gear. Set **Wide** under **Size in tiles**. Anything over 32 is a long level:

- The picture moves along with the player, sideways only. The height stays 28 tiles at most.
- The strip below the room shows the whole level. The frame is the part you see above. Click or drag to go elsewhere. Page Up, Page Down, Home and End work too.
- It can hold 64 objects. Only those near the picture move. The others rest until the player comes, and keep their places. At most 16 can be awake at once, so GGS warns you if more are close together.
- On a Master System the left 8 pixels stay blank in a long level. The console needs them to bring in new tiles.
- Title screens and chapter screens that show a long level show how it begins.
- Events can change tiles anywhere in it. It remembers the last 32 tiles they changed that are not in the picture.

**Checkpoint**, under **New kind of object**, is a flag. Once the player has touched it, they start again there after losing all health or falling out of the room. To make one of your own, choose **The player comes back here** under **When the player touches it**. It can turn into another kind, such as a raised flag. Checkpoints work in every kind of room.

## Enemies, coins, keys and doors

Choose **Objects** above the room, then **New kind of object**. Pick one, then click the floor to place as many as you like:

- **Enemy** wanders about and takes one health when it touches the player.
- **Coin** is picked up and counted.
- **Key** opens a **Locked door**, which uses the key up.
- **Heart** gives back one health.
- **Shooter** stands still and shoots when the player is in line with it.
- **Pot** breaks when it is hit, and leaves a coin.

Each brings its picture, its sound and its count on screen. The first enemy or heart also gives the player three health. Change the picture under Sprites, as with any other.

With an object chosen, the panel on the right sets how every one of its kind behaves:

- **How it moves.** It stays put, wanders about, walks a path, follows the player when it sees them, or guards a path: it walks until it sees the player, follows, then goes back. It has three speeds. What follows the player finds its way round walls and solid objects.
- **When the player touches it.** It is picked up, hurts the player, opens for a key, or does nothing by itself.
- **Back when the room is entered again.** Without this, what is taken or opened stays gone, also in a saved game.

**To draw a path**, choose **Walks a path** and place the object. Drag the numbered places it walks to, and use **Add a stop** for more, up to eight. It goes across first, then up or down, and from the last stop back to where it stands. GGS warns you if a wall is in the way. To move a stop with the arrow keys, choose it in the list, then click into the room.

### Attacks

To let the player attack, open **Screens**, then **During play**, then **Attack**:

- **Swing** holds the weapon out in front, and the player stands still for a moment. **Throw** sends it off in a straight line, one at a time, and the player can keep walking.
- Choose the button, the picture and the sound. A picture with animations called down, up, left and right turns the way the player faces.
- **It needs** is a variable that must be above 0, such as a sword that has to be found. It can also use one up each time, for things like arrows.

A press that makes something talk, or that an event uses, does not attack as well.

Then choose an object and open **Fighting**:

- **Hits to beat it** is how strong it is. With 0, nothing can beat it.
- **It leaves behind** turns it into another kind, such as a coin.
- **Stays beaten** keeps it gone when the room is entered again, also in a saved game.
- **Shoots at the player** makes it fire when the player is in line, near enough to see, and no wall is between them. At most two shots fly at once.

Events can start when an object, or any of a kind, is beaten. The condition **None of a kind are left** opens a door after the last one.

In the largest room, twelve enemies that wander keep the game at full speed, or eight that follow, shoot and can be beaten. To see how close a room comes to its limit, use **Measure every room** under Build.

### Faces

Give a sprite animations called down, up, left and right, and it faces the way it walks.

For anything else, use events: **The player touches an object**, **A variable reaches a value**, **Stop an object moving**.

## Title screen, game over and ending

The **Screens** section has three screens. Each is optional. Change the words, choose a room or a plain colour behind them, and choose the music. The picture in the middle is what the console shows.

- **Title screen** starts a new game. **Continue** appears once there is a saved game, so an event has to save it.
- **Game over** shows when health runs out, or when an event ends the game. **Try again** starts the room afresh with full health.
- **The end** shows when an event does **Show the ending**.

**During play** turns the player's health on, sets how much is full, and chooses up to four counts for the top corners. It also sets how fast words appear, and whether the picture fades between rooms and screens.

F6 skips the title screen and goes straight into the room.

### Decorate a screen

Every screen has its own decoration, in the Inspector:

- **Frame** goes round the edge. There are nine, from a thin line to cogs and waves.
- **Palette** and the three colours under it change the words, what is behind them, and the frame.
- **A box behind the words** can be turned off when a room is behind the screen. The words then sit on the room with an outline.
- **Add an ornament** has 14 pictures, and all your own sprites in the nearest colours of the palette. A screen holds up to 12.

Click an ornament in the picture to choose it, then drag it or move it with the arrow keys. Delete removes it. Ornaments near a corner stay in that corner on the larger Master System screen.

Words are drawn over ornaments and the frame. GGS tells you when large letters cover part of the frame.

### Chapter screens

**New chapter screen**, under the list of screens, makes one of two kinds. You can have as many as you like.

- **Story page** shows up to a page of words, until the player presses a button.
- **List of chapters** has up to eight things to choose from. Each one goes to a room, goes on with the game, or goes back to the title screen. **Star after** puts a star beside it once a variable is no longer 0. **Locked until** keeps it shut until then.

A chapter screen shows when an event does **Show a chapter screen**. **Make an event that shows it** writes that event for you, in the room you had open. Afterwards the game goes on where it was.

## Folders and long lists

Sprites, sets of tiles, events, music and sounds can be put in folders. Right-click one in its list, or use the folder button over the list, and choose **New folder** or one that is there. You can also drag it onto a folder. While you drag, **New folder** and **No folder** are below the list. Click a folder to fold it away. Right-click it to rename it, or to take it away and keep what is in it. Folders are only for you: they change nothing in the game.

A long list has a filter on top. Type part of a name, or the name of a folder. Esc shows everything again.

## Sprites and tiles

Draw with the pencil, line, rectangle and fill tools. Colour 0 is see-through in sprites.

**Previous picture**, or the O key, shows the picture before this one faintly while you draw the next. That makes it easier to see how far something moves. It is only a help on screen, and never goes into the game.

The two consoles have different colours: 4096 on the Game Gear and 64 on the Master System. Each colour in a palette has one value for each console, shown side by side. Click a colour in the grid to use it. The Master System's grid has all 64. On the Game Gear, the square has red across and green down, and the row below it changes blue. **Sliders** gives a slider for red, green and blue instead.

**Match the Game Gear colour** finds the closest one for the Master System.

**Name**, at the top right, renames the sprite or the set of tiles. Everything that uses it follows, apart from your own code: GGS tells you which scripts use names that changed.

**Import a picture** turns a PNG into tiles or a sprite. You see the result before anything changes.

### Tiles that move

Water, lamps and flags can move through up to eight pictures.

1. Choose the tile, and under **Movement** on the right choose **Add a picture**. The new picture is a copy, right after the tile.
2. Choose the new picture and draw the change. Add more the same way.
3. Choose the first one again to set how fast it goes: slow, normal or fast. The preview shows it moving.

Paint rooms with the first tile. It moves wherever it is used, all at the same time. Up to 16 tiles in a set can move. In Rooms, and as decoration on a screen, they stand still.

## Port a screenshot

**Port a screenshot** in the project menu (Ctrl+P) brings the artwork of a game to the Game Gear or Master System. Use your own game, or one you have permission to adapt, because the artwork becomes part of yours.

1. Open, paste or drop a screenshot. One from an emulator is best. A frame of a video works too, and so does a photo taken straight from the front.
2. Drag a frame around the game, without the borders of the window or the screen.
3. Choose what to use it as: the title screen, a room, tiles or a sprite.
4. Look at the result. It is exactly what the console will show.
5. Press **Add to the project**. The window stays open for the next one, and Undo takes it out again.

GGS finds how large the game's pixels are in the screenshot and gets back the ones that were drawn. If the result looks smeared or doubled, clear **Find the size of its pixels** and set the size yourself.

- **Size** shrinks the picture to one screen, fills the screen and cuts off the sides, or keeps its own size in a room that scrolls.
- **Put its tiles in** can name a set that you have. Screenshots of the same game then share tiles and colours.
- **Most tiles in the set**: the console holds 256 tiles, and letters need some of them. If a picture needs more, tiles that look alike are shared. The text under the result says how many places changed.
- **Colours** and **Uneven light** can be set by hand if the result has too many or too few shades.

A title screen made this way has no heading or words, so all of the picture shows. The choices, such as "New game", are still drawn over its lower part.

## Events

An event is a list of rules. Each rule says when something happens, what must be true, and what to do then. Each of the three has its own colour. The panel on the right reads each rule back in plain words.

- **When** is what starts it, such as the player walking into an area, an object moving onto one, or button 1 pressed in front of something.
- **If** is optional. Every condition must be true.
- **Then** is done in order: show words, change a tile, hide an object, play a sound, go to a room, save the game.

**Copy event** and the copy button on each rule let you use them again. A rule is pasted at the end of the event you are looking at. An event is pasted into the room it came from, or into the room that is open if you paste in Rooms. If the new room lacks something the copy names, GGS says what to choose again.

A variable is a number from 0 to 255 that the game remembers. Use one for things like "how many plates are pressed".

### Ready-made events

**Ready-made event** adds one that works at once to the room that is open in Rooms: a sign, someone to talk to, something hidden, a shop, a switch or a fight that opens a gate, a place to heal or to save, the end of the game, and more. It brings the areas, objects and variables it needs. A line at the top says what was added, so you can drag it to the right place in Rooms. Then change the words, or anything else.

### Scenes

The arrow at the right of a rule folds it to one line that says what it does. **Fold all** does it for every rule. Drag a rule or an action by its dots to put it somewhere else, or choose the dots and press the up and down arrows.

Where an action needs a place, **Show in the room** opens the room and shows it. Click another place to change it, or press Esc to go back.

These actions make a short scene. The player cannot move until the event ends.

- **Walk an object somewhere** and **Walk the player somewhere** go across first, then up or down. Walls do not stop them, so choose a clear way.
- **Turn an object** and **Turn the player** make them face a direction.
- **Look at a place** moves the picture to another part of a room that is larger than the screen. The Master System shows nearly all of a room at once, so little or nothing moves there. It goes back to the player at the end of the rule, or earlier with **Look back at the player**.

To play a scene only once, make a variable for it. Under If, ask that it is 0, and make setting it to 1 the first action.

### People who speak

Under **People who speak**, on the left, add a person and give them a name of up to 12 letters. A picture and a voice are optional. The picture is any 16x16 sprite, and the voice is a sound that repeats while the words appear. Then choose who says each line, in **spoken by**.

The picture on the right shows the words as they will look in the game, a page at a time. In the game, button 1 finishes the page at once, or goes on to the next.

### Questions

**Ask a question** shows words and lets the player choose an answer. There can be two to four, of up to 12 letters each.

- Under **if the answer is**, add what happens after that answer. An answer with nothing under it just closes the words.
- To add an answer, type it in the next empty box. Then choose **Add an action** at the bottom of the rule, and **If the answer is**.
- Anything else you add at the bottom goes under **whatever the answer**, so it happens every time.

Put a safe answer first. That is the one a player gets by pressing the button too quickly.

Three recipes:

- **A door that opens.** Then: change the tile at the door's place to one that is not solid.
- **Two plates at once.** Make a variable called plates. When a crate moves onto a plate, add 1. When it leaves, subtract 1. When a crate stops moving, if plates is equal to 2, open the door.
- **A way to start a room again.** When button 2 is pressed, restart the room. A player who pushes a crate into a corner needs this.

## Music and sounds

Music has four channels: three for tones and one for noise. Click the piano or type letters to put notes in. Each instrument has a volume shape that you draw.

A sound starts from one of eight examples, and nine settings change it. You hear every change.

A sound borrows the third tone or the noise channel while it plays. Put the tune in the first two channels so that nothing important goes missing.

Each room can have its own music, chosen on the right when nothing in the room is selected. VGM, VGZ and PSG files can be imported.

## Code

A script is a C file that belongs to you. An event can run any function in it that takes nothing and gives nothing back:

```
#include "ggs.h"

void open_door(void) {
  ggs_set_tile(19, 10, TILE_ANNEX_DOOR, 0);
  ggs_play_sound(SOUND_DOOR);
}
```

The panel on the right lists what the engine can do. **Names, as C** lists the names of your rooms, objects, areas, tiles, sounds and variables. **Events, as C** shows the code that GGS makes from your events. You can read it but not change it.

## Playing and testing

- The arrow beside **Play** lists every way to play, and builds or exports the game.
- F5 plays from the start. F6 plays from the room you are editing.
- Shift+F6, or **Play from a spot you click**, starts at any place in the room. Click where the player should stand.
- Shift+F5 plays on both consoles at once.
- The keys are the arrows, Z for button 1, X for button 2 and Enter for Start or Pause. **Keys and controller**, in the project menu, changes them, and a controller's buttons too.
- A game controller works too, also when you plug it in while the game runs. The left stick or the direction buttons walk. The lower and left buttons are button 1, the right and upper ones are button 2, and Start is Start. The play window says which controller it found.
- In the play window, F8 freezes the game and F9 runs one frame.
- F2 keeps the moment you are at, and F3 goes back to it as often as you like. It is forgotten when the window closes.
- F7 runs the game four times as fast, without sound. Press it again to go back.
- You can watch variables change, set them, and stop the game when a chosen rule runs.

**Build** answers first whether the game is ready. What has to be fixed, or is worth a look, is listed below the answer, each with a button that leads there.

**Measure every room**, under Build, shows how fast each room is. The console has a fixed time for each frame, and GGS plays every room for a few seconds to see how much of it the game uses. A room near 100% still keeps up. Above that, everything in it slows down. Fewer enemies near each other help the most. GGS only walks to and fro and presses buttons, so a fight that it never gets into can take longer. **Look inside**, in the play window, shows the same while you play.

The **Hardware budget** shows how much of the console the game uses. It warns you before something no longer fits, and says which room or sprite to change. It is one line, at the bottom right, unless something can be done about it where you are: a full room shows its advice in that room. Click it to see everything. Under Build it is always open.

The limit people meet first is sprites on a line: eight, each 8 pixels wide. The player and every object use two. So the player and three crates can stand in one row, and a fourth thing makes something flicker. Crates are an exception: in a room where that could happen, those that rest are drawn with the background, so only the ones that move count. That does not work in rooms seen from the side, or where the floor has colours that the sprites do not have and the crate is see-through there. Counts on screen are sprites too, in the top rows of the picture.

## Finishing a game

**Export the game**, or Ctrl+E, writes the `.gg` and `.sms` files, a report for making a cartridge, and a checklist for real consoles.

An emulator is not a console. Try the files on real hardware before you make cartridges.

## The example games

The welcome screen opens your own copy of two finished games.

**Clockwork Fair** uses every kind of event, movement, sound and screen in this guide at least once. Look here to see how something is done:

- **Fair gate**: a story page at the start, a bear that wanders and answers questions, a coin that comes back, saving and loading, chance, lamps that blink on a timer, and a picture to draw over. Its set of tiles has six groups, such as a hedge, a stall and the boat.
- **Midway**: a room larger than the screen, locked doors, music that changes in one area, a cannon and a boat that move the player, and a hedge that can be walked through. The sign by the pond opens a list of rides, with a star and a lock. The water moves, the dancer crosses her stage the first time you come near, and with three springs the picture goes to the shutter of the big wheel as it opens.
- **Workshop**: parcels to push onto plates, a lever that puts them back, and a button that asks before it ends the game.
- **Ghost train**: a soldier on a path, a ghost that follows the player, and a lever that stops a cart.
- **Rooftops**, west of the gate: a room seen from the side, with a joining wall for the roofs, ledges of flags, a swing that carries the player, and a duck to land on. Button 2 jumps here, so the whistle waits until you are down.
- **Skyline**, west of the rooftops: a long level of 160 tiles, with two swings, two checkpoints and wind-up ducks on the roofs. Its west end leads back to the gate.
- **Tin gallery**, west of the workshop: a mallet to swing, ducks that leave coins, a guard, a toy cannon that shoots, and a prize for the last duck.
- **Arcade**: a puzzle in C, and a jukebox.
- **Big wheel**: a script that ends the game with a show.

Two sheets of events work in every room: one gives prizes for coins and springs, and one starts a room again with button 2.

**Tidewick Annex** is a darker game of puzzles in five rooms:

- **Coat room**: words, a lever and a door.
- **Ballast store**: two plates, with a variable that counts them.
- **Pump room**: a script that moves the water.
- **Lamp gallery**: a script that follows a beam of light through mirrors.
- **Moth loft**: all of these together.

## Where things are kept

A project is a folder of readable files: JSON for rooms and events, PNG for pictures, C for scripts. It works well with version control. The `.ggs` folder inside it holds temporary files, the last build and your test saves, and can be deleted while GGS is closed.
