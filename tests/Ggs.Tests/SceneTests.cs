using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

/// <summary>Tiles that move, short scenes, and events that come ready-made.</summary>
public class SceneTests
{
    private static Project First => Support.LoadSample("first-steps");
    private static Project With(Project p, EventPart when, params EventPart[] then) =>
        p with { Events = p.Events.SetItem($"scene{p.Events.Count}", new("Scene", p.Settings.Player.Room, [new(when, [], [.. then])])) };

    // ---- Tiles that move

    /// <summary>The floor under the player's room moves through three plain pictures.</summary>
    private static (Project Project, string Set, int Tile) Moving(Pace pace)
    {
        var p = First;
        var room = p.Rooms[p.Settings.Player.Room];
        string set = room.Tileset;
        int tile = room[p.Settings.Player.X, p.Settings.Player.Y + 3].Index;
        p = ArtEdit.AddPicture(ArtEdit.AddPicture(p, set, tile), set, tile);
        for (int i = 0; i < 3; i++) { byte colour = (byte)(i + 3); p = p.EditTile(set, tile + i, t => t with { Pixels = [.. Enumerable.Repeat(colour, 64)] }); }
        return (p.EditTile(set, tile, t => t with { Pace = pace }), set, tile);
    }

    [Theory]
    [InlineData(Target.GameGear, Pace.Fast)]
    [InlineData(Target.MasterSystem, Pace.Slow)]
    public async Task A_tile_moves_through_its_pictures(Target target, Pace pace)
    {
        var (p, set, _) = Moving(pace);
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        var room = p.Rooms[p.Settings.Player.Room];
        var (w, h) = ScreenPicture.Size(target);
        int x = (p.Settings.Player.X * 8 + Math.Max(0, w - room.Width * 8) / 2 + 4) , y = (p.Settings.Player.Y + 3) * 8 + Math.Max(0, h - room.Height * 8) / 2 + 4;
        var colours = p.Palettes[p.Tilesets[set].Palette].For(target).Skip(3).Take(3).Select(Game.Shown).ToList();
        var seen = new List<int>();
        for (int i = 0; i < Tile.Stay(pace) * 7; i++)
        {
            await game.Emulator.RunAsync(1);
            var f = await game.Emulator.GetFrameAsync();
            int at = (y * f.Width + x) * 4, now = colours.IndexOf((f.Rgba[at] >> 4, f.Rgba[at + 1] >> 4, f.Rgba[at + 2] >> 4));
            if (now >= 0) seen.Add(now);
        }
        Assert.Equal(3, colours.Distinct().Count());
        var changes = seen.Where((v, i) => i == 0 || seen[i - 1] != v).ToList();
        Assert.InRange(changes.Count, 6, 9);
        Assert.All(changes.Zip(changes.Skip(1)), c => Assert.Equal((c.First + 1) % 3, c.Second)); // always in order
    }

    [Fact]
    public void Pictures_go_in_and_out_without_changing_a_room()
    {
        var (p, set, tile) = Moving(Pace.Fast);
        var before = First;
        Assert.Equal(before.Tilesets[set].Tiles.Length + 2, p.Tilesets[set].Tiles.Length);
        foreach (var (id, room) in before.Rooms.Where(r => r.Value.Tileset == set))
            for (int i = 0; i < room.Tiles.Length; i++)
                if (room.Tiles[i].Index != tile) Assert.Equal(before.Tilesets[set].Tiles[room.Tiles[i].Index].Pixels, p.Tilesets[set].Tiles[p.Rooms[id].Tiles[i].Index].Pixels);
        var again = ArtEdit.RemoveTile(ArtEdit.RemoveTile(p, set, tile + 2), set, tile + 1);
        Assert.Equal(1, again.Tilesets[set].Tiles[tile].Frames);
        Assert.Equal(before.Rooms.Values.SelectMany(r => r.Tiles), again.Rooms.Values.SelectMany(r => r.Tiles));

        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, p);
        var loaded = ProjectStore.Load(folder.Path);
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal((3, Pace.Fast), (loaded.Project!.Tilesets[set].Tiles[tile].Frames, loaded.Project.Tilesets[set].Tiles[tile].Pace));

        var last = p.Tilesets[set].Tiles.Length - 1;
        Assert.Contains(Validator.Check(p.EditTile(set, last, t => t with { Frames = 2 })), d => d.Code == "GGS177");
        var many = p.EditTileset(set, t => t with { Tiles = [.. t.Tiles, .. Enumerable.Repeat(new Tile(null, false, t.Tiles[0].Pixels) { Frames = 2 }, 17), t.Tiles[0]] });
        Assert.Contains(Validator.Check(many), d => d.Code == "GGS178");
    }

    /// <summary>A picture that looks like another tile must not make that tile move too.</summary>
    [Fact]
    public void A_moving_tile_shares_its_place_with_nothing()
    {
        var (p, set, tile) = Moving(Pace.Normal);
        int other = Enumerable.Range(0, p.Tilesets[set].Tiles.Length).First(i => (i < tile || i > tile + 2) && p.Rooms.Values.Any(r => r.Tileset == set && r.Tiles.Any(c => c.Index == i)));
        p = p.EditTile(set, other, t => t with { Pixels = p.Tilesets[set].Tiles[tile].Pixels });
        var data = GameData.Convert(p, Target.GameGear);
        Assert.NotEqual(data.Mapped[set][tile].Index, data.Mapped[set][other].Index);
        Assert.Equal(data.Mapped[set][tile].Index, Assert.Single(data.Moving[set]).Slot);
    }

    // ---- Scenes

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task People_walk_and_turn_in_a_scene(Target target)
    {
        var p = First;
        var player = p.Settings.Player;
        p = p with { Objects = p.Objects.SetItem("friend", new("Friend", player.Sprite)), Variables = p.Variables.Add(new("done")) };
        p = p.EditRoom(player.Room, r => r with { Objects = [new("Friend", "friend", 3, 5)], Exits = [] });
        p = With(p, Of("room-starts"),
            Of("walk-object", ("object", "Friend"), ("x", "7"), ("y", "8")), Of("turn-object", ("object", "Friend"), ("way", "left")),
            Of("walk-player", ("x", "10"), ("y", "7")), Of("turn-player", ("way", "up")), Of("set", ("variable", "done"), ("value", "1")));
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        int done = game.Symbol("_ggs_vars") + p.Variables.Length - 1, friend = game.Symbol("_ggs_objects");
        for (int i = 0; i < 400 && (await game.Emulator.ReadRamAsync(done, 1))[0] == 0; i++) await game.Emulator.RunAsync(1);
        var s = await game.StateAsync();
        var o = await game.Emulator.ReadRamAsync(friend, 4);
        Assert.Equal((80, 56, 1), (s.X, s.Y, s.Facing));
        Assert.Equal((56, 64, 2), (o[0], o[1], o[3]));
        await game.Emulator.PressAsync(Keys.Right, 1);
        Assert.Equal(81, (await game.StateAsync()).X); // the game goes on
    }

    [Fact]
    public async Task A_scene_looks_at_a_place_and_back()
    {
        var p = Support.LoadSample("clockwork-fair");
        p = p with { Screens = p.Screens.Clear(), Events = p.Events.Clear(), Hud = [], Settings = p.Settings with { Player = p.Settings.Player with { Room = "midway", X = 2, Y = 13 } } };
        p = With(p, Of("button", ("button", "2")), Of("look-at", ("x", "28"), ("y", "22")), Of("wait", ("tenths", "20")));
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, Target.GameGear);
        async Task<uint> LooksAsync() { var f = await game.Emulator.GetFrameAsync(); return f.Rgba.Where((_, i) => i % 97 == 0).Aggregate(17u, (h, b) => h * 31 + b); }
        // Cap, face and clothes are nobody else's, so counting red dots tells whether the player is in sight.
        var red = Game.Shown(p.Palettes[p.Sprites["mechanic"].Palette].For(Target.GameGear)[p.Sprites["mechanic"].Frames[0].First(c => c != 0 && c != 1)]);
        async Task<int> DotsAsync(int left, int top) { var f = await game.Emulator.GetFrameAsync(); return Enumerable.Range(0, 256).Count(i => ((top + i / 16) * f.Width + left + i % 16) * 4 is var at && (f.Rgba[at] >> 4, f.Rgba[at + 1] >> 4, f.Rgba[at + 2] >> 4) == red); }
        var start = await game.StateAsync();
        int y = start.Y + 8 - 72; // the picture's middle is the player's
        Assert.True(await DotsAsync(start.X, start.Y - Math.Max(0, y)) > 5);
        uint before = await LooksAsync();
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(90);
        Assert.NotEqual(before, await LooksAsync());
        Assert.True(await DotsAsync(start.X, start.Y - Math.Max(0, y)) < 5);
        await game.Emulator.RunAsync(170);
        Assert.True(await DotsAsync(start.X, start.Y - Math.Max(0, y)) > 5);
        await game.Emulator.PressAsync(Keys.Right, 4);
        Assert.Equal(start.X + 4, (await game.StateAsync()).X);
    }

    [Fact]
    public void Mistakes_in_scenes_are_named()
    {
        var p = With(First, Of("room-starts"), Of("turn-player", ("way", "north")), Of("walk-player", ("x", "30"), ("y", "26")));
        var found = Validator.Check(p).Select(d => d.Code).ToList();
        Assert.Contains("GGS158", found);
        Assert.Contains("GGS159", found);
        var everywhere = p with { Events = p.Events.SetItem("all", new("All", null, [new(Of("room-starts"), [], [Of("walk-player", ("x", "3"), ("y", "3"))])])) };
        Assert.Contains(Validator.Check(everywhere), d => d.Code == "GGS152");
    }

    // ---- Ready-made events

    [Fact]
    public async Task The_scene_and_the_gate_play_as_they_say()
    {
        var p = First;
        string room = p.Settings.Player.Room;
        (p, _, _) = ReadyEvent.All.First(r => r.Name == "Someone who comes to meet you").AddTo(p, room);
        (p, _, _) = ReadyEvent.All.First(r => r.Name == "A switch that opens a gate").AddTo(p, room);
        var at = p.Rooms[room];
        var meeting = at.Triggers.First(t => t.Name == "Meeting");
        var home = at.Objects.First(o => o.Name == "Robin");
        await using (var game = await Game.StartAsync(p with { Settings = p.Settings with { Player = p.Settings.Player with { X = meeting.X, Y = meeting.Y } } }, Target.GameGear))
        {
            int robin = game.Symbol("_ggs_objects") + at.Objects.IndexOf(home) * 8;
            await game.Emulator.RunAsync(100);
            var o = await game.Emulator.ReadRamAsync(robin, 2);
            Assert.Equal(16, Math.Abs(o[0] - meeting.X * 8)); // face to face
            for (int i = 0; i < 6; i++) { await game.Emulator.PressAsync(Keys.One, 2); await game.Emulator.RunAsync(20); }
            await game.Emulator.RunAsync(120);
            o = await game.Emulator.ReadRamAsync(robin, 2);
            Assert.Equal((home.X * 8, home.Y * 8), (o[0], o[1]));
        }
        var lever = at.Triggers.First(t => t.Name == "Switch");
        await using (var game = await Game.StartAsync(p with { Settings = p.Settings with { Player = p.Settings.Player with { X = lever.X, Y = lever.Y } } }, Target.GameGear))
            Assert.NotEqual(0, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects") + at.Objects.ToList().FindIndex(o => o.Name == "Gate") * 8 + 5, 1))[0]);
    }
}

/// <summary>
/// Every ready-made event works in a game nobody has prepared for it, more than once, and compiles without a warning.
/// Each needs an engine of its own, so they are shared out over classes that can run side by side.
/// </summary>
public abstract class ReadyEvents(int part)
{
    private const int Parts = 4;
    [Fact]
    public async Task They_build_at_once()
    {
        foreach (var ready in ReadyEvent.All.Where((_, i) => i % Parts == part))
        {
            var p = Support.LoadSample("first-steps");
            foreach (string room in new[] { p.Settings.Player.Room, p.Rooms.Keys.Last(), p.Settings.Player.Room })
            {
                Assert.True(ready.Fits(p, room), ready.Name);
                (p, string id, var added) = ready.AddTo(p, room);
                Assert.Equal(room, p.Events[id].Room);
                Assert.All(added, a => Assert.True(p.Rooms[room].Objects.Any(o => o.Name == a) || p.Rooms[room].Triggers.Any(t => t.Name == a)));
            }
            Assert.Empty(Validator.Check(p));
            await using var game = await Game.StartAsync(p, Target.GameGear);
        }
    }
}
public sealed class ReadyEventsA() : ReadyEvents(0);
public sealed class ReadyEventsB() : ReadyEvents(1);
public sealed class ReadyEventsC() : ReadyEvents(2);
public sealed class ReadyEventsD() : ReadyEvents(3);
