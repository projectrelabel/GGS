using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>The small digits and pictures for counts on screen, in whichever of the game's own colours are nearest.</summary>
public static class HudArt
{
    // # is light, + the picture's own colour, - its darker shade, o the outline.
    private static readonly string[] Digits =
    [
        "..oooo..|.o####o.|o##oo##o|o##oo##o|o##oo##o|o##oo##o|.o####o.|..oooo..",
        "...ooo..|..o##o..|.o###o..|..o##o..|..o##o..|..o##o..|.o####o.|..oooo..",
        "..oooo..|.o####o.|o##oo##o|.oooo##o|..o###o.|.o##ooo.|o######o|.oooooo.",
        "..oooo..|.o####o.|o#ooo##o|..o###o.|..ooo##o|o#ooo##o|.o####o.|..oooo..",
        "...oooo.|..o###o.|.o####o.|o##o##o.|o######o|.ooo##o.|...o##o.|....oo..",
        ".oooooo.|o######o|o##oooo.|o#####o.|.oooo##o|o##oo##o|.o####o.|..oooo..",
        "..oooo..|.o####o.|o##oooo.|o#####o.|o##oo##o|o##oo##o|.o####o.|..oooo..",
        ".oooooo.|o######o|.oooo##o|...o##o.|..o##o..|..o##o..|..o##o..|...oo...",
        "..oooo..|.o####o.|o##oo##o|.o####o.|o##oo##o|o##oo##o|.o####o.|..oooo..",
        "..oooo..|.o####o.|o##oo##o|o##oo##o|.o#####o|.oooo##o|.o####o.|..oooo..",
        "........|........|........|........|........|........|........|........",
    ];

    private static string Picture(HudIcon icon) => icon switch
    {
        HudIcon.Heart => ".oo..oo.|o++oo++o|o+#++++o|o++++++o|o-++++-o|.o-++-o.|..o--o..|...oo...",
        HudIcon.Key => "..ooo...|.o+++o..|o+ooo+o.|o+ooo+o.|.o+++ooo|..oo++++|...oo-o-|.....ooo",
        HudIcon.Coin => "..oooo..|.o++++o.|o+##++-o|o+#+++-o|o++++--o|o+++---o|.o----o.|..oooo..",
        HudIcon.Gem => "........|.oooooo.|o+##++-o|o+#++--o|.o+++-o.|..o+-o..|...oo...|........",
        HudIcon.Star => "...oo...|..o++o..|ooo++ooo|o++++++o|.o++++o.|o++oo++o|o-o..o-o|.oo..oo.",
        _ => Digits[10],
    };
    private static Rgb Colour(HudIcon icon) => icon switch { HudIcon.Heart => new(238, 51, 68), HudIcon.Gem => new(68, 204, 238), _ => new(255, 204, 51) };

    public static byte[] Digit(int n, Palette palette) => Draw(Digits[n], new(255, 255, 255), palette);
    public static byte[] Icon(HudIcon icon, Palette palette) => Draw(Picture(icon), Colour(icon), palette);

    private static byte[] Draw(string rows, Rgb colour, Palette palette)
    {
        // Entry 0 is see-through. The same entries serve both consoles.
        byte Nearest(Rgb wanted) => (byte)Enumerable.Range(1, 15).MinBy(i => Distance(palette.GameGear[i], wanted) + Distance(palette.MasterSystem[i], wanted));
        static int Distance(Rgb a, Rgb b) => (a.R - b.R) * (a.R - b.R) * 3 + (a.G - b.G) * (a.G - b.G) * 4 + (a.B - b.B) * (a.B - b.B) * 2;
        byte dark = Nearest(new(0, 0, 0)), light = Nearest(new(255, 255, 255)), main = Nearest(colour), shade = Nearest(new((byte)(colour.R * 2 / 3), (byte)(colour.G * 2 / 3), (byte)(colour.B * 2 / 3)));
        return [.. rows.Where(c => c != '|').Select(c => c switch { '#' => light, '+' => main, '-' => shade, 'o' => dark, _ => (byte)0 })];
    }
}
