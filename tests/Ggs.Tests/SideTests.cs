using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>Rooms seen from the side: the player jumps, things fall, and ledges hold from above only.</summary>
public class SideTests
{
    /// <summary>A room drawn with letters: # is a wall, = a ledge, and everything else is open. The floor is at row 16.</summary>
    private static Project Side(string[] rows, (int X, int Y) player, PlacedObject[]? things = null, Func<Project, Project>? change = null)
    {
        var project = Support.LoadSample("first-steps");
        string people = project.Sprites[project.Settings.Player.Sprite].Palette;
        ImmutableArray<byte> Flat(byte c) => [.. Enumerable.Repeat(c, 64)];
        string look = project.Objects.First(o => o.Value.Pushable).Value.Sprite;
        var room = new Room
        {
            Name = "Side", Tileset = "annex", Width = rows[0].Length, Height = rows.Length, Side = true,
            Tiles = [.. rows.SelectMany(r => r.Select(c => new Cell(c == '#' ? 1 : c == '=' ? 2 : 0, false, false)))],
            Objects = [.. things ?? []],
        };
        project = project with
        {
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with { Tiles = [new("air", false, Flat(1)), new("wall", true, Flat(5)), new("ledge", false, Flat(7)) { Ledge = true }] }),
            Objects = ImmutableSortedDictionary<string, ObjectKind>.Empty.Add("crate", new("Crate", look, true, true)).Add("walker", new("Walker", look, false, false) { Moves = Movement.Wander })
                .Add("lift", new("Lift", look, true, false) { Moves = Movement.Path }).Add("spikes", new("Spikes", look, false, false) { Touch = TouchAction.Hurt, Strength = 1 }),
            Rooms = project.Rooms.Clear().Add("side", room),
            Events = project.Events.Clear(), Scripts = project.Scripts.Clear(),
            Variables = [new("health", 3)], Health = "health",
            Settings = project.Settings with { Player = project.Settings.Player with { Room = "side", X = player.X, Y = player.Y } },
        };
        return change is null ? project : change(project);
    }

    private static string[] Rows(int width, int height, params (int X, int Y, int Width, char What)[] parts)
    {
        var rows = Enumerable.Range(0, height).Select(y => new string(y >= height - 2 ? '#' : '.', width).ToCharArray()).ToArray();
        foreach (var (x, y, w, what) in parts) for (int i = 0; i < w; i++) rows[y][x + i] = what;
        return [.. rows.Select(r => new string(r))];
    }

    private static async Task HoldAsync(Game game, Keys held, int frames)
    {
        await game.Emulator.HoldAsync(held);
        await game.Emulator.RunAsync(frames);
    }

    private static async Task<(int X, int Y)> PlayerAsync(Game game)
    {
        byte[] s = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state") + 2, 2);
        return (s[0], s[1]);
    }

    private static async Task<(int X, int Y, bool Hidden)> ThingAsync(Game game, int i)
    {
        byte[] o = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + i * 8, 8);
        return (o[0], o[1], o[5] != 0);
    }

    private static async Task<List<int>> HeightsAsync(Game game, Keys held, int frames)
    {
        var all = new List<int>();
        for (int i = 0; i < frames; i++) { await HoldAsync(game, held, 1); all.Add((await PlayerAsync(game)).Y); }
        return all;
    }

    [Theory]
    [InlineData(Target.GameGear, JumpHeight.Low, 2)]
    [InlineData(Target.GameGear, JumpHeight.Normal, 4)]
    [InlineData(Target.GameGear, JumpHeight.High, 6)]
    [InlineData(Target.MasterSystem, JumpHeight.Normal, 4)]
    public async Task A_jump_reaches_as_high_as_it_says(Target target, JumpHeight height, int tiles)
    {
        var project = Side(Rows(20, 18), (9, 14), change: p => p with { Jump = new() { Height = height } });
        await using var game = await Game.StartAsync(project, target);
        await HoldAsync(game, Keys.None, 20);
        Assert.Equal(14 * 8, (await PlayerAsync(game)).Y);
        var full = await HeightsAsync(game, Keys.One, 70);
        Assert.InRange(14 * 8 - full.Min(), tiles * 8 + 1, tiles * 8 + 7);
        Assert.Equal(14 * 8, full[^1]);           // held down, it does not jump again
        await HoldAsync(game, Keys.None, 5);
        var tap = await HeightsAsync(game, Keys.One, 3);
        tap.AddRange(await HeightsAsync(game, Keys.None, 60));
        Assert.True(tap.Min() > full.Min(), $"{tap.Min()} {full.Min()}");
        Assert.Equal(14 * 8, tap[^1]);
    }

    [Fact]
    public async Task The_player_falls_onto_floors_and_stops_at_walls_and_ceilings()
    {
        var project = Side(Rows(20, 18, (14, 14, 1, '#'), (14, 15, 1, '#'), (2, 11, 4, '#')), (9, 3));
        await using var game = await Game.StartAsync(project, Target.GameGear);
        var down = await HeightsAsync(game, Keys.None, 80);
        Assert.Equal(14 * 8, down[^1]);
        Assert.All(down.Zip(down.Skip(1)), p => Assert.InRange(p.Second - p.First, 0, 4));
        await HoldAsync(game, Keys.Right, 60);
        Assert.InRange((await PlayerAsync(game)).X, 14 * 8 - 16, 14 * 8 - 12);
        await HoldAsync(game, Keys.Left, 130);
        Assert.Equal(0, (await PlayerAsync(game)).X);
        await HoldAsync(game, Keys.Right, 20);
        var up = await HeightsAsync(game, Keys.One, 60);
        Assert.Equal(12 * 8 - 2, up.Min());       // the head is against the ceiling
        Assert.Equal(14 * 8, up[^1]);
    }

    [Fact]
    public async Task A_ledge_is_jumped_through_from_below_holds_from_above_and_lets_go_with_down()
    {
        var project = Side(Rows(20, 18, (7, 13, 6, '=')), (9, 14));
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await HoldAsync(game, Keys.None, 20);
        Assert.Equal(11 * 8, (await HeightsAsync(game, Keys.One, 70))[^1]);
        Assert.Equal(11 * 8, (await HeightsAsync(game, Keys.None, 20))[^1]);
        await HoldAsync(game, Keys.Down, 2);
        Assert.Equal(14 * 8, (await HeightsAsync(game, Keys.None, 50))[^1]);
    }

    [Fact]
    public async Task Falling_out_of_the_room_costs_health_and_starts_again()
    {
        var rows = Rows(20, 18);
        for (int y = 16; y < 18; y++) rows[y] = "##########....######";
        await using var game = await Game.StartAsync(Side(rows, (4, 14)), Target.GameGear);
        await HoldAsync(game, Keys.Right, 60);
        await HoldAsync(game, Keys.None, 120);
        Assert.Equal((4 * 8, 14 * 8), await PlayerAsync(game));
        Assert.Equal(2, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 1))[0]);
    }

    [Fact]
    public async Task Crates_fall_are_pushed_and_can_be_stood_on()
    {
        var project = Side(Rows(20, 18), (6, 14), [new("a", "crate", 10, 14), new("b", "crate", 15, 4)]);
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await HoldAsync(game, Keys.None, 150);
        Assert.Equal((15 * 8, 14 * 8, false), await ThingAsync(game, 1));
        await HoldAsync(game, Keys.Right, 40);
        Assert.True((await ThingAsync(game, 0)).X > 10 * 8);
        await HoldAsync(game, Keys.None, 20);
        await HoldAsync(game, Keys.One | Keys.Right, 25);
        Assert.Equal(12 * 8, (await HeightsAsync(game, Keys.None, 40))[^1]);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Those_that_wander_turn_at_edges_and_walls(Target target)
    {
        var project = Side(Rows(20, 18, (6, 10, 8, '#'), (13, 9, 1, '#')), (1, 14), [new("w", "walker", 8, 8)]);
        await using var game = await Game.StartAsync(project, target);
        var seen = new List<int>();
        for (int i = 0; i < 60; i++) { await HoldAsync(game, Keys.None, 8); var t = await ThingAsync(game, 0); Assert.Equal(8 * 8, t.Y); seen.Add(t.X); }
        Assert.InRange(seen.Min(), 6 * 8, 6 * 8 + 1);
        Assert.InRange(seen.Max(), 11 * 8 - 1, 11 * 8);
    }

    [Fact]
    public async Task A_lift_carries_the_player_up_and_down()
    {
        var project = Side(Rows(20, 18), (9, 10), [new("l", "lift", 9, 12) { Path = [new(9, 6)] }]);
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await HoldAsync(game, Keys.None, 10);
        int least = 255, most = 0;
        for (int i = 0; i < 300; i++)
        {
            await HoldAsync(game, Keys.None, 1);
            var (player, lift) = (await PlayerAsync(game), await ThingAsync(game, 0));
            Assert.InRange(lift.Y - player.Y, 15, 17);
            (least, most) = (Math.Min(least, player.Y), Math.Max(most, player.Y));
        }
        Assert.True(least <= 5 * 8 && most >= 9 * 8, $"{least} to {most}");
    }

    [Fact]
    public async Task Landing_on_an_enemy_beats_it_and_walking_into_it_hurts()
    {
        var project = Side(Rows(20, 18), (9, 6), [new("s", "spikes", 9, 14), new("t", "spikes", 14, 14)]);
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await HoldAsync(game, Keys.None, 90);
        Assert.True((await ThingAsync(game, 0)).Hidden);
        int health = game.Symbol("_ggs_vars");
        Assert.Equal(3, (await game.Emulator.ReadRamAsync(health, 1))[0]);
        await HoldAsync(game, Keys.Right, 40);
        Assert.Equal(2, (await game.Emulator.ReadRamAsync(health, 1))[0]);
    }

    [Fact]
    public void Those_that_walk_count_only_on_their_own_floor()
    {
        PlacedObject[] walkers = [new("a", "walker", 7, 8), new("b", "walker", 2, 14), new("c", "walker", 12, 14)];
        var rows = Rows(20, 18, (6, 10, 8, '#'));
        // Two on the ground and the player.
        Assert.Equal(6, Budget.SpritesOnALine(Side(rows, (1, 12), walkers), Side(rows, (1, 12), walkers).Rooms["side"]));
        // One in the air can come down to them.
        PlacedObject[] above = [.. walkers, new("d", "walker", 16, 2)];
        Assert.Equal(8, Budget.SpritesOnALine(Side(rows, (1, 12), above), Side(rows, (1, 12), above).Rooms["side"]));
    }

    [Fact]
    public void The_side_view_is_kept_in_the_files()
    {
        var project = Side(Rows(20, 18, (7, 13, 6, '=')), (9, 14), change: p => p with { Jump = new() { Button = 2, Height = JumpHeight.High } });
        string folder = Directory.CreateTempSubdirectory("ggs-side").FullName;
        try
        {
            ProjectStore.Save(folder, project);
            var back = ProjectStore.Load(folder).Project!;
            Assert.True(back.Rooms["side"].Side);
            Assert.True(back.Tilesets["annex"].Tiles[2].Ledge);
            Assert.Equal(project.Jump, back.Jump);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task A_ledge_is_still_a_ledge_after_a_chapter_screen()
    {
        EventPart P(string kind, params (string, string)[] v) => EventPart.Of(kind, v);
        var rows = Rows(20, 18, (0, 16, 20, '#'), (2, 13, 6, '='));
        var project = Side(rows, (4, 14), change: p => p with
        {
            Variables = [new("health", 3), new("seen", 0)],
            Cards = ImmutableSortedDictionary<string, Screen>.Empty.Add("two", new Screen("Two", "", "", "") { Title = "Two" }),
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("all", new("All", "side", [
                new(P("button", ("button", "2")), [P("variable-is", ("variable", "seen"), ("compare", "equal to"), ("value", "0"))], [P("add", ("variable", "seen"), ("value", "1")), P("show-screen", ("screen", "two"))])])),
        });
        await using var game = await Game.StartAsync(project, Target.GameGear);
        byte[] before = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), 32 * 18);
        await game.Emulator.PressAsync(Keys.Two, 4);
        await game.Emulator.RunAsync(60);
        Assert.NotEqual(0, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7]);
        await game.Emulator.PressAsync(Keys.One, 4);
        await game.Emulator.RunAsync(60);
        Assert.Equal(before, await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), 32 * 18));
        // Up through it from below, and onto it.
        await game.Emulator.HoldAsync(Keys.One); await game.Emulator.RunAsync(20);
        await game.Emulator.HoldAsync(Keys.None); await game.Emulator.RunAsync(60);
        Assert.Equal(11 * 8, (await game.StateAsync()).Y);
    }
}
