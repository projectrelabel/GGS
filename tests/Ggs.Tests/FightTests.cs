using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

/// <summary>The player's attack, and enemies that find their way, guard and shoot.</summary>
public class FightTests
{
    private static readonly ObjectKind Slime = new("Slime", "crate", Solid: false) { Strength = 1 };

    /// <summary>One enemy in the porch, and a player who can attack with button 2.</summary>
    private static Project Fight(ObjectKind foe, int x, int y, (int X, int Y) player, AttackWay way = AttackWay.Swing, params (int X, int Y)[] path)
    {
        var p = CharacterTests.With(foe, x, y, player, path);
        return p with { Attack = new(way, "crate"), Objects = p.Objects.Add("coin", new("Coin", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "coins", Amount = 5 }) };
    }
    private static Project Rule(Project p, EventPart when, ImmutableArray<EventPart> ifs, params EventPart[] then) =>
        p with { Events = p.Events.SetItem($"porch{p.Events.Count}", new("Porch", "porch", [new(when, ifs, [.. then])])) };
    private static EventPart Add(string variable, int value = 1) => Of("add", ("variable", variable), ("value", $"{value}"));

    private sealed record Thing(int X, int Y, int Kind, int Way, int Steps, bool Hidden);
    private static async Task<Thing> ThingAsync(Game game, int i = 0)
    {
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + i * 8, 6);
        return new(b[0], b[1], b[2], b[3], b[4], b[5] != 0);
    }
    private static async Task<byte[]> VariablesAsync(Game game) => await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 3);
    /// <summary>Turns, or takes a step, and then presses the attack button.</summary>
    private static async Task AttackAsync(Game game, int rest = 40)
    {
        await game.Emulator.PressAsync(Keys.Two, 3);
        await game.Emulator.RunAsync(rest);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_swing_beats_what_is_in_front_and_nothing_else(Target target)
    {
        var p = Fight(Slime, 10, 9, (8, 9)); // two tiles away: beside the player
        p = Rule(p, Of("object-beaten", ("object", "Thing")), [], Add("keys"));
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        var before = await game.Emulator.GetFrameAsync();
        await AttackAsync(game); // the player faces down at first
        Assert.False((await ThingAsync(game)).Hidden);
        await game.Emulator.PressAsync(Keys.Right, 1);
        await game.Emulator.PressAsync(Keys.Two, 4);
        await game.Emulator.RunAsync(2);
        Assert.False((await ThingAsync(game)).Hidden); // it blinks first
        await game.Emulator.RunAsync(20);
        Assert.True((await ThingAsync(game)).Hidden);
        Assert.Equal(new byte[] { 3, 0, 1 }, await VariablesAsync(game));
        await AttackAsync(game);
        Assert.Equal(1, (await VariablesAsync(game))[2]); // only once
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_weapon_is_seen_in_each_of_the_four_ways(Target target)
    {
        var p = Fight(Slime, 2, 15, (9, 9));
        await using var game = await Game.StartAsync(p, target);
        var wood = Game.Shown(p.Palettes["caretaker"].For(target)[8]);
        foreach (var (key, dx, dy) in new[] { (Keys.Right, 16, 0), (Keys.Left, -16, 0), (Keys.Up, 0, -16), (Keys.Down, 0, 16) })
        {
            await game.Emulator.PressAsync(key, 1);
            var state = await game.StateAsync();
            int left = target == Target.GameGear ? 0 : 48, top = target == Target.GameGear ? 0 : 24;
            await game.Emulator.PressAsync(Keys.Two, 4);
            var frame = await game.Emulator.GetFrameAsync();
            // The room is wider than what Game Gear shows, so the view may have moved: look for the wood round about.
            int found = 0;
            for (int y = -6; y <= 6; y++)
                for (int x = -6; x <= 6; x++)
                    if (Game.Shown(frame[left + state.X + 8 + dx + x, top + state.Y + 8 + dy + y]) == wood) found++;
            Assert.True(found > 80, $"Facing {key}, {found} dots of the weapon can be seen.");
            await game.Emulator.RunAsync(30);
        }
    }

    [Fact]
    public async Task Tough_things_take_several_hits_and_are_knocked_back()
    {
        var p = Fight(Slime with { Strength = 3, Moves = Movement.Path, Pace = Pace.Slow, Touch = TouchAction.Hurt }, 13, 9, (8, 9), AttackWay.Swing, (4, 9));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 1);
        for (int hit = 1; hit <= 3; hit++)
        {
            int near = 0;
            for (int i = 0; i < 400 && (near = (await ThingAsync(game)).X) > 64 + 26; i++) await game.Emulator.RunAsync(1);
            Assert.InRange(near, 80, 90);
            await game.Emulator.PressAsync(Keys.Two, 3);
            await game.Emulator.RunAsync(20);
            var t = await ThingAsync(game);
            Assert.Equal(hit == 3, t.Hidden);
            if (hit < 3) Assert.InRange(t.X, near + 8, near + 24);
        }
        Assert.Equal(3, (await VariablesAsync(game))[0]); // it never reached the player
    }

    [Fact]
    public async Task What_is_beaten_can_leave_something_and_come_back()
    {
        foreach (bool stays in new[] { false, true })
        {
            var p = Fight(Slime with { Leaves = "coin", StaysBeaten = stays }, 10, 9, (8, 9));
            await using var game = await Game.StartAsync(p, Target.GameGear);
            int slime = (await ThingAsync(game)).Kind;
            await game.Emulator.PressAsync(Keys.Right, 1);
            await AttackAsync(game);
            var left = await ThingAsync(game);
            Assert.False(left.Hidden);
            Assert.NotEqual(slime, left.Kind);
            await game.Emulator.PressAsync(Keys.Right, 100);
            Assert.True((await ThingAsync(game)).Hidden);
            Assert.Equal(5, (await VariablesAsync(game))[1]);
            // Out of the door and back.
            await game.Emulator.PressAsync(Keys.Right, 60);
            await game.Emulator.RunAsync(60);
            Assert.Equal(1, (await game.StateAsync()).Room);
            await game.Emulator.PressAsync(Keys.Left, 60);
            await game.Emulator.RunAsync(60);
            Assert.Equal(0, (await game.StateAsync()).Room);
            var again = await ThingAsync(game);
            Assert.Equal((slime, stays), (again.Kind, again.Hidden));
        }
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_thrown_weapon_flies_until_it_meets_something_and_can_run_out(Target target)
    {
        var p = Fight(Slime, 15, 9, (4, 9), AttackWay.Throw);
        p = p with { Attack = p.Attack! with { Needs = "coins", UsesUp = true, Button = 1 } };
        p = Rule(p, Of("button", ("button", "2")), [], Add("coins", 2));
        p = Rule(p, Of("any-beaten", ("kind", "thing")), [], Add("keys"));
        await using var game = await Game.StartAsync(p, target);
        await game.Emulator.PressAsync(Keys.Right, 1);
        async Task Throw() { await game.Emulator.PressAsync(Keys.One, 3); await game.Emulator.RunAsync(60); }
        await Throw();
        Assert.False((await ThingAsync(game)).Hidden); // nothing to throw yet
        await game.Emulator.PressAsync(Keys.Two, 3);
        await game.Emulator.RunAsync(5);
        await game.Emulator.PressAsync(Keys.Down, 1);
        await Throw(); // at the wall
        Assert.Equal((1, 0), ((await VariablesAsync(game))[1], (await VariablesAsync(game))[2]));
        await game.Emulator.PressAsync(Keys.Right, 1);
        await Throw();
        Assert.True((await ThingAsync(game)).Hidden);
        Assert.Equal((0, 1), ((await VariablesAsync(game))[1], (await VariablesAsync(game))[2]));
    }

    [Fact]
    public async Task Events_know_when_the_last_of_a_kind_is_beaten()
    {
        var p = Fight(Slime, 10, 9, (8, 9));
        p = p.EditRoom("porch", r => r with { Objects = [.. r.Objects, new("Other", "thing", 6, 9), new("Third", "thing", 6, 9)] });
        p = Rule(p, Of("any-beaten", ("kind", "thing")), [Of("none-left", ("kind", "thing"))], Add("keys"));
        p = Rule(p, Of("any-beaten", ("kind", "thing")), [], Add("coins"));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 1);
        await AttackAsync(game);
        Assert.Equal(new byte[] { 3, 1, 0 }, await VariablesAsync(game));
        await game.Emulator.PressAsync(Keys.Left, 1);
        await AttackAsync(game); // two at once, which are counted one after the other
        Assert.Equal(new byte[] { 3, 3, 1 }, await VariablesAsync(game));
    }

    [Fact]
    public async Task Talking_is_not_attacking()
    {
        var p = Fight(Slime with { Solid = true }, 10, 9, (8, 9));
        p = Rule(p with { Attack = p.Attack! with { Button = 1 } }, Of("player-uses", ("object", "Thing")), [], Of("say", ("text", "Do not hit me.")));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 2);
        await game.Emulator.PressAsync(Keys.One, 3);
        await game.Emulator.RunAsync(60);
        await game.Emulator.PressAsync(Keys.One, 3);
        await game.Emulator.RunAsync(60);
        Assert.False((await ThingAsync(game)).Hidden);
    }

    /// <summary>A wall like a cup that opens away from the player, with the ghost inside.</summary>
    private static Project Cup(ObjectKind ghost)
    {
        var p = CharacterTests.With(ghost, 11, 8, (4, 8), (14, 8));
        return p.EditRoom("porch", r =>
        {
            var solid = Enumerable.Range(0, r.Width * r.Height).Select(i => r.Solid.IsDefaultOrEmpty ? null : r.Solid[i]).ToArray();
            for (int y = 5; y <= 12; y++) solid[y * r.Width + 9] = true;
            for (int x = 9; x <= 13; x++) solid[5 * r.Width + x] = solid[12 * r.Width + x] = true;
            return r with { Solid = [.. solid] };
        });
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_follower_walks_round_walls(Target target)
    {
        var p = Cup(new("Ghost", "crate", Solid: false) { Moves = Movement.Chase, Pace = Pace.Fast, Sight = 20 });
        await using var game = await Game.StartAsync(p, target);
        for (int i = 0; i < 60; i++)
        {
            await game.Emulator.RunAsync(10);
            var g = await ThingAsync(game);
            for (int c = 0; c < 4; c++) Assert.False(p.Rooms["porch"].IsSolid((g.X + c % 2 * 15) / 8, (g.Y + c / 2 * 15) / 8, p.Tilesets["annex"]));
            if (Math.Abs(g.X - 32) <= 4 && Math.Abs(g.Y - 64) <= 4) return;
        }
        Assert.Fail($"It is still at {await ThingAsync(game)}.");
    }

    [Fact]
    public async Task A_follower_walks_round_crates_and_through_walls_that_open()
    {
        // A wall right across, with one gap that a crate fills, and one that an event opens.
        var p = CharacterTests.With(new("Ghost", "crate", Solid: false) { Moves = Movement.Chase, Pace = Pace.Fast, Sight = 20 }, 14, 8, (4, 8));
        int column = 10;
        p = p.EditRoom("porch", r =>
        {
            var solid = Enumerable.Range(0, r.Width * r.Height).Select(i => r.Solid.IsDefaultOrEmpty ? null : r.Solid[i]).ToArray();
            for (int y = 0; y < r.Height; y++) if (y is not (8 or 9)) solid[y * r.Width + column] = true;
            return r with { Solid = [.. solid], Objects = r.Objects.Add(new("Crate", "crate", column, 8)) };
        });
        p = Rule(p, Of("button", ("button", "2")), [], Of("hide-object", ("object", "Crate")));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.RunAsync(240);
        Assert.InRange((await ThingAsync(game)).X, 8 * (column + 1), 200);
        await game.Emulator.PressAsync(Keys.Two, 3);
        await game.Emulator.RunAsync(240);
        Assert.InRange((await ThingAsync(game)).X, 28, 36);
    }

    [Fact]
    public async Task A_guard_walks_its_path_until_it_sees_the_player_and_goes_back()
    {
        var guard = new ObjectKind("Guard", "crate", Solid: false) { Moves = Movement.Guard, Pace = Pace.Fast, Sight = 3 };
        await using var game = await Game.StartAsync(CharacterTests.With(guard, 14, 4, (3, 13), (8, 4)), Target.GameGear);
        for (int i = 0; i < 20; i++)
        {
            await game.Emulator.RunAsync(12);
            var t = await ThingAsync(game);
            Assert.Equal(32, t.Y);
            Assert.InRange(t.X, 64, 112);
        }
        // Up to its path: it comes.
        await game.Emulator.PressAsync(Keys.Right, 40);
        await game.Emulator.PressAsync(Keys.Up, 60);
        await game.Emulator.RunAsync(120);
        var (state, near) = (await game.StateAsync(), await ThingAsync(game));
        Assert.True(Math.Abs(state.X - near.X) <= 4 && Math.Abs(state.Y - near.Y) <= 4, $"The player is at {state.X}, {state.Y} and it is at {near}.");
        // Faster than it can start, the player is somewhere else: it goes back to its rounds.
        await game.Emulator.WriteRamAsync(game.Symbol("_ggs_state") + 2, 24);
        await game.Emulator.WriteRamAsync(game.Symbol("_ggs_state") + 3, 104);
        await game.Emulator.RunAsync(200);
        for (int i = 0; i < 10; i++)
        {
            await game.Emulator.RunAsync(12);
            Assert.Equal(32, (await ThingAsync(game)).Y);
        }
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_shooter_hits_the_player_in_line_but_not_through_walls(Target target)
    {
        var cannon = new ObjectKind("Cannon", "crate") { Shot = "crate", Sight = 12 };
        async Task<int> HealthAsync(Project p, int frames)
        {
            Assert.DoesNotContain(Validator.Check(p), d => d.Severity == Severity.Error);
            await using var game = await Game.StartAsync(p, target);
            await game.Emulator.RunAsync(frames);
            return (await VariablesAsync(game))[0];
        }
        Assert.Equal(2, await HealthAsync(CharacterTests.With(cannon, 13, 8, (5, 8)), 150));
        if (target == Target.MasterSystem) return; // the rest is the same on both, and each takes a build
        Assert.Equal(2, await HealthAsync(CharacterTests.With(cannon, 5, 13, (5, 6)), 150));
        Assert.Equal(3, await HealthAsync(CharacterTests.With(cannon, 13, 12, (5, 7)), 400));       // not in line
        Assert.Equal(3, await HealthAsync(CharacterTests.With(cannon with { Sight = 4 }, 13, 8, (5, 8)), 400)); // too far
        Assert.Equal(3, await HealthAsync(Cup(cannon), 400));                                        // behind a wall
        // Behind a crate too, although it does shoot.
        var safe = CharacterTests.With(cannon, 13, 8, (5, 8));
        Assert.Equal(3, await HealthAsync(safe.EditRoom("porch", r => r with { Objects = r.Objects.Add(new("Crate", "crate", 9, 8)) }), 400));
    }

    [Theory]
    [InlineData(8, true)]   // each with everything there is
    [InlineData(8, false)]
    public async Task Many_clever_enemies_keep_up(int count, bool everything)
    {
        var foe = new ObjectKind("Foe", "crate", Solid: false) { Moves = Movement.Guard, Pace = Pace.Fast, Sight = 20 };
        if (everything) foe = foe with { Shot = "crate", Strength = 2, Touch = TouchAction.Hurt };
        var p = Fight(foe, 2, 4, (9, 9), AttackWay.Throw);
        if (!everything) p = p with { Attack = null };
        p = p.EditRoom("porch", r => r with { Objects = [.. Enumerable.Range(0, count).Select(i => new PlacedObject($"Foe {i}", "thing", 2 + i % 4 * 4, i < 4 ? 4 : 13) { Path = [new(3 + i % 4 * 4, i < 4 ? 4 : 13)] })] });
        p = p with { Variables = p.Variables.SetItem(0, new("health", 200)) };
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.RunAsync(30);
        int lost = 0;
        for (int n = 0; n < 8; n++)
        {
            int before = (await game.StateAsync()).Ticks;
            await game.Emulator.PressAsync(n % 2 == 0 ? Keys.Left : Keys.Right, 30);
            await game.Emulator.RunAsync(5);
            await game.Emulator.PressAsync(Keys.Two, 20);
            lost += 55 - ((await game.StateAsync()).Ticks - before + 256) % 256;
        }
        Assert.InRange(lost, -20, 6); // each press may take a frame more
    }

    [Fact]
    public void Mistakes_are_found_and_everything_survives_saving()
    {
        static string Codes(Project p) => string.Join(" ", Validator.Check(p).Select(d => d.Code));
        var foe = Slime with { Strength = 4, Leaves = "coin", StaysBeaten = true, Shot = "crate", Moves = Movement.Guard, Sight = 9 };
        var p = Fight(foe, 8, 4, (3, 13), AttackWay.Throw, (12, 4));
        p = p with { Attack = p.Attack! with { Button = 1, Strength = 3, Needs = "keys", UsesUp = true } };
        Assert.Equal("", Codes(p));
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, p);
        var back = ProjectStore.Load(folder.Path).Project!;
        Assert.Equal(p.Attack, back.Attack);
        Assert.Equal(p.Objects.AsEnumerable(), back.Objects);
        // A cannon that stands still remembers how far it sees too.
        var still = p with { Objects = p.Objects.SetItem("thing", p.Objects["thing"] with { Moves = Movement.None }) };
        ProjectStore.Save(folder.Path, still);
        Assert.Equal(9, ProjectStore.Load(folder.Path).Project!.Objects["thing"].Sight);

        Project With(Func<ObjectKind, ObjectKind> change) => p with { Objects = p.Objects.SetItem("thing", change(p.Objects["thing"])) };
        Assert.Equal("GGS167", Codes(With(k => k with { Strength = 51 })));
        Assert.Equal("GGS167", Codes(With(k => k with { Leaves = "gone" })));
        Assert.Equal("GGS167", Codes(With(k => k with { Leaves = "thing" })));
        Assert.Equal("GGS148", Codes(With(k => k with { BeatenSound = "gone" })));
        Assert.Equal("GGS148", Codes(With(k => k with { ShotSound = "gone" })));
        Assert.Equal("GGS168", Codes(With(k => k with { Shot = "gone" })));
        Assert.Equal("GGS168", Codes(p with { Health = null }));
        Assert.Equal("GGS166", Codes(p with { Attack = p.Attack with { Sprite = "gone" } }));
        Assert.Equal("GGS166", Codes(p with { Attack = p.Attack with { Needs = "gone" } }));
        Assert.Equal("GGS166", Codes(p with { Attack = p.Attack with { Needs = null } }));
        Assert.Equal("GGS166", Codes(p with { Attack = p.Attack with { Button = 3 } }));
        Assert.Equal("GGS169", Codes(Rule(With(k => k with { Strength = 0 }), Of("object-beaten", ("object", "Thing")), [], Add("coins"))));

        Assert.Equal("doors", ProjectEdit.RenameVariable(p, "keys", "doors").Attack!.Needs);
        Assert.Equal(1, ProjectEdit.CountVariableUses(p, "keys"));
        Assert.False(ProjectEdit.IsKindUnused(p, "coin"));
        Assert.Null(ProjectEdit.TurnOffHealth(p).Objects["thing"].Shot);
        // Without anything to fight, the game holds none of it.
        var data = CodeGenerator.Generate(GameData.Convert(CharacterTests.With(new("Box", "crate"), 8, 8, (3, 13)), Target.GameGear))["ggs_data.h"];
        foreach (string part in new[] { "has_fights", "has_shots", "has_attack", "finds_ways", "counts_kinds" }) Assert.Contains($"ggs_{part} 0", data);
    }
}
