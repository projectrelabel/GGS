using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.Tests;

/// <summary>Each room loads only its own sprites, so a game can have far more of them than fit at once.</summary>
public class RoomSpriteTests
{
    /// <summary>Two rooms with a way from one to the other, and eight kinds of their own in each, with four pictures every one.</summary>
    private static Project TwoCrowds(int kinds = 8, string start = "porch")
    {
        var project = Support.LoadSample("first-steps");
        var random = new Random(7);
        string palette = project.Sprites[project.Settings.Player.Sprite].Palette;
        var rooms = new[] { "porch", "yard" };
        var sprites = project.Sprites.ToBuilder();
        var objects = project.Objects.ToBuilder();
        project = project with { Rooms = project.Rooms.Clear() };
        foreach (var (r, room) in rooms.Index())
        {
            var placed = ImmutableArray.CreateBuilder<PlacedObject>();
            for (int i = 0; i < kinds; i++)
            {
                string id = $"{room}-{i}";
                var frames = Enumerable.Range(0, 4).Select(_ => Enumerable.Range(0, 256).Select(_ => (byte)random.Next(1, 16)).ToImmutableArray()).ToImmutableArray();
                sprites[id] = new Sprite("x.png", palette, 16, 16, frames, ImmutableSortedDictionary<string, ImmutableArray<Cell>>.Empty.Add("idle", [new(0), new(1), new(2), new(3)]));
                objects[id] = new ObjectKind(id, id, false, false);
                placed.Add(new(id, id, i % 4 * 5, 1 + i / 4 * 5 + 1));
            }
            project = project with { Rooms = project.Rooms.Add(room, new() { Name = room, Tileset = "annex", Width = 20, Height = 18, Tiles = [.. Enumerable.Repeat(new Cell(0), 360)], Objects = placed.ToImmutable(),
                Exits = [new(18, 14, 2, 3, rooms[1 - r], 8, 13)] }) };
        }
        return project with { Sprites = sprites.ToImmutable(), Objects = objects.ToImmutable(), Settings = project.Settings with { Player = project.Settings.Player with { Room = start, X = 14, Y = 14 } } };
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_room_looks_the_same_however_it_is_reached(Target target)
    {
        var project = TwoCrowds();
        var data = GameData.Convert(project, target);
        Assert.Equal(8 + 64, data.Sprites.Pictures.Length);
        Assert.Equal(160, data.SpriteTiles);
        await using var walked = await Game.StartAsync(project, target);
        await using var there = await Game.StartAsync(TwoCrowds(start: "yard"), target);
        await walked.Emulator.HoldAsync(Ggs.Emulation.Keys.Right);
        for (int i = 0; i < 120 && (await walked.StateAsync()).Room == 0; i++) await walked.Emulator.RunAsync(1);
        await walked.Emulator.HoldAsync(Ggs.Emulation.Keys.None);
        await walked.Emulator.RunAsync(40);
        Assert.Equal(1, (await walked.StateAsync()).Room);
        // The player stands elsewhere, so only the rows above are compared, at the same point of every animation.
        async Task<byte[]> Picture(Game game)
        {
            while ((await game.StateAsync()).Ticks % 64 != 40) await game.Emulator.RunAsync(1);
            await game.Emulator.RunAsync(1);
            var frame = await game.Emulator.GetFrameAsync();
            return frame.Rgba[..(frame.Width * (frame.Height / 2) * 4)];
        }
        byte[] picture = await Picture(walked);
        Assert.True(picture.Distinct().Count() > 3);
        Assert.Equal(await Picture(there), picture);

        // And back again.
        await walked.Emulator.HoldAsync(Ggs.Emulation.Keys.Right);
        for (int i = 0; i < 200 && (await walked.StateAsync()).Room == 1; i++) await walked.Emulator.RunAsync(1);
        Assert.Equal(0, (await walked.StateAsync()).Room);
        await walked.Emulator.HoldAsync(Ggs.Emulation.Keys.None);
        await walked.Emulator.RunAsync(40);
        await using var fresh = await Game.StartAsync(project, target);
        Assert.Equal(await Picture(fresh), await Picture(walked));
    }

    [Fact]
    public void Only_one_room_has_to_fit_and_the_message_names_it()
    {
        var problem = Assert.Throws<ProjectException>(() => GameData.Convert(TwoCrowds(11), Target.GameGear)).Diagnostic;
        Assert.Equal(("GGS221", "rooms/porch.json"), (problem.Code, problem.File));
        Assert.Contains("porch", problem.Message, StringComparison.Ordinal);
        var line = Budget.Measure(TwoCrowds(11), Target.GameGear).First(l => l.Name == "Sprite tiles");
        Assert.Equal((32 + 176, BudgetLevel.Over), (line.Used, line.Level));
        Assert.Contains("porch", line.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void Pictures_keep_their_places_and_always_fit()
    {
        var random = new Random(3);
        for (int round = 0; round < 50; round++)
        {
            var rooms = Enumerable.Range(0, 12).Select(i => ($"r{i}", (IEnumerable<int>)Enumerable.Range(0, random.Next(1, 20)).Select(_ => random.Next(8, 60)).ToList())).ToList();
            var plan = SpritePlan.For([], [], [], 8, rooms);
            Assert.Equal(8 + rooms.Max(r => r.Item2.Distinct().Count()), plan.Slots);
            foreach (var (room, needs) in rooms)
            {
                Assert.Equal(needs.Distinct().Order(), plan.InRoom[room].Where(p => p >= 0).Order());
                Assert.True(plan.InRoom[room].Length <= plan.Slots - 8);
            }
        }
        // The same set in two rooms needs no loading between them.
        var same = SpritePlan.For([], [], [], 2, [("a", [5, 6, 7]), ("b", [7, 6]), ("c", [5, 6, 7])]);
        Assert.Equal(same.InRoom["a"], same.InRoom["c"]);
        Assert.Equal(same.InRoom["a"].IndexOf(6), same.InRoom["b"].IndexOf(6));
    }

    [Fact]
    public void What_a_script_or_a_beaten_thing_can_bring_is_there_too()
    {
        var project = TwoCrowds(3);
        int before = GameData.Convert(project, Target.GameGear).SpriteTiles;
        var leaves = project with { Objects = project.Objects.SetItem("porch-0", project.Objects["porch-0"] with { Strength = 1, Leaves = "yard-0" }) };
        Assert.Equal(before + 16, GameData.Convert(leaves, Target.GameGear).SpriteTiles);
        var named = project with { Scripts = project.Scripts.Add("swap", "#include \"ggs.h\"\nvoid swap(void) { ggs_objects[0].kind = KIND_YARD_0; ggs_objects[1].kind = KIND_YARD_1; }\n") };
        Assert.Equal(before + 32, GameData.Convert(named, Target.GameGear).SpriteTiles);
    }
}
