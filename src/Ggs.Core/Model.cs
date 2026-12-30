using System.Collections.Immutable;

namespace Ggs.Core;

// The model is immutable. An edit makes a new Project that shares everything it did not
// change, so undo is a list of past projects and a build can never see a half-made edit.

public sealed record Project(
    ProjectSettings Settings,
    ImmutableSortedDictionary<string, Palette> Palettes,
    ImmutableSortedDictionary<string, Tileset> Tilesets,
    ImmutableSortedDictionary<string, Sprite> Sprites,
    ImmutableSortedDictionary<string, Room> Rooms);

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

public sealed record PlayerStart(string Sprite, string Room, int X, int Y);

public sealed record Palette(ImmutableArray<Rgb> GameGear, ImmutableArray<Rgb> MasterSystem)
{
    public ImmutableArray<Rgb> For(Target target) => target == Target.GameGear ? GameGear : MasterSystem;
}

public sealed record Tileset(string Image, string Palette, int Columns, ImmutableArray<Tile> Tiles);

/// <summary>Pixels are 64 palette indexes, row by row.</summary>
public sealed record Tile(string? Name, bool Solid, ImmutableArray<byte> Pixels);

public sealed record Sprite(
    string Image, string Palette, int FrameWidth, int FrameHeight,
    ImmutableArray<ImmutableArray<byte>> Frames,
    ImmutableSortedDictionary<string, ImmutableArray<Cell>> Animations);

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
    /// <summary>Remembered from the file so that saving does not reshuffle its symbols.</summary>
    public ImmutableDictionary<char, Cell> Legend { get; init; } = ImmutableDictionary<char, Cell>.Empty;

    public Cell this[int x, int y] => Tiles[y * Width + x];

    public bool IsSolid(int x, int y, Tileset tileset)
    {
        int i = y * Width + x;
        return (Solid.IsDefaultOrEmpty ? null : Solid[i]) ?? tileset.Tiles[Tiles[i].Index].Solid;
    }
}

public sealed record RoomExit(int X, int Y, int Width, int Height, string To, int ToX, int ToY);
