using System.Collections.Immutable;
using Ggs.Core;
using Ggs.Core.Editing;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

public class ArtTests
{
    private static Project Sample => Support.LoadSample("first-steps");
    private static ImmutableArray<byte> Square(string rows) => [.. rows.Where(char.IsDigit).Select(c => (byte)(c - '0'))];

    [Fact]
    public void Pixels_are_drawn_filled_and_shifted()
    {
        var blank = ImmutableArray.Create(new byte[16]);
        var line = ArtEdit.Draw(blank, 4, [(1, 0), (1, 1), (1, 2), (1, 3), (9, 9), (-1, 0)], 2);
        Assert.Equal(Square("0200 0200 0200 0200"), line);
        Assert.Equal(line, ArtEdit.Draw(line, 4, [(1, 1)], 2));
        Assert.Equal(Square("3200 3200 3200 3200"), ArtEdit.Fill(line, 4, 0, 3, 3));
        Assert.Equal(Square("0002 0002 0002 0002"), ArtEdit.Shift(line, 4, 2, 0));
        Assert.Equal(Square("0002 0002 0002 0002"), ArtEdit.Shift(line, 4, -2, 5));
    }

    [Fact]
    public void Removing_a_tile_keeps_every_other_picture()
    {
        var p = Sample;
        string set = p.Rooms["porch"].Tileset;
        var tiles = p.Tilesets[set].Tiles;
        int gone = p.Rooms["porch"].Tiles.First(t => t.Index > 0).Index;
        // One event names a tile and another gives its number.
        string last = $"#{tiles.Length - 1}";
        p = p with { Events = p.Events.Add("e", new("E", "porch", [new(Of("room-starts"), [], [Of("set-tile", ("x", "1"), ("y", "1"), ("tile", last)), Of("set-tile", ("x", "1"), ("y", "1"), ("tile", tiles[gone].Name ?? $"#{gone}"))])])) };
        Assert.True(ArtEdit.CountUses(p, set, gone) > 1);
        var after = ArtEdit.RemoveTile(p, set, gone);
        foreach (string id in p.Rooms.Keys)
            Assert.All(p.Rooms[id].Tiles.Zip(after.Rooms[id].Tiles), c => Assert.Equal(c.First.Index == gone ? tiles[0].Pixels : tiles[c.First.Index].Pixels, after.Tilesets[set].Tiles[c.Second.Index].Pixels));
        var acts = after.Events["e"].Rules[0].Then;
        Assert.Equal(tiles[^1].Pixels, after.Tilesets[set].Tiles[ProjectStore.FindTile(after.Tilesets[set], acts[0]["tile"])!.Value.Index].Pixels);
        Assert.Equal(0, ProjectStore.FindTile(after.Tilesets[set], acts[1]["tile"])!.Value.Index);
        Assert.False(Validator.Check(after).HasErrors());

        var renamed = ArtEdit.RenameTile(p, set, tiles.Length - 1, "last-one");
        Assert.Equal("last-one", renamed.Events["e"].Rules[0].Then[0]["tile"]);
    }

    [Fact]
    public void Removing_a_frame_keeps_animations_right()
    {
        var p = Sample;
        string id = p.Settings.Player.Sprite;
        var before = p.Sprites[id];
        var after = ArtEdit.RemoveFrame(p, id, 0).Sprites[id];
        Assert.Equal(before.Frames.Length - 1, after.Frames.Length);
        foreach (var (name, cells) in before.Animations)
        {
            var kept = cells.Where(c => c.Index != 0).Select(c => before.Frames[c.Index]).ToList();
            if (kept.Count > 0) Assert.Equal(kept, after.Animations[name].Select(c => after.Frames[c.Index]));
            else Assert.Single(after.Animations[name]);
        }
    }

    [Fact]
    public void New_art_survives_saving_even_when_blank()
    {
        string folder = Directory.CreateTempSubdirectory("ggs-art-").FullName;
        try
        {
            var (p, set) = ArtEdit.AddTileset(Sample, "Cellar", Sample.Palettes.Values.First());
            p = p.EditTileset(set, t => t with { Tiles = t.Tiles.Add(new(null, false, [.. new byte[64]])) });
            (p, string sprite) = ArtEdit.AddSprite(p, "Moth");
            p = ArtEdit.ChangeTileset(p, "porch", set);
            ProjectStore.Save(folder, p);
            var back = ProjectStore.Load(folder);
            Assert.Empty(back.Diagnostics);
            Assert.Equal(3, back.Project!.Tilesets[set].Tiles.Length);
            Assert.Single(back.Project.Sprites[sprite].Frames);
            Assert.Equal(p.Rooms["porch"].Tiles, back.Project.Rooms["porch"].Tiles);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static SourcePicture Paint(int w, int h, Func<int, int, (int R, int G, int B, int A)> at)
    {
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (r, g, b, a) = at(x, y);
                (rgba[(y * w + x) * 4], rgba[(y * w + x) * 4 + 1], rgba[(y * w + x) * 4 + 2], rgba[(y * w + x) * 4 + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }
        return new(w, h, rgba);
    }

    [Fact]
    public void A_picture_with_few_colours_keeps_them_exactly()
    {
        var picture = Paint(10, 9, (x, y) => x < 5 ? (0xff, 0xdd, 0x66, 255) : y == 0 ? (0, 0, 0, 0) : (0x22, 0x44, 0x88, 255));
        var done = PictureImport.Reduce(picture, 10, null, transparent: false, mix: true, cell: 8);
        Assert.Equal((16, 16, 2), (done.Width, done.Height, done.ColoursBefore));
        Assert.Equal(new Rgb(0xff, 0xdd, 0x66), done.Palette.GameGear[done.Indexes[0]]);
        Assert.Equal(new Rgb(0x22, 0x44, 0x88), done.Palette.GameGear[done.Indexes[16 + 6]]);
        Assert.Equal(0, done.Indexes[6]); // see-through
        Assert.All(done.Palette.MasterSystem, c => Assert.True(HardwareProfile.MasterSystem.CanShow(c)));
    }

    [Fact]
    public void A_picture_with_many_colours_is_reduced_to_ones_the_console_has()
    {
        var picture = Paint(64, 64, (x, y) => (x * 4, y * 4, 255 - x * 2 - y, 255));
        var done = PictureImport.Reduce(picture, 64, null, transparent: true, mix: false, cell: 16);
        Assert.InRange(done.ColoursAfter, 12, 15);
        Assert.DoesNotContain((byte)0, done.Indexes);
        Assert.All(done.Palette.GameGear, c => Assert.True(HardwareProfile.GameGear.CanShow(c)));
        double error = 0;
        for (int i = 0; i < done.Indexes.Length; i++)
        {
            var c = done.Palette.GameGear[done.Indexes[i]];
            error += Math.Abs(c.R - picture.Rgba[i * 4]) + Math.Abs(c.G - picture.Rgba[i * 4 + 1]) + Math.Abs(c.B - picture.Rgba[i * 4 + 2]);
        }
        Assert.True(error / done.Indexes.Length / 3 < 28, $"average error {error / done.Indexes.Length / 3:0.0}");
        Assert.Equal(done.Indexes, PictureImport.Reduce(picture, 64, null, true, false, 16).Indexes);
    }

    [Fact]
    public void Repeated_and_mirrored_tiles_are_only_added_once()
    {
        // Four tiles: a corner, its mirror image, the corner again, and one the set already has.
        var picture = Paint(32, 8, (x, y) => (x / 8) switch
        {
            0 or 2 => x % 8 + y < 5 ? (255, 255, 255, 255) : (0, 0, 0, 255),
            1 => 7 - x % 8 + y < 5 ? (255, 255, 255, 255) : (0, 0, 0, 255),
            _ => (255, 255, 255, 255),
        });
        var done = PictureImport.Reduce(picture, 32, null, false, false, 8);
        var white = TileConverter.Slice(done.Indexes, 32, 8, 8)[3];
        var (added, all) = PictureImport.NewTiles(done, [new("white", false, white)]);
        Assert.Equal((1, 4), (added.Length, all));
    }
}
