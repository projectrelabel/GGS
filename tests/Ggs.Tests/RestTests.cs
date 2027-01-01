using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>Things that can be pushed are part of the background while they rest, and sprites while they slide.</summary>
public class RestTests
{
    private const int Resting = 32;

    /// <summary>More of them, at the top, because a game with few crates draws them all as sprites.</summary>
    private static readonly (int, int)[] Others = [(6, 0), (12, 0), (17, 0)];

    private static EventPart Part(string what, params (string, string)[] fields) => new(what, fields.ToImmutableSortedDictionary(f => f.Item1, f => f.Item2, StringComparer.Ordinal));

    /// <summary>A plain room with crates in it. With round ones, the floor shows through at the corners.</summary>
    private static Project Store((int X, int Y)[] crates, (int X, int Y) player, bool round = false, int floor = 1)
    {
        var project = Support.LoadSample("first-steps");
        string kind = project.Objects.First(o => o.Value.Pushable).Key, look = project.Objects[kind].Sprite;
        var sprite = project.Sprites[look];
        if (round) sprite = sprite with { Frames = [.. sprite.Frames.Select(f => f.Select((c, i) => (i % 16 is 0 or 15 or 1 or 14) && (i / 16 is 0 or 15 or 1) ? (byte)0 : c == 0 ? (byte)1 : c).ToImmutableArray())] };
        else sprite = sprite with { Frames = [.. sprite.Frames.Select(f => f.Select(c => c == 0 ? (byte)1 : c).ToImmutableArray())] };
        string people = project.Sprites[project.Settings.Player.Sprite].Palette, tiles = project.Tilesets["annex"].Palette;
        // The floor is in the colour that the sprites have as number 2, drawn as a slope so that a mirrored tile looks different.
        var palette = project.Palettes[tiles];
        palette = palette with { GameGear = palette.GameGear.SetItem(5, project.Palettes[people].GameGear[2]).SetItem(6, project.Palettes[people].GameGear[3]), MasterSystem = palette.MasterSystem.SetItem(5, project.Palettes[people].MasterSystem[2]).SetItem(6, project.Palettes[people].MasterSystem[3]) };
        var far = palette with { GameGear = palette.GameGear.SetItem(5, new(255, 0, 255)), MasterSystem = palette.MasterSystem.SetItem(5, new(255, 0, 255)) };
        ImmutableArray<byte> slope = [.. Enumerable.Range(0, 64).Select(i => (byte)(i % 8 > i / 8 ? 5 : 6))], flat = [.. Enumerable.Repeat((byte)6, 64)];
        var room = new Room
        {
            Name = "Store", Tileset = "annex", Width = 20, Height = 18,
            Tiles = [.. Enumerable.Range(0, 360).Select(i => new Cell(floor, i % 3 == 1, i / 20 % 2 == 1))],
            Objects = [.. crates.Select((c, i) => new PlacedObject($"crate-{i}", kind, c.X, c.Y))],
        };
        return project with
        {
            Palettes = project.Palettes.SetItem(tiles, floor == 3 ? far : palette),
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with { Tiles = [new("blank", false, flat), new("slope", false, slope), new("flat", false, flat), new("far", false, [.. Enumerable.Repeat((byte)5, 64)])] }),
            Sprites = project.Sprites.SetItem(look, sprite),
            Rooms = project.Rooms.Clear().Add("store", room),
            Settings = project.Settings with { Player = project.Settings.Player with { Room = "store", X = player.X, Y = player.Y } },
        };
    }

    private static async Task<(int X, int Y, bool Rests)[]> CratesAsync(Game game, int count)
    {
        byte[] all = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), count * 8);
        return [.. Enumerable.Range(0, count).Select(i => ((int)all[i * 8], (int)all[i * 8 + 1], (all[i * 8 + 7] & Resting) != 0))];
    }

    private static byte[] Cut(Frame frame, int x, int y, int width, int height)
    {
        var bytes = new List<byte>();
        for (int row = y; row < y + height; row++) bytes.AddRange(frame.Rgba.AsSpan((row * frame.Width + x) * 4, width * 4));
        return [.. bytes];
    }

    [Theory]
    [InlineData(Target.GameGear, false)]
    [InlineData(Target.GameGear, true)]
    [InlineData(Target.MasterSystem, true)]
    public async Task Six_crates_in_the_players_row_are_all_seen_in_every_frame(Target target, bool round)
    {
        (int, int)[] crates = [(0, 8), (3, 8), (6, 8), (11, 8), (14, 8), (17, 8)];
        var project = Store(crates, (9, 8), round);
        await using var game = await Game.StartAsync(project, target);
        Assert.All(await CratesAsync(game, 6), c => Assert.True(c.Rests));
        // A single one, which the console draws as a sprite without any trouble, shows how they should look.
        await using var alone = await Game.StartAsync(Store([], (9, 8), round), target);
        var (left, top) = target == Target.GameGear ? (0, 0) : (48, 24);
        var first = await game.Emulator.GetFrameAsync();
        for (int i = 0; i < 6; i++)
        {
            await game.Emulator.RunAsync(1);
            Assert.Equal(first.Rgba, (await game.Emulator.GetFrameAsync()).Rgba);
        }
        var look = project.Sprites[project.Objects[project.Rooms["store"].Objects[0].Kind].Sprite].Frames[0];
        var colours = project.Palettes[project.Sprites[project.Settings.Player.Sprite].Palette].For(target);
        var bare = await alone.Emulator.GetFrameAsync();
        foreach (var (x, y) in crates)
            for (int i = 0; i < 256; i++)
            {
                int px = left + x * 8 + i % 16, py = top + y * 8 + i / 16;
                Assert.Equal(look[i] == 0 ? Game.Shown(bare[px, py]) : Game.Shown(colours[look[i]]), Game.Shown(first[px, py]));
            }
        Assert.True(Budget.SpritesOnALine(project, project.Rooms["store"]) > HardwareProfile.SpritesPerLine);
        Assert.Equal(6, Budget.Measure(project, target).First(l => l.Name == "Sprites on a line").Used);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_pushed_crate_slides_as_a_sprite_and_leaves_the_floor_behind(Target target)
    {
        await using var game = await Game.StartAsync(Store([(9, 8), (4, 3), .. Others], (6, 8), true), target);
        await game.Emulator.HoldAsync(Keys.Right);
        // While it slides there is exactly one of it, wherever it is: no gap and no second picture.
        var (left, top) = target == Target.GameGear ? (0, 0) : (48, 24);
        bool slid = false;
        for (int i = 0; i < 60; i++)
        {
            await game.Emulator.RunAsync(1);
            slid |= !(await CratesAsync(game, 1))[0].Rests;
            var frame = await game.Emulator.GetFrameAsync();
            // Along its middle there is no floor for just its 16 pixels, and it may have moved by one since.
            int x = (await CratesAsync(game, 1))[0].X;
            var (a, b) = (new HashSet<Rgb>(), new HashSet<Rgb>());
            for (int p = x + 1; p < x + 15; p++) a.Add(frame[left + p, top + 72]);
            for (int p = x + 18; p < 158; p++) b.Add(frame[left + p, top + 72]);
            Assert.Empty(a.Intersect(b));
        }
        Assert.True(slid);
        await game.Emulator.HoldAsync(Keys.None);
        await game.Emulator.RunAsync(20);
        var at = (await CratesAsync(game, 2))[0];
        Assert.True(at.Rests && at.X >= 80 && at.X % 8 == 0, $"{at}");
        // The room looks as if it had always been there. The player's picture hangs over its left edge.
        await using var there = await Game.StartAsync(Store([(at.X / 8, 8), (4, 3), .. Others], (1, 14), true), target);
        Assert.Equal(Cut(await there.Emulator.GetFrameAsync(), left + at.X + 4, top + 56, 156 - at.X, 32), Cut(await game.Emulator.GetFrameAsync(), left + at.X + 4, top + 56, 156 - at.X, 32));
        Assert.Equal(Cut(await there.Emulator.GetFrameAsync(), left, top, 160, 56), Cut(await game.Emulator.GetFrameAsync(), left, top, 160, 56));
        await game.Emulator.HoldAsync(Keys.Down);
        await game.Emulator.RunAsync(40);
        await game.Emulator.HoldAsync(Keys.None);
        Assert.Equal(Cut(await there.Emulator.GetFrameAsync(), left, top, 160, 84), Cut(await game.Emulator.GetFrameAsync(), left, top, 160, 84));
    }

    [Fact]
    public async Task A_floor_of_another_colour_leaves_round_crates_as_sprites()
    {
        var far = Store([(3, 3), (9, 3), .. Others], (9, 8), true, floor: 3);
        await using (var game = await Game.StartAsync(far, Target.GameGear)) Assert.All(await CratesAsync(game, 2), c => Assert.False(c.Rests));
        Assert.Equal(12, Budget.Measure(far, Target.GameGear).First(l => l.Name == "Sprites on a line").Used);
        // With square ones the floor does not matter.
        await using (var game = await Game.StartAsync(Store([(3, 3), (9, 3), .. Others], (9, 8), floor: 3), Target.GameGear)) Assert.All(await CratesAsync(game, 2), c => Assert.True(c.Rests));
    }

    [Fact]
    public async Task A_game_with_few_crates_does_without()
    {
        var few = Store([(3, 3), (9, 3)], (9, 8), true);
        Assert.Equal(0, GameData.Convert(few, Target.GameGear).Rests.Most);
        await using var game = await Game.StartAsync(few, Target.GameGear);
        Assert.All(await CratesAsync(game, 2), c => Assert.False(c.Rests));
    }

    [Fact]
    public async Task Events_can_move_hide_and_show_them_and_change_the_floor_below()
    {
        var project = Store([(9, 3), (3, 3), .. Others], (9, 12), true);
        project = project with
        {
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("store", new("Store", "store", [
                new(Part("button", ("button", "1")), [], [Part("set-tile", ("x", "9"), ("y", "3"), ("tile", "flat")), Part("wait", ("tenths", "3")), Part("move-object", ("object", "crate-0"), ("x", "13"), ("y", "3")), Part("hide-object", ("object", "crate-1"))]),
                new(Part("button", ("button", "2")), [], [Part("show-object", ("object", "crate-1")), Part("say", ("text", "Here it is"))])])),
        };
        var bare = Store([(13, 3), .. Others], (9, 12), true);
        bare = bare with { Rooms = bare.Rooms.SetItem("store", bare.Rooms["store"] with { Tiles = bare.Rooms["store"].Tiles.SetItem(3 * 20 + 9, new(2)) }) };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await using var there = await Game.StartAsync(bare, Target.GameGear);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(30);
        Assert.True((await CratesAsync(game, 2))[0].Rests);
        Assert.Equal((await there.Emulator.GetFrameAsync()).Rgba, (await game.Emulator.GetFrameAsync()).Rgba);
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(60);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(10);
        Assert.True((await CratesAsync(game, 2))[1].Rests);
    }

    [Fact]
    public async Task A_chapter_screen_gives_the_room_back_as_it_was()
    {
        var project = Store([(9, 3), (3, 3), (6, 8), .. Others], (4, 8), true);
        project = project with
        {
            Cards = ImmutableSortedDictionary<string, Screen>.Empty.Add("two", new Screen("Two", "", "", "") { Title = "Two" }),
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("store", new("Store", "store", [new(Part("button", ("button", "2")), [], [Part("show-screen", ("screen", "two"))])])),
        };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await game.Emulator.HoldAsync(Keys.Right);
        await game.Emulator.RunAsync(40);
        await game.Emulator.HoldAsync(Keys.None);
        await game.Emulator.RunAsync(20);
        var before = (await CratesAsync(game, 3), (await game.Emulator.GetFrameAsync()).Rgba);
        Assert.True(before.Item1[2].X > 48);
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(80);
        Assert.NotEqual(before.Rgba, (await game.Emulator.GetFrameAsync()).Rgba);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(60);
        Assert.Equal(before.Item1, await CratesAsync(game, 3));
        Assert.Equal(before.Rgba, (await game.Emulator.GetFrameAsync()).Rgba);
    }
}
