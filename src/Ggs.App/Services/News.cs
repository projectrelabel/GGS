using System.Collections.Immutable;

namespace Ggs.App.Services;

/// <summary>What each version brought, in a few words. Shown once after an update, and whenever the user asks.</summary>
/// <param name="Version">As in Directory.Build.props. A test checks that the newest entry is this version.</param>
public sealed record News(string Version, ImmutableArray<(string Title, string Text)> Changes)
{
    public static readonly ImmutableArray<News> All =
    [
        new("0.16.0",
        [
            ("Room for large text", "In a narrow window or with large text, the side panels become tabs at the edge. Click one, and its panel slides over the editor. Nothing scrolls sideways any more."),
            ("Is my game ready?", "The Build page says so first. Each thing to fix or to look at has a button that leads to it. The numbers are below."),
            ("Zoom the full map", "The full map opens with every room in sight. Zoom with the buttons, with + and -, or with Ctrl and the wheel. 0 shows all of it again."),
            ("Drag into folders", "Drag a sprite, a set of tiles, an event, music or a sound onto a folder. While you drag, \"New folder\" and \"No folder\" wait below the list."),
            ("Help behind a question mark", "Long explanations in the panels are behind a question mark beside the title, so the controls are closer together."),
            ("Every menu tried", "Each version is now tested by opening every menu and list and pressing the buttons of every section, in several window sizes and themes."),
        ]),
        new("0.15.0",
        [
            ("Layers over the room", "Objects, Tiles, Collision and Reference are buttons above the room now, always in sight."),
            ("Tools on one line", "In a small window, the tools that do not fit are under More, and no longer take two or three lines."),
            ("Rules that fold", "In Events, the arrow on a rule folds it to one line that says what it does. \"Fold all\" does it for the whole event."),
            ("Drag to put in order", "Drag a rule or an action by its dots. The up and down arrow keys move it too."),
            ("Places by a click", "\"Show in the room\", beside a place in an event, shows where it is. Click another place to change it."),
            ("Folders and a filter", "Put sprites, sets of tiles, events, music and sounds in folders: right-click one, or use the folder button. Long lists have a filter on top."),
            ("Fixed: the name at the top", "Clicking the name of the open room, sprite or event shows the others again. In 0.14.0 the list stayed empty."),
            ("Advice where it helps", "What the hardware box says about a room is shown in that room. Elsewhere it is one line."),
        ]),
        new("0.14.0",
        [
            ("A more useful top bar", "Everything you need often is one click away: Save, back and forward, what is open, problems, Play and help. It makes space for itself in a narrow window, and nothing is cut off."),
            ("Back and forward", "Go back to what you had open before, in any section. Alt+Left and Alt+Right do it too, and so do the side buttons of a mouse."),
            ("Switch rooms from the top", "Click the name of the room, sprite, event or screen at the top for a list of the others."),
            ("All problems in one list", "A number at the top counts what is wrong in the whole game. Click it, and then a problem, to go there."),
            ("More ways to play", "The arrow beside Play has \"Play from this room\", \"Play from a spot you click\", both consoles, and building or exporting the game."),
            ("The search finds more", "Ctrl+K now finds sprites, events, screens, scripts and kinds of object too."),
            ("Recent projects", "They are in the project menu. Help, the examples and \"What's new\" moved to the question mark at the top right."),
        ]),
        new("0.13.0",
        [
            ("Long levels", "A room seen from the side can be 240 tiles wide, twelve screens of a Game Gear. The picture moves along with the player, and up to 64 objects fit. A strip below the room shows the whole level: click or drag in it to go to another part."),
            ("Checkpoints", "A player who loses all health comes back at the last one touched. \"Checkpoint\" is under New kind of object."),
            ("Try jumps while you draw", "Click Jumps above a room seen from the side, or press J, and point at the floor. Lines show how high and how far the player jumps, and where they can land."),
            ("How fast is each room?", "Build has \"Measure every room\". GGS plays each room for a few seconds and shows how much of the time it needs, so you see what slows down before a player does. Look inside, in the play window, shows it live."),
            ("More enemies at once", "Rooms with many enemies run faster. Twelve that wander, or eight that follow, shoot and can be beaten, keep up in the largest room."),
            ("Only the editor", "F11 hides all panels, and brings them back."),
            ("Keyboard shortcuts on one sheet", "Shift+F1 shows every key, with those of the section you are in first."),
            ("A walk over the roofs", "Clockwork Fair has a long level, west of its rooftops."),
            ("A fault with ledges", "After a chapter screen, ledges could turn into walls. They no longer do."),
        ]),
        new("0.12.0",
        [
            ("Platform games", "A room can be seen from the side. The player jumps and falls, crates fall, and enemies turn back at edges. Choose it in Rooms, under Room. How high the player jumps is in Screens, under Jumping."),
            ("Ledges and lifts", "A tile can be a ledge, to jump through from below and stand on. Something solid that follows a path carries the player."),
            ("A platform game to start from", "\"Platform\" on the welcome screen has hills, a cave and a tower. Clockwork Fair has a room on its roofs."),
            ("Walls that join themselves", "Select a wall with all its corners and choose \"Keep as a joining wall\". Paint with it, and the right corners and edges come by themselves. They close up again where you cut a way through."),
            ("More sprites in a game", "Each room has the whole space for sprites to itself. It used to be shared by all rooms."),
            ("More space for events and code", "Events, screens and most scripts moved out of the 32 KB that were the limit for a whole game."),
            ("Less flicker with crates", "Where many crates could stand in a row, those that rest are drawn with the background, so a fourth one no longer flickers."),
        ]),
        new("0.11.0",
        [
            ("Where is it used?", "For a sprite, tile, kind of object, sound, tune or variable, GGS lists every room, event and screen that uses it. Click one to go there. Ctrl+Shift+F does it for what is open."),
            ("Undo history", "The clock beside Undo lists your changes in plain words. Click one to go back to that point, or forward again."),
            ("Groups of tiles", "Select the tiles of a tree or a house, keep them as a group, and place the whole in one click."),
            ("Problems show where they are", "A section with a problem has a mark: a red circle stops the game from building, a triangle is a warning. Point at it to read what it is."),
            ("Every colour to click", "Colours are chosen from a grid of all that the console has. \"Sliders\" brings the sliders back."),
            ("When, if and then in colour", "Each part of a rule in Events has a colour of its own."),
            ("More room", "The hardware budget is one line until something comes close to a limit. Right-click the section bar to show only its icons."),
            ("The first stroke", "The first tiles painted after opening a project could stop after one tile. They no longer do."),
        ]),
        new("0.10.1",
        [
            ("Quicker between sections", "The first click on each section used to wait while GGS built it. That now happens beforehand, while you do nothing. Sections also change as the mouse button goes down."),
            ("Starts faster", "GGS is prepared for your computer before you install it, so it takes less time to start. It needs a little more disk space for that."),
        ]),
        new("0.10.0",
        [
            ("More room to draw", "The room map folds to one line outside Rooms. \"Show\" at its right end opens it, and each section remembers what you chose."),
            ("Right-click in a room", "On an object: edit it, make an event, give it a path, copy or delete it. On the floor: paste, put something there, or play from there. Right-click used to pick up a tile. That is now Alt+click, and it is in the menu too."),
            ("Your games by picture", "The welcome screen shows your latest game, the ones before it, and everything you can start from, each with a picture of its first room."),
            ("The side panel follows you", "What you click comes first, with its picture, its kind and the events that mention it. Room and Reference image fold away below. You can also make an object another kind."),
            ("Icons", "Sections, tools and common buttons have one beside their words, and sprites have a small picture in their list."),
            ("Messages out of the way", "They come up at the bottom, and no longer cover the top bar. After copying, \"Paste\" is in the message."),
        ]),
        new("0.9.2",
        [
            ("A top that matches", "The top of each window now has the colours of your theme, with its own minimise, maximise and close. The main window has one bar instead of two, which leaves more room for your game."),
            ("Or as it was", "To have the Windows title bar back, go to Preferences, then \"Top of the window\"."),
            ("Large text", "With large text, the panels could start a little scrolled, with their tops hidden. They no longer do."),
        ]),
        new("0.9.1",
        [
            ("Everything fits the screen", "On a laptop, or with Windows set to 125% or 150%, GGS opened larger than the screen, and the bottom of \"What's new\" and other panels was out of reach. Windows now open no larger than the screen."),
            ("Small windows and large text", "Toolbars go on to a second line when there is no room, and the welcome screen, questions, \"Project details\" and \"Import a picture\" scroll. Play stays in reach at every text size."),
            ("Version history", "What every version brought, on one page. It is in the help menu, and in \"What's new\"."),
            ("Esc closes dialogs", "It did nothing before."),
        ]),
        new("0.9.0",
        [
            ("Smoother games", "Busy rooms drop far fewer frames, and going from room to room is quicker. A button pressed while the game is busy is no longer missed. Build a game again to get this."),
            ("Much shorter builds", "The first build takes a little over half the time. After that, a change to variables or objects takes seconds, because only what changed is compiled."),
            ("Copy and paste", "Ctrl+C and Ctrl+V now work for objects, areas and whole events. In Events, each rule has a copy button too. Paste in the same room or another one."),
            ("Start where you click", "\"Play from a spot you click\", or Shift+F6, starts the game at any place in the room."),
            ("Keep a moment", "While you play, F2 remembers the moment and F3 goes back to it, as often as you like. F7 runs the game four times as fast."),
            ("How fast the player walks", "Choose the player in Rooms: slow, normal, quick or fast."),
            ("Your own keys and buttons", "Preferences, then \"Keys and controller\", chooses the keyboard's keys and a controller's buttons for the play window."),
            ("Names for sprites and tiles", "Sprites and sets of tiles can be renamed. Everything that uses them follows."),
            ("Save by itself", "Turn on \"Save by itself as you work\" in Preferences, and GGS saves two seconds after each change."),
        ]),
        new("0.8.0",
        [
            ("Your first game, step by step", "Eleven short steps from an empty meadow to a game with an ending. GGS points at what to use and notices when a step is done. It is on the welcome screen and in the help menu."),
            ("Games to start from", "A new project can begin as an adventure, a puzzle, an action game, an empty room, or two plain rooms as before. Each one is a small finished game to change."),
            ("The previous picture, while drawing", "In Sprites and tiles, \"Previous picture\" or the O key shows the picture before this one faintly, so that movement is easier to draw."),
            ("Game controllers", "Plug one in and play. The left stick or the direction buttons walk, the lower and left buttons are 1, the right and upper are 2, and Start is Start."),
            ("Doors through thick walls", "Connecting two rooms on the map now opens walls that are more than one tile thick. A new room also keeps a border of trees or other large blocks whole."),
            ("Opening another project", "Opening one project while another was open could change the music of its first room. That is mended."),
        ]),
        new("0.7.0",
        [
            ("An attack for the player", "The player can swing a weapon or throw something. Turn it on under Screens, then During play. You choose the button, the picture, the sound, and what has to be found first."),
            ("Things to beat", "Choose a kind of object, then Fighting: how many hits it takes, what it leaves behind, and whether it stays beaten. Events can tell when something is beaten, or the last of its kind."),
            ("Smarter enemies", "Enemies that follow the player now find their way round walls. A guard walks its path until it sees the player, and others can shoot. Build a game again to give it the new engine."),
            ("Tiles that move", "Water, lamps and flags can move through up to eight pictures. Choose a tile in Sprites and tiles, then \"Add a picture\"."),
            ("Short scenes", "Events can walk the player or an object somewhere, turn them, and look at another part of a large room."),
            ("Ready-made events", "In Events, \"Ready-made event\" adds a sign, a shop, a place to save, a gate that opens after a fight and more. Each one works at once, and you can change all of it."),
            ("New ready-made objects", "\"New kind of object\" also has a shooter, and a pot that breaks and leaves a coin."),
            ("Faster games", "The engine now spends less time on drawing, most of all in large rooms with many objects. Build a game again to get this."),
            ("More room for words", "What events say no longer takes space from the code, so games can hold much more of it."),
        ]),
        new("0.6.0",
        [
            ("People who speak", "Give someone a name, a picture and a voice under Events, then choose who says each line. A picture on the right shows the words as they will look in the game."),
            ("Questions", "\"Ask a question\" gives the player two to four answers, and each answer has its own actions."),
            ("Fades", "Rooms and screens now fade out and in, also in games you made before. To turn that off, or to change how fast words appear, go to Screens, then During play."),
            ("Panels that fold", "Click the title of a section in a side panel to fold it away. It stays that way until you open it again."),
        ]),
        new("0.5.0",
        [
            ("Decorate every screen", "The title, game over and ending screens can each have a frame, their own colours, and up to 12 ornaments that you drag into place. Use the 14 that come with GGS or your own sprites."),
            ("Chapter screens", "Add as many as you like under Screens: a page of story before a chapter, or a list of chapters to choose from, with stars for finished ones and locks for later ones. An event shows them."),
            ("Panel titles in light themes", "The title of the panel you were working in turned white, and could not be read."),
        ]),
        new("0.4.0",
        [
            ("Port a screenshot", "Turn a screenshot of a game into a title screen, a room, tiles or a sprite. GGS finds the game's own pixels, even in a video or a photo of a screen, and fits them to the console. It is in the project menu, or press Ctrl+P."),
            ("Pictures as title screens", "Clear the heading and words of a screen to show all of the room behind it."),
        ]),
        new("0.3.1",
        [
            ("A second example game", "Clockwork Fair uses everything GGS can do, in six rooms. Open it from the welcome screen, then look at how each part is made."),
            ("Busy rooms run faster", "Rooms with many objects could slow a game down to half speed. The engine now does the same work in much less time. Build a game again to give it the new engine."),
            ("A fairer sprite check", "\"Sprites on a line\" now knows which objects walls keep apart, so it warns about fewer rooms that are fine."),
            ("Tidewick Annex on the map", "Its rooms were too far apart to see on the full map. A new copy of the game has them side by side."),
        ]),
        new("0.3.0",
        [
            ("Things that move", "Objects can wander, walk a path that you draw, or follow the player."),
            ("Health, keys and coins", "Under Objects, \"New kind of object\" has an enemy, a coin, a key, a locked door and a heart that work as soon as you place them. Counts show in the corners of the screen."),
            ("Title screen, game over and ending", "The new Screens section has all three ready to edit, with Continue for saved games."),
            ("Glass buttons", "In see-through themes, buttons are now glass with a gradient edge."),
        ]),
        new("0.2.0",
        [
            ("Themes", "Glass, Arcade, Paper and High contrast join Dark and Light, and you can make your own in Preferences."),
            ("Updates", "GGS finds new versions by itself and installs them when you close it."),
        ]),
    ];

    /// <summary>The versions that are new to someone who last used this one. Null is 0.2.0 or older, from before GGS kept count.</summary>
    public static ImmutableArray<News> Since(string? last) => [.. All.Where(n => Parse(n.Version) > (Parse(last) ?? new(0, 2, 0)))];

    private static Version? Parse(string? version) => System.Version.TryParse(version?.Split('-', '+')[0], out var v) ? v : null;
}
