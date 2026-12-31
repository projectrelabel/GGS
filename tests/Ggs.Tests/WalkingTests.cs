using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>How fast the player walks, and what a faster step must not break.</summary>
public class WalkingTests
{
    private static Project At(WalkSpeed speed, Project p) => p with { Settings = p.Settings with { Player = p.Settings.Player with { Speed = speed } } };

    [Theory]
    [InlineData(WalkSpeed.Slow, 30, Target.GameGear)]
    [InlineData(WalkSpeed.Quick, 60, Target.GameGear)]
    [InlineData(WalkSpeed.Fast, 80, Target.MasterSystem)]
    public async Task The_player_walks_at_the_chosen_speed_and_stops_at_walls(WalkSpeed speed, int far, Target target)
    {
        await using var game = await Game.StartAsync(At(speed, Support.LoadSample("first-steps")), target);
        await game.Emulator.PressAsync(Keys.Right, 40);
        var s = await game.StateAsync();
        Assert.InRange(s.X, 32 + far - 2, 32 + far + 2);
        // Exactly against the wall, as at the usual speed: no gap from a step that was too large.
        await game.Emulator.PressAsync(Keys.Left, 200);
        s = await game.StateAsync();
        Assert.Equal((0, 5, 72), (s.Room, s.X, s.Y));
        await game.Emulator.PressAsync(Keys.Right, 230);
        Assert.Equal(1, (await game.StateAsync()).Room);
    }

    [Theory]
    [InlineData(WalkSpeed.Slow)]
    [InlineData(WalkSpeed.Quick)]
    [InlineData(WalkSpeed.Fast)]
    public async Task A_crate_is_pushed_at_any_speed(WalkSpeed speed)
    {
        await using var game = await Game.StartAsync(At(speed, ObjectTests.WithCrates(4, 10, (8, 10))), Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 90);
        await game.Emulator.RunAsync(20);
        var crate = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 2);
        Assert.True(crate[0] > 64 && crate[0] % 8 == 0 && crate[1] == 80, $"The crate is at {crate[0]}, {crate[1]}.");
        Assert.True((await game.StateAsync()).X + 16 <= crate[0] + 3, "The player went into the crate.");
    }

    [Theory]
    [InlineData(Keys.Left, 0, 8)]
    [InlineData(Keys.Right, 19, 8)]
    [InlineData(Keys.Up, 9, 0)]
    [InlineData(Keys.Down, 9, 17)]
    public async Task Doors_work_on_every_edge_when_fast(Keys way, int x, int y)
    {
        var project = Support.LoadSample("first-steps");
        var porch = project.Rooms["porch"];
        var open = porch with { Tiles = [.. Enumerable.Repeat(new Cell(0), porch.Tiles.Length)], Exits = [new(x, y, 1, 1, "pump-hall", 4, 12)] };
        project = project with { Settings = project.Settings with { Player = new("caretaker", "porch", 8, 7, WalkSpeed.Fast) }, Rooms = project.Rooms.SetItem("porch", open) };
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await game.Emulator.PressAsync(way, 60);
        Assert.Equal(1, (await game.StateAsync()).Room);
    }

    [Fact]
    public void The_speed_is_kept_in_the_project_and_left_out_when_usual()
    {
        using var folder = new TempFolder();
        var p = Support.LoadSample("first-steps");
        ProjectStore.Save(folder.Path, At(WalkSpeed.Quick, p));
        Assert.Contains("quick", File.ReadAllText(Path.Combine(folder.Path, "project.json")), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(WalkSpeed.Quick, ProjectStore.Load(folder.Path).Project!.Settings.Player.Speed);
        ProjectStore.Save(folder.Path, p);
        Assert.DoesNotContain("\"speed\"", File.ReadAllText(Path.Combine(folder.Path, "project.json")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_moment_can_be_returned_to()
    {
        var project = Support.LoadSample("first-steps");
        await using var game = await Game.StartAsync(project, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Right, 10);
        var then = await game.StateAsync();
        byte[] moment = await game.Emulator.KeepMomentAsync(TestContext.Current.CancellationToken);
        await game.Emulator.PressAsync(Keys.Right, 165);
        Assert.Equal(1, (await game.StateAsync()).Room);
        // A key that is held while going back is still held there.
        await game.Emulator.HoldAsync(Keys.Down, TestContext.Current.CancellationToken);
        await game.Emulator.ReturnToAsync(moment, TestContext.Current.CancellationToken);
        Assert.Equal(then, await game.StateAsync());
        await game.Emulator.RunAsync(8, TestContext.Current.CancellationToken);
        var now = await game.StateAsync();
        Assert.Equal((0, then.X), (now.Room, now.X));
        Assert.InRange(now.Y, then.Y + 6, then.Y + 8);
        // The picture is the room's again, not the one that was left.
        await using var other = await Game.StartAsync(project, Target.GameGear);
        Assert.Equal((await other.Emulator.GetFrameAsync())[80, 8], (await game.Emulator.GetFrameAsync())[80, 8]);
    }
}

public class NameTests
{
    [Fact]
    public void A_sprite_is_renamed_wherever_it_is_used()
    {
        var p = Support.LoadSample("clockwork-fair");
        foreach (string id in p.Sprites.Keys)
        {
            var (next, to) = ArtEdit.RenameSprite(p, id, "Quite Another " + id.Length);
            Assert.False(next.Sprites.ContainsKey(id));
            Assert.Equal(p.Sprites.Count, next.Sprites.Count);
            Assert.Null(ArtEdit.UserOf(next, id));
            Assert.Equal(ArtEdit.UserOf(p, id), ArtEdit.UserOf(next, to));
            Assert.Equal(p.Sprites[id].Frames, next.Sprites[to].Frames);
            Assert.Equal(Validator.Check(p), Validator.Check(next));
        }
    }

    [Fact]
    public void A_set_of_tiles_is_renamed_with_its_colours()
    {
        var p = Support.LoadSample("clockwork-fair");
        foreach (string id in p.Tilesets.Keys)
        {
            var (next, to) = ArtEdit.RenameTileset(p, id, "Mossy Stones");
            Assert.Equal("mossy-stones", to);
            Assert.DoesNotContain(next.Rooms.Values, r => r.Tileset == id);
            Assert.Equal(p.Palettes.Count, next.Palettes.Count);
            if (p.Tilesets[id].Palette == id) Assert.Equal("mossy-stones", next.Tilesets[to].Palette);
            Assert.Equal(Validator.Check(p).Count, Validator.Check(next).Count);
            // Saving over the old project leaves no file behind, and it loads as it was.
            using var folder = new TempFolder();
            ProjectStore.Save(folder.Path, p);
            ProjectStore.Save(folder.Path, next, p);
            Assert.False(File.Exists(Path.Combine(folder.Path, "tiles", id + ".json")));
            var back = ProjectStore.Load(folder.Path);
            Assert.DoesNotContain(back.Diagnostics, d => d.Severity == Severity.Error);
            Assert.Equal(next.Rooms.Keys, back.Project!.Rooms.Keys);
            Assert.True(back.Project.Tilesets.ContainsKey("mossy-stones"));
        }
        Assert.Contains("lights", ArtEdit.ScriptsNaming(p, "indoors"));
        Assert.Empty(ArtEdit.ScriptsNaming(p, "nothing"));
    }

    [Fact]
    public void A_name_that_is_taken_gets_a_number()
    {
        var p = Support.LoadSample("clockwork-fair");
        var (a, b) = (p.Sprites.Keys.First(), p.Sprites.Keys.Last());
        Assert.Equal(b + "-2", ArtEdit.RenameSprite(p, a, b).Id);
        Assert.Same(p, ArtEdit.RenameSprite(p, a, a).Project);
    }

    [Fact]
    public void Copies_fit_into_a_smaller_room_and_get_names_of_their_own()
    {
        var room = Support.LoadSample("first-steps").Rooms["porch"];
        var walker = new PlacedObject("Guard 2", "guard", 20, 14) { Path = [new(26, 14), new(26, 20)] };
        var small = RoomEdit.Resize(room, 10, 9);
        var next = ProjectEdit.PasteObject(small with { Objects = [walker] }, walker, 6, 3);
        Assert.Equal("Guard", next.Objects[1].Name);
        Assert.Equal((6, 3), (next.Objects[1].X, next.Objects[1].Y));
        Assert.Equal([new(8, 3), new(8, 7)], next.Objects[1].Path);
        Assert.Equal("Guard 3", ProjectEdit.PasteObject(next, walker, 0, 0).Objects[2].Name);
        var area = ProjectEdit.PasteTrigger(small, new("Plate", 12, 2, 14, 3), 8, 8).Triggers[^1];
        Assert.Equal((0, 6, 10, 3), (area.X, area.Y, area.Width, area.Height));
    }

    [Fact]
    public void What_a_pasted_event_names_is_looked_for_in_its_new_room()
    {
        var p = Support.LoadSample("first-steps");
        var rule = new EventRule(EventPart.Of("player-touches", ("object", "Lost crate")), [], [EventPart.Of("say", ("text", "Hello."))]);
        Assert.Equal(["Lost crate"], ProjectEdit.Missing(p, "porch", [rule]));
        p = p.EditRoom("porch", r => r with { Objects = [new("Lost crate", "crate", 3, 3)] });
        Assert.Empty(ProjectEdit.Missing(p, "porch", [rule]));
        Assert.Equal(["Lost crate"], ProjectEdit.Missing(p, null, [rule]));
    }
}
