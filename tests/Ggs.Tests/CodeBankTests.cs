using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>Events, scripts and screens are kept in banks, so that the first 32 KB are left for the engine.</summary>
public class CodeBankTests
{
    private static EventPart Part(string what, params (string, string)[] fields) => new(what, fields.ToImmutableSortedDictionary(f => f.Item1, f => f.Item2, StringComparer.Ordinal));
    private static Project With(params (string Variable, int Start)[] variables) => Support.LoadSample("first-steps") with { Variables = [.. variables.Select(v => new Variable(v.Variable, (byte)v.Start))] };

    /// <summary>A script that says something, changes a variable, and has a table of its own to look things up in.</summary>
    private const string Talker = "#include \"ggs.h\"\nstatic const unsigned char steps[4] = { 3, 5, 7, 11 };\nextern unsigned char helper(unsigned char n);\nvoid talker(void) {\n  unsigned char i;\n  for (i = 0; i != 4; i++) VAR_SUM += helper(steps[i]);\n  ggs_say(\"All of it adds up\");\n  VAR_SAID = steps[3];\n}\n";
    private const string Helper = "#include \"ggs.h\"\nstatic const unsigned char more[2] = { 1, 2 };\nunsigned char helper(unsigned char n) { return n + more[n & 1]; }\n";

    private static Project Scripted(string talker) => With(("sum", 0), ("said", 0), ("after", 0)) with
    {
        Scripts = ImmutableSortedDictionary<string, string>.Empty.Add("talker", talker).Add("helper", Helper),
        Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("porch", new("Porch", "porch", [
            new(Part("button", ("button", "2")), [], [Part("script", ("function", "talker")), Part("add", ("variable", "after"), ("value", "1"))])])),
    };

    private static async Task RunsAsync(Project project, Target target, bool banked)
    {
        await using var game = await Game.StartAsync(project, target);
        Assert.Equal(banked, game.Symbol("_talker") > 0xFFFF);
        Assert.Equal(banked, game.Build.Report!.Code.Any(c => c.Name == CodePlan.Scripts));
        Assert.True(game.Symbol("_event_porch_rule_1") > 0xFFFF);
        async Task<byte[]> Values() => await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 3);
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(90);
        Assert.Equal([5 + 7 + 9 + 13, 0, 0], await Values());                     // it waits with the words on screen
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(5);
        Assert.Equal([34, 11, 1], await Values());
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public Task A_script_in_a_bank_talks_and_reads_its_own_tables(Target target) => RunsAsync(Scripted(Talker), target, true);

    [Fact]
    public Task A_script_that_changes_banks_itself_stays_where_it_is_always_there() =>
        RunsAsync(Scripted(Talker.Replace("unsigned char i;", "unsigned char i;\n  SMS_mapROMBank(2);")), Target.GameGear, false);

    [Fact]
    public Task Scripts_too_long_for_a_bank_go_where_there_is_room() =>
        RunsAsync(Scripted(Talker + "const unsigned char lots[17000] = { 1 };\n"), Target.GameGear, false);

    [Fact]
    public async Task Many_sheets_of_events_fill_more_than_one_bank()
    {
        // Far more than the 32 KB that are always there could hold.
        string[] names = [.. Enumerable.Range(0, 12).Select(i => $"count-{i}")];
        var project = With([.. names.Select(n => (n, 0))]);
        EventPart[] busy = [.. Enumerable.Range(0, 20).Select(i => Part("add", ("variable", names[i % 12]), ("value", "1")))];
        project = project with
        {
            Events = Enumerable.Range(0, 24).ToImmutableSortedDictionary(i => $"sheet-{i:00}", i => new EventSheet($"Sheet {i}", "porch", [.. Enumerable.Repeat(new EventRule(Part(i == 23 ? "room-starts" : "button", i == 23 ? [] : [("button", "2")]), [], [.. busy]), 5)])),
        };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        var code = game.Build.Report!.Code.Where(c => c.Name.StartsWith("EVENTS_", StringComparison.Ordinal)).ToList();
        Assert.True(code.Count > 4 && code.Sum(c => c.Size) > 32768, $"{code.Count} parts, {code.Sum(c => c.Size)} bytes");
        Assert.All(code, c => Assert.True(c.Size <= HardwareProfile.BankSize));
        // Every one of them runs, in a single frame, and the last one did so when the room opened.
        async Task<int> Total() => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 12)).Sum(b => b);
        Assert.Equal(100, await Total());
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(5);
        Assert.Equal(24 * 100, await Total());
        var rom = Budget.Measure(project, Target.GameGear, game.Build.Report, true).First(l => l.Name == "ROM");
        Assert.Equal(game.Build.Report.RomSize / 1024, int.Parse(rom.Text.Split(' ')[0]));
    }

    [Fact]
    public async Task The_game_stops_at_a_rule_in_any_bank_and_not_at_the_same_place_in_another()
    {
        var project = With(("a", 0), ("b", 0));
        ImmutableArray<EventRule> Rules(string button, string variable) => [.. Enumerable.Repeat(new EventRule(Part("button", ("button", button)), [], [.. Enumerable.Repeat(Part("add", ("variable", variable), ("value", "1")), 10)]), 70)];
        project = project with { Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("one", new("One", "porch", Rules("1", "a"))).Add("two", new("Two", "porch", Rules("2", "b"))) };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        int one = game.Symbol("_event_one_rule_1"), two = game.Symbol("_event_two_rule_1");
        Assert.NotEqual(one >> 16, two >> 16);
        // The same address in the other bank runs all the time, and is not what was asked for.
        await game.Emulator.BreakAtAsync([one & 0xFFFF | (two >> 16) << 16]);
        await game.Emulator.HoldAsync(Keys.One);
        Assert.Null(await game.Emulator.RunAsync(5));
        await game.Emulator.HoldAsync(Keys.None);
        await game.Emulator.RunAsync(2);
        await game.Emulator.BreakAtAsync([one, two]);
        await game.Emulator.HoldAsync(Keys.Two);
        Assert.Equal(two, await game.Emulator.RunAsync(5));
        await game.Emulator.HoldAsync(Keys.One);
        Assert.Equal(one, await game.Emulator.RunAsync(5));
    }

    [Fact]
    public void Code_fills_what_the_data_leaves()
    {
        var plan = BankAllocator.Plan([new("a", "a", new byte[16000], [("a", "unsigned char", 0)]), new("b", "b", new byte[10000], [("b", "unsigned char", 0)])]);
        var places = BankAllocator.Place(plan, [new("X", 300), new("Y", 9000), new("Z", 6000), new("NONE", 0)]);
        Assert.Equal((2, 16000), places["X"]);
        Assert.Equal((4, 0), places["Y"]);
        Assert.Equal((3, 10000), places["Z"]);
        Assert.Equal(3, places.Count);
        Assert.Equal("GGS214", Assert.Throws<ProjectException>(() => BankAllocator.Place(plan, [new("EVENTS_1", 16385)])).Diagnostic.Code);
    }
}
