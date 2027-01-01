using System.Collections.Immutable;
using Ggs.Core.Sound;

namespace Ggs.Core;

// The model is immutable. An edit makes a new Project that shares everything it did not
// change, so undo is a list of past projects and a build can never see a half-made edit.

public sealed record Project(
    ProjectSettings Settings,
    ImmutableSortedDictionary<string, Palette> Palettes,
    ImmutableSortedDictionary<string, Tileset> Tilesets,
    ImmutableSortedDictionary<string, Sprite> Sprites,
    ImmutableSortedDictionary<string, Room> Rooms)
{
    /// <summary>Kinds of thing that rooms can hold, such as a crate.</summary>
    public ImmutableSortedDictionary<string, ObjectKind> Objects { get; init; } = ImmutableSortedDictionary<string, ObjectKind>.Empty;
    public ImmutableArray<Variable> Variables { get; init; } = [];
    public ImmutableSortedDictionary<string, EventSheet> Events { get; init; } = ImmutableSortedDictionary<string, EventSheet>.Empty;
    /// <summary>The user's own C files. GGS reads these but never writes them.</summary>
    public ImmutableSortedDictionary<string, string> Scripts { get; init; } = ImmutableSortedDictionary<string, string>.Empty;
    public ImmutableSortedDictionary<string, Song> Songs { get; init; } = ImmutableSortedDictionary<string, Song>.Empty;
    public ImmutableSortedDictionary<string, SoundEffect> Sounds { get; init; } = ImmutableSortedDictionary<string, SoundEffect>.Empty;
    /// <summary>True when an event can save, so the cartridge needs memory that lasts.</summary>
    public bool Saves => Events.Values.Any(e => e.Rules.Any(r => r.Then.Any(p => p.Is is "save" or "load" or "erase-save") || r.If.Any(p => p.Is == "has-save")))
        || Scripts.Values.Any(s => s.Contains("_save(", StringComparison.Ordinal) || s.Contains("ggs_load(", StringComparison.Ordinal));
    /// <summary>The screens around the game: the title, game over and the ending. Each is optional.</summary>
    public ImmutableSortedDictionary<ScreenKind, Screen> Screens { get; init; } = ImmutableSortedDictionary<ScreenKind, Screen>.Empty;
    /// <summary>Screens that events show during the game, such as the story before a chapter or a list of chapters.</summary>
    public ImmutableSortedDictionary<string, Screen> Cards { get; init; } = ImmutableSortedDictionary<string, Screen>.Empty.WithComparers(StringComparer.Ordinal);
    /// <summary>People who speak in the game's words.</summary>
    public ImmutableSortedDictionary<string, Speaker> Speakers { get; init; } = ImmutableSortedDictionary<string, Speaker>.Empty.WithComparers(StringComparer.Ordinal);
    public WordPace WordPace { get; init; } = WordPace.Quick;
    /// <summary>Whether the picture fades out and in between rooms and screens.</summary>
    public bool Fades { get; init; } = true;
    /// <summary>Variables that the player can always see, at most <see cref="HudItem.Most"/>.</summary>
    public ImmutableArray<HudItem> Hud { get; init; } = [];
    /// <summary>The variable that is the player's health, or null. It starts full, and the game is over when it reaches 0.</summary>
    public string? Health { get; init; }
    /// <summary>What the player can do to enemies, or null for a game without fights.</summary>
    public PlayerAttack? Attack { get; init; }
    /// <summary>How the player jumps, where a room is seen from the side.</summary>
    public PlayerJump Jump { get; init; } = new();
    /// <summary>Pictures to trace over, as PNG or JPEG files. The compiler never looks at these.</summary>
    public ImmutableSortedDictionary<string, ImmutableArray<byte>> References { get; init; } = ImmutableSortedDictionary<string, ImmutableArray<byte>>.Empty;
}

public sealed record ProjectSettings
{
    public required string Name { get; init; }
    public string Author { get; init; } = "";
    /// <summary>"major.minor", as stored in the ROM's homebrew header.</summary>
    public string Version { get; init; } = "0.1";
    /// <summary>Release date for the ROM header. Fixed here so that the same project always gives the same ROM.</summary>
    public required DateOnly Date { get; init; }
    public required ImmutableArray<Target> Targets { get; init; }
    public required PlayerStart Player { get; init; }
}

/// <summary>How far the player walks in a frame: three quarters of a pixel, one, one and a half, or two.</summary>
public enum WalkSpeed { Slow, Normal, Quick, Fast }
public sealed record PlayerStart(string Sprite, string Room, int X, int Y, WalkSpeed Speed = WalkSpeed.Normal);

public sealed record Palette(ImmutableArray<Rgb> GameGear, ImmutableArray<Rgb> MasterSystem)
{
    public ImmutableArray<Rgb> For(Target target) => target == Target.GameGear ? GameGear : MasterSystem;
}

public sealed record Tileset(string Image, string Palette, int Columns, ImmutableArray<Tile> Tiles)
{
    /// <summary>The colours for words, if they are not the darkest and lightest. Set while a game is built, and never saved.</summary>
    public (int Dark, int Light)? Ink { get; init; }
    /// <summary>Pieces made of several tiles, such as a tree or a house, that the editor places in one go. The game does not use them.</summary>
    public ImmutableArray<TileGroup> Groups { get; init; } = [];
    /// <summary>The folder it is kept in, in the lists of the editor. Empty for none. The game does not use it.</summary>
    public string Folder { get; init; } = "";
}

/// <summary>Several tiles kept as one piece, row by row, with the same exceptions about what blocks the player as a room has.</summary>
public sealed record TileGroup(string Name, int Width, int Height, ImmutableArray<Cell> Tiles, ImmutableArray<bool?> Solid)
{
    /// <summary>It is an example of a wall, whose edges and corners the editor then picks by itself.</summary>
    public bool Joins { get; init; }
}

/// <summary>Pixels are 64 palette indexes, row by row.</summary>
public sealed record Tile(string? Name, bool Solid, ImmutableArray<byte> Pixels)
{
    /// <summary>In rooms seen from the side it can be stood on, and jumped through from below. Seen from above it does nothing.</summary>
    public bool Ledge { get; init; }
    /// <summary>How many pictures it moves through: its own, and those of the tiles that come after it in the set. 1 for a tile that keeps still.</summary>
    public int Frames { get; init; } = 1;
    /// <summary>How fast the pictures change.</summary>
    public Pace Pace { get; init; } = Pace.Normal;
    public const int MostFrames = 8;
    /// <summary>The moving tiles that one set can have.</summary>
    public const int MostMoving = 16;
    /// <summary>How many frames of the game each picture stays.</summary>
    public static int Stay(Pace pace) => pace switch { Pace.Slow => 32, Pace.Fast => 8, _ => 16 };
}

public sealed record Sprite(
    string Image, string Palette, int FrameWidth, int FrameHeight,
    ImmutableArray<ImmutableArray<byte>> Frames,
    ImmutableSortedDictionary<string, ImmutableArray<Cell>> Animations)
{
    /// <summary>The folder it is kept in, in the lists of the editor. Empty for none. The game does not use it.</summary>
    public string Folder { get; init; } = "";
}

/// <summary>A reference to a tile or sprite frame, optionally mirrored.</summary>
public readonly record struct Cell(int Index, bool FlipX = false, bool FlipY = false)
{
    public string Suffix => FlipX || FlipY ? $":{(FlipX ? "x" : "")}{(FlipY ? "y" : "")}" : "";
}

public sealed record Room
{
    public required string Name { get; init; }
    public required string Tileset { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required ImmutableArray<Cell> Tiles { get; init; }
    /// <summary>Per-cell exceptions to the tile's own solid flag; null means "use the tile".</summary>
    public ImmutableArray<bool?> Solid { get; init; } = [];
    public ImmutableArray<RoomExit> Exits { get; init; } = [];
    public ImmutableArray<PlacedObject> Objects { get; init; } = [];
    public ImmutableArray<Trigger> Triggers { get; init; } = [];
    /// <summary>The song that plays here, <see cref="Silence"/> for none, or null to leave whatever is playing alone.</summary>
    public string? Music { get; init; }
    public const string Silence = "none";
    /// <summary>The room is seen from the side: the player jumps, and things fall. Otherwise it is seen from above.</summary>
    public bool Side { get; init; }
    /// <summary>It is wider than the screen map, so the game draws it a column at a time.</summary>
    public bool IsLong => Side && Width > HardwareProfile.MapColumns;
    public static int MostColumns(bool side) => side ? HardwareProfile.LongestLevel : HardwareProfile.MapColumns;
    /// <summary>As many columns as things can be awake in at once.</summary>
    public const int AwakeColumns = 37;
    /// <summary>Where in a long level the most things can be near each other, and how many. Those on a path count wherever it goes.</summary>
    public static (int At, int Count) Crowd(Room room)
    {
        var spans = room.Objects.Select(o => (From: o.Path.Select(p => p.X).Append(o.X).Min(), To: o.Path.Select(p => p.X).Append(o.X).Max())).ToList();
        return Enumerable.Range(0, Math.Max(1, room.Width - AwakeColumns + 1)).Select(x => (At: x + AwakeColumns / 2, Count: spans.Count(s => s.To >= x && s.From < x + AwakeColumns))).MaxBy(x => x.Count);
    }
    public static int MostObjects(bool isLong) => isLong ? Validator.ObjectsPerLevel : Validator.ObjectsPerRoom;
    /// <summary>Remembered from the file so that saving does not reshuffle its symbols.</summary>
    public ImmutableDictionary<char, Cell> Legend { get; init; } = ImmutableDictionary<char, Cell>.Empty;

    /// <summary>Where the room's card sits on the map in the editor. The game does not use it.</summary>
    public MapPosition? Position { get; init; }
    public Reference? Reference { get; init; }

    /// <summary>Cells that are drawn in front of everything that moves. Set while a game is built, for the decorations of a screen. It is never saved.</summary>
    public ImmutableArray<bool> Front { get; init; } = [];

    public Cell this[int x, int y] => Tiles[y * Width + x];

    /// <summary>It can be stood on here, and jumped through from below.</summary>
    public bool IsLedge(int x, int y, Tileset tileset) => Side && tileset.Tiles[this[x, y].Index] is { Ledge: true, Solid: false } && (Solid.IsDefaultOrEmpty || Solid[y * Width + x] is null);

    public bool IsSolid(int x, int y, Tileset tileset)
    {
        int i = y * Width + x;
        return (Solid.IsDefaultOrEmpty ? null : Solid[i]) ?? tileset.Tiles[Tiles[i].Index].Solid;
    }
}

/// <summary>What every copy of an object has in common. A pushable object is always solid.</summary>
public sealed record ObjectKind(string Name, string Sprite, bool Solid = true, bool Pushable = false)
{
    public Movement Moves { get; init; }
    public Pace Pace { get; init; } = Pace.Normal;
    /// <summary>How many tiles away it notices the player, if it follows or shoots at the player.</summary>
    public int Sight { get; init; } = 6;
    public TouchAction Touch { get; init; }
    /// <summary>The variable that a touch adds to, or that opening it uses up.</summary>
    public string Counter { get; init; } = "";
    public int Amount { get; init; } = 1;
    /// <summary>Heard when the touch does something.</summary>
    public string? Sound { get; init; }
    /// <summary>It is back the next time the room is entered, instead of gone for good.</summary>
    public bool Returns { get; init; }

    /// <summary>How many hits it takes to beat it, or 0 if the player's attack does nothing to it.</summary>
    public int Strength { get; init; }
    public const int MostStrength = 50;
    /// <summary>Heard when it is beaten.</summary>
    public string? BeatenSound { get; init; }
    /// <summary>The kind of object that it turns into when it is beaten, or null if it just goes.</summary>
    public string? Leaves { get; init; }
    /// <summary>Once beaten it never comes back. Otherwise it is there again the next time the room is entered.</summary>
    public bool StaysBeaten { get; init; }
    /// <summary>The sprite that it shoots at the player, or null if it does not shoot.</summary>
    public string? Shot { get; init; }
    public string? ShotSound { get; init; }

    /// <summary>In a room seen from the side, the player can land on it, which counts as a hit, instead of being hurt.</summary>
    public bool CanBeJumpedOn => Strength > 0 && Touch == TouchAction.Hurt;
    /// <summary>It does things by itself, so the game has to look after it all the time.</summary>
    public bool Acts => Moves != Movement.None || Shot is not null;
    /// <summary>It goes after the player, round walls.</summary>
    public bool Follows => Moves is Movement.Chase or Movement.Guard;
    /// <summary>It can be somewhere else than where it was placed.</summary>
    public bool CanMove => Pushable || Moves != Movement.None;
    /// <summary>The game remembers that this one was taken or opened.</summary>
    public bool IsRemembered => Touch is TouchAction.Collect or TouchAction.Unlock && !Returns;
    /// <summary>The game remembers that this one was taken, opened or beaten.</summary>
    public bool CanBeGone => IsRemembered || Strength > 0 && StaysBeaten;
    /// <summary>An animation for each way it can face, as the player has.</summary>
    public static bool Faces(Sprite sprite) => Validator.PlayerAnimations.All(a => sprite.Animations.TryGetValue(a, out var steps) && !steps.IsDefaultOrEmpty);
}

/// <summary>A guard walks its path until it sees the player, follows, and goes back when it has lost them.</summary>
public enum Movement { None, Wander, Path, Chase, Guard }
public enum Pace { Slow, Normal, Fast }
/// <summary>At a checkpoint the player starts again after losing.</summary>
public enum TouchAction { None, Collect, Hurt, Unlock, Checkpoint }

public enum AttackWay { Swing, Throw }

public enum JumpHeight { Low, Normal, High }
/// <summary>How the player jumps in rooms seen from the side.</summary>
public sealed record PlayerJump
{
    public int Button { get; init; } = 1;
    /// <summary>Two tiles, four or six. Letting go of the button early makes it lower.</summary>
    public JumpHeight Height { get; init; } = JumpHeight.Normal;
    public string? Sound { get; init; }
    /// <summary>The first speed upwards, in sixteenths of a pixel for each frame.</summary>
    public static int Speed(JumpHeight height) => height switch { JumpHeight.Low => 48, JumpHeight.High => 80, _ => 66 };
}

/// <summary>What happens when the player presses the attack button.</summary>
/// <param name="Sprite">What is swung or thrown. With an animation for each way, as the player has, it is seen from that side.</param>
public sealed record PlayerAttack(AttackWay Way, string Sprite)
{
    public int Button { get; init; } = 2;
    /// <summary>How many hits each one counts for.</summary>
    public int Strength { get; init; } = 1;
    public const int MostStrength = 9;
    public string? Sound { get; init; }
    /// <summary>A variable that must be 1 or more, such as a sword that has to be found first, or null.</summary>
    public string? Needs { get; init; }
    /// <summary>Each attack takes 1 from <see cref="Needs"/>, as with arrows or stones.</summary>
    public bool UsesUp { get; init; }
}

/// <summary>One object in a room, two tiles wide and high. It returns to this place whenever the room is entered.</summary>
public sealed record PlacedObject(string Name, string Kind, int X, int Y)
{
    /// <summary>Where it walks to, one after the other, before it goes back to its own place and starts again. Only used if its kind walks a path or guards one.</summary>
    public ImmutableArray<MapPosition> Path { get; init; } = [];
    public const int MostStops = 8;

    public bool Equals(PlacedObject? other) => other is not null && (Name, Kind, X, Y) == (other.Name, other.Kind, other.X, other.Y) && Path.AsSpan().SequenceEqual(other.Path.AsSpan());
    public override int GetHashCode() => HashCode.Combine(Name, Kind, X, Y, Path.Length);
}

public sealed record RoomExit(int X, int Y, int Width, int Height, string To, int ToX, int ToY);

public sealed record MapPosition(int X, int Y);

/// <summary>A tracing guide shown in the editor only. Sizes are in room pixels; crops are fractions of the picture.</summary>
public sealed record Reference(string Image)
{
    /// <summary>Per cent.</summary>
    public double Opacity { get; init; } = 55;
    /// <summary>Per cent. 100 shows one picture pixel on one room pixel.</summary>
    public double Scale { get; init; } = 100;
    public double X { get; init; }
    public double Y { get; init; }
    public double CropLeft { get; init; }
    public double CropTop { get; init; }
    public double CropRight { get; init; }
    public double CropBottom { get; init; }
    public bool Visible { get; init; } = true;
    public bool Locked { get; init; }
    public bool Snap { get; init; }
    /// <summary>Under the tiles instead of over them.</summary>
    public bool Under { get; init; }
}
