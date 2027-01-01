using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>Levels seen from the side that are longer than the console's screen map.</summary>
public class LongTests
{
    /// <summary>A level whose floor has a different tile in every column, so that a wrong column shows, with steps to jump on.</summary>
    private static Project Long(int width, int height, (int X, int Y) player, PlacedObject[]? things = null, Func<Project, Project>? change = null)
    {
        var project = Support.LoadSample("first-steps");
        string people = project.Sprites[project.Settings.Player.Sprite].Palette;
        string look = project.Objects.First(o => o.Value.Pushable).Value.Sprite;
        var tiles = new List<Tile> { new("air", false, [.. Enumerable.Repeat((byte)1, 64)]), new("ledge", false, [.. Enumerable.Repeat((byte)7, 64)]) { Ledge = true } };
        // Eight pixels tell the number of the tile.
        for (int i = 0; i < 64; i++) tiles.Add(new($"wall-{i}", true, [.. Enumerable.Range(0, 64).Select(p => (byte)((i >> p % 8 & 1) == 1 ? 5 : 3))]));
        var cells = new Cell[width * height];
        for (int x = 0; x < width; x++) for (int y = height - 2; y < height; y++) cells[y * width + x] = new(2 + x % 61, false, false);
        for (int x = 10; x + 3 < width; x += 12) for (int i = 0; i < 3; i++) cells[(height - 5) * width + x + i] = new(1, false, false);
        var room = new Room { Name = "Long", Tileset = "annex", Width = width, Height = height, Side = true, Tiles = [.. cells], Objects = [.. things ?? []] };
        project = project with
        {
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with { Tiles = [.. tiles], Groups = [] }),
            Objects = ImmutableSortedDictionary<string, ObjectKind>.Empty.Add("crate", new("Crate", look, true, true)).Add("walker", new("Walker", look, false, false) { Moves = Movement.Wander })
                .Add("hunter", new("Hunter", look, false, false) { Moves = Movement.Chase, Sight = 8, Touch = TouchAction.Hurt, Strength = 1 })
                .Add("lift", new("Lift", look, true, false) { Moves = Movement.Path }).Add("flag", new("Flag", look, false, false) { Touch = TouchAction.Checkpoint }),
            Rooms = project.Rooms.Clear().Add("side", room),
            Events = project.Events.Clear(), Scripts = project.Scripts.Clear(),
            Variables = [new("health", 99)], Health = "health",
            Settings = project.Settings with { Player = project.Settings.Player with { Room = "side", X = player.X, Y = player.Y } },
        };
        return change is null ? project : change(project);
    }

    private static PlacedObject Thing(string kind, int i, int x, int y) => new($"{kind}-{i}", kind, x, y);
    private static async Task HoldAsync(Game game, Keys held, int frames) { await game.Emulator.HoldAsync(held); await game.Emulator.RunAsync(frames); }
    private static async Task<int> AtAsync(Game game)
    {
        byte[] s = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 18);
        return s[2] + 256 * s[9];
    }

    private static async Task<int> VariableAsync(Game game, int i) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars") + i, 1))[0];
    private static async Task<int> AwakeAsync(Game game) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs__live_count"), 1))[0];

    /// <summary>Where each thing that is awake is, by its number in the level.</summary>
    private static async Task<Dictionary<int, int>> ThingsAsync(Game game)
    {
        int count = await AwakeAsync(game);
        byte[] who = await game.Emulator.ReadRamAsync(game.Symbol("_ggs__who"), 16), pages = await game.Emulator.ReadRamAsync(game.Symbol("_ggs__pages"), 16), all = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 128);
        return Enumerable.Range(0, count).ToDictionary(i => (int)who[i], i => pages[i] * 256 + all[i * 8]);
    }

    private static int Camera(Target target, int width, int player) => Math.Clamp(player + 8 - (target == Target.GameGear ? 80 : 128), 0, width * 8 - (target == Target.GameGear ? 160 : 256));

    /// <summary>The floor tells which column is where.</summary>
    private static async Task PictureIsRightAsync(Game game, Target target, int width, int height = 18, int hole = -9)
    {
        // The picture shows where the player was a frame ago, so this only works while the player stands.
        int camera = Camera(target, width, await AtAsync(game));
        var f = await game.Emulator.GetFrameAsync();
        int left = (f.Width - (target == Target.GameGear ? 160 : 256)) / 2, y = f.Height / 2 + height * 4 - 4;
        for (int x = target == Target.GameGear ? 0 : 8; x < (target == Target.GameGear ? 160 : 256); x++)
        {
            int at = camera + x;
            if (at / 8 >= hole && at / 8 < hole + 5) continue;
            Assert.True(((at / 8 % 61) >> at % 8 & 1) == 1 == (Seen(f, x) == Bright(f)), $"camera {camera}, {x} across");
        }
        (int, int, int) Seen(Frame frame, int x) { var c = frame[left + x, y]; return (c.R, c.G, c.B); }
        (int, int, int) Bright(Frame frame) => Enumerable.Range(target == Target.GameGear ? 0 : 8, 150).Where(x => ((camera + x) / 8 % 61 >> (camera + x) % 8 & 1) == 1).Select(x => Seen(frame, x)).First();
    }

    [Theory]
    [InlineData(Target.GameGear, 18)]
    [InlineData(Target.MasterSystem, 24)]
    public async Task The_whole_level_is_drawn_both_ways_at_full_speed(Target target, int height)
    {
        await using var game = await Game.StartAsync(Long(240, height, (2, height - 4)), target);
        await PictureIsRightAsync(game, target, 240, height);
        foreach (var way in new[] { Keys.Right, Keys.Left })
        {
            for (int i = 0; i < 21; i++)
            {
                int ticks = (await game.StateAsync()).Ticks;
                await HoldAsync(game, way, 93);
                Assert.InRange((byte)((await game.StateAsync()).Ticks - ticks), 92, 94);
                await HoldAsync(game, Keys.None, 3);
                await PictureIsRightAsync(game, target, 240, height);
            }
            Assert.Equal(way == Keys.Right ? 239 * 8 - 8 : 0, await AtAsync(game));
        }
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Things_far_away_sleep_and_keep_their_place(Target target)
    {
        var things = Enumerable.Range(0, 40).Select(i => Thing(i % 2 == 0 ? "crate" : "walker", i, 20 + i * 5, 14)).ToArray();
        await using var game = await Game.StartAsync(Long(240, 18, (2, 14), things, p => p with { Objects = p.Objects.SetItem("crate", p.Objects["crate"] with { Solid = false, Pushable = false }) }), target);
        var seen = new HashSet<int>();
        int view = target == Target.GameGear ? 160 : 256;
        foreach (var way in new[] { Keys.Right, Keys.Left })
            for (int i = 0; i < 66; i++)
            {
                await HoldAsync(game, way, 30);
                int camera = Camera(target, 240, await AtAsync(game));
                var now = await ThingsAsync(game);
                seen.UnionWith(now.Keys);
                Assert.InRange(now.Count, 0, 12);
                // Everything that can be seen is awake, and a crate is where it was put.
                for (int t = 0; t < 40; t += 2)
                {
                    int at = (20 + t * 5) * 8;
                    if (now.TryGetValue(t, out int x)) Assert.Equal(at, x);
                    else Assert.False(at + 16 > camera && at < camera + view, $"{t} is missing at {camera}");
                }
            }
        Assert.Equal(40, seen.Count);
    }

    [Fact]
    public async Task Events_reach_everything_in_a_long_level()
    {
        EventPart P(string kind, params (string, string)[] v) => EventPart.Of(kind, v);
        var project = Long(200, 18, (2, 14), [Thing("crate", 0, 60, 14), Thing("crate", 1, 190, 14), Thing("walker", 2, 120, 14)], p => p with
        {
            Variables = [new("health", 9), new("came", 0), new("met", 0), new("moved", 0)],
            Rooms = p.Rooms.SetItem("side", p.Rooms["side"] with { Triggers = [new("far", 150, 10, 4, 6), new("there", 156, 10, 4, 6)] }),
            Cards = ImmutableSortedDictionary<string, Screen>.Empty.Add("two", new Screen("Two", "", "", "") { Title = "Two", Room = "side" }),
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("all", new("All", "side", [
                new(P("room-starts"), [], [P("set-tile", ("x", "100"), ("y", "12"), ("tile", "ledge")), P("set-tile", ("x", "3"), ("y", "12"), ("tile", "ledge")), P("move-object", ("object", "crate-1"), ("x", "157"), ("y", "14"))]),
                new(P("object-enters", ("object", "crate-1"), ("trigger", "there")), [], [P("add", ("variable", "moved"), ("value", "1"))]),
                new(P("player-enters", ("trigger", "far")), [P("variable-is", ("variable", "came"), ("compare", "equal to"), ("value", "0"))], [P("add", ("variable", "came"), ("value", "1")), P("show-screen", ("screen", "two"))]),
                new(P("player-touches", ("object", "crate-1")), [], [P("add", ("variable", "met"), ("value", "1"))]),
            ])),
        });
        project = project with { Objects = project.Objects.SetItem("crate", project.Objects["crate"] with { Solid = false, Pushable = false }) };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        Assert.Equal("9 0 0 1", string.Join(' ', await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 4)));
        byte[] walls = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), 32 * 18);
        Assert.Equal(2, walls[12 * 32 + 3]);
        Assert.Equal(0, walls[12 * 32 + 4]);
        await HoldAsync(game, Keys.Right, 100 * 8 - 16);
        walls = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), 32 * 18);
        Assert.Equal(2, walls[12 * 32 + 100 % 32]);
        Assert.Equal(0, walls[12 * 32 + 99 % 32]);
        for (int i = 0; i < 20 && await VariableAsync(game, 1) == 0; i++) await HoldAsync(game, Keys.Right, 30);
        Assert.Equal(1, await VariableAsync(game, 1));
        await HoldAsync(game, Keys.None, 60);
        await game.Emulator.PressAsync(Keys.One, 4);
        await HoldAsync(game, Keys.None, 60);      // back from the story page, in the same place
        Assert.InRange(await AtAsync(game), 148 * 8, 153 * 8);
        await PictureIsRightAsync(game, Target.GameGear, 200);
        Assert.Equal([1], (await ThingsAsync(game)).Keys.Where(k => k != 2));
        await HoldAsync(game, Keys.Right, 90);
        Assert.Equal(1, await VariableAsync(game, 2));
        // Back where the level began, the tile that was changed is still changed.
        await HoldAsync(game, Keys.Left, 165 * 8);
        walls = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), 32 * 18);
        Assert.Equal(0, await AtAsync(game));
        Assert.Equal(2, walls[12 * 32 + 3]);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_player_starts_again_from_the_last_checkpoint(Target target)
    {
        var project = Long(100, 18, (2, 14), [Thing("flag", 0, 30, 14), Thing("flag", 1, 60, 14)], p => p with
        {
            Objects = p.Objects.SetItem("flag", p.Objects["flag"] with { Leaves = "raised" }).Add("raised", p.Objects["flag"] with { Name = "Raised" , Touch = TouchAction.None }),
        });
        var room = project.Rooms["side"];
        // A hole in the floor, further on.
        room = Ggs.Core.Editing.RoomEdit.Paint(room, from x in Enumerable.Range(70, 5) from y in new[] { 16, 17 } select (x, y), new Cell(0, false, false));
        project = project with { Rooms = project.Rooms.SetItem("side", room) };
        await using var game = await Game.StartAsync(project, target);
        await HoldAsync(game, Keys.Right, 66 * 8 - 16);
        Assert.Equal(99, await VariableAsync(game, 0));
        await HoldAsync(game, Keys.Right, 40);
        await HoldAsync(game, Keys.None, 90);
        Assert.Equal(60 * 8, await AtAsync(game));
        Assert.Equal(98, await VariableAsync(game, 0));
        await PictureIsRightAsync(game, target, 100, hole: 70);
        var kinds = project.Objects.Keys.ToList();
        byte[] o = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 8);
        Assert.Contains("raised", kinds);
        Assert.True(o[2] != 0);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Two_things_at_either_side_of_the_picture_do_not_meet(Target target)
    {
        // 256 pixels apart, a byte holds the same place for both.
        var project = Long(100, 18, (30, 14), [Thing("hunter", 0, 62, 14), new("crate-1", "crate", 30 + 32, 10), new("hunter-2", "hunter", 30 - 30, 14)], p => p with
            { Objects = p.Objects.SetItem("hunter", p.Objects["hunter"] with { Moves = Movement.None }) });
        await using var game = await Game.StartAsync(project, target);
        await HoldAsync(game, Keys.None, 30);
        await HoldAsync(game, Keys.Right, 24);
        await HoldAsync(game, Keys.Left, 48);
        Assert.Equal(99, await VariableAsync(game, 0));
        Assert.Equal(30 * 8 - 24, await AtAsync(game));
    }

    [Fact]
    public void A_level_says_what_does_not_fit()
    {
        var wide = Long(240, 18, (2, 14));
        Assert.Empty(Validator.Check(wide));
        var above = wide with { Rooms = wide.Rooms.SetItem("side", wide.Rooms["side"] with { Side = false }) };
        Assert.Contains(Validator.Check(above), d => d.Code == "GGS127");
        var crowd = Long(240, 18, (2, 14), [.. Enumerable.Range(0, 20).Select(i => Thing("crate", i, 40 + i, 2))]);
        Assert.Contains(Validator.Check(crowd), d => d.Code == "GGS128" && d.Severity == Severity.Warning);
        var spread = Long(240, 18, (2, 14), [.. Enumerable.Range(0, 64).Select(i => Thing("crate", i, 10 + i * 3, 2))]);
        Assert.DoesNotContain(Validator.Check(spread), d => d.Code is "GGS128" or "GGS140");
        Assert.Equal(64, Ggs.Core.Editing.RoomEdit.Resize(above.Rooms["side"], 200, 18).Width + 32);
    }

    /// <summary>A thing wakes a little before its columns are there. It may not take others, a whole turn further on, for its floor.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Things_that_wake_outside_the_picture_stay_on_their_floor(Target target)
    {
        // Short ledges, two tiles apart and not in step with the 32 columns, each with something that walks on it.
        const int width = 200;
        var things = Enumerable.Range(0, 26).Select(i => Thing("walker", i, 9 + i * 7, 10)).ToArray();
        var project = Long(width, 18, (2, 14), things, p => p with
        {
            Objects = p.Objects.SetItem("hunter", p.Objects["hunter"] with { Moves = Movement.None }),
            Rooms = p.Rooms.SetItem("side", p.Rooms["side"] with { Tiles = [.. p.Rooms["side"].Tiles.Select((t, i) => i / width == 12 && i % width is >= 8 and < 190 ? new Cell((i % width - 8) % 7 < 5 ? 1 : 0) : i / width < 16 ? new Cell(0) : t)] }),
        });
        await using var game = await Game.StartAsync(project, target);
        for (int i = 0; i < 2 * width * 8 / 6; i++)
        {
            await HoldAsync(game, i < width * 8 / 6 ? Keys.Right : Keys.Left, 6);
            int live = await AwakeAsync(game);
            byte[] o = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 128), who = await game.Emulator.ReadRamAsync(game.Symbol("_ggs__who"), 16);
            for (int k = 0; k < live; k++) Assert.True(o[k * 8 + 1] == 80, $"{project.Rooms["side"].Objects[who[k]].Name} is at height {o[k * 8 + 1]} while the player is at {await AtAsync(game) / 8}");
        }
    }

    [Fact]
    public void Things_far_apart_do_not_share_a_line()
    {
        int On(PlacedObject[] things, bool likely = false) { var p = Long(200, 18, (2, 14), things); return Budget.SpritesOnALine(p, p.Rooms["side"], likely: likely); }
        PlacedObject Lift(int i, int x) => Thing("lift", i, x, 10) with { Path = [new(x + 6, 10)] };
        Assert.Equal(2 + 2, On([Thing("flag", 0, 10, 14), Thing("flag", 1, 60, 14), Thing("flag", 2, 110, 14)]));
        Assert.Equal(2 + 4, On([Thing("flag", 0, 10, 14), Thing("flag", 1, 40, 14), Thing("flag", 2, 110, 14)]));
        Assert.Equal(2, On([]));
        Assert.Equal(2 + 2, On([Lift(0, 10), Lift(1, 60), Lift(2, 120)]));
        Assert.Equal(2 + 4, On([Lift(0, 10), Lift(1, 50), Lift(2, 120)]));
        // Anything that walks freely may come from far away. The game has to count with that, and the list for the maker tells what is likely.
        PlacedObject[] walkers = [Thing("walker", 0, 10, 14), Thing("walker", 1, 90, 14), Thing("walker", 2, 170, 14)];
        Assert.Equal(2 + 6, On(walkers));
        Assert.Equal(2 + 2, On(walkers, likely: true));
    }

    [Fact]
    public void The_largest_level_is_counted_quickly()
    {
        var p = Long(240, 28, (2, 24), [.. Enumerable.Range(0, 64).Select(i => Thing(i % 2 == 0 ? "walker" : "crate", i, 3 + i * 3, 24))]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Budget.SpritesOnALine(p, p.Rooms["side"]);
        Assert.True(clock.ElapsedMilliseconds < 1500, $"{clock.ElapsedMilliseconds} ms");
    }
}

public class SpeedTests
{
    [Theory]
    [InlineData(190, 99)]
    [InlineData(192, 0)]
    [InlineData(0xDA, 9)]
    [InlineData(0, 26)]
    public void A_line_of_the_picture_tells_the_time(int line, int percent) => Assert.Equal(percent, SpeedCheck.Percent((byte)line));

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task It_finds_the_room_that_slows_down(Target target)
    {
        var project = Support.LoadSample("starters/action");
        var hunter = new ObjectKind("Hunter", project.Settings.Player.Sprite, false, false) { Moves = Movement.Chase, Sight = 32 };
        var (calm, room) = project.Rooms.First(r => r.Key != project.Settings.Player.Room);
        var places = Enumerable.Range(0, room.Width * room.Height).Select(i => (X: i % room.Width, Y: i / room.Width)).Where(c => c is { X: > 0, Y: > 0 } && c.X % 2 == 0 && c.Y % 2 == 0 && Ggs.Core.Editing.ProjectEdit.CanStand(project, calm, c.X, c.Y)).Take(16);
        project = project with
        {
            Screens = project.Screens.Clear(), Objects = project.Objects.Add("hunter", hunter),
            Rooms = project.Rooms.SetItem(calm, room with { Objects = [.. places.Select((c, i) => new PlacedObject($"h-{i}", "hunter", c.X, c.Y))] }),
        };
        await using var game = await Game.StartAsync(project, target);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = await SpeedCheck.MeasureAsync(project, game.Build.Rom!, target, game.Build.Symbols, cancel: TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine($"{clock.ElapsedMilliseconds} ms: {string.Join("; ", found.Select(f => $"{f.Room} {f.Most} {f.Usual} {f.Late}"))}");
        Assert.Equal(project.Rooms.Keys, found.Select(f => f.Room));
        Assert.True(found.First(f => f.Room == calm).IsSlow);
        Assert.All(found.Where(f => f.Room != calm), f => Assert.InRange(f.Most, 3, 100));
    }

    [Theory]
    [InlineData("starters/platform")]
    [InlineData("first-steps")]
    public async Task Rooms_that_keep_up_are_measured_as_such(string sample)
    {
        var project = Support.LoadSample(sample);
        project = project with { Screens = project.Screens.Clear() };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        var found = await SpeedCheck.MeasureAsync(project, game.Build.Rom!, Target.GameGear, game.Build.Symbols, cancel: TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join("; ", found.Select(f => $"{f.Room} {f.Most} {f.Usual} {f.Late}")));
        Assert.All(found, f => Assert.False(f.IsSlow));
        Assert.All(found, f => Assert.InRange(f.Usual, 3, f.Most));
    }

    /// <summary>It has a story to read first, rooms that greet the player, and a button that opens the room again.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Every_room_of_Clockwork_Fair_is_measured_and_keeps_up(Target target)
    {
        var project = Support.LoadSample("clockwork-fair");
        project = project with { Screens = project.Screens.Remove(ScreenKind.Title) };
        await using var game = await Game.StartAsync(project, target);
        var found = await SpeedCheck.MeasureAsync(project, game.Build.Rom!, target, game.Build.Symbols, cancel: TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join("; ", found.Select(f => $"{f.Room} {f.Most} {f.Usual} {f.Late}")));
        Assert.All(found, f => Assert.True(f is { IsKnown: true, IsSlow: false }, f.ToString()));
    }
}

public class CrowdTests
{
    /// <summary>What the guide promises for a room of 32 by 28 tiles.</summary>
    [Theory]
    [InlineData(12, false, Target.GameGear)]
    [InlineData(12, false, Target.MasterSystem)]
    [InlineData(8, true, Target.GameGear)]
    [InlineData(8, true, Target.MasterSystem)]
    public async Task Enemies_keep_up_in_a_large_room(int count, bool everything, Target target)
    {
        var p = Support.LoadSample("starters/action");
        string start = p.Settings.Player.Room;
        var room = p.Rooms[start];
        var kind = new ObjectKind("Enemy", p.Settings.Player.Sprite, false, false) { Moves = everything ? Movement.Chase : Movement.Wander, Sight = 32, Touch = TouchAction.Hurt, Strength = 2, Shot = everything ? p.Settings.Player.Sprite : null };
        int open = room.Tiles.GroupBy(t => t.Index).Where(g => !p.Tilesets[room.Tileset].Tiles[g.Key].Solid).MaxBy(g => g.Count())!.Key;
        room = room with
        {
            Width = 32, Height = 28, Solid = [], Triggers = [], Exits = [], Tiles = [.. Enumerable.Repeat(new Cell(open), 32 * 28)],
            Objects = [.. Enumerable.Range(0, count).Select(i => new PlacedObject($"e-{i}", "crowd", 2 + i % 4 * 8, 2 + i / 4 * 7))],
        };
        p = p with
        {
            Screens = p.Screens.Clear(), Events = p.Events.Clear(), Scripts = p.Scripts.Clear(), Objects = p.Objects.Add("crowd", kind), Rooms = p.Rooms.Clear().Add(start, room),
            Settings = p.Settings with { Player = p.Settings.Player with { X = 15, Y = 13 } },
        };
        await using var game = await Game.StartAsync(p, target);
        await game.Emulator.RunAsync(60);
        int health = game.Symbol("_ggs_vars") + p.Variables.ToList().FindIndex(v => v.Name == p.Health);
        int ran = 0, last = (await game.StateAsync()).Ticks;
        for (int i = 0; i < 30; i++)
        {
            await game.Emulator.HoldAsync((i / 2 % 4) switch { 0 => Keys.Right, 1 => Keys.Left, 2 => Keys.Right | Keys.Down, _ => Keys.Left | Keys.Up });
            await game.Emulator.WriteRamAsync(health, 9);
            await game.Emulator.RunAsync(20);
            int now = (await game.StateAsync()).Ticks;
            (ran, last) = (ran + (now - last + 256) % 256, now);
        }
        Assert.True(ran >= 600 * 95 / 100, $"{ran} of 600 frames");
    }
}
