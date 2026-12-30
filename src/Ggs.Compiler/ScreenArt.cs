using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>The frames and ornaments that every project can use, in whichever of its own colours are nearest.</summary>
public static class ScreenArt
{
    // ---- Frames. One tile for the edges, seen from outside in, and one for the corners. # is the frame's colour, - is between that and the paper, o is the paper.

    private static (string Edge, string Corner) Frame(FrameKind kind) => kind switch
    {
        FrameKind.Line => ("........|........|........|########|........|........|........|........",
                           "........|........|........|...#####|...#....|...#....|...#....|...#...."),
        FrameKind.Double => ("........|........|########|........|........|########|........|........",
                             "........|........|..######|..#.....|..#.....|..#..###|..#..#..|..#..#.."),
        // Dots that thin out towards the edge, and a line inside them.
        FrameKind.Stipple => ("#.......|....#...|..#...#.|#...#...|.#.#.#.#|#.#.#.#.|oooooooo|########",
                              "#.......|....#...|..#...#.|#...#...|.#.#.#.#|#.#.#.#.|.#.#.#oo|#.#.#.o#"),
        FrameKind.Corners => ("........|........|........|........|........|........|........|........",
                              "........|.#######|.#######|.##-----|.##-....|.##-....|.##-....|.##-...."),
        FrameKind.Rope => ("........|oooooooo|##--##--|#--##--#|--##--##|oooooooo|........|........",
                           ".oooooo.|o####--o|o#--##-o|o#-oo##o|o##oo--o|o-##--#o|o--##-#o|.oooooo."),
        FrameKind.Leaves => ("........|..##....|.#--#...|#----#..|########|....#--#|.....##.|........",
                             "........|.###....|.#--##..|.#---#..|..#--###|..##-#..|....##..|....#..."),
        FrameKind.Stones => ("########|#-----#-|#-----#-|#######-|--#----#|--#----#|########|oooooooo",
                             "########|#------#|#------#|#--##--#|#--##--#|#------#|#------#|########"),
        FrameKind.Waves => ("........|........|..##....|.#..#...|#....#.#|......#.|........|........",
                            "........|........|...##...|..#..#..|..#..#.#|...##.#.|....#...|...#...."),
        FrameKind.Gears => ("........|##..##..|##..##..|########|--------|########|........|........",
                            "..##.##.|.#######|##-----#|##-oo-##|.#-oo-##|##-----#|.#######|.##.##.."),
        _ => ("", ""),
    };

    internal static void DrawFrame(FrameKind kind, ScreenStage.Canvas canvas, int wide, int high, int line, int shade, int paper)
    {
        if (kind == FrameKind.None) return;
        var (edge, corner) = Frame(kind);
        void Tile(string art, int left, int top, bool turn, bool flipX, bool flipY)
        {
            string[] rows = art.Split('|');
            for (int i = 0; i < 64; i++)
            {
                int x = i % 8, y = i / 8, fx = flipX ? 7 - x : x, fy = flipY ? 7 - y : y;
                int colour = (turn ? rows[fx][fy] : rows[fy][fx]) switch { '#' => line, '-' => shade, 'o' => paper, _ => -1 };
                if (colour >= 0) canvas.Set(left * 8 + x, top * 8 + y, colour);
            }
        }
        for (int x = 1; x < wide - 1; x++) { Tile(edge, x, 0, false, false, false); Tile(edge, x, high - 1, false, false, true); }
        for (int y = 1; y < high - 1; y++) { Tile(edge, 0, y, true, false, false); Tile(edge, wide - 1, y, true, true, false); }
        foreach (var (x, y) in new[] { (0, 0), (wide - 1, 0), (0, high - 1), (wide - 1, high - 1) }) Tile(corner, x, y, false, x > 0, y > 0);
        if (kind != FrameKind.Corners) return;
        // The arms of the corners are three tiles long.
        const string arm = "........|########|########|--------|........|........|........|........", end = "........|######..|#####...|----....|........|........|........|........";
        for (int n = 1; n <= 2; n++)
            foreach (bool right in new[] { false, true })
                foreach (bool bottom in new[] { false, true })
                {
                    Tile(n == 2 ? end : arm, right ? wide - 1 - n : n, bottom ? high - 1 : 0, false, right, bottom);
                    Tile(n == 2 ? end : arm, right ? wide - 1 : 0, bottom ? high - 1 - n : n, true, right, bottom);
                }
    }

    // ---- Ornaments, 16 by 16. Rows of 8 are mirrored. o is the outline, # is light, + and - are the first colour and its shade, * and = the second.

    private static (string Art, Rgb First, Rgb Second) Picture(OrnamentPicture picture) => picture switch
    {
        OrnamentPicture.Star => (".......o|......o+|......o+|.....o++|.....o++|ooooo+++|o+++++++|.o+++++#|..o+++##|...o++++|...o++++|..o+++++|..o+++--|.o++--oo|.o--oo..|..oo....", Gold, White),
        OrnamentPicture.Heart => ("................|..oooo....oooo..|.o++++o..o++++o.|o++##++oo++++++o|o+##++++++++++-o|o+#+++++++++++-o|o+++++++++++++-o|o++++++++++++--o|.o+++++++++++-o.|..o+++++++++-o..|...o+++++++-o...|....o+++++-o....|.....o+++-o.....|......o+-o......|.......oo.......|................", Red, White),
        OrnamentPicture.Moon => (".....ooooo......|...oo+++o.......|..o++++o........|.o++++o.........|.o+++o..........|o+++-o..........|o+++-o..........|o+++-o..........|o+++-o........o.|o+++-o.......o+o|.o+++-o.....o+o.|.o+++--ooooo+-o.|..o+++-----+-o..|...oo++++++-o...|.....oo+++oo....|.......ooo......", new(238, 238, 187), White),
        OrnamentPicture.Sun => ("...o...o|..o+o.o+|...o+oo+|.o..oooo|o+ooo+++|.o+o++++|..oo+++#|ooo+++##|++o+++##|ooo++++#|..oo++++|.o+o-+++|o+ooo--+|.o..oooo|...o+oo+|..o+o.o+", Gold, White),
        OrnamentPicture.Crown => ("........|.......o|......o*|.......o|o......o|*o....o+|oo....o+|o+o..o++|o++oo+++|o+++++++|o+++++++|o++++*++|o+++++++|oooooooo|o-------|oooooooo", Gold, Red),
        OrnamentPicture.Skull => ("....oooo|..oo####|.o######|.o######|o#######|o##ooo##|o#ooooo#|o#ooooo#|o##ooo##|.o#####o|..o####o|...o####|...o#o#o|...o#o#o|....ooo-|......oo", White, White),
        OrnamentPicture.Candle => (".......o|......o*|......o*|.....o**|.....o*#|......o*|.......o|....oooo|....o###|....o##+|....o##+|....o##+|....o##+|.oooo##+|.o===ooo|..oooooo", new(238, 221, 187), new(255, 170, 34)),
        OrnamentPicture.Book => ("................|.oooooo..oooooo.|o######oo######o|o#----##o##---#o|o######oo######o|o#-----#o#----#o|o######oo######o|o#----##o##---#o|o######oo######o|o#-----#o#----#o|o######oo######o|o######oo######o|o+ooooo##ooooo+o|o++++++oo++++++o|.oooooo..oooooo.|................", new(153, 68, 34), White),
        OrnamentPicture.Eye => ("........|........|.....ooo|...oo###|..o##+++|.o##++oo|o###+ooo|o###+oo#|o###+ooo|.o##++oo|..o##+++|...oo###|.....ooo|........|........|........", new(51, 170, 102), White),
        OrnamentPicture.Flower => ("....ooo.....ooo.|...o+++ooo.o+++o|...o++++++oo+++o|....o++***++++o.|..ooo+*###*+ooo.|.o+++**###**+++o|.o+++**###**+++o|..ooo+*###*+ooo.|....o++***++o...|...o+++o+++++o..|...o+++oo+++oo..|....ooo.ooooo...|......o--o......|...ooo--o.......|..o----o........|...oooo.........", new(238, 102, 170), Gold),
        OrnamentPicture.Key => ("....oooo........|..oo++++oo......|.o+++oo+++o.....|.o++o..o++o.....|o++o....o++o....|o++o....o++o....|.o++o..o++o.....|.o+++oo+++o.....|..oo++++++o.....|....oooo+++o....|.......o+++o....|........o+++oo..|.........o++++o.|........o++o+++o|........o+o.o++o|.........o...oo.", Gold, White),
        OrnamentPicture.Sword => ("............ooo.|...........o##-o|..........o##--o|.........o##--o.|........o##--o..|.......o##--o...|......o##--o....|.oo..o##--o.....|.o+oo##--o......|..o++o--o.......|..o+++oo........|...o+++o........|..o*oo++o.......|.o*=o.ooo.......|o*=o............|.oo.............", Gold, new(153, 85, 51)),
        OrnamentPicture.Gem => ("........|..oooooo|.o###++#|o###++##|o+++++++|oooooooo|o++++o++|.o+++o++|..o++o++|...o++o+|....o+o+|.....oo+|......o+|.......o|........|........", new(68, 204, 238), White),
        _ => (".......o|......o+|......oo|....oo++|...o+++#|..o+++##|..o+++#+|..o+++#+|..o+++#+|..o+++#+|.o++++#+|.o++++++|o+------|oooooooo|......o*|.......o", Gold, new(153, 85, 51)), // a bell
    };
    private static readonly Rgb Gold = new(255, 204, 51), Red = new(238, 51, 68), White = new(255, 255, 255);

    /// <summary>The ornament as entries of this palette, with -1 where it is see-through, and its width in pixels.</summary>
    public static (int[] Pixels, int Width) Draw(Project project, Ornament ornament, Palette palette)
    {
        if (ornament.Sprite is not { } id)
        {
            var (art, first, second) = Picture(ornament.Picture);
            static Rgb Shade(Rgb c) => new((byte)(c.R * 2 / 3), (byte)(c.G * 2 / 3), (byte)(c.B * 2 / 3));
            var colours = new Dictionary<char, int> { ['o'] = Nearest(palette, new(0, 0, 0)), ['#'] = Nearest(palette, White), ['+'] = Nearest(palette, first), ['-'] = Nearest(palette, Shade(first)), ['*'] = Nearest(palette, second), ['='] = Nearest(palette, Shade(second)), ['.'] = -1 };
            var rows = art.Split('|').Select(r => r.Length == 8 ? r + string.Concat(r.Reverse()) : r);
            return ([.. rows.SelectMany(r => ornament.Flip ? r.Reverse() : r).Select(c => colours[c])], 16);
        }
        var sprite = project.Sprites[id];
        var from = project.Palettes[sprite.Palette];
        // The two palettes need not agree, so each colour becomes the one that is nearest on both consoles.
        int[] map = [-1, .. Enumerable.Range(1, 15).Select(i => from == palette ? i : Nearest(palette, from.GameGear[i], from.MasterSystem[i]))];
        var cell = ScreenPicture.Still(sprite);
        return ([.. TileConverter.Flip(sprite.Frames[cell.Index], sprite.FrameWidth, cell.FlipX ^ ornament.Flip, cell.FlipY).Select(p => map[p])], sprite.FrameWidth);
    }

    /// <summary>How large an ornament is, in tiles.</summary>
    public static (int Width, int Height) Size(Project project, Ornament ornament) =>
        ornament.Sprite is { } id && project.Sprites.TryGetValue(id, out var sprite) ? ((sprite.FrameWidth + 7) / 8, (sprite.FrameHeight + 7) / 8) : (2, 2);

    /// <summary>The colour half way between two others. It is one of the two if there is none.</summary>
    internal static int Between(Palette palette, int a, int b)
    {
        static Rgb Mix(Rgb a, Rgb b) => new((byte)((a.R + b.R) / 2), (byte)((a.G + b.G) / 2), (byte)((a.B + b.B) / 2));
        return Nearest(palette, Mix(palette.GameGear[a], palette.GameGear[b]), Mix(palette.MasterSystem[a], palette.MasterSystem[b]));
    }

    private static int Nearest(Palette palette, Rgb wanted) => Nearest(palette, wanted, wanted);
    private static int Nearest(Palette palette, Rgb gameGear, Rgb masterSystem)
    {
        static int Distance(Rgb a, Rgb b) => (a.R - b.R) * (a.R - b.R) * 3 + (a.G - b.G) * (a.G - b.G) * 4 + (a.B - b.B) * (a.B - b.B) * 2;
        return Enumerable.Range(1, 15).MinBy(i => Distance(palette.GameGear[i], gameGear) + Distance(palette.MasterSystem[i], masterSystem));
    }
}
