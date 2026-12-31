using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>A game running in the emulator, with the engine's own state read back from RAM.</summary>
internal sealed class Game(EmulatorSession emulator, BuildResult build) : IAsyncDisposable
{
    public EmulatorSession Emulator => emulator;
    public BuildResult Build => build;
    public int Symbol(string name) => build.Symbols[name];

    /// <summary>Matches ggs_state_t in engine/ggs_engine.h.</summary>
    public sealed record State(int Ready, int Room, int X, int Y, int Facing, int Paused, int Ticks);

    public async Task<State> StateAsync()
    {
        var b = await emulator.ReadRamAsync(build.Symbols["_ggs_state"], 7);
        return new(b[0], b[1], b[2], b[3], b[4], b[5], b[6]);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Project, Dictionary<Target, BuildResult>> Built = [];

    /// <param name="saved">What the cartridge's save memory holds when the console is switched on.</param>
    public static async Task<Game> StartAsync(Project project, Target target, byte[]? saved = null)
    {
        Support.RequireEmulator();
        var tools = await Support.RequireToolsAsync();
        var known = Built.GetOrCreateValue(project);
        if (!known.TryGetValue(target, out var result))
        {
            using var folder = new TempFolder();
            known[target] = result = await new GameBuilder(tools) { CacheFolder = Support.CompileCache }.BuildAsync(project, target, folder.Path);
        }
        Assert.Empty(result.Diagnostics);
        var game = new Game(await EmulatorSession.StartAsync(result.Rom!, target), result);
        if (saved is not null) await game.Emulator.RestoreSaveAsync(saved);
        await game.Emulator.RunAsync(60);
        Assert.Equal(0xA5, (await game.StateAsync()).Ready);
        return game;
    }

    /// <summary>The emulator passes colours through 16-bit pixels, so compare the four highest bits of each channel.</summary>
    public static (int, int, int) Shown(Rgb c) => (c.R >> 4, c.G >> 4, c.B >> 4);

    public ValueTask DisposeAsync() => emulator.DisposeAsync();
}

public class PlayTests
{
    [Theory]
    [InlineData(Target.GameGear, 160, 144)]
    [InlineData(Target.MasterSystem, 256, 192)]
    public async Task Sample_boots_and_plays(Target target, int width, int height)
    {
        var project = Support.LoadSample("first-steps");
        await using var game = await Game.StartAsync(project, target);

        // Boots in the first room, with the right picture size and the right colours in the right place.
        Assert.Equal((0, 4 * 8, 9 * 8), Position(await game.StateAsync()));
        var frame = await game.Emulator.GetFrameAsync();
        Assert.Equal((width, height), (frame.Width, frame.Height));
        int left = target == Target.GameGear ? 0 : 48, top = target == Target.GameGear ? 0 : 24;
        var tileset = project.Tilesets["annex"];
        var colours = project.Palettes["annex"].For(target);
        Assert.Equal(Game.Shown(colours[tileset.Tiles[3].Pixels[0]]), Game.Shown(frame[left, top]));

        // Moves one pixel per frame.
        await game.Emulator.PressAsync(Keys.Right, 10);
        Assert.Equal((0, 42, 72), Position(await game.StateAsync()));

        // A wall stops the player: body starts 3 pixels in, wall is 8 pixels wide.
        await game.Emulator.PressAsync(Keys.Left, 90);
        Assert.Equal((0, 5, 72), Position(await game.StateAsync()));

        // Pause freezes movement and dims the picture, on both consoles' very different pause buttons.
        await game.Emulator.PressAsync(Keys.Start, 2);
        Assert.Equal(1, (await game.StateAsync()).Paused);
        var dimmed = await game.Emulator.GetFrameAsync();
        Assert.NotEqual(Game.Shown(frame[left, top]), Game.Shown(dimmed[left, top]));
        await game.Emulator.PressAsync(Keys.Right, 10);
        Assert.Equal((0, 5, 72), Position(await game.StateAsync()));
        await game.Emulator.PressAsync(Keys.Start, 2);
        Assert.Equal(0, (await game.StateAsync()).Paused);

        // Through the door at the right, and back again.
        await game.Emulator.PressAsync(Keys.Right, 155);
        var there = await game.StateAsync();
        Assert.Equal(1, there.Room);
        await game.Emulator.PressAsync(Keys.Left, 40);
        Assert.Equal(0, (await game.StateAsync()).Room);
    }

    private static (int, int, int) Position(Game.State s) => (s.Room, s.X, s.Y);
}

public class ScrollTests
{
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Large_rooms_scroll_and_match_the_map(Target target)
    {
        // Start near the bottom right corner of the 30x26 room, so every scroll sum is exercised.
        var project = Support.LoadSample("first-steps");
        project = project with { Settings = project.Settings with { Player = new("caretaker", "pump-hall", 26, 22) } };
        await using var game = await Game.StartAsync(project, target);
        var frame = await game.Emulator.GetFrameAsync();
        var room = project.Rooms["pump-hall"];
        var hw = HardwareProfile.For(target);
        int cameraX = Math.Max(0, Math.Min(26 * 8 + 8 - hw.ViewWidth / 2, room.Width * 8 - hw.ViewWidth));
        int cameraY = Math.Max(0, Math.Min(22 * 8 + 8 - hw.ViewHeight / 2, room.Height * 8 - hw.ViewHeight));
        int originX = room.Width * 8 < hw.ViewWidth ? (hw.ViewWidth - room.Width * 8) / 2 & ~7 : 0;
        var tiles = project.Tilesets["annex"].Tiles;
        var colours = project.Palettes["annex"].For(target);
        int wrong = 0;
        for (int y = 0; y < hw.ViewHeight; y++)
            for (int x = 0; x < hw.ViewWidth; x++)
            {
                int rx = x - originX + cameraX, ry = y + cameraY;
                if (rx < 0 || rx >= room.Width * 8 || rx >= 26 * 8 && rx < 28 * 8 && ry >= 22 * 8 && ry < 24 * 8) continue; // outside, or under the player
                var expected = colours[tiles[room[rx / 8, ry / 8].Index].Pixels[ry % 8 * 8 + rx % 8]];
                if (Game.Shown(expected) != Game.Shown(frame[x, y])) wrong++;
            }
        Assert.Equal(0, wrong);
    }
}

public class DoorTests
{
    [Theory]
    [InlineData(Keys.Left, 0, 8)]
    [InlineData(Keys.Right, 19, 8)]
    [InlineData(Keys.Up, 9, 0)]
    [InlineData(Keys.Down, 9, 17)]
    public async Task Doors_work_on_every_edge(Keys way, int x, int y)
    {
        var project = Support.LoadSample("first-steps");
        var porch = project.Rooms["porch"];
        var open = porch with { Tiles = [.. Enumerable.Repeat(new Cell(0), porch.Tiles.Length)], Exits = [new(x, y, 1, 1, "pump-hall", 4, 12)] };
        project = project with { Settings = project.Settings with { Player = new("caretaker", "porch", 8, 7) }, Rooms = project.Rooms.SetItem("porch", open) };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await game.Emulator.PressAsync(way, 90);
        Assert.Equal(1, (await game.StateAsync()).Room);
    }
}

public class RepeatableBuildTests
{
    [Fact]
    public async Task Same_project_same_rom()
    {
        var tools = await Support.RequireToolsAsync();
        var project = Support.LoadSample("first-steps");
        using var one = new TempFolder();
        using var two = new TempFolder();
        var a = await new GameBuilder(tools).BuildAsync(project, Target.GameGear, one.Path, cancel: TestContext.Current.CancellationToken);
        var b = await new GameBuilder(tools).BuildAsync(project, Target.GameGear, two.Path, cancel: TestContext.Current.CancellationToken);
        var cached = await new GameBuilder(tools).BuildAsync(project, Target.GameGear, two.Path, cancel: TestContext.Current.CancellationToken);
        Assert.Equal(a.Rom, b.Rom);
        Assert.Equal(a.Rom, cached.Rom);
    }

    [Fact]
    public async Task Builds_at_the_same_time_share_their_parts()
    {
        var tools = await Support.RequireToolsAsync();
        var project = Support.LoadSample("first-steps");
        using var cache = new TempFolder();
        var roms = await Task.WhenAll(Enumerable.Range(0, 4).Select(async i =>
        {
            using var folder = new TempFolder();
            var target = i % 2 == 0 ? Target.GameGear : Target.MasterSystem;
            var result = await new GameBuilder(tools) { CacheFolder = cache.Path }.BuildAsync(project, target, folder.Path, cancel: TestContext.Current.CancellationToken);
            Assert.Empty(result.Diagnostics);
            return result.Rom!;
        }));
        Assert.Equal(roms[0], roms[2]);
        Assert.Equal(roms[1], roms[3]);
        Assert.All(Directory.GetFiles(cache.Path), f => Assert.EndsWith(".rel", f, StringComparison.Ordinal)); // nothing half done is left
    }

    [Fact]
    public async Task Rom_matches_the_reference_tool()
    {
        // Compares with devkitSMS's own makesms where it is available. The homebrew header is ours alone.
        if (Environment.GetEnvironmentVariable("GGS_MAKESMS") is not { Length: > 0 } makesms) { Assert.Skip("GGS_MAKESMS is not set."); return; }
        var tools = await Support.RequireToolsAsync();
        using var folder = new TempFolder();
        var result = await new GameBuilder(tools).BuildAsync(Support.LoadSample("first-steps"), Target.GameGear, folder.Path, cancel: TestContext.Current.CancellationToken);
        string build = Path.Combine(folder.Path, "build", "gg");
        await ProcessRunner.RunAsync(makesms, ["-pp", "-emptyfill", "0xFF", "game.ihx", "ref.gg"], build, TestContext.Current.CancellationToken);
        var reference = File.ReadAllBytes(Path.Combine(build, "ref.gg"));
        var ours = (byte[])result.Rom!.Clone();
        ours.AsSpan(0x7FE0, 32).Fill(0xFF);
        Assert.Equal(reference, ours);
    }
}
