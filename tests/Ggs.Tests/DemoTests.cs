using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>Plays a game as a person would: walks round things, pushes, uses, and reads what is said.</summary>
internal sealed class Walker(Game game, Project project)
{
    private readonly string[] rooms = [.. project.Rooms.Keys];

    public async Task<string> RoomAsync() => rooms[(await game.StateAsync()).Room];
    public async Task<int> VariableAsync(string name) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars") + project.Variables.TakeWhile(v => v.Name != name).Count(), 1))[0];

    /// <summary>An object of this room: where it is in pixels, and whether it is hidden.</summary>
    public async Task<(int X, int Y, bool Hidden)> ObjectAsync(string name)
    {
        int i = project.Rooms[await RoomAsync()].Objects.TakeWhile(o => o.Name != name).Count();
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + i * 6, 6);
        return (b[0], b[1], b[5] != 0);
    }

    /// <summary>Read on until the player can move again.</summary>
    public async Task ReadAsync()
    {
        for (int i = 0; i < 200; i++)
        {
            int facing = (await game.StateAsync()).Facing, other = facing ^ 1;
            await game.Emulator.PressAsync(Way(other), 2);
            if ((await game.StateAsync()).Facing == other) return;
            await game.Emulator.PressAsync(Keys.One, 2);
            await game.Emulator.RunAsync(20);
        }
        Assert.Fail($"The player is stuck in \"{await RoomAsync()}\".");
    }

    private static Keys Way(int facing) => facing switch { 0 => Keys.Down, 1 => Keys.Up, 2 => Keys.Left, _ => Keys.Right };

    /// <summary>Walk to a place, in tiles, by the shortest way that pushes nothing.</summary>
    public async Task GoAsync(int toX, int toY)
    {
        await ReadAsync();
        var room = project.Rooms[await RoomAsync()];
        var walls = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_walls"), room.Width * room.Height);
        var blocks = new List<(int X, int Y)>();
        foreach (var o in room.Objects.Where(o => project.Objects[o.Kind].Solid)) if (await ObjectAsync(o.Name) is { Hidden: false } at) blocks.Add((at.X / 8, at.Y / 8));
        bool Free(int x, int y) => x >= 0 && y >= 0 && x + 1 < room.Width && y + 1 < room.Height
            && walls[(y + 1) * room.Width + x] == 0 && walls[(y + 1) * room.Width + x + 1] == 0
            && !room.Exits.Any(e => x + 1 >= e.X && x + 1 < e.X + e.Width && y + 1 >= e.Y && y + 1 < e.Y + e.Height)
            && !blocks.Any(b => x < b.X + 2 && x + 2 > b.X && y + 1 < b.Y + 2 && y + 2 > b.Y);

        var here = await game.StateAsync();
        (int X, int Y) start = ((here.X + 4) / 8, (here.Y + 4) / 8), goal = (toX, toY);
        var from = new Dictionary<(int X, int Y), (int X, int Y)> { [start] = start };
        var next = new Queue<(int X, int Y)>([start]);
        while (next.TryDequeue(out var p) && p != goal)
            foreach (var q in new[] { (p.X + 1, p.Y), (p.X - 1, p.Y), (p.X, p.Y + 1), (p.X, p.Y - 1) })
                if (!from.ContainsKey(q) && Free(q.Item1, q.Item2)) { from[q] = p; next.Enqueue(q); }
        Assert.True(from.ContainsKey(goal), $"There is no way from {start} to {goal} in \"{room.Name}\".");
        var path = new List<(int X, int Y)>();
        for (var p = goal; p != start; p = from[p]) path.Add(p);
        path.Add(start);
        path.Reverse();
        // Corners only: long straight runs are one press.
        for (int i = 0; i < path.Count; i++)
            if (i == 0 || i == path.Count - 1 || (path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y) != (path[i + 1].X - path[i].X, path[i + 1].Y - path[i].Y)) await ToPixelAsync(path[i].X * 8, path[i].Y * 8);
    }

    private async Task ToPixelAsync(int x, int y)
    {
        for (int i = 0; i < 60; i++)
        {
            var s = await game.StateAsync();
            if (s.X == x && s.Y == y) return;
            await game.Emulator.PressAsync(s.X != x ? s.X < x ? Keys.Right : Keys.Left : s.Y < y ? Keys.Down : Keys.Up, s.X != x ? Math.Abs(s.X - x) : Math.Abs(s.Y - y));
        }
        var end = await game.StateAsync();
        Assert.Fail($"Wanted to reach {x}, {y} in \"{await RoomAsync()}\" but stopped at {end.X}, {end.Y}.");
    }

    /// <summary>Stand here, walk this way until the object has gone this far, in tiles, then let it settle.</summary>
    public async Task PushAsync(string name, int fromX, int fromY, Keys way, int until)
    {
        await GoAsync(fromX, fromY);
        var last = await ObjectAsync(name);
        for (int i = 0, still = 0; i < 200; i++)
        {
            var o = await ObjectAsync(name);
            still = o == last ? still + 1 : 0;
            last = o;
            if (still > 6) await game.Emulator.PressAsync(Keys.One, 2); // the push made something speak
            int at = way is Keys.Left or Keys.Right ? o.X : o.Y, left = way is Keys.Right or Keys.Down ? until * 8 - at : at - until * 8;
            if (left <= 0) { await game.Emulator.RunAsync(12); Assert.Equal(0, left); return; }
            await game.Emulator.PressAsync(way, left > 8 ? 4 : 1);
        }
        Assert.Fail($"\"{name}\" would not go {way} to {until}.");
    }

    public async Task UseAsync(int fromX, int fromY, Keys way)
    {
        await GoAsync(fromX, fromY);
        await game.Emulator.PressAsync(way, 10);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(8);
    }

    public async Task LeaveAsync(int fromX, int fromY, Keys way, string to)
    {
        await GoAsync(fromX, fromY);
        for (int i = 0; i < 20 && await RoomAsync() != to; i++) await game.Emulator.PressAsync(way, 4);
        Assert.Equal(to, await RoomAsync());
        await game.Emulator.RunAsync(10);
    }

    public async Task ShotAsync(string name)
    {
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        var f = await game.Emulator.GetFrameAsync();
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, $"demo-{name}-{(f.Width == 160 ? "gg" : "sms")}.png"), PngImage.EncodeRgba(f.Width, f.Height, f.Rgba));
    }
}

public class DemoTests
{
    /// <summary>The whole of Tidewick Annex, from switching on to the last words.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Tidewick_Annex_can_be_finished(Target target)
    {
        var project = Support.LoadSample("tidewick-annex");
        await using var game = await Game.StartAsync(project, target);
        var me = new Walker(game, project);
        await game.Emulator.RunAsync(60);
        await me.ShotAsync("0-words");
        await me.ReadAsync();
        await me.ShotAsync("1-coat-room");

        await me.PushAsync("Crate", 7, 9, Keys.Right, 13);
        await me.UseAsync(13, 13, Keys.Right);
        await me.LeaveAsync(16, 9, Keys.Right, "ballast-store");
        await me.ReadAsync();
        await me.ShotAsync("2-ballast-store");

        // Wedge a crate where it cannot be moved again. The bell puts it back.
        await me.PushAsync("Crate 1", 3, 9, Keys.Up, 3);
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(20);
        Assert.Equal((3 * 8, 7 * 8, false), await me.ObjectAsync("Crate 1"));

        await me.PushAsync("Crate 1", 3, 5, Keys.Down, 9);
        await me.PushAsync("Crate 1", 1, 9, Keys.Right, 11);
        await me.PushAsync("Crate 1", 11, 11, Keys.Up, 5);
        await me.PushAsync("Crate 1", 13, 5, Keys.Left, 9);
        Assert.Equal(1, await me.VariableAsync("plates"));
        await me.PushAsync("Crate 2", 3, 13, Keys.Up, 9);
        await me.PushAsync("Crate 2", 1, 9, Keys.Right, 11);
        await me.PushAsync("Crate 2", 11, 7, Keys.Down, 13);
        await me.PushAsync("Crate 2", 13, 13, Keys.Left, 9);
        await me.ShotAsync("3-ballast-solved");
        await me.LeaveAsync(16, 13, Keys.Right, "pump-room");
        await me.ReadAsync();
        await me.ShotAsync("4-pump-high");

        // Switch off and on again: the save starts the night where it stopped.
        byte[] saved = await game.Emulator.ReadSaveAsync();
        await using (var again = await Game.StartAsync(project, target, saved)) Assert.Equal("pump-room", await new Walker(again, project).RoomAsync());

        await me.UseAsync(3, 5, Keys.Up);
        await me.PushAsync("Crate", 17, 7, Keys.Left, 3);
        await me.ShotAsync("5-pump-low");
        await me.PushAsync("Crate", 3, 5, Keys.Down, 13);
        await me.UseAsync(13, 15, Keys.Right);
        await me.LeaveAsync(22, 9, Keys.Right, "lamp-gallery");
        await me.ReadAsync();
        await me.ShotAsync("6-gallery");

        await me.UseAsync(7, 5, Keys.Right);
        await me.UseAsync(7, 15, Keys.Right);
        await me.PushAsync("Crate", 13, 17, Keys.Up, 11);
        await me.UseAsync(15, 15, Keys.Right);
        await me.UseAsync(15, 9, Keys.Right);
        Assert.Equal(1, await me.VariableAsync("lit"));
        await me.ShotAsync("7-gallery-lit");
        await game.Emulator.RunAsync(90);
        await me.LeaveAsync(20, 17, Keys.Right, "moth-loft");
        await me.ReadAsync();
        await me.ShotAsync("8-loft");

        await me.UseAsync(3, 7, Keys.Up);
        await me.PushAsync("Crate", 5, 15, Keys.Right, 17);
        await me.PushAsync("Crate", 17, 17, Keys.Up, 13);
        Assert.Equal(1, await me.VariableAsync("weight"));
        await me.ShotAsync("9-loft-low");
        await me.UseAsync(11, 19, Keys.Right);
        await me.UseAsync(19, 19, Keys.Right);
        await me.UseAsync(23, 15, Keys.Right);
        await game.Emulator.RunAsync(80);
        Assert.Equal(1, await me.VariableAsync("lit"));
        await me.ShotAsync("a-loft-lit");

        // The end: the moths leave, and the game goes back to the start with no save.
        for (int i = 0; i < 400 && await me.RoomAsync() != "coat-room"; i++)
        {
            if (i % 12 == 6) await me.ShotAsync($"b-end-{i:000}");
            await game.Emulator.PressAsync(Keys.One, 2);
            await game.Emulator.RunAsync(20);
        }
        Assert.Equal("coat-room", await me.RoomAsync());
        Assert.Equal(0, await me.VariableAsync("progress"));
    }

    /// <summary>In a solved room the crates are back at the start, so they must not stand between the doors.</summary>
    [Fact]
    public void Solved_rooms_let_the_player_through()
    {
        var p = Support.LoadSample("tidewick-annex");
        Assert.Equal(5, p.Rooms.Count);
        Assert.NotEmpty(p.Scripts);
        foreach (var (id, room) in p.Rooms)
        {
            var set = p.Tilesets[room.Tileset];
            // The tide can be turned from either side, so water is no wall here.
            bool Open(int x, int y) => x >= 0 && x < room.Width && y < room.Height && (!room.IsSolid(x, y, set) || set.Tiles[room[x, y].Index].Name is "water" or "shutter")
                && !room.Objects.Any(o => p.Objects[o.Kind].Solid && x >= o.X && x < o.X + 2 && y >= o.Y && y < o.Y + 2);
            var seen = new HashSet<(int, int)>();
            var next = new Queue<(int X, int Y)>([(room.Exits[0].X, room.Exits[0].Y + 1)]);
            while (next.TryDequeue(out var c))
                if (Open(c.X, c.Y) && seen.Add(c)) foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) next.Enqueue((c.X + dx, c.Y + dy));
            Assert.All(room.Exits, e => Assert.Contains((e.X, e.Y + 1), seen));
            // The way back to every wheel, too.
            Assert.All(room.Objects.Where(o => o.Kind is "wheel" or "lever"), o => Assert.Contains(new[] { (o.X, o.Y + 2), (o.X - 1, o.Y + 1), (o.X + 2, o.Y + 1) }, seen.Contains));
        }
    }
}
