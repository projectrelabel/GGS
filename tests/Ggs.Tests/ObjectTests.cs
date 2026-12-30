using System.Collections.Immutable;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

public class ObjectTests
{
    /// <summary>The sample with an empty porch, a crate, and the player at a chosen place.</summary>
    internal static Project WithCrates(int x, int y, params (int X, int Y)[] crates)
    {
        var p = Support.LoadSample("first-steps");
        var box = new Sprite("crate.png", "caretaker", 16, 16, [[.. Enumerable.Range(0, 256).Select(i => (byte)(i % 16 is 0 or 15 || i / 16 is 0 or 15 ? 6 : 8))]],
            ImmutableSortedDictionary<string, ImmutableArray<Cell>>.Empty.Add("idle", [new(0)]));
        var porch = p.Rooms["porch"] with { Objects = [.. crates.Select((c, i) => new PlacedObject($"Crate {i + 1}", "crate", c.X, c.Y))] };
        return p with
        {
            Settings = p.Settings with { Player = p.Settings.Player with { X = x, Y = y } },
            Sprites = p.Sprites.SetItem("crate", box),
            Objects = p.Objects.SetItem("crate", new("Crate", "crate", Pushable: true)),
            Rooms = p.Rooms.SetItem("porch", porch),
        };
    }

    private static async Task<(int X, int Y)> CrateAsync(Game game, int index = 0)
    {
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + index * 6, 2);
        return (b[0], b[1]);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_crate_is_pushed_and_stops_at_walls(Target target)
    {
        await using var game = await Game.StartAsync(WithCrates(4, 10, (8, 10)), target);
        Assert.Equal((64, 80), await CrateAsync(game));
        var frame = await game.Emulator.GetFrameAsync();
        int left = target == Target.GameGear ? 0 : 48, top = target == Target.GameGear ? 0 : 24;
        var wood = Support.LoadSample("first-steps").Palettes["caretaker"].For(target)[8];
        Assert.Equal(Game.Shown(wood), Game.Shown(frame[left + 72, top + 88]));
        Assert.Equal(Game.Shown(wood), Game.Shown(frame[left + 64 + 4, top + 88]));

        await game.Emulator.PressAsync(Keys.Right, 60);
        var (x, _) = await CrateAsync(game);
        Assert.InRange(x, 72, 120);
        await game.Emulator.RunAsync(10); // it always finishes its step, so crates stay on the grid
        Assert.Equal(0, (await CrateAsync(game)).X % 8);

        // Against the wall it stops, and never enters the doorway in the wall.
        await game.Emulator.PressAsync(Keys.Right, 200);
        Assert.Equal((19 * 8 - 16, 80), await CrateAsync(game));
        Assert.Equal(0, (await game.StateAsync()).Room);
    }

    [Fact]
    public async Task Crates_go_every_way_and_never_through_each_other()
    {
        await using var game = await Game.StartAsync(WithCrates(8, 8, (8, 5), (8, 11), (5, 8), (11, 8), (14, 8)), Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 90);
        await game.Emulator.RunAsync(10);
        Assert.Equal((12 * 8, 64), await CrateAsync(game, 3)); // stopped by the crate at 14, one tile further on
        Assert.Equal((14 * 8, 64), await CrateAsync(game, 4));
        foreach (var (key, index, dx, dy) in new[] { (Keys.Up, 0, 0, -1), (Keys.Down, 1, 0, 1), (Keys.Left, 2, -1, 0) })
        {
            await using var fresh = await Game.StartAsync(WithCrates(8, 8, (8, 5), (8, 11), (5, 8)), Target.GameGear);
            var before = await CrateAsync(fresh, index);
            await fresh.Emulator.PressAsync(key, 50);
            await fresh.Emulator.RunAsync(10);
            var after = await CrateAsync(fresh, index);
            Assert.Equal((dx, dy), (Math.Sign(after.X - before.X), Math.Sign(after.Y - before.Y)));
            Assert.Equal((0, 0), (after.X % 8, after.Y % 8));
        }
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_crate_leaves_the_top_of_the_screen_row_by_row(Target target)
    {
        // The pump hall is taller than either screen. Scroll until the crate's top half is cut off.
        var p = WithCrates(4, 10);
        var hw = HardwareProfile.For(target);
        int crateY = 1, wanted = crateY * 8 + 8, startY = (wanted + hw.ViewHeight / 2 - 8) / 8;
        var hall = p.Rooms["pump-hall"];
        var open = hall with { Tiles = [.. Enumerable.Repeat(new Cell(0), hall.Tiles.Length)], Solid = [], Exits = [], Objects = [new("Crate", "crate", 14, crateY)] };
        p = p with { Rooms = p.Rooms.SetItem("pump-hall", open), Settings = p.Settings with { Player = new("caretaker", "pump-hall", 20, startY) } };
        await using var game = await Game.StartAsync(p, target);
        var state = await game.StateAsync();
        int cameraY = Math.Clamp(state.Y + 8 - hw.ViewHeight / 2, 0, hall.Height * 8 - hw.ViewHeight);
        Assert.InRange(cameraY - crateY * 8, 1, 15);
        int cameraX = Math.Max(0, Math.Min(state.X + 8 - hw.ViewWidth / 2, hall.Width * 8 - hw.ViewWidth));
        int originX = hall.Width * 8 < hw.ViewWidth ? (hw.ViewWidth - hall.Width * 8) / 2 & ~7 : 0;
        var frame = await game.Emulator.GetFrameAsync();
        var wood = p.Palettes["caretaker"].For(target)[8];
        Assert.Equal(Game.Shown(wood), Game.Shown(frame[14 * 8 + 8 - cameraX + originX, 2]));
    }

    [Fact]
    public void Objects_survive_saving_and_mistakes_are_found()
    {
        using var folder = new TempFolder();
        var project = WithCrates(4, 10, (8, 10));
        ProjectStore.Save(folder.Path, project);
        var loaded = ProjectStore.Load(folder.Path);
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(project.Objects["crate"], loaded.Project!.Objects["crate"]);
        Assert.Equal(project.Rooms["porch"].Objects.AsEnumerable(), loaded.Project.Rooms["porch"].Objects);

        Assert.Empty(Validator.Check(project));
        string[] Codes(Project p) => [.. Validator.Check(p).Select(d => d.Code).Distinct()];
        Assert.Equal(["GGS116"], Codes(WithCrates(4, 10, (4, 10))));                // on the player
        Assert.Equal(["GGS144"], Codes(WithCrates(4, 10, (0, 5))));                 // in a wall
        Assert.Equal(["GGS145"], Codes(WithCrates(4, 10, (8, 10), (9, 11))));       // on each other
        Assert.Equal(["GGS143"], Codes(WithCrates(4, 10, (19, 5))));                // half outside
        Assert.Contains("GGS140", Codes(WithCrates(16, 10, [.. Enumerable.Range(0, 17).Select(i => (2 + i % 6 * 2, 2 + i / 6 * 2))])));
        Assert.Equal(["GGS141"], Codes(project with { Objects = project.Objects.Clear() }));
        Assert.Equal(["GGS130"], Codes(project with { Sprites = project.Sprites.Remove("crate") }));
        Assert.Equal(["GGS133"], Codes(project with { Sprites = project.Sprites.SetItem("crate", project.Sprites["crate"] with { Palette = "annex" }) }));
    }
}
