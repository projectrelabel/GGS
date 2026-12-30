using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

public class EventTests
{
    private static EventRule Rule(EventPart when, EventPart[] then, params EventPart[] test) => new(when, [.. test], [.. then]);

    /// <summary>The porch with a crate, a plate and a searchable corner.</summary>
    private static Project Porch(int x, int y, string[] variables, params EventRule[] rules)
    {
        var p = ObjectTests.WithCrates(x, y, (8, 10));
        return p with
        {
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Triggers = [new("Plate", 11, 10, 2, 2), new("Corner", 2, 12, 4, 3)] }),
            Variables = [.. variables.Select(v => new Variable(v))],
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("porch", new("Porch", "porch", [.. rules])),
        };
    }

    private static async Task<byte> VariableAsync(Game game, int index = 0) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars") + index, 1))[0];

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_crate_on_a_plate_opens_the_way_and_off_it_closes_again(Target target)
    {
        var project = Porch(4, 10, ["pressed"],
            Rule(Of("object-enters", ("object", "Crate 1"), ("trigger", "Plate")), [Of("set", ("variable", "pressed"), ("value", "1")), Of("set-tile", ("x", "10"), ("y", "17"), ("tile", "door"))]),
            Rule(Of("object-leaves", ("object", "Crate 1"), ("trigger", "Plate")), [Of("set", ("variable", "pressed"), ("value", "2")), Of("set-tile", ("x", "10"), ("y", "17"), ("tile", "wall"))]));
        Assert.Empty(Validator.Check(project));
        await using var game = await Game.StartAsync(project, target);
        Assert.Equal(0, await VariableAsync(game));
        int left = target == Target.GameGear ? 0 : 48, top = target == Target.GameGear ? 0 : 24;
        (int, int, int)[] Tile(Frame f) => [.. Enumerable.Range(0, 64).Select(i => Game.Shown(f[left + 80 + i % 8, top + 17 * 8 + i / 8]))];
        var wall = Tile(await game.Emulator.GetFrameAsync());

        async Task PushUntil(byte wanted)
        {
            for (int i = 0; i < 40 && await VariableAsync(game) != wanted; i++) await game.Emulator.PressAsync(Keys.Right, 8);
            Assert.Equal(wanted, await VariableAsync(game));
            await game.Emulator.RunAsync(2);
        }
        await PushUntil(1);
        var door = Tile(await game.Emulator.GetFrameAsync());
        Assert.NotEqual(wall, door);
        await PushUntil(2);
        Assert.Equal(wall, Tile(await game.Emulator.GetFrameAsync()));
    }

    [Theory]
    [InlineData(Target.GameGear, "porch")]
    [InlineData(Target.MasterSystem, "porch")]
    [InlineData(Target.GameGear, "pump-hall")] // scrolled, so the box wraps round the screen map
    public async Task Words_appear_wait_and_leave_no_trace(Target target, string room)
    {
        var p = Porch(4, 10, ["done"]);
        // Two pages: five short words fill two lines, the rest go on the next page.
        var say = Rule(Of("button", ("button", "2")), [Of("say", ("text", "The tide gauge is stuck at high water again tonight.")), Of("add", ("variable", "done"), ("value", "1"))]);
        p = p with
        {
            Events = p.Events.SetItem("porch", new("Everywhere", null, [say])),
            Settings = p.Settings with { Player = p.Settings.Player with { Room = room, X = room == "porch" ? 4 : 26, Y = room == "porch" ? 10 : 22 } },
        };
        await using var game = await Game.StartAsync(p, target);
        var before = await game.Emulator.GetFrameAsync();
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(120);
        var first = await game.Emulator.GetFrameAsync();
        // Tall letters inside the box, light on dark, and nothing of the room showing through.
        var ink = p.Palettes["annex"].For(target);
        int left = target == Target.GameGear ? 0 : 48, bottom = first.Height;
        var shades = new HashSet<(int, int, int)>();
        for (int y = bottom - 30; y < bottom - 10; y++) for (int x = left + 10; x < left + 150; x++) shades.Add(Game.Shown(first[x, y]));
        Assert.Equal(2, shades.Count);
        Assert.Equal(0, await VariableAsync(game));

        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(120);
        var second = await game.Emulator.GetFrameAsync();
        Assert.False(Same(first, second));
        Assert.Equal(0, await VariableAsync(game));
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(4);
        Assert.Equal(1, await VariableAsync(game));
        Assert.True(Same(before, await game.Emulator.GetFrameAsync()), "The room looks different after the words close.");

        static bool Same(Frame a, Frame b) => a.Rgba.AsSpan().SequenceEqual(b.Rgba);
    }

    [Fact]
    public async Task Rules_check_their_conditions_and_run_in_order()
    {
        var project = Porch(3, 12, ["a", "b", "c", "d"],
            Rule(Of("room-starts"), [Of("set", ("variable", "a"), ("value", "250"))]),
            Rule(Of("button", ("button", "2")), [Of("add", ("variable", "a"), ("value", "10")), Of("subtract", ("variable", "b"), ("value", "3"))]),
            Rule(Of("player-searches", ("trigger", "Corner")), [Of("add", ("variable", "c"), ("value", "1"))], Of("variable-is", ("variable", "a"), ("compare", "at least"), ("value", "255"))),
            Rule(Of("timer", ("seconds", "2")), [Of("add", ("variable", "d"), ("value", "1"))]));
        await using var game = await Game.StartAsync(project, Target.GameGear);
        Assert.Equal(250, await VariableAsync(game));
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(2);
        Assert.Equal(0, await VariableAsync(game, 2)); // the condition is not met yet
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(2);
        Assert.Equal((255, 0), (await VariableAsync(game), await VariableAsync(game, 1))); // stops at the ends
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(2);
        Assert.Equal(1, await VariableAsync(game, 2));
        byte ticks = await VariableAsync(game, 3);
        await game.Emulator.RunAsync(240);
        Assert.Equal(ticks + 2, await VariableAsync(game, 3));
    }

    [Fact]
    public async Task Rooms_restart_and_events_move_the_player()
    {
        var project = Porch(4, 10, ["seen"],
            Rule(Of("player-enters", ("trigger", "Corner")), [Of("go-to", ("room", "pump-hall"), ("x", "4"), ("y", "12"))]),
            Rule(Of("button", ("button", "2")), [Of("restart-room"), Of("add", ("variable", "seen"), ("value", "1"))]),
            Rule(Of("player-uses", ("object", "Crate 1")), [Of("hide-object", ("object", "Crate 1"))]));
        await using var game = await Game.StartAsync(project, Target.GameGear);
        async Task<byte[]> Crate() => await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 6);
        await game.Emulator.PressAsync(Keys.Right, 60);
        Assert.NotEqual(64, (await Crate())[0]);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(2);
        Assert.Equal(1, (await Crate())[5]);

        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(10);
        var state = await game.StateAsync();
        Assert.Equal((0, 32, 80), (state.Room, state.X, state.Y));
        Assert.Equal((64, 0), ((await Crate())[0], (await Crate())[5]));
        Assert.Equal(1, await VariableAsync(game));

        await game.Emulator.PressAsync(Keys.Down, 40);
        await game.Emulator.RunAsync(10);
        Assert.Equal(1, (await game.StateAsync()).Room);
    }

    [Fact]
    public async Task Scripts_run_and_their_mistakes_point_at_the_right_line()
    {
        const string good = "#include \"ggs.h\"\n\n/* Doubles a number. */\nvoid double_it(void) {\n  VAR_DEPTH = VAR_DEPTH * 2;\n  ggs_show_object(OBJECT_PORCH_CRATE_1, 0);\n}\n";
        var project = Porch(4, 10, ["depth"],
            Rule(Of("room-starts"), [Of("set", ("variable", "depth"), ("value", "21")), Of("script", ("function", "double_it"))]));
        Assert.Equal(["GGS157"], Validator.Check(project).Select(d => d.Code));
        project = project with { Scripts = project.Scripts.Add("tide", good) };
        await using (var game = await Game.StartAsync(project, Target.GameGear))
        {
            Assert.Equal(42, await VariableAsync(game));
            Assert.Equal(1, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 6))[5]);
        }

        using var folder = new TempFolder();
        var broken = project with { Scripts = project.Scripts.SetItem("tide", good.Replace("VAR_DEPTH * 2", "VAR_DEEP * 2")) };
        var result = await new GameBuilder(await Support.RequireToolsAsync()).BuildAsync(broken, Target.GameGear, folder.Path);
        Assert.False(result.Succeeded);
        var problem = result.Diagnostics.First(d => d.Severity == Severity.Error);
        Assert.Equal(("scripts/tide.c", 5), (problem.File, problem.Line));
    }

    [Fact]
    public void Events_survive_saving_and_scripts_are_never_written()
    {
        using var folder = new TempFolder();
        var project = Porch(4, 10, ["depth", "lamp"],
            Rule(Of("room-starts"), [Of("say", ("text", "It's \"wet\"."))], Of("variable-is", ("variable", "lamp"), ("compare", "less than"), ("value", "3"))));
        project = project with { Scripts = project.Scripts.Add("tide", "void a(void) {}\n") };
        Assert.DoesNotContain(ProjectStore.ToFiles(project).Keys, k => k.StartsWith("scripts", StringComparison.Ordinal));
        ProjectStore.Save(folder.Path, project);
        Directory.CreateDirectory(Path.Combine(folder.Path, "scripts"));
        File.WriteAllText(Path.Combine(folder.Path, "scripts", "tide.c"), "void mine(void) {}\n");
        var loaded = ProjectStore.Load(folder.Path);
        Assert.Empty(loaded.Diagnostics);
        var back = loaded.Project!;
        Assert.Equal(ProjectStore.ToFiles(project).Select(f => (f.Key, Convert.ToHexString(f.Value))), ProjectStore.ToFiles(back).Select(f => (f.Key, Convert.ToHexString(f.Value))));
        Assert.Equal("void mine(void) {}\n", back.Scripts["tide"]);
        ProjectStore.Save(folder.Path, back with { Events = back.Events.Clear(), Scripts = back.Scripts.Clear() }, back);
        Assert.False(File.Exists(Path.Combine(folder.Path, "events", "porch.json")));
        Assert.Equal("void mine(void) {}\n", File.ReadAllText(Path.Combine(folder.Path, "scripts", "tide.c")));
    }

    [Fact]
    public void Mistakes_in_events_name_the_event_and_the_rule()
    {
        string Code(params EventRule[] rules) => string.Join(" ", Validator.Check(Porch(4, 10, ["lamp"], rules)).Select(d => d.Code));
        var start = Of("room-starts");
        Assert.Equal("", Code(Rule(start, [])));
        Assert.Equal("GGS151", Code(Rule(Of("say", ("text", "a")), [])));
        Assert.Equal("GGS153", Code(Rule(Of("player-enters"), [])));
        Assert.Equal("GGS157", Code(Rule(Of("player-enters", ("trigger", "Nowhere")), [])));
        Assert.Equal("GGS154", Code(Rule(start, [Of("set", ("variable", "lamp"), ("value", "256"))])));
        Assert.Equal("GGS156", Code(Rule(start, [Of("say", ("text", "Café"))])));
        Assert.Equal("GGS159", Code(Rule(start, [Of("set-tile", ("x", "20"), ("y", "1"), ("tile", "wall"))])));
        Assert.Equal("GGS115", Code(Rule(start, [Of("go-to", ("room", "porch"), ("x", "0"), ("y", "4"))])));
        var everywhere = Porch(4, 10, []) with { Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("all", new("All", null, [Rule(Of("player-enters", ("trigger", "Plate")), [])])) };
        var problem = Assert.Single(Validator.Check(everywhere));
        Assert.Equal(("GGS152", "events/all.json"), (problem.Code, problem.File));
        Assert.StartsWith("\"All\", rule 1: ", problem.Message);
        // Every kind has words for each field, and new parts start with sensible values.
        foreach (var kind in EventCatalogue.Kinds) foreach (var f in kind.Fields) Assert.Contains($"{{{f.Name}}}", kind.Sentence);
    }
}
