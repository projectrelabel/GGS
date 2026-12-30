using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;

namespace Ggs.Tests;

public class PortingTests
{
    private static readonly Rgb[] Greens = [new(0x55, 0x61, 0x37), new(0x6e, 0x7c, 0x4b), new(0x81, 0x92, 0x56), new(0xa3, 0xb8, 0x75)];

    /// <summary>A made-up title screen in four colours: a dotted frame, large letters with shadows, thin lines and small marks.</summary>
    private static byte[] Artwork(int w, int h)
    {
        var art = Enumerable.Repeat((byte)1, w * h).ToArray();
        void Dot(int x, int y, byte c) { if (x >= 0 && y >= 0 && x < w && y < h) art[y * w + x] = c; }
        void Box(int x, int y, int bw, int bh, byte c) { for (int j = 0; j < bh; j++) for (int i = 0; i < bw; i++) Dot(x + i, y + j, c); }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if ((x < 8 || y < 8 || x >= w - 8 || y >= h - 8) && (x + y) % 2 == 0) Dot(x, y, 0);
        for (int n = 0; n < 9; n++)
        {
            int x = 24 + n * 21;
            Box(x + 1, 25, 5, 24, 0); Box(x, 24, 5, 24, 3); Box(x + 5, 24 + n * 2, 8, 4, 3); Box(x + 5, 29 + n * 2, 7, 1, 0);
        }
        var random = new Random(5);
        for (int n = 0; n < 14; n++)
        {
            int x = random.Next(20, w - 20), y = random.Next(70, h - 20);
            for (int i = 0; i < 40; i++) { Dot(x, y, 3); if (random.Next(2) == 0) x += random.Next(3) - 1; else y += random.Next(3) - 1; if (i % 9 == 0) Box(x, y, 6, 4, 2); }
        }
        for (int n = 0; n < 200; n++) Dot(random.Next(60, w - 60), random.Next(80, h - 20), 0);
        return art;
    }

    /// <summary>What a camera or a video makes of it: larger by any amount, soft, brighter in one place than another, and grainy.</summary>
    private static SourcePicture Film(byte[] art, int w, int h, double size, double startX, double startY, bool uneven, int grain)
    {
        int pw = (int)(w * size + startX), ph = (int)(h * size + startY);
        var random = new Random(9);
        var rgba = new byte[pw * ph * 4];
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
            {
                double r = 0, g = 0, b = 0;
                const int fine = 6;
                for (int j = 0; j < fine; j++)
                    for (int i = 0; i < fine; i++)
                    {
                        // Each point of the film sees a little more than its own place.
                        int ax = Math.Clamp((int)Math.Floor((x + 0.5 + (i + 0.5 - fine / 2.0) / fine * 1.4 - startX) / size), 0, w - 1), ay = Math.Clamp((int)Math.Floor((y + 0.5 + (j + 0.5 - fine / 2.0) / fine * 1.4 - startY) / size), 0, h - 1);
                        var c = Greens[art[ay * w + ax]];
                        r += c.R; g += c.G; b += c.B;
                    }
                double u = 2.0 * x / pw - 1, v = 2.0 * y / ph - 1, light = (uneven ? 1.08 - 0.16 * v * v - 0.1 * u * u + 0.05 * u : 1) / (fine * fine);
                int noise = grain == 0 ? 0 : random.Next(-grain, grain + 1), at = (y * pw + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (Byte(r * light + noise), Byte(g * light + noise), Byte(b * light + noise), 255);
            }
        return new(pw, ph, rgba);
        static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
    }

    private static SourcePicture Enlarge(byte[] art, int w, int h, int times) =>
        new(w * times, h * times, [.. Enumerable.Range(0, w * h * times * times).SelectMany(i => { var c = Greens[art[i / (w * times) / times * w + i % (w * times) / times]]; return new byte[] { c.R, c.G, c.B, 255 }; })]);

    private static Area All(SourcePicture p) => new(0, 0, p.Width, p.Height);

    [Theory]
    [InlineData(2.56, 0, 0, true, 4)]
    [InlineData(2.56, 1.3, 0.7, false, 0)]
    [InlineData(3.37, 2, 1, true, 6)]
    [InlineData(5.2, 0, 3, true, 6)]
    public void A_filmed_screen_gives_back_the_pixels_that_were_drawn(double size, double startX, double startY, bool uneven, int grain)
    {
        const int w = 236, h = 150;
        var art = Artwork(w, h);
        var film = Film(art, w, h, size, startX, startY, uneven, grain);
        var found = Porting.Recover(film, new(All(film)));
        Assert.Equal(size, found.Grid.StepX, 0.01);
        Assert.Equal(size, found.Grid.StepY, 0.01);
        Assert.False(found.IsClean);
        Assert.Equal(uneven, found.EvenedLight);
        Assert.Equal(4, found.Colours.Length);
        // A strip of the edge may be there twice, so look for the best place.
        double best = 0;
        for (int dy = 0; dy <= found.Height - h + 1; dy++)
            for (int dx = 0; dx <= found.Width - w + 1; dx++)
            {
                int same = 0;
                for (int y = 0; y < h - 1; y++) for (int x = 0; x < w - 1; x++) if (y + dy < found.Height && x + dx < found.Width && found.Indexes[(y + dy) * found.Width + x + dx] == art[y * w + x]) same++;
                best = Math.Max(best, (double)same / ((w - 1) * (h - 1)));
            }
        Assert.InRange(best, 0.985, 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_clean_screenshot_is_kept_exactly(int times)
    {
        const int w = 160, h = 144;
        var art = Artwork(w, h);
        var shot = Enlarge(art, w, h, times);
        var ported = Porting.Port(shot, new(All(shot)) { MostTiles = 256 });
        var own = ported.Original;
        Assert.Equal((w, h, true, false), (own.Width, own.Height, own.IsClean, own.EvenedLight));
        Assert.Equal(art.Select(i => Greens[i]), own.Indexes.Select(i => own.Colours[i]));
        Assert.Equal((20, 18), (ported.Width, ported.Height));
        if (ported.Different <= 256) Assert.Equal(0, ported.Changed);
        Assert.Equal(ported.Changed > 0, ported.Different > 256);
    }

    [Fact]
    public void A_small_part_uses_the_pixel_size_of_the_whole_picture()
    {
        var film = Film(Artwork(236, 150), 236, 150, 2.56, 0, 0, true, 4);
        // One letter, with hardly any edges of its own.
        var letter = Porting.Recover(film, new(new(58, 58, 44, 70)));
        Assert.Equal(2.56, letter.Grid.StepX, 0.02);
        Assert.InRange(letter.Width, 16, 18);
    }

    [Fact]
    public void Bars_are_cut_off_and_a_picture_without_pixels_still_works()
    {
        const int w = 200, h = 120;
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool inside = x is >= 12 and < 190 && y is >= 9 and < 100;
                // Slow changes of colour, as in a painting. There is nothing here to find a grid in.
                (rgba[(y * w + x) * 4], rgba[(y * w + x) * 4 + 1], rgba[(y * w + x) * 4 + 2], rgba[(y * w + x) * 4 + 3]) = inside ? ((byte)(40 + x), (byte)(60 + y), (byte)(200 - x / 2 - y / 2), (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)255);
            }
        var picture = new SourcePicture(w, h, rgba);
        var part = Porting.Trim(picture);
        Assert.Equal(new(12, 9, 178, 91), part);
        var ported = Porting.Port(picture, new(part) { Size = PortSize.Own });
        Assert.False(ported.Original.Grid.IsFound);
        Assert.Equal((23, 12), (ported.Width, ported.Height));
        Assert.InRange(ported.Tiles.Length, 1, 200);
        var plain = new SourcePicture(40, 40, [.. Enumerable.Repeat((byte)255, 6400)]);
        Assert.Equal(new(0, 0, 40, 40), Porting.Trim(plain));
        Assert.Single(Porting.Port(plain, new(All(plain))).Tiles);
        Assert.Equal((20, 18), Porting.Port(new(1, 1, [9, 9, 9, 255]), new(new(0, 0, 1, 1))) is var tiny ? (tiny.Width, tiny.Height) : default);
    }

    [Fact]
    public void Sizes_limits_and_existing_sets_are_kept_to()
    {
        const int w = 236, h = 150;
        var shot = Enlarge(Artwork(w, h), w, h, 2);
        foreach (var (size, wide, high) in new[] { (PortSize.WholeGameGear, 20, 18), (PortSize.FillGameGear, 20, 18), (PortSize.WholeMasterSystem, 32, 24), (PortSize.Own, 30, 19) })
        {
            var p = Porting.Port(shot, new(All(shot)) { Size = size, MostTiles = 90 });
            Assert.Equal((wide, high), (p.Width, p.Height));
            Assert.InRange(p.Tiles.Length, 1, 90);
            Assert.All(p.Cells, c => Assert.InRange(c.Index, 0, p.Tiles.Length - 1));
            Assert.True(p.Different > 90 && p.Changed > 0);
        }
        // The shades of a game in one colour stay apart, and in order, on both consoles.
        var found = Porting.Recover(shot, new(All(shot)));
        var palette = Porting.PaletteFor(found);
        foreach (var target in new[] { palette.GameGear, palette.MasterSystem })
        {
            Assert.Equal(4, target.Take(4).Distinct().Count());
            var light = target.Take(4).Zip(found.Colours).OrderBy(c => c.Second.G).Select(c => c.First.R * 3 + c.First.G * 6 + c.First.B).ToList();
            Assert.Equal(light.Order(), light);
            Assert.All(target.Take(4), c => Assert.True(c.G >= c.R && c.G > c.B, c + " is not a green"));
            Assert.All(palette.MasterSystem, c => Assert.True(HardwareProfile.MasterSystem.CanShow(c)));
        }
        // A second screenshot of the same game shares the first one's tiles.
        var first = Porting.Port(shot, new(All(shot)) { MostTiles = 150 });
        var second = Porting.Port(shot, new(All(shot)) { MostTiles = 150, Existing = first.Tiles, Palette = first.Palette });
        Assert.Equal(first.Tiles.Select(t => t.Pixels.ToArray()), second.Tiles.Select(t => t.Pixels.ToArray()));
        var named = first.Tiles.SetItem(3, first.Tiles[3] with { Name = "leaf", Solid = true });
        Assert.Equal("leaf", Porting.Port(shot, new(new(0, 0, 200, 200)) { MostTiles = 170, Existing = named, Palette = first.Palette }).Tiles[3].Name);
    }

    [Fact]
    public void A_character_is_cut_out_of_its_background()
    {
        const int w = 30, h = 26;
        var art = Enumerable.Repeat((byte)1, w * h).ToArray();
        for (int y = 5; y < 19; y++) for (int x = 8; x < 20; x++) art[y * w + x] = (byte)(x is 8 or 19 || y is 5 or 18 ? 0 : 3);
        art[10 * w + 12] = 1; // an eye in the colour of the background
        var shot = Enlarge(art, w, h, 4);
        var p = Support.LoadSample("first-steps");
        var palette = p.Palettes[p.Sprites[p.Settings.Player.Sprite].Palette];
        var own = Porting.Recover(shot, new(All(shot)) { PixelSize = 4 });
        Assert.Equal((w, h), (own.Width, own.Height));
        var cut = Porting.CutOut(own, palette, oneFrame: true);
        Assert.Equal((16, 16), (cut.Width, cut.Height));
        Assert.Equal(12 * 14, cut.Indexes.Count(i => i != 0));
        Assert.All(Enumerable.Range(0, 16), x => Assert.Equal(x is >= 2 and < 14, cut.Indexes[15 * 16 + x] != 0)); // it stands on the floor
        Assert.Equal((16, 16), Porting.CutOut(Porting.Recover(shot, new(All(shot)) { PixelSize = 1 }), palette, true) is var small ? (small.Width, small.Height) : default);
        Assert.Equal((48, 64), Porting.CutOut(Porting.Recover(shot, new(All(shot)) { PixelSize = 1 }), palette, false) is var big ? (big.Width, big.Height) : default);
    }

    /// <summary>From a filmed screenshot to a title screen in the emulator, compared dot for dot with what the studio showed.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_screenshot_becomes_a_title_screen_that_runs(Target target)
    {
        const int w = 236, h = 150;
        var film = Film(Artwork(w, h), w, h, 2.56, 0, 0, true, 4);
        var p = Support.LoadSample("first-steps");
        var ported = Porting.Port(film, new(All(film)) { Size = target == Target.GameGear ? PortSize.WholeGameGear : PortSize.WholeMasterSystem, MostTiles = 220 });
        (p, string room) = Porting.AddRoom(p, "Filmed title", ported, null);
        p = Porting.UseAsTitle(p, room);
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        await game.Emulator.RunAsync(30);
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.Title, target, false));
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        var f = await game.Emulator.GetFrameAsync();
        await File.WriteAllBytesAsync(Path.Combine(folder, $"port-title-{(target == Target.GameGear ? "gg" : "sms")}.png"), PngImage.EncodeRgba(f.Width, f.Height, f.Rgba));
    }
}
