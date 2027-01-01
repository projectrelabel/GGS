using System.Collections.Immutable;

namespace Ggs.Core;

public enum Target { GameGear, MasterSystem }

/// <summary>Every hardware limit the studio relies on. Sources are listed in docs/PLAN.md, section 8.</summary>
public sealed record HardwareProfile(
    Target Target, string DisplayName, string Extension,
    int ViewWidth, int ViewHeight, int ViewX, int ViewY,
    int LevelsPerChannel, int BytesPerColour, byte RegionCode)
{
    public const int FrameWidth = 256, FrameHeight = 192;
    public const int MapColumns = 32, MapRows = 28;
    /// <summary>A level seen from the side can be longer than the screen map: the game replaces its columns on the way. Places in tiles stay below 256, with room for what sticks out.</summary>
    public const int LongestLevel = 240;
    public const int TileSize = 8, BytesPerTile = 32;
    public const int VideoRam = 16 * 1024;
    /// <summary>512 patterns fit in video RAM; the screen map and sprite table take the last 64.</summary>
    public const int FreeTiles = 448;
    public const int SpriteTileBase = 256;
    public const int BackgroundTiles = SpriteTileBase, SpriteTiles = FreeTiles - SpriteTileBase;
    public const int ColoursPerPalette = 16;
    public const int Sprites = 64, SpritesPerLine = 8;
    public const int WorkRam = 8 * 1024;
    /// <summary>The top 16 bytes mirror the mapper registers.</summary>
    public const int UsableRam = WorkRam - 16;
    public const int BankSize = 16 * 1024;
    /// <summary>Banks 0 and 1 stay in place; data is paged into the third slot.</summary>
    public const int FirstDataBank = 2;
    public const int MaxRom = 512 * 1024;
    public const int CpuClockNtsc = 3_579_545, CpuClockPal = 3_546_895;

    public static readonly HardwareProfile GameGear =
        new(Target.GameGear, "Game Gear", ".gg", 160, 144, 48, 24, 16, 2, 0x7);
    public static readonly HardwareProfile MasterSystem =
        new(Target.MasterSystem, "Master System", ".sms", 256, 192, 0, 0, 4, 1, 0x4);

    public static HardwareProfile For(Target target) => target == Target.GameGear ? GameGear : MasterSystem;

    public int ColourCount => LevelsPerChannel * LevelsPerChannel * LevelsPerChannel;
    private int Step => 255 / (LevelsPerChannel - 1);

    public bool CanShow(Rgb c) => c.R % Step == 0 && c.G % Step == 0 && c.B % Step == 0;
    public Rgb Nearest(Rgb c) => new(Snap(c.R), Snap(c.G), Snap(c.B));
    private byte Snap(byte v) => (byte)((v + Step / 2) / Step * Step);

    /// <summary>Colour RAM bytes: %00BBGGRR on Master System, %GGGGRRRR %0000BBBB on Game Gear.</summary>
    public ImmutableArray<byte> Encode(Rgb c)
    {
        if (!CanShow(c)) throw new ArgumentException($"{DisplayName} cannot show {c}.");
        int r = c.R / Step, g = c.G / Step, b = c.B / Step;
        return Target == Target.GameGear ? [(byte)(g << 4 | r), (byte)b] : [(byte)(b << 4 | g << 2 | r)];
    }
}

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public override string ToString() => $"#{R:x2}{G:x2}{B:x2}";

    /// <summary>The short form keeps Game Gear palettes readable: #fd6.</summary>
    public string ToShortString() =>
        R % 17 == 0 && G % 17 == 0 && B % 17 == 0 ? $"#{R / 17:x}{G / 17:x}{B / 17:x}" : ToString();

    public static bool TryParse(string? text, out Rgb colour)
    {
        colour = default;
        if (text is null || text.Length is not (4 or 7) || text[0] != '#') return false;
        if (!int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out int v)) return false;
        colour = text.Length == 4
            ? new((byte)((v >> 8) * 17), (byte)((v >> 4 & 15) * 17), (byte)((v & 15) * 17))
            : new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}
