using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

/// <summary>Things that move by themselves, and what happens when the player meets them.</summary>
public class CharacterTests
{
    /// <summary>The porch with one thing of a kind, and the player standing at a chosen place.</summary>
    internal static Project With(ObjectKind kind, int x, int y, (int X, int Y) player, params (int X, int Y)[] path)
    {
        var p = ObjectTests.WithCrates(player.X, player.Y);
        return p with
        {
            Objects = p.Objects.SetItem("thing", kind with { Sprite = "crate" }),
            Variables = [new("health", 3), new("coins"), new("keys")], Health = "health",
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Objects = [new("Thing", "thing", x, y) { Path = [.. path.Select(s => new MapPosition(s.X, s.Y))] }] }),
        };
    }

    private sealed record Thing(int X, int Y, int Kind, int Way, int Steps, bool Hidden);
    private static async Task<Thing> ThingAsync(Game game, int i = 0)
    {
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + i * 8, 6);
        return new(b[0], b[1], b[2], b[3], b[4], b[5] != 0);
    }
    private static async Task<byte[]> VariablesAsync(Game game) => await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 3);

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task It_walks_its_path_round_and_round(Target target)
    {
        var p = With(new("Guard", "crate") { Moves = Movement.Path, Pace = Pace.Fast }, 8, 4, (3, 13), (12, 4), (12, 8), (8, 8));
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        var seen = new List<(int, int)>();
        for (int i = 0; i < 280; i++)
        {
            await game.Emulator.RunAsync(1);
            var t = await ThingAsync(game);
            Assert.True(t.X == 64 || t.X == 96 || t.Y == 32 || t.Y == 64, $"It left its path at {t.X}, {t.Y}.");
            if (t.X % 32 == 0 && t.Y % 32 == 0 && (seen.Count == 0 || seen[^1] != (t.X, t.Y))) seen.Add((t.X, t.Y));
        }
        (int, int)[] round = [(64, 32), (96, 32), (96, 64), (64, 64)];
        int from = Array.IndexOf(round, seen[0]);
        Assert.True(seen.Count >= 6, "It is slower than a pixel a frame.");
        for (int i = 0; i < seen.Count; i++) Assert.Equal(round[(from + i) % 4], seen[i]);
    }

    [Fact]
    public async Task It_moves_at_three_speeds_and_waits_for_the_player_to_get_out_of_the_way()
    {
        foreach (var (pace, pixels) in new[] { (Pace.Slow, 16), (Pace.Normal, 32), (Pace.Fast, 64) })
        {
            await using var game = await Game.StartAsync(With(new("Cart", "crate") { Moves = Movement.Path, Pace = pace }, 2, 4, (10, 12), (17, 4)), Target.GameGear);
            int before = (await ThingAsync(game)).X;
            await game.Emulator.RunAsync(64);
            Assert.InRange((await ThingAsync(game)).X - before, pixels - 1, pixels + 1);
        }
        // The player stands in its way: it stops beside them, never on them, and they can walk off.
        await using var met = await Game.StartAsync(With(new("Cart", "crate") { Moves = Movement.Path, Pace = Pace.Fast }, 2, 9, (8, 9), (15, 9)), Target.GameGear);
        await met.Emulator.RunAsync(90);
        var cart = await ThingAsync(met);
        Assert.Equal(64 + 3 - 16, cart.X);
        await met.Emulator.PressAsync(Keys.Down, 30);
        Assert.Equal(102, (await met.StateAsync()).Y);
        await met.Emulator.RunAsync(40);
        Assert.True((await ThingAsync(met)).X > cart.X + 20);
    }

    [Fact]
    public async Task It_follows_the_player_only_when_near_enough()
    {
        var kind = new ObjectKind("Ghost", "crate", Solid: false) { Moves = Movement.Chase, Sight = 5 };
        await using var game = await Game.StartAsync(With(kind, 12, 12, (3, 4)), Target.GameGear);
        await game.Emulator.RunAsync(60);
        Assert.Equal((96, 96), ((await ThingAsync(game)).X, (await ThingAsync(game)).Y));
        await game.Emulator.PressAsync(Keys.Right, 50);
        await game.Emulator.PressAsync(Keys.Down, 40);
        await game.Emulator.RunAsync(200);
        var (state, ghost) = (await game.StateAsync(), await ThingAsync(game));
        Assert.InRange(Math.Abs(state.X - ghost.X), 0, 4);
        Assert.InRange(Math.Abs(state.Y - ghost.Y), 0, 4);
    }

    [Fact]
    public async Task Wanderers_stay_on_the_floor_and_apart()
    {
        var p = With(new("Hen", "crate") { Moves = Movement.Wander, Pace = Pace.Fast }, 4, 4, (9, 9));
        p = p.EditRoom("porch", r => r with { Objects = [.. Enumerable.Range(0, 8).Select(i => new PlacedObject($"Hen {i}", "thing", 2 + i % 4 * 4, i < 4 ? 4 : 13))] });
        Assert.DoesNotContain(Validator.Check(p), d => d.Severity == Severity.Error);
        await using var game = await Game.StartAsync(p, Target.GameGear);
        var room = p.Rooms["porch"];
        var places = new HashSet<(int, int)>();
        for (int n = 0; n < 60; n++)
        {
            await game.Emulator.RunAsync(20);
            var hens = new List<Thing>();
            for (int i = 0; i < 8; i++) hens.Add(await ThingAsync(game, i));
            var state = await game.StateAsync();
            foreach (var h in hens)
            {
                places.Add((h.X, h.Y));
                for (int c = 0; c < 4; c++) Assert.False(room.IsSolid((h.X + c % 2 * 15) / 8, (h.Y + c / 2 * 15) / 8, p.Tilesets["annex"]));
                Assert.Single(hens, o => Math.Abs(o.X - h.X) < 16 && Math.Abs(o.Y - h.Y) < 16);
                Assert.False(state.X + 3 < h.X + 16 && state.X + 12 >= h.X && state.Y + 8 < h.Y + 16 && state.Y + 15 >= h.Y, "One stands on the player.");
            }
        }
        Assert.True(places.Count > 60, $"They have only been in {places.Count} places.");
        // Eight at once must not slow the game down.
        int before = (await game.StateAsync()).Ticks;
        await game.Emulator.RunAsync(120);
        Assert.Equal(120, ((await game.StateAsync()).Ticks - before + 256) % 256);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Coins_are_counted_and_stay_gone(Target target)
    {
        var p = With(new("Coin", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "coins", Amount = 5 }, 8, 9, (4, 9));
        p = p with { Hud = [new("coins", HudIcon.Coin)] };
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        var before = await game.Emulator.GetFrameAsync();
        await game.Emulator.PressAsync(Keys.Right, 40);
        Assert.True((await ThingAsync(game)).Hidden);
        Assert.Equal(5, (await VariablesAsync(game))[1]);
        await game.Emulator.RunAsync(3);
        // The digit beside the coin has changed, and the coin has not.
        var after = await game.Emulator.GetFrameAsync();
        int Changed(int x, int y, int w, int h) => Enumerable.Range(0, w * h).Count(i => before[x + i % w, y + i / w] != after[x + i % w, y + i / w]);
        Assert.InRange(Changed(12, 5, 8, 8), 6, 60);
        Assert.Equal(0, Changed(4, 5, 8, 8));
        // Out of the door and back.
        await game.Emulator.PressAsync(Keys.Right, 100);
        await game.Emulator.RunAsync(60);
        Assert.Equal(1, (await game.StateAsync()).Room);
        await game.Emulator.PressAsync(Keys.Left, 60);
        await game.Emulator.RunAsync(60);
        Assert.Equal(0, (await game.StateAsync()).Room);
        Assert.True((await ThingAsync(game)).Hidden);
        Assert.Equal(5, (await VariablesAsync(game))[1]);
    }

    [Fact]
    public async Task A_locked_door_takes_a_key()
    {
        var door = new ObjectKind("Door", "crate") { Touch = TouchAction.Unlock, Counter = "keys" };
        var p = With(door, 12, 9, (4, 9));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 90);
        Assert.False((await ThingAsync(game)).Hidden);
        Assert.Equal(12 * 8 - 13, (await game.StateAsync()).X);

        var withKey = p with
        {
            Objects = p.Objects.Add("key", new("Key", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "keys" }),
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Objects = p.Rooms["porch"].Objects.Add(new("Key", "key", 8, 9)) }),
        };
        await using var opened = await Game.StartAsync(withKey, Target.GameGear);
        await opened.Emulator.PressAsync(Keys.Right, 90);
        Assert.True((await ThingAsync(opened)).Hidden);
        Assert.Equal(0, (await VariablesAsync(opened))[2]);
        Assert.True((await opened.StateAsync()).X > 12 * 8);
    }

    [Fact]
    public async Task An_enemy_hurts_once_at_a_time_until_the_room_starts_again()
    {
        var p = With(new("Slime", "crate", Solid: false) { Touch = TouchAction.Hurt }, 8, 9, (11, 9));
        p = p with
        {
            Objects = p.Objects.Add("coin", new("Coin", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "coins" }),
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Objects = p.Rooms["porch"].Objects.Add(new("Coin", "coin", 4, 9)) }),
        };
        await using var game = await Game.StartAsync(p, Target.GameGear);
        Assert.Equal(3, (await VariablesAsync(game))[0]);
        await game.Emulator.PressAsync(Keys.Left, 40); // through the slime
        Assert.Equal(2, (await VariablesAsync(game))[0]);
        await game.Emulator.PressAsync(Keys.Left, 14);
        Assert.Equal(1, (await VariablesAsync(game))[1]);
        await game.Emulator.RunAsync(60);
        await game.Emulator.PressAsync(Keys.Right, 24);
        await game.Emulator.RunAsync(20);
        Assert.Equal(1, (await VariablesAsync(game))[0]);
        // The last one: with no game over screen, straight back to the start of the room, as it was.
        for (int i = 0; i < 30 && (await VariablesAsync(game))[0] != 3; i++) await game.Emulator.RunAsync(8);
        await game.Emulator.RunAsync(10);
        Assert.Equal(new byte[] { 3, 0, 0 }, await VariablesAsync(game));
        Assert.Equal(11 * 8, (await game.StateAsync()).X);
        Assert.False((await ThingAsync(game, 1)).Hidden);
    }

    [Fact]
    public async Task Events_hear_of_touches_and_can_hold_things_still()
    {
        var p = With(new("Cart", "crate") { Moves = Movement.Path, Pace = Pace.Fast }, 2, 9, (12, 9), (17, 9));
        p = p with
        {
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty
                .Add("porch", new("Porch", "porch", [new(Of("player-touches", ("object", "Thing")), [], [Of("add", ("variable", "coins"), ("value", "1")), Of("stop-object", ("object", "Thing"))])]))
                .Add("all", new("All", null,
                [
                    new(Of("player-touches-any", ("kind", "thing")), [], [Of("add", ("variable", "keys"), ("value", "1"))]),
                    new(Of("variable-becomes", ("variable", "keys"), ("compare", "at least"), ("value", "1")), [], [Of("add", ("variable", "health"), ("value", "4"))]),
                ])),
        };
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.RunAsync(80);
        Assert.Equal(new byte[] { 7, 1, 1 }, await VariablesAsync(game));
        var at = await ThingAsync(game);
        await game.Emulator.PressAsync(Keys.Down, 30);
        await game.Emulator.RunAsync(60);
        Assert.InRange((await ThingAsync(game)).X, at.X, at.X + 8); // it finishes its step and then stays
    }

    [Fact]
    public void Mistakes_are_found_and_everything_survives_saving()
    {
        string[] Codes(Project p) => [.. Validator.Check(p).Select(d => d.Code).Distinct()];
        var walker = new ObjectKind("Guard", "crate") { Moves = Movement.Path, Pace = Pace.Slow };
        var coin = new ObjectKind("Coin", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "coins", Amount = 2, Returns = true };
        Assert.Empty(Codes(With(walker, 8, 4, (3, 13), (12, 4))));
        Assert.Equal(["GGS149"], Codes(With(walker, 8, 4, (3, 13), (18, 4))));  // into a wall
        Assert.Equal(["GGS149"], Codes(With(walker, 8, 4, (3, 13), (30, 4))));  // outside
        Assert.Contains("GGS144", Codes(With(walker, 0, 4, (3, 13))));
        Assert.Equal(["GGS134"], Codes(With(walker with { Pushable = true }, 8, 4, (3, 13))));
        Assert.Equal(["GGS138"], Codes(With(coin with { Counter = "gold" }, 8, 4, (3, 13))));
        Assert.Equal(["GGS137"], Codes(With(coin with { Touch = TouchAction.Hurt }, 8, 4, (3, 13)) with { Health = null }));
        Assert.Equal(["GGS139"], Codes(With(coin with { Touch = TouchAction.Unlock }, 8, 4, (3, 13))));
        Assert.Equal(["GGS148"], Codes(With(coin with { Sound = "ping" }, 8, 4, (3, 13))));
        Assert.Equal(["GGS187"], Codes(With(coin, 8, 4, (3, 13)) with { Health = "luck" }));
        Assert.Equal(["GGS186"], Codes(With(coin, 8, 4, (3, 13)) with { Hud = [new("luck", HudIcon.Star)] }));

        var project = With(walker, 8, 4, (3, 13), (12, 4), (12, 8)) with { Hud = [new("coins", HudIcon.Gem), new("health", HudIcon.Heart)] };
        project = project with { Objects = project.Objects.Add("coin", coin) };
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, project);
        var loaded = ProjectStore.Load(folder.Path).Project!;
        Assert.Equal(project.Objects.AsEnumerable(), loaded.Objects);
        Assert.Equal(project.Rooms["porch"].Objects.AsEnumerable(), loaded.Rooms["porch"].Objects);
        Assert.Equal((project.Health, project.Hud.Length, project.Hud[0]), (loaded.Health, loaded.Hud.Length, loaded.Hud[0]));
        var renamed = ProjectEdit.RenameVariable(loaded, "coins", "gold");
        Assert.Equal(("gold", "gold"), (renamed.Objects["coin"].Counter, renamed.Hud[0].Variable));
        Assert.Equal("hp", ProjectEdit.RenameVariable(loaded, "health", "hp").Health);
    }
}
