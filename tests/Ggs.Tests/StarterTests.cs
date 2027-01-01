using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>The games that a new project can start from. Each is played to its end, because a beginner starts by trusting it.</summary>
public class StarterTests
{
    private static async Task<(Game, Walker, Func<Keys, int, Task>, Func<Task<int>>)> BeginAsync(Project project, Target target)
    {
        var game = await Game.StartAsync(project, target);
        var me = new Walker(game, project);
        async Task TapAsync(Keys key, int rest) { await game.Emulator.PressAsync(key, 3); await game.Emulator.RunAsync(rest); }
        async Task<int> ScreenAsync() => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7];
        await game.Emulator.RunAsync(60);
        if (project.Screens.ContainsKey(ScreenKind.Title))
        {
            Assert.Equal(1, await ScreenAsync());
            await me.ShotAsync($"starter-{project.Settings.Name}-0-title");
            await TapAsync(Keys.One, 60);
        }
        await me.ShotAsync($"starter-{project.Settings.Name}-1-words");
        await me.ReadAsync();
        await me.ShotAsync($"starter-{project.Settings.Name}-2-start");
        return (game, me, TapAsync, ScreenAsync);
    }

    private static async Task EndsAsync(Game game, Func<Keys, int, Task> tap, Func<Task<int>> screen, Walker me, string shot, int ending = 2)
    {
        // Screens are numbered in order, from 1, and only those that the game has.
        for (int i = 0; i < 60 && await screen() != ending; i++) await tap(Keys.One, 20);
        Assert.Equal(ending, await screen());
        await game.Emulator.RunAsync(60);
        await me.ShotAsync(shot);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("adventure")]
    [InlineData("puzzle")]
    [InlineData("action")]
    [InlineData("platform")]
    public void Leaves_room_to_build_on(string starter)
    {
        var project = Support.LoadSample($"starters/{starter}");
        foreach (var target in project.Settings.Targets)
            Assert.All(Budget.Measure(project, target), line => Assert.True(line.Used <= line.Limit * (line.Name == "Sprites on a line" ? 1 : 0.75), $"{line.Name} {line.Text} {line.Advice}"));
        // Everything that came along is there for a reason.
        if (starter == "empty") return;
        Assert.All(project.Objects.Keys, k => Assert.True(project.Rooms.Values.Any(r => r.Objects.Any(o => o.Kind == k)) || project.Objects.Values.Any(o => o.Leaves == k), k));
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_adventure_can_be_finished(Target target)
    {
        var project = Support.LoadSample("starters/adventure");
        var (game, me, tap, screen) = await BeginAsync(project, target);
        await using var _ = game;
        await me.UseAsync(9, 7, Keys.Up);
        await game.Emulator.RunAsync(150);
        await me.ShotAsync($"starter-Adventure-3-wren");
        await me.ReadAsync();
        await me.UseAsync(12, 7, Keys.Up); // the sign
        await me.ReadAsync();
        await me.GoAsync(12, 3);
        await me.GoAsync(9, 13);
        Assert.Equal(2, await me.VariableAsync("coins"));
        await me.LeaveAsync(16, 8, Keys.Right, "forest");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Adventure-4-forest");
        await me.UseAsync(12, 10, Keys.Up); // Pip, without enough coins
        await me.ReadAsync();
        Assert.Equal((0, 2), (await me.VariableAsync("keys"), await me.VariableAsync("coins")));
        await me.GoAsync(16, 4);
        await me.UseAsync(7, 10, Keys.Down);
        await me.ReadAsync();
        await me.GoAsync(2, 14);
        Assert.Equal(6, await me.VariableAsync("coins"));
        await me.UseAsync(12, 10, Keys.Up);
        await me.ReadAsync();
        Assert.Equal((1, 1), (await me.VariableAsync("keys"), await me.VariableAsync("coins")));
        await me.GoAsync(8, 6);
        await game.Emulator.PressAsync(Keys.Up, 20);
        await game.Emulator.RunAsync(10);
        Assert.Equal(0, await me.VariableAsync("keys"));
        await me.LeaveAsync(8, 4, Keys.Up, "cave");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Adventure-5-cave");
        await me.GoAsync(4, 3);
        await me.ReadAsync();
        Assert.Equal(1, await me.VariableAsync("lantern"));
        await me.LeaveAsync(9, 14, Keys.Down, "forest");
        await me.LeaveAsync(2, 8, Keys.Left, "village");
        await me.UseAsync(9, 7, Keys.Up);
        await EndsAsync(game, tap, screen, me, $"starter-Adventure-6-end");
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_puzzles_can_be_solved(Target target)
    {
        var project = Support.LoadSample("starters/puzzle");
        var (game, me, tap, screen) = await BeginAsync(project, target);
        await using var _ = game;
        static (int X, int Y) At(int x, int y) => (1 + 2 * x, 3 + 2 * y);
        async Task Push(string stone, int x, int y, Keys way, int to) => await me.PushAsync(stone, At(x, y).X, At(x, y).Y, way, way is Keys.Left or Keys.Right ? At(to, 0).X : At(0, to).Y);

        await Push("Stone", 2, 3, Keys.Right, 4);
        await tap(Keys.Two, 30); // back to the start
        Assert.Equal((At(3, 3).X * 8, At(3, 3).Y * 8, false), await me.ObjectAsync("Stone"));
        await Push("Stone", 2, 3, Keys.Right, 6);
        await me.LeaveAsync(16, 5, Keys.Right, "second");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Puzzle-3-second");

        await Push("Moon stone", 4, 5, Keys.Up, 3);
        await Push("Moon stone", 3, 3, Keys.Right, 7);
        await Push("Moon stone", 7, 2, Keys.Down, 4);
        Assert.Equal(0, await me.VariableAsync("open-2"));
        await Push("Sun stone", 4, 1, Keys.Down, 3);
        await Push("Sun stone", 5, 3, Keys.Left, 1);
        await Push("Sun stone", 1, 4, Keys.Up, 2);
        Assert.Equal(1, await me.VariableAsync("open-2"));
        await me.LeaveAsync(16, 5, Keys.Right, "third");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Puzzle-4-third");

        await Push("Sun stone", 5, 2, Keys.Down, 4);
        await Push("Moon stone", 2, 3, Keys.Right, 7);
        await Push("Moon stone", 7, 4, Keys.Up, 2);
        await Push("Sun stone", 5, 5, Keys.Up, 3);
        await Push("Sun stone", 6, 3, Keys.Left, 1);
        await Push("Sun stone", 1, 4, Keys.Up, 2);
        Assert.Equal(1, await me.VariableAsync("open-3"));
        await me.LeaveAsync(16, 5, Keys.Right, "heart");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Puzzle-5-heart");
        await me.GoAsync(9, 13);
        await game.Emulator.PressAsync(Keys.Up, 30); // into the light
        await EndsAsync(game, tap, screen, me, $"starter-Puzzle-6-end");
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_action_game_can_be_won(Target target)
    {
        // This player walks straight into things, so it has more health than the game gives.
        var project = Support.LoadSample("starters/action");
        project = project with { Variables = [.. project.Variables.Select(v => v.Name == "health" ? v with { Start = 99 } : v)] };
        var (game, me, tap, screen) = await BeginAsync(project, target);
        await using var _ = game;
        for (int i = 1; i <= 3; i++)
        {
            Assert.Equal(0, await me.VariableAsync("gate-1"));
            await me.BeatAsync($"Blob {i}", i == 1 ? $"starter-Action-3-swing" : null);
        }
        await game.Emulator.RunAsync(40);
        Assert.Equal(1, await me.VariableAsync("gate-1"));
        await me.LeaveAsync(16, 8, Keys.Right, "ruins");
        await game.Emulator.RunAsync(40);
        await me.ShotAsync($"starter-Action-4-ruins");
        foreach (string name in new[] { "Blob 1", "Shooter", "Blob 2" }) await me.BeatAsync(name);
        await game.Emulator.RunAsync(40);
        Assert.Equal(1, await me.VariableAsync("gate-2"));
        await me.LeaveAsync(16, 8, Keys.Right, "throne");
        await game.Emulator.RunAsync(60);
        await me.ReadAsync();
        await me.ShotAsync($"starter-Action-5-throne");
        await me.BeatAsync("King blob");
        await game.Emulator.RunAsync(60);
        await EndsAsync(game, tap, screen, me, $"starter-Action-6-end", ending: 3);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_platform_game_can_be_finished(Target target)
    {
        // This player does not look out for blobs, so it has more health than the game gives.
        var project = Support.LoadSample("starters/platform");
        project = project with { Variables = [.. project.Variables.Select(v => v.Name == "health" ? v with { Start = 99 } : v)] };
        var (game, me, tap, screen) = await BeginAsync(project, target);
        await using var _ = game;
        // Runs to a place, and jumps as it passes each of the others. All in tiles.
        async Task RunAsync(double to, params double[] jumps)
        {
            var left = jumps.ToList();
            int held = 0;
            for (int i = 0; i < 500; i++)
            {
                var at = await game.StateAsync();
                int goal = (int)(to * 8);
                if (Math.Abs(at.X - goal) < 2) { await game.Emulator.HoldAsync(Keys.None); return; }
                var way = at.X < goal ? Keys.Right : Keys.Left;
                if (left.Count > 0 && (way == Keys.Right ? at.X >= left[0] * 8 : at.X <= left[0] * 8)) { left.RemoveAt(0); held = 24; }
                await game.Emulator.HoldAsync(way | (held-- > 0 ? Keys.One : Keys.None));
                await game.Emulator.RunAsync(1);
            }
            Assert.Fail($"Stuck at {await game.StateAsync()} in {await me.RoomAsync()} on the way to {to}.");
        }
        async Task LandsAsync(int y)
        {
            await game.Emulator.RunAsync(45);
            Assert.Equal(y * 8, (await game.StateAsync()).Y);
        }
        async Task OutAsync(string to, params double[] jumps)
        {
            await RunAsync(29.5, jumps);
            await game.Emulator.PressAsync(Keys.Right, 20);
            for (int i = 0; i < 60 && await me.RoomAsync() != to; i++) await game.Emulator.RunAsync(2);
            Assert.Equal(to, await me.RoomAsync());
            await game.Emulator.RunAsync(40);
            await me.ReadAsync();
        }

        await RunAsync(8, 4.5);                            // up onto the ledge, through it from below
        await LandsAsync(10);
        Assert.Equal(1, await me.VariableAsync("coins"));
        await me.ShotAsync("starter-Platform-3-ledge");
        await RunAsync(11);
        await LandsAsync(14);
        await OutAsync("cave", 11.5);                       // over the gap
        await me.ShotAsync("starter-Platform-4-cave");
        await RunAsync(2);
        await RunAsync(4);
        for (int i = 0; i < 40 && (await me.ObjectAsync("Crate")).X < 6 * 8; i++) await game.Emulator.PressAsync(Keys.Right, 8);
        Assert.Equal((6 * 8, 14 * 8, false), await me.ObjectAsync("Crate"));
        await RunAsync(3);
        await RunAsync(6, 3.8);                             // onto the crate
        await LandsAsync(12);
        await RunAsync(8, 5.9);                             // and from there onto the wall
        await LandsAsync(8);
        await RunAsync(12);
        await LandsAsync(14);
        for (int i = 0; i < 400 && (await me.ObjectAsync("Lift")).X > 14 * 8; i++) await game.Emulator.RunAsync(1);
        await RunAsync(14);
        await me.ShotAsync("starter-Platform-5-lift");
        for (int i = 0; i < 400 && (await me.ObjectAsync("Lift")).X < 20 * 8; i++) await game.Emulator.RunAsync(1);
        Assert.InRange((await game.StateAsync()).X, 19 * 8, 21 * 8);
        Assert.Equal(14 * 8, (await game.StateAsync()).Y);
        await OutAsync("tower");

        await RunAsync(8, 4.5);
        await LandsAsync(20);
        await RunAsync(13, 9);
        await LandsAsync(16);
        await RunAsync(8, 11.5);
        await LandsAsync(13);
        await RunAsync(4.5);
        for (int i = 0, last = 255; i < 900; i++)           // until it comes down past the ledge
        {
            int y = (await me.ObjectAsync("Lift")).Y;
            if (y > last && y > 15 * 8) break;
            last = y;
            await game.Emulator.RunAsync(1);
        }
        await me.ShotAsync("starter-Platform-6-tower");
        await RunAsync(2);
        for (int i = 0; i < 400 && (await me.ObjectAsync("Lift")).Y > 6 * 8; i++) await game.Emulator.RunAsync(1);
        await RunAsync(6.5, 2.5);
        await LandsAsync(4);
        await RunAsync(13.5);
        await game.Emulator.PressAsync(Keys.Right, 12);
        await me.ShotAsync("starter-Platform-7-flag");
        await game.Emulator.RunAsync(60);
        await EndsAsync(game, tap, screen, me, "starter-Platform-8-end", ending: 3);
    }

    /// <summary>What the lesson leads to: a second room, a way there, and an ending.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_room_added_to_the_empty_one_can_be_walked_to(Target target)
    {
        var (project, second) = ProjectEdit.AddRoom(Support.LoadSample("starters/empty"), "Clearing", "meadow");
        project = ProjectEdit.Connect(project, "meadow", second);
        (project, _, _) = ReadyEvent.All.First(r => r.Name == "The end of the game").AddTo(project, second);
        var end = project.Rooms[second].Triggers.Single();
        await using var game = await Game.StartAsync(project, target);
        var me = new Walker(game, project);
        await game.Emulator.RunAsync(60);
        await me.LeaveAsync(16, 7, Keys.Right, second);
        await game.Emulator.RunAsync(40);
        await me.ShotAsync("starter-Empty-second");
        await me.LeaveAsync(2, 7, Keys.Left, "meadow");
        await me.LeaveAsync(16, 7, Keys.Right, second);
        // Round the area and not through it, so that the last words are still to come.
        await me.GoAsync(2, end.Y + 4);
        await me.GoAsync(end.X, end.Y + 4);
        await game.Emulator.PressAsync(Keys.Up, 30);
        await EndsAsync(game, async (key, rest) => { await game.Emulator.PressAsync(key, 3); await game.Emulator.RunAsync(rest); },
            async () => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7], me, "starter-Empty-end", ending: 1);
    }
}
