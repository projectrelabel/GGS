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
