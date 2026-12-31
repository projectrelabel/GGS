using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.Tests;

public class BudgetTests
{
    private static BudgetLine Line(Project p, string name, BuildReport? last = null) => Budget.Measure(p, Target.GameGear, last, true).First(l => l.Name == name);

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_budget_agrees_with_the_build(Target target)
    {
        var tools = await Support.RequireToolsAsync();
        // A project with words, objects, a second set of tiles and enough art for several banks.
        var p = ObjectTests.WithCrates(6, 6, (8, 10));
        var random = new Random(3);
        ImmutableArray<Tile> many = [.. Enumerable.Range(0, 180).Select(_ => new Tile(null, false, [.. Enumerable.Range(0, 64).Select(_ => (byte)random.Next(16))]))];
        (p, string set) = ArtEdit.AddTileset(p, "Cellar", p.Palettes.Values.First(), many);
        for (int i = 0; i < 6; i++)
        {
            (p, string room) = ProjectEdit.AddRoom(p, $"Cellar {i}", "porch");
            p = p.EditRoom(room, r => r with { Tileset = set, Width = 32, Height = 28, Tiles = [.. Enumerable.Range(0, 32 * 28).Select(t => new Cell(t % 180))] });
        }
        p = p with { Events = p.Events.Add("hello", new("Hello", "porch", [new(EventPart.Of("room-starts"), [], [EventPart.Of("say", ("text", "The tide is out."))])])) };
        string folder = Directory.CreateTempSubdirectory("ggs-budget-").FullName;
        try
        {
            var result = await new GameBuilder(tools) { CacheFolder = Support.CompileCache }.BuildAsync(p, target, folder, cancel: TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
            var report = result.Report!;
            var lines = Budget.Measure(p, target, report, true).ToDictionary(l => l.Name);
            Assert.Equal(report.BackgroundTiles, lines["Background tiles"].Used);
            Assert.True(report.BackgroundTiles > 180);
            Assert.Equal(report.SpriteTiles, lines["Sprite tiles"].Used);
            Assert.Equal(report.CodeUsed, lines["Code"].Used);
            Assert.Equal(report.RamUsed, lines["Work RAM"].Used);
            Assert.True(report.DataBanks.Count > 1);
            Assert.Equal(32 + report.DataBanks.Count * 16, lines["ROM"].Used);
            Assert.Equal($"{report.RomSize / 1024} of 512 KB", lines["ROM"].Text);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Things_that_can_meet_on_a_line_are_counted()
    {
        var p = ObjectTests.WithCrates(6, 6, (8, 4), (8, 8), (8, 12));
        Assert.Equal(8, Budget.SpritesOnALine(p, p.Rooms["porch"])); // the player and three crates, wherever they are pushed
        Assert.Equal(BudgetLevel.Close, Line(p, "Sprites on a line").Level);
        string kind = p.Rooms["porch"].Objects[0].Kind;
        var still = p with { Objects = p.Objects.SetItem(kind, p.Objects[kind] with { Pushable = false }) };
        Assert.Equal(4, Budget.SpritesOnALine(still, still.Rooms["porch"])); // never in the same row
        // An event can move one of them next to another.
        var moved = still with { Events = still.Events.Add("m", new("M", "porch", [new(EventPart.Of("room-starts"), [], [EventPart.Of("move-object", ("object", still.Rooms["porch"].Objects[0].Name), ("x", "4"), ("y", "8"))])])) };
        Assert.Equal(6, Budget.SpritesOnALine(moved, moved.Rooms["porch"]));
    }

    [Fact]
    public void Walls_keep_things_off_each_others_lines()
    {
        // A wall across the middle parts the two crates.
        var p = ObjectTests.WithCrates(6, 6, (8, 4), (8, 12));
        Assert.Equal(6, Budget.SpritesOnALine(p, p.Rooms["porch"]));
        var parted = p.EditRoom("porch", r => r with { Solid = [.. Enumerable.Range(0, r.Width * r.Height).Select(i => i / r.Width == 9 ? true : (bool?)null)] });
        Assert.Equal(4, Budget.SpritesOnALine(parted, parted.Rooms["porch"]));
        // An event that opens the wall lets one through, if a crate fits.
        EventPart At(int x) => EventPart.Of("set-tile", ("x", x.ToString()), ("y", "9"), ("tile", "floor"));
        var opened = parted with { Events = parted.Events.Add("m", new("M", "porch", [new(EventPart.Of("room-starts"), [], [At(8), At(9)])])) };
        Assert.Equal(6, Budget.SpritesOnALine(opened, opened.Rooms["porch"]));

        // The counts are over the wall, where the player's head can be but, if it is three tiles high, no crate. On a Master System they are beside the room.
        var counts = p with { Variables = [new("a"), new("b"), new("c")], Hud = [new("a", HudIcon.Coin), new("b", HudIcon.Key), new("c", HudIcon.Gem)] };
        Assert.Equal(10, Budget.SpritesOnALine(counts, counts.Rooms["porch"]));
        var walled = counts.EditRoom("porch", r => r with { Solid = [.. Enumerable.Range(0, r.Width * r.Height).Select(i => i / r.Width == 2 ? true : (bool?)null)] });
        Assert.Equal(6, Budget.SpritesOnALine(walled, walled.Rooms["porch"]));
        var tall = counts.EditRoom("porch", r => r with { Height = 22, Tiles = [.. r.Tiles, .. r.Tiles.TakeLast(r.Width * 4)], Solid = [] });
        Assert.Equal(10, Budget.SpritesOnALine(tall, tall.Rooms["porch"])); // now it scrolls beneath them
        Assert.Equal(6, Budget.SpritesOnALine(tall, tall.Rooms["porch"], Target.MasterSystem));
    }

    [Fact]
    public void Going_over_a_limit_is_measured_and_comes_with_advice()
    {
        var random = new Random(4);
        ImmutableArray<Tile> many = [.. Enumerable.Range(0, 300).Select(_ => new Tile(null, false, [.. Enumerable.Range(0, 64).Select(_ => (byte)random.Next(16))]))];
        var p = Support.LoadSample("first-steps");
        (p, string set) = ArtEdit.AddTileset(p, "Cellar", p.Palettes.Values.First(), many);
        p = p.EditRoom("porch", r => r with { Tileset = set, Tiles = [.. r.Tiles.Select((_, i) => new Cell(i % 300))] });
        var line = Line(p, "Background tiles");
        Assert.Equal((301, BudgetLevel.Over), (line.Used, line.Level));
        Assert.Contains("Porch", line.Advice);
    }
}
