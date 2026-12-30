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
            var result = await new GameBuilder(tools).BuildAsync(p, target, folder, cancel: TestContext.Current.CancellationToken);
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
