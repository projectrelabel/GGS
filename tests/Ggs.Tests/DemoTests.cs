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
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + i * 8, 6);
        return (b[0], b[1], b[5] != 0);
    }

    /// <summary>Read on until the player can move again.</summary>
    public async Task ReadAsync()
    {
        for (int i = 0; i < 200; i++)
        {
            int facing = (await game.StateAsync()).Facing, other = facing is 0 or 1 ? 2 : facing ^ 1; // up and down would choose another answer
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
        var path = await PathAsync(toX, toY, exact: true);
        // Corners only: long straight runs are one press.
        for (int i = 0; i < path.Count; i++)
            if (i == 0 || i == path.Count - 1 || (path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y) != (path[i + 1].X - path[i].X, path[i + 1].Y - path[i].Y)) await ToPixelAsync(path[i].X * 8, path[i].Y * 8);
    }

    /// <summary>One tile nearer to something that may move, or may itself be in the way.</summary>
    public async Task StepTowardsAsync(int toX, int toY)
    {
        var path = await PathAsync(toX, toY, exact: false);
        var s = await game.StateAsync();
        var (x, y) = path.Count > 1 && (s.X, s.Y) == (path[0].X * 8, path[0].Y * 8) ? path[1] : path[0];
        if (s.X != x * 8) await game.Emulator.PressAsync(s.X < x * 8 ? Keys.Right : Keys.Left, Math.Abs(s.X - x * 8));
        else if (s.Y != y * 8) await game.Emulator.PressAsync(s.Y < y * 8 ? Keys.Down : Keys.Up, Math.Abs(s.Y - y * 8));
        else await game.Emulator.PressAsync(Keys.One, 2); // as near as can be, or something spoke
        if (await game.StateAsync() is var now && (now.X, now.Y) == (s.X, s.Y)) await game.Emulator.PressAsync(Keys.One, 2);
    }

    private async Task<List<(int X, int Y)>> PathAsync(int toX, int toY, bool exact)
    {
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
        if (!exact) goal = from.Keys.MinBy(p => Math.Abs(p.X - toX) + Math.Abs(p.Y - toY));
        Assert.True(from.ContainsKey(goal), $"There is no way from {start} to {goal} in \"{room.Name}\".");
        var path = new List<(int X, int Y)>();
        for (var p = goal; p != start; p = from[p]) path.Add(p);
        path.Add(start);
        path.Reverse();
        return path;
    }

    private async Task ToPixelAsync(int x, int y)
    {
        for (int i = 0; i < 60; i++)
        {
            var s = await game.StateAsync();
            if (s.X == x && s.Y == y) return;
            await game.Emulator.PressAsync(s.X != x ? s.X < x ? Keys.Right : Keys.Left : s.Y < y ? Keys.Down : Keys.Up, s.X != x ? Math.Abs(s.X - x) : Math.Abs(s.Y - y));
            var now = await game.StateAsync();
            if (now.X == s.X && now.Y == s.Y) await game.Emulator.PressAsync(Keys.One, 2); // something on the way spoke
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

    /// <summary>Goes after something that fights, and hits it until it is gone or has become something else.</summary>
    /// <param name="shot">A picture to keep of the first swings.</param>
    public async Task BeatAsync(string name, string? shot = null)
    {
        int index = project.Rooms[await RoomAsync()].Objects.TakeWhile(o => o.Name != name).Count();
        async Task<int> KindAsync() => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + index * 8 + 2, 1))[0];
        int kind = await KindAsync();
        for (int i = 0; i < 600; i++)
        {
            if (await KindAsync() != kind || (await ObjectAsync(name)).Hidden) return;
            var (o, s) = (await ObjectAsync(name), await game.StateAsync());
            int dx = o.X - s.X, dy = o.Y - s.Y;
            if (Math.Abs(dx) < 24 && Math.Abs(dy) < 24 && (Math.Abs(dx) < 12 || Math.Abs(dy) < 12))
            {
                await game.Emulator.PressAsync(Math.Abs(dx) > Math.Abs(dy) ? dx > 0 ? Keys.Right : Keys.Left : dy > 0 ? Keys.Down : Keys.Up, 1);
                await game.Emulator.PressAsync(Keys.One, 5);
                if (shot is not null && i < 40) await ShotAsync(shot);
                await game.Emulator.RunAsync(20);
            }
            else await StepTowardsAsync(o.X / 8, o.Y / 8);
        }
        Assert.Fail($"{name} was never beaten.");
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

    /// <summary>The whole of Clockwork Fair, from its title to its ending, with everything there is to try on the way.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_can_be_finished(Target target)
    {
        var project = Support.LoadSample("clockwork-fair");
        await using var game = await Game.StartAsync(project, target);
        var me = new Walker(game, project);
        async Task<int> ScreenAsync() => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7];
        async Task TapAsync(Keys key, int rest = 30) { await game.Emulator.PressAsync(key, 3); await game.Emulator.RunAsync(rest); }
        async Task IsAsync(string variable, int value) => Assert.Equal((variable, value), (variable, await me.VariableAsync(variable)));
        await game.Emulator.RunAsync(60);
        Assert.Equal(1, await ScreenAsync());
        await me.ShotAsync("fair-0-title");
        await TapAsync(Keys.One, 60);
        await me.ReadAsync();
        await me.ShotAsync("fair-1-gate");

        // The gate: a coin, a photo, a fortune, and the album, which takes the fortune back.
        await me.GoAsync(15, 11);
        await IsAsync("coins", 1);
        await me.UseAsync(6, 3, Keys.Up);
        await me.ReadAsync();
        await me.UseAsync(3, 3, Keys.Up);
        await me.ReadAsync();
        Assert.Contains(await game.Emulator.ReadSaveAsync(), b => b is not 0 and not 255);
        await me.UseAsync(15, 3, Keys.Up);
        await me.ReadAsync();
        Assert.Contains(await me.VariableAsync("coins"), new[] { 0, 3 });
        await me.UseAsync(6, 3, Keys.Up);
        await game.Emulator.RunAsync(30);
        await IsAsync("coins", 1);

        await me.LeaveAsync(16, 9, Keys.Right, "midway");
        await me.GoAsync(17, 7);
        Assert.False((await me.ObjectAsync("Dancer")).Hidden);
        await me.ShotAsync("fair-2-stage");
        await me.LeaveAsync(7, 3, Keys.Up, "workshop");
        await me.ReadAsync();

        // The button that should not be pressed. Trying again starts the room afresh.
        await me.UseAsync(17, 5, Keys.Up);
        await me.ReadAsync(); // the first answer leaves it alone
        Assert.Equal(0, await ScreenAsync());
        await me.UseAsync(17, 5, Keys.Up);
        await game.Emulator.RunAsync(150);
        await me.ShotAsync("fair-3-ask");
        await TapAsync(Keys.Down);
        for (int i = 0; i < 20 && await ScreenAsync() == 0; i++) await TapAsync(Keys.One);
        Assert.Equal(2, await ScreenAsync());
        await game.Emulator.RunAsync(40);
        await me.ShotAsync("fair-3-over");
        await TapAsync(Keys.One, 60);
        Assert.Equal((0, "workshop"), (await ScreenAsync(), await me.RoomAsync()));

        // The crane puts back what was pushed.
        await me.PushAsync("Red parcel", 5, 5, Keys.Down, 9);
        await me.UseAsync(1, 7, Keys.Up);
        await me.ReadAsync();
        Assert.Equal((5 * 8, 7 * 8, false), await me.ObjectAsync("Red parcel"));
        Assert.True((await me.ObjectAsync("Mainspring")).Hidden);
        await me.PushAsync("Red parcel", 5, 5, Keys.Down, 13);
        await me.PushAsync("Red parcel", 3, 13, Keys.Right, 13);
        await me.PushAsync("Blue parcel", 13, 5, Keys.Down, 11);
        await me.PushAsync("Blue parcel", 15, 11, Keys.Left, 5);
        await me.PushAsync("Blue parcel", 5, 9, Keys.Down, 13);
        await me.ReadAsync();
        await me.ShotAsync("fair-4-workshop");
        await me.GoAsync(9, 13);
        await me.LeaveAsync(9, 14, Keys.Down, "midway");
        await IsAsync("springs", 1);
        await IsAsync("keys", 1);

        // By cannon to the island, and back by boat.
        await me.UseAsync(7, 19, Keys.Up);
        await game.Emulator.RunAsync(60);
        await IsAsync("coins", 0);
        await me.GoAsync(13, 17);
        await me.ShotAsync("fair-5-island");
        await me.GoAsync(13, 21);
        await me.UseAsync(21, 21, Keys.Down);
        await game.Emulator.RunAsync(30);
        await IsAsync("keys", 2);
        await IsAsync("coins", 1);

        // Through the hedge that is only paint, to the hidden heart and coin.
        await me.GoAsync(27, 17);
        await IsAsync("coins", 2);
        await me.ShotAsync("fair-6-nook");

        await me.LeaveAsync(27, 9, Keys.Right, "arcade");
        await me.ReadAsync();
        await me.ShotAsync("fair-7-arcade");
        await me.UseAsync(15, 9, Keys.Right);
        await me.GoAsync(7, 7);
        await TapAsync(Keys.One);
        await me.GoAsync(9, 9);
        await TapAsync(Keys.One);
        await me.GoAsync(11, 11);
        await TapAsync(Keys.One, 50);
        await IsAsync("lights-won", 1);
        await me.ReadAsync();
        await me.GoAsync(9, 13);
        await me.ShotAsync("fair-8-lights");
        await me.LeaveAsync(3, 9, Keys.Left, "midway");
        await IsAsync("springs", 2);
        await IsAsync("keys", 1);

        await me.LeaveAsync(23, 5, Keys.Up, "ghost-train");
        await me.ReadAsync();
        await IsAsync("keys", 0);
        await me.ShotAsync("fair-9-train");
        await me.GoAsync(17, 13);
        await me.UseAsync(21, 7, Keys.Up);
        await me.ReadAsync();
        var cart = await me.ObjectAsync("Cart");
        await me.ShotAsync("fair-a-cart");
        await game.Emulator.RunAsync(60);
        Assert.Equal(cart, await me.ObjectAsync("Cart"));
        await me.GoAsync(29, 3);
        await me.ReadAsync();
        await IsAsync("springs", 3);
        await me.LeaveAsync(3, 14, Keys.Down, "midway");
        Assert.NotEqual(0, await me.VariableAsync("health"));

        await me.LeaveAsync(28, 21, Keys.Right, "big-wheel");
        await me.ReadAsync();
        await me.ShotAsync("fair-b-wheel");
        await me.UseAsync(1, 13, Keys.Down);
        await me.UseAsync(9, 19, Keys.Right);
        await me.UseAsync(21, 9, Keys.Up);
        Assert.Equal(0, await ScreenAsync());
        for (int i = 0; i < 60 && await ScreenAsync() == 0; i++)
        {
            await TapAsync(Keys.One);
            if (i % 6 == 0) await me.ShotAsync($"fair-c-end-{i:00}");
        }
        Assert.Equal(3, await ScreenAsync());
        await game.Emulator.RunAsync(30);
        await me.ShotAsync("fair-d-ending");
        await TapAsync(Keys.One, 60);
        Assert.Equal(1, await ScreenAsync());
        await me.ShotAsync("fair-e-title"); // with nothing to continue
    }

    /// <summary>Clockwork Fair is there to show everything. Whatever is added to the studio has to be added to it too.</summary>
    [Fact]
    public void Clockwork_Fair_uses_every_feature()
    {
        var p = Support.LoadSample("clockwork-fair");
        Assert.Empty(Validator.Check(p));
        var parts = p.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then.Concat(r.If).Prepend(r.When)).Select(x => x.Is).ToHashSet();
        Assert.Empty(EventCatalogue.Kinds.Select(k => k.Id).Except(parts));
        var kinds = p.Rooms.Values.SelectMany(r => r.Objects).Select(o => p.Objects[o.Kind]).ToList();
        Assert.Empty(p.Objects.Keys.Except(p.Rooms.Values.SelectMany(r => r.Objects).Select(o => o.Kind)).Except(kinds.Select(k => k.Leaves).OfType<string>()));
        Assert.Empty(Enum.GetValues<Movement>().Except(kinds.Select(k => k.Moves)));
        Assert.Empty(Enum.GetValues<Pace>().Except(kinds.Where(k => k.Moves != Movement.None).Select(k => k.Pace)));
        Assert.Empty(Enum.GetValues<TouchAction>().Except(kinds.Select(k => k.Touch)));
        Assert.NotEmpty(p.Tilesets["fairground"].Groups);
        Assert.Contains(kinds, k => k.Pushable);
        Assert.Contains(kinds, k => k.Returns);
        Assert.Contains(kinds, k => ObjectKind.Faces(p.Sprites[k.Sprite]));
        Assert.Contains(kinds, k => k is { Strength: > 1, Leaves: not null, BeatenSound: not null, StaysBeaten: true });
        Assert.Contains(kinds, k => k is { Shot: not null, ShotSound: not null });
        Assert.True(p.Attack is { Needs: not null, Sound: not null } && ObjectKind.Faces(p.Sprites[p.Attack.Sprite]));
        Assert.Empty(Enum.GetValues<ScreenKind>().Except(p.Screens.Keys));
        Assert.All(Screen.All(p), x => Assert.NotEqual(FrameKind.None, x.Screen.Look.Frame));
        Assert.Contains(Screen.All(p), x => !x.Screen.Look.Box);
        Assert.Contains(Screen.All(p), x => x.Screen.Look.Ornaments.Any(o => o.Sprite is not null));
        var entries = p.Cards.Values.SelectMany(c => c.Entries).ToList();
        Assert.Empty(Enum.GetValues<EntryGoes>().Except(entries.Select(e => e.Goes)));
        Assert.Contains(entries, e => e.Done is not null);
        Assert.Contains(entries, e => e.Needs is not null);
        Assert.Equal(HudItem.Most, p.Hud.Length);
        Assert.NotNull(p.Health);
        Assert.True(p.Saves);
        Assert.Contains(p.Speakers.Values, s => s is { Sprite: not null, Voice: not null });
        Assert.NotEqual(WordPace.Quick, p.WordPace);
        Assert.True(p.Fades);
        Assert.Contains(p.Tilesets.Values.SelectMany(t => t.Tiles), t => t is { Frames: > 2 });
        Assert.Contains(p.Rooms.Values, r => r.Side);
        Assert.NotNull(p.Jump.Sound);
        Assert.Contains(p.Rooms.Values, r => r is { Side: true, Width: > 32 });
        Assert.Contains(p.Tilesets.Values.SelectMany(t => t.Tiles), t => t.Ledge);
        Assert.Contains(p.Tilesets.Values.SelectMany(t => t.Groups), g => g.Joins);
        Assert.NotEmpty(p.Scripts);
        Assert.Contains(p.Events.Values, e => e.Room is null);
        Assert.Empty(Enum.GetValues<Ggs.Core.Sound.SoundKind>().Except(p.Sounds.Values.Select(s => s.Kind)));
        Assert.Empty(p.Songs.Keys.Except(p.Rooms.Values.Select(r => r.Music).OfType<string>().Concat(p.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Select(x => x["song"]))));
        Assert.True(p.Tilesets.Count > 1);
        Assert.Contains(p.Rooms.Values, r => r is { Width: 32, Height: 28 });
        Assert.Contains(p.Rooms.Values, r => r.Solid.Contains(false)); // the hedge that is only paint
        Assert.Contains(p.Rooms.Values, r => r.Reference is not null);
        foreach (var target in Enum.GetValues<Target>())
            Assert.All(Budget.Measure(p, target), l => Assert.True(l.Level == BudgetLevel.Fine || l is { Name: "Sprites on a line" or "Sprite tiles", Level: BudgetLevel.Close }, $"{l.Name} {l.Text} {l.Advice}"));
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_has_roofs_to_jump_on(Target target)
    {
        var p = Support.LoadSample("clockwork-fair");
        p = p with { Variables = [.. p.Variables.Select(v => v.Name == "met-gate" ? v with { Start = 1 } : v)], Screens = p.Screens.Remove(ScreenKind.Title) };
        await using var game = await Game.StartAsync(p, target);
        var me = new Walker(game, p);
        await game.Emulator.RunAsync(60);
        await me.LeaveAsync(2, 9, Keys.Left, "rooftops");
        await game.Emulator.RunAsync(60);
        await me.ReadAsync();
        await me.ShotAsync("fair-roofs-1");
        Assert.Equal(1, await me.VariableAsync("on-roof"));
        async Task LeftAsync(int until, int jump = -1)
        {
            int held = 0;
            for (int i = 0; i < 300 && (await game.StateAsync()).X is var x && x > until * 8; i++)
            {
                if (jump >= 0 && x <= jump * 8) (held, jump) = (26, -1);
                await game.Emulator.HoldAsync(Keys.Left | (held-- > 0 ? Keys.Two : Keys.None));
                await game.Emulator.RunAsync(1);
            }
            await game.Emulator.HoldAsync(Keys.None);
            await game.Emulator.RunAsync(40);
            Assert.InRange((await game.StateAsync()).X, until * 8 - 8, until * 8);
        }
        // Over the gap, up onto the higher part, across on the swing, and to the heart. The whistle keeps quiet up here.
        await LeftAsync(19, 24);
        Assert.Equal(12 * 8, (await game.StateAsync()).Y);
        await LeftAsync(13, 17);
        Assert.Equal((9 * 8, 1), ((await game.StateAsync()).Y, await me.VariableAsync("on-roof")));
        await me.ShotAsync("fair-roofs-2");
        for (int i = 0; i < 600 && (await me.ObjectAsync("Swing")).X < 10 * 8; i++) await game.Emulator.RunAsync(1);
        for (int i = 0; i < 20 && (await game.StateAsync()).Y < 12 * 8; i++) await game.Emulator.PressAsync(Keys.Left, 4);
        await game.Emulator.RunAsync(20);
        Assert.Equal(12 * 8, (await game.StateAsync()).Y);
        for (int i = 0; i < 600 && (await me.ObjectAsync("Swing")).X > 5 * 8; i++) await game.Emulator.RunAsync(1);
        await LeftAsync(1, (await game.StateAsync()).X / 8);
        Assert.Equal(10 * 8, (await game.StateAsync()).Y);
        Assert.True((await me.ObjectAsync("Heart")).Hidden);
        await me.ShotAsync("fair-roofs-3");
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_has_a_long_way_over_the_roofs(Target target)
    {
        var p = Support.LoadSample("clockwork-fair");
        var room = p.Rooms["skyline"];
        Assert.True(room.IsLong);
        p = p with { Variables = [.. p.Variables.Select(v => v.Name == "met-roof" ? v with { Start = 1 } : v)], Screens = p.Screens.Remove(ScreenKind.Title) };
        p = p with { Settings = p.Settings with { Player = p.Settings.Player with { Room = "rooftops", X = 3, Y = 10 } } };
        await using var game = await Game.StartAsync(p, target);
        var me = new Walker(game, p);
        int health = game.Symbol("_ggs_vars") + p.Variables.ToList().FindIndex(v => v.Name == p.Health);
        async Task<(int Room, int X, int Y)> AtAsync() { byte[] s = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 10); return (s[1], s[2] + 256 * s[9], s[3]); }
        async Task<int> SwingAsync(string name)
        {
            int i = room.Objects.ToList().FindIndex(o => o.Name == name);
            byte[] who = await game.Emulator.ReadRamAsync(game.Symbol("_ggs__who"), 16);
            int live = (await game.Emulator.ReadRamAsync(game.Symbol("_ggs__live_count"), 1))[0], slot = Array.IndexOf(who, (byte)i, 0, live);
            if (slot < 0) return -1;
            return (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + 8 * slot, 1))[0] + 256 * (await game.Emulator.ReadRamAsync(game.Symbol("_ggs__pages") + slot, 1))[0];
        }
        int sky = p.Rooms.Keys.ToList().IndexOf("skyline"), gate = p.Rooms.Keys.ToList().IndexOf("gate");
        var set = p.Tilesets[room.Tileset];
        bool Ground(int x, int y) => x < 0 || y + 16 >= room.Height * 8 || x >= 0 && (room.IsSolid(x / 8, (y + 16) / 8, set) || room.IsLedge(x / 8, (y + 16) / 8, set));
        bool Wall(int x, int y) => x < 0 || room.IsSolid(x / 8, (y + 15) / 8, set);
        for (int i = 0; i < 200 && (await AtAsync()).Room != sky; i++) { await game.Emulator.HoldAsync(Keys.Left); await game.Emulator.RunAsync(1); }
        await game.Emulator.HoldAsync(Keys.None);
        await game.Emulator.RunAsync(60);
        Assert.Equal(sky, (await AtAsync()).Room);
        await me.ShotAsync("fair-sky-words");
        await me.ReadAsync();
        await me.ShotAsync("fair-sky-1");

        // Runs to the left, jumps where the ground ends or a wall is in the way, and waits for the two swings.
        int held = 0, before = 0, shot = 1, least = 9999, falls = 0;
        bool fell = false, rides = false;
        for (int i = 0; i < 9000; i++)
        {
            var (now, x, y) = await AtAsync();
            if (now == gate) break;
            Assert.Equal(sky, now);
            await game.Emulator.WriteRamAsync(health, 5);
            bool stands = y == before;
            before = y;
            if (x > least + 40) falls++; // back at the start, or at a flag
            least = falls > 0 && x > least + 40 ? x : Math.Min(least, x);
            var keys = Keys.Left;
            string? swing = x is > 90 * 8 - 12 and < 102 * 8 ? "High swing" : x is > 10 * 8 - 4 and < 19 * 8 - 4 ? "Last swing" : null;
            if (held > 0) { held--; keys |= Keys.Two; }
            else if (swing is not null)
            {
                int at = await SwingAsync(swing), right = swing == "High swing" ? 98 * 8 : 16 * 8, left = swing == "High swing" ? 90 * 8 : 10 * 8;
                if (x > right + 10) { rides = false; if (x <= right + 20 && at != right) keys = Keys.None; }
                else if (!rides && at == left) rides = true;
                if (x <= right + 10 && !rides && x <= at + 1) keys = Keys.None; // stands on it until it is across
            }
            else if (stands && (!Ground(x + 3, y) || Wall(x + 1, y))) { held = 26; keys |= Keys.Two; }
            fell |= y > 15 * 8;
            await game.Emulator.HoldAsync(keys);
            await game.Emulator.RunAsync(1);
            if (shot < 7 && x < 1280 - shot * 190) await me.ShotAsync($"fair-sky-{++shot}");
        }
        var end = await AtAsync();
        Assert.True(end.Room == gate, $"stopped at {end.X / 8},{end.Y / 8} after {falls} falls");
        TestContext.Current.TestOutputHelper?.WriteLine($"{falls} falls, {fell}");
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_has_a_gallery_to_fight_in(Target target)
    {
        var p = Support.LoadSample("clockwork-fair");
        // Plenty of health, because this player walks straight into things.
        p = p with
        {
            Screens = p.Screens.Clear(), Settings = p.Settings with { Player = p.Settings.Player with { Room = "gallery", X = 17, Y = 9 } },
            Variables = [.. p.Variables.Select(v => v.Name == "health" ? v with { Start = 99 } : v)],
        };
        await using var game = await Game.StartAsync(p, target);
        var player = new Walker(game, p);
        await game.Emulator.RunAsync(60);
        await player.ReadAsync();
        await player.ShotAsync("gallery");
        var mallet = p.Rooms["gallery"].Objects.First(o => o.Name == "Mallet");
        await player.GoAsync(mallet.X, mallet.Y);
        await player.ReadAsync();
        Assert.Equal(1, await player.VariableAsync("mallet"));
        int coins = await player.VariableAsync("coins");
        foreach (int duck in new[] { 2, 3, 1 }) await player.BeatAsync($"Tin duck {duck}", "gallery-swing");
        await player.ReadAsync();
        Assert.True(await player.VariableAsync("coins") >= coins + 5);
        Assert.Equal(1, await player.VariableAsync("ducks-won"));
        await player.BeatAsync("Sergeant");
        await player.ReadAsync();
        await player.BeatAsync("Toy cannon");
        await game.Emulator.RunAsync(30);
        Assert.True((await player.ObjectAsync("Toy cannon")).Hidden);
        await player.ShotAsync("gallery-won");
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_has_a_list_of_rides(Target target)
    {
        var p = Support.LoadSample("clockwork-fair");
        var sign = p.Rooms["midway"].Triggers.First(t => t.Name == "Pond sign");
        p = p with
        {
            Screens = p.Screens.Clear(), Settings = p.Settings with { Player = p.Settings.Player with { Room = "midway", X = sign.X + 1, Y = sign.Y + 1 } },
            Variables = [.. p.Variables.Select(v => v.Name == "sorted" ? v with { Start = 1 } : v)],
        };
        await using var game = await Game.StartAsync(p, target);
        async Task TapAsync(Keys key, int rest) { await game.Emulator.PressAsync(key, 3); await game.Emulator.RunAsync(rest); }
        async Task<int> ScreenAsync() => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7];
        for (int i = 0; i < 40 && await ScreenAsync() == 0; i++) await TapAsync(Keys.One, 10);
        await game.Emulator.RunAsync(70); // a new screen ignores buttons for half a second
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, "~2-rides", target, false));
        // The wheel is locked, so two presses up from the first entry lead past it to the workshop.
        for (int i = 0; i < 2; i++) await TapAsync(Keys.Up, 10);
        await TapAsync(Keys.One, 60);
        Assert.Equal(p.Rooms.Keys.ToList().IndexOf("workshop"), (await game.StateAsync()).Room);
        foreach (var (key, _, _) in Screen.All(Support.LoadSample("clockwork-fair")))
            if (Environment.GetEnvironmentVariable("GGS_SHOTS") is { Length: > 0 } folder && ScreenPicture.Size(target) is var (w, h))
                await File.WriteAllBytesAsync(Path.Combine(folder, $"fair-{target}-{key[3..]}.png"), PngImage.EncodeRgba(w, h, [.. ScreenPicture.Draw(Support.LoadSample("clockwork-fair"), key, target, false).SelectMany(c => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255 })]));
    }

    /// <summary>A page has no objects, which must not upset the drawing in turns that an attack brings to a busy game.</summary>
    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Clockwork_Fair_opens_with_a_clean_page(Target target)
    {
        var p = Support.LoadSample("clockwork-fair");
        p = p with { Screens = p.Screens.Clear() };
        await using var game = await Game.StartAsync(p, target);
        await game.Emulator.RunAsync(80);
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, "~2-arrival", target, false));
    }

    /// <summary>With three springs, the picture goes to the shutter as it opens. The dancer crosses her stage the first time.</summary>
    [Fact]
    public async Task Clockwork_Fair_has_two_scenes()
    {
        var p = Support.LoadSample("clockwork-fair");
        p = p with { Screens = p.Screens.Clear(), Variables = [.. p.Variables.Select(v => v.Name == "springs" ? v with { Start = 3 } : v.Name == "met-gate" ? v with { Start = 1 } : v)], Settings = p.Settings with { Player = p.Settings.Player with { Room = "midway", X = 14, Y = 10 } } };
        await using var game = await Game.StartAsync(p, Target.GameGear);
        async Task<byte> VariableAsync(string name) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars") + p.Variables.ToList().FindIndex(v => v.Name == name), 1))[0];
        await game.Emulator.RunAsync(75);
        await game.Emulator.RunAsync(110);
        Assert.Equal(1, await VariableAsync("wheel-seen"));
        for (int i = 0; i < 20; i++) { await game.Emulator.PressAsync(Keys.One, 3); await game.Emulator.RunAsync(20); }
       
        Assert.Equal((112, 80), ((await game.StateAsync()).X, (await game.StateAsync()).Y)); // back at the player, who has not moved

        await game.Emulator.PressAsync(Keys.Up, 26);
       
        Assert.Equal(1, await VariableAsync("stage"));
        await game.Emulator.RunAsync(80);
        await game.Emulator.RunAsync(60);
        int dancer = game.Symbol("_ggs_objects") + p.Rooms["midway"].Objects.ToList().FindIndex(o => o.Name == "Dancer") * 8;
        Assert.Equal([120, 40], await game.Emulator.ReadRamAsync(dancer, 2));
        Assert.Equal((120, 56, 1), ((await game.StateAsync()).X, (await game.StateAsync()).Y, (await game.StateAsync()).Facing)); // in front of the stage, looking up
        int before = (await game.StateAsync()).Y;
        await game.Emulator.PressAsync(Keys.Down, 8);
        Assert.InRange((await game.StateAsync()).Y, before + 6, before + 8); // and the game goes on
    }

    /// <summary>A frame that takes too long halves the speed of the game, and swallows quick presses.</summary>
    [Theory]
    [InlineData("tidewick-annex", Target.GameGear)]
    [InlineData("tidewick-annex", Target.MasterSystem)]
    [InlineData("clockwork-fair", Target.GameGear)]
    [InlineData("clockwork-fair", Target.MasterSystem)]
    [InlineData("starters/adventure", Target.GameGear)]
    [InlineData("starters/adventure", Target.MasterSystem)]
    [InlineData("starters/puzzle", Target.GameGear)]
    [InlineData("starters/puzzle", Target.MasterSystem)]
    [InlineData("starters/platform", Target.GameGear)]
    [InlineData("starters/platform", Target.MasterSystem)]
    [InlineData("starters/action", Target.GameGear)]
    [InlineData("starters/action", Target.MasterSystem)]
    public async Task Every_room_keeps_up(string sample, Target target)
    {
        var project = Support.LoadSample(sample);
        project = project with { Screens = project.Screens.Clear() };
        var slow = await Task.WhenAll(project.Rooms.Keys.Select(async room =>
        {
            var at = project.Rooms.Values.SelectMany(r => r.Exits).FirstOrDefault(e => e.To == room);
            var player = project.Settings.Player;
            if (at is not null) player = player with { Room = room, X = at.ToX, Y = at.ToY };
            await using var game = await Game.StartAsync(project with { Settings = project.Settings with { Player = player } }, target);
            for (int i = 0; i < 12; i++) { await game.Emulator.PressAsync(Keys.One, 4); await game.Emulator.RunAsync(16); }
            int before = (await game.StateAsync()).Ticks;
            await game.Emulator.RunAsync(100);
            int frames = (byte)((await game.StateAsync()).Ticks - before);
            return frames >= 97 ? null : $"{room}: {frames} of 100 frames";
        }));
        Assert.Empty(slow.OfType<string>());
    }
}
