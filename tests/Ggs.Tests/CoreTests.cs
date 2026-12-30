using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Nodes;
using Ggs.Core;

namespace Ggs.Tests;

public class HardwareTests
{
    [Fact]
    public void Screens_match_the_documented_sizes()
    {
        var gg = HardwareProfile.GameGear;
        var sms = HardwareProfile.MasterSystem;
        Assert.Equal((160, 144), (gg.ViewWidth, gg.ViewHeight));
        Assert.Equal((256, 192), (sms.ViewWidth, sms.ViewHeight));
        Assert.Equal((4096, 64), (gg.ColourCount, sms.ColourCount));
        // The Game Gear shows the exact middle of the frame.
        Assert.Equal(((256 - 160) / 2, (192 - 144) / 2), (gg.ViewX, gg.ViewY));
    }

    [Fact]
    public void Free_tiles_are_what_the_screen_map_and_sprite_table_leave()
    {
        int map = HardwareProfile.MapColumns * HardwareProfile.MapRows * 2, sprites = 256;
        Assert.Equal(HardwareProfile.FreeTiles * HardwareProfile.BytesPerTile, HardwareProfile.VideoRam - map - sprites);
    }

    [Fact]
    public void Shared_limits() => Assert.Equal((64, 8, 16, 8192, 16384),
        (HardwareProfile.Sprites, HardwareProfile.SpritesPerLine, HardwareProfile.ColoursPerPalette, HardwareProfile.WorkRam, HardwareProfile.BankSize));

    [Theory]
    [InlineData("#f00", 0x0F, 0x00)]
    [InlineData("#0f0", 0xF0, 0x00)]
    [InlineData("#00f", 0x00, 0x0F)]
    [InlineData("#321", 0x23, 0x01)]
    public void Game_Gear_colours(string text, int low, int high)
    {
        Assert.True(Rgb.TryParse(text, out var c));
        Assert.Equal([(byte)low, (byte)high], HardwareProfile.GameGear.Encode(c));
    }

    [Theory]
    [InlineData("#ff0000", 0x03)]
    [InlineData("#00ff00", 0x0C)]
    [InlineData("#0000ff", 0x30)]
    [InlineData("#55aaff", 0x39)]
    public void Master_System_colours(string text, int value)
    {
        Assert.True(Rgb.TryParse(text, out var c));
        Assert.Equal([(byte)value], HardwareProfile.MasterSystem.Encode(c));
    }

    [Fact]
    public void Nearest_colour_can_always_be_shown()
    {
        foreach (var hw in new[] { HardwareProfile.GameGear, HardwareProfile.MasterSystem })
            for (int v = 0; v < 256; v++)
            {
                var near = hw.Nearest(new((byte)v, (byte)(255 - v), 128));
                Assert.True(hw.CanShow(near));
                Assert.True(Math.Abs(near.R - v) <= 255 / (hw.LevelsPerChannel - 1) / 2 + 1);
            }
    }

    [Theory]
    [InlineData("")] [InlineData("red")] [InlineData("#12")] [InlineData("#ggg")] [InlineData("#+12")]
    public void Bad_colours_are_refused(string text) => Assert.False(Rgb.TryParse(text, out _));
}

public class TileTests
{
    [Fact]
    public void Planar_layout()
    {
        var pixels = new byte[64];
        pixels[0] = 1;       // top left: plane 0, highest bit
        pixels[7] = 0b1010;  // top right: planes 1 and 3, lowest bit
        pixels[63] = 15;
        var bytes = TileConverter.ToPlanar(pixels);
        Assert.Equal([0x80, 0x01, 0x00, 0x01], bytes[..4]);
        Assert.Equal([1, 1, 1, 1], bytes[^4..]);
        Assert.All(bytes[4..^4], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Colours_past_15_are_refused() => Assert.Throws<ArgumentException>(() => TileConverter.ToPlanar(Enumerable.Repeat((byte)16, 64).ToArray()));

    [Fact]
    public void Mirrored_tiles_are_stored_once_for_backgrounds_only()
    {
        ImmutableArray<byte> tile = [.. Enumerable.Range(0, 64).Select(i => (byte)(i % 7))];
        var flipped = TileConverter.Flip(tile, 8, true, false);
        var background = new TilePool(matchFlips: true);
        Assert.Equal(new Cell(0), background.Add(tile));
        Assert.Equal(new Cell(0, true), background.Add(flipped));
        Assert.Single(background.Tiles);
        var sprites = new TilePool(matchFlips: false);
        sprites.Add(tile);
        Assert.Equal(new Cell(1), sprites.Add(flipped));
    }

    [Fact]
    public void A_matched_flip_really_reproduces_the_picture()
    {
        var random = new Random(1);
        ImmutableArray<byte> tile = [.. Enumerable.Range(0, 64).Select(_ => (byte)random.Next(16))];
        var pool = new TilePool(matchFlips: true);
        pool.Add(tile);
        foreach (var (x, y) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var wanted = TileConverter.Flip(tile, 8, x, y);
            var cell = pool.Add(wanted);
            Assert.Equal(wanted, TileConverter.Flip(pool.Tiles[cell.Index], 8, cell.FlipX, cell.FlipY));
        }
        Assert.Single(pool.Tiles);
    }

    [Fact]
    public void Map_entries()
    {
        Assert.Equal(0x0605, TileConverter.MapEntry(new(5, true, true)));
        Assert.Equal(0x01FF, TileConverter.MapEntry(new(511)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TileConverter.MapEntry(new(512)));
    }
}

public class PngTests
{
    [Fact]
    public void Indexed_images_keep_their_indexes()
    {
        Rgb[] palette = [new(1, 2, 3), new(4, 5, 6), new(4, 5, 6)]; // two entries share a colour
        byte[] pixels = [0, 1, 2, 2, 1, 0];
        var image = PngImage.Decode(PngImage.EncodeIndexed(3, 2, pixels, palette));
        Assert.Equal(pixels, image.Indexes);
        Assert.Equal(palette, image.Palette);
    }

    [Fact]
    public void Rgba_round_trip()
    {
        var pixels = new byte[5 * 4 * 4];
        new Random(2).NextBytes(pixels);
        Assert.Equal(pixels, PngImage.Decode(PngImage.EncodeRgba(5, 4, pixels)).Rgba);
    }

    [Fact]
    public void Reads_a_file_written_by_another_program()
    {
        // Pillow wrote this one, using packed 4-bit pixels and row filters.
        var image = PngImage.Decode(File.ReadAllBytes(Path.Combine(Support.Sample("first-steps"), "sprites", "caretaker.png")));
        Assert.Equal((96, 16), (image.Width, image.Height));
        Assert.Equal(1, image.Indexes![5]);
    }

    [Fact]
    public void Damage_is_reported_not_crashed_on()
    {
        var good = PngImage.EncodeRgba(4, 4, new byte[64]);
        for (int cut = 0; cut < good.Length; cut++) Assert.Throws<InvalidDataException>(() => PngImage.Decode(good.AsSpan(0, cut)));
        for (int i = 8; i < good.Length; i++)
        {
            var bad = (byte[])good.Clone();
            bad[i] ^= 0x55;
            Assert.Throws<InvalidDataException>(() => PngImage.Decode(bad));
        }
    }
}

public class MigrationTests
{
    private static Migrator Sample => new(3, new Dictionary<(string, int), Action<JsonObject>>
    {
        [("room", 1)] = d => { d["title"] = d["name"]!.DeepClone(); d.Remove("name"); },
        [("room", 2)] = d => d["title"] = d["title"]!.GetValue<string>() + "!",
    });

    [Fact]
    public void Steps_run_in_order()
    {
        var doc = JsonNode.Parse("""{ "format": 1, "name": "Hall" }""")!.AsObject();
        Assert.True(Sample.Migrate("room", doc, "r"));
        Assert.Equal("""{"format":3,"title":"Hall!"}""", doc.ToJsonString());
        Assert.False(Sample.Migrate("room", doc, "r"));
    }

    [Fact]
    public void Kinds_that_did_not_change_only_get_a_new_number()
    {
        var doc = JsonNode.Parse("""{ "format": 1, "x": 1 }""")!.AsObject();
        Assert.True(Sample.Migrate("palette", doc, "p"));
        Assert.Equal("""{"format":3,"x":1}""", doc.ToJsonString());
    }

    [Theory]
    [InlineData("""{ "format": 4 }""", "GGS011")]
    [InlineData("""{ }""", "GGS010")]
    [InlineData("""{ "format": "one" }""", "GGS010")]
    public void Newer_or_unnumbered_files_are_refused(string json, string code) =>
        Assert.Equal(code, Assert.Throws<ProjectException>(() => Sample.Migrate("room", JsonNode.Parse(json)!.AsObject(), "f")).Diagnostic.Code);
}

public class ProjectStoreTests
{
    [Fact]
    public void Saving_an_unchanged_project_changes_nothing_that_matters()
    {
        var project = Support.LoadSample("first-steps");
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, project);
        var again = ProjectStore.Load(folder.Path);
        Assert.Empty(again.Diagnostics);
        var first = ProjectStore.ToFiles(project);
        var second = ProjectStore.ToFiles(again.Project!);
        Assert.Equal(first.Keys, second.Keys);
        foreach (string name in first.Keys) Assert.Equal(first[name], second[name]);
    }

    [Fact]
    public void Sample_text_files_are_already_in_the_form_GGS_saves()
    {
        foreach (var (name, bytes) in ProjectStore.ToFiles(Support.LoadSample("first-steps")).Where(f => f.Key.EndsWith(".json")))
            Assert.Equal(File.ReadAllText(Path.Combine(Support.Sample("first-steps"), name)).ReplaceLineEndings("\n"), Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Painting_one_tile_changes_one_line()
    {
        var project = Support.LoadSample("first-steps");
        var room = project.Rooms["porch"];
        var edited = project with { Rooms = project.Rooms.SetItem("porch", room with { Tiles = room.Tiles.SetItem(3 * 20 + 3, room[14, 12]) }) };
        string[] Lines(Project p) => Encoding.UTF8.GetString(ProjectStore.ToFiles(p)["rooms/porch.json"]).Split('\n');
        Assert.Equal(1, Lines(project).Zip(Lines(edited)).Count(p => p.First != p.Second));
    }

    [Fact]
    public void A_room_where_every_tile_differs_survives_a_round_trip()
    {
        var tiles = Enumerable.Range(0, 448).Select(i => new Tile(null, false, [.. Enumerable.Range(0, 64).Select(p => (byte)(i >> p % 9 & 1))])).ToImmutableArray();
        var project = Support.LoadSample("first-steps");
        project = project with
        {
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with { Tiles = tiles, Columns = 16 }),
            Rooms = project.Rooms.Clear().Add("porch", new() { Name = "Big", Tileset = "annex", Width = 32, Height = 28,
                Tiles = [.. Enumerable.Range(0, 896).Select(i => new Cell(i % 448, i >= 448))] }),
        };
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, project);
        var again = ProjectStore.Load(folder.Path);
        Assert.Empty(again.Diagnostics);
        Assert.Equal(project.Rooms["porch"].Tiles, again.Project!.Rooms["porch"].Tiles);
    }

    [Theory]
    [InlineData("rooms/porch.json", "\"annex\"", "\"attic\"", "GGS050")]
    [InlineData("rooms/porch.json", "\"floor\"", "\"flor\"", "GGS053")]
    [InlineData("rooms/porch.json", "#..................#", "#.................#", "GGS054")]
    [InlineData("rooms/porch.json", "\"name\"", "\"nmae\"", "GGS002")]
    [InlineData("palettes/annex.json", "\"#aa5500\"", "\"#ab5500\"", "GGS022")]
    [InlineData("tiles/annex.json", "annex.png", "../secret.png", "GGS031")]
    [InlineData("project.json", "\"format\": 1", "\"format\": 99", "GGS011")]
    public void Mistakes_name_the_file(string file, string find, string replace, string code)
    {
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, Support.LoadSample("first-steps"));
        string path = Path.Combine(folder.Path, file), text = File.ReadAllText(path);
        int at = text.IndexOf(find, StringComparison.Ordinal);
        Assert.True(at >= 0);
        File.WriteAllText(path, text[..at] + replace + text[(at + find.Length)..]);
        var result = ProjectStore.Load(folder.Path);
        Assert.Null(result.Project);
        Assert.Contains(result.Diagnostics, d => d.Code == code && d.File == file);
    }

    [Fact]
    public void Validation_catches_a_start_inside_a_wall()
    {
        var project = Support.LoadSample("first-steps");
        var s = project.Settings;
        Assert.Empty(Validator.Check(project));
        var bad = project with { Settings = s with { Player = s.Player with { X = 0, Y = 0 } } };
        Assert.Equal("GGS115", Assert.Single(Validator.Check(bad)).Code);
    }

    [Fact]
    public void Validation_catches_doors_that_bounce_the_player()
    {
        var project = Support.LoadSample("first-steps");
        var porch = project.Rooms["porch"];
        project = project with { Rooms = project.Rooms.SetItem("porch", porch with { Exits = [porch.Exits[0] with { ToX = 0 }] }) };
        Assert.Equal("GGS124", Assert.Single(Validator.Check(project)).Code);
    }
}
