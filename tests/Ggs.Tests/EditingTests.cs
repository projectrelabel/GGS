using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.Tests;

public class EditSessionTests
{
    private static readonly Project Start = Support.LoadSample("first-steps");
    private static Project Rename(Project p, string name) => p with { Settings = p.Settings with { Name = name } };

    [Fact]
    public void Undo_and_redo_return_the_very_same_projects()
    {
        var s = new EditSession(Start);
        s.Apply("a", p => Rename(p, "a"));
        var a = s.Project;
        s.Apply("b", p => Rename(p, "b"));
        s.Undo();
        Assert.Same(a, s.Project);
        s.Undo();
        Assert.Same(Start, s.Project);
        Assert.False(s.CanUndo);
        s.Redo(); s.Redo();
        Assert.Equal("b", s.Project.Settings.Name);
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void Groups_and_merged_edits_are_one_step()
    {
        var s = new EditSession(Start);
        s.BeginGroup("stroke");
        foreach (string n in new[] { "1", "2", "3" }) s.Apply("x", p => Rename(p, n));
        s.EndGroup();
        foreach (string n in new[] { "4", "5" }) s.Apply("slide", p => Rename(p, n), "slider");
        s.Undo();
        Assert.Equal("3", s.Project.Settings.Name);
        s.Undo();
        Assert.Same(Start, s.Project);
    }

    [Fact]
    public void Nothing_changed_means_nothing_to_undo()
    {
        var s = new EditSession(Start);
        s.Apply("nothing", p => p);
        s.BeginGroup("empty"); s.EndGroup();
        Assert.False(s.CanUndo || s.IsChanged);
    }

    [Fact]
    public void Undoing_to_the_saved_state_counts_as_saved()
    {
        var s = new EditSession(Start);
        s.Apply("a", p => Rename(p, "a"));
        s.MarkSaved(s.Project);
        s.Apply("b", p => Rename(p, "b"));
        Assert.True(s.IsChanged);
        s.Undo();
        Assert.False(s.IsChanged);
    }
}

public class RoomEditTests
{
    private static readonly Project Project = Support.LoadSample("first-steps");
    private static readonly Room Porch = Project.Rooms["porch"];

    [Fact]
    public void Lines_have_no_gaps()
    {
        var cells = RoomEdit.Line(1, 1, 14, 5).ToList();
        Assert.Equal(((1, 1), (14, 5)), (cells[0], cells[^1]));
        Assert.All(cells.Zip(cells.Skip(1)), p => Assert.True(Math.Abs(p.First.X - p.Second.X) <= 1 && Math.Abs(p.First.Y - p.Second.Y) <= 1));
    }

    [Fact]
    public void Fill_stops_at_other_tiles()
    {
        var filled = RoomEdit.Paint(Porch, RoomEdit.Connected(Porch, 5, 5), new(1));
        Assert.DoesNotContain(new Cell(0), filled.Tiles);
        Assert.Equal(Porch.Tiles.Count(t => t.Index == 2), filled.Tiles.Count(t => t.Index == 2));
    }

    [Fact]
    public void Painting_outside_or_the_same_tile_changes_nothing()
    {
        Assert.Same(Porch, RoomEdit.Paint(Porch, [(-1, 3), (99, 99)], new(1)));
        Assert.Same(Porch, RoomEdit.Paint(Porch, [(5, 5)], Porch[5, 5]));
    }

    [Fact]
    public void Collision_overrides_disappear_when_none_are_left()
    {
        var set = Project.Tilesets["annex"];
        var room = RoomEdit.SetSolid(Porch, [(5, 5)], true);
        Assert.True(room.IsSolid(5, 5, set));
        Assert.True(RoomEdit.SetSolid(room, [(5, 5)], null).Solid.IsEmpty);
    }

    [Fact]
    public void Copy_and_paste_carry_tiles_and_collision()
    {
        var room = RoomEdit.SetSolid(RoomEdit.Paint(Porch, [(4, 4)], new(4, true)), [(5, 4)], true);
        var pasted = RoomEdit.Paste(room, RoomEdit.Copy(room, new(4, 4, 2, 1)), 10, 6);
        Assert.Equal(new Cell(4, true), pasted[10, 6]);
        Assert.True(pasted.Solid[6 * room.Width + 11]);
    }

    [Fact]
    public void Flipping_twice_gives_the_same_stamp()
    {
        var stamp = RoomEdit.Copy(Porch, new(0, 0, 5, 3));
        var twice = RoomEdit.Flip(RoomEdit.Flip(stamp, true), true);
        Assert.Equal(stamp.Tiles, twice.Tiles);
        Assert.Equal(Porch[0, 0] with { FlipX = true }, RoomEdit.Flip(stamp, true).Tiles[4]);
    }

    [Fact]
    public void Resizing_keeps_the_corner_and_drops_lost_exits()
    {
        var small = RoomEdit.Resize(Porch, 10, 9);
        Assert.Equal(Porch[3, 7], small[3, 7]);
        Assert.Empty(small.Exits);
        Assert.Equal(32, RoomEdit.Resize(Porch, 99, 99).Width);
    }

    [Fact]
    public void New_connected_rooms_are_valid_and_build()
    {
        var (project, id) = ProjectEdit.AddRoom(Project, "Moth archive!", "porch");
        Assert.Equal("moth-archive", id);
        project = ProjectEdit.Connect(project, "pump-hall", id);
        Assert.Empty(Validator.Check(project));
        GameData.Convert(project, Target.GameGear);
        project = ProjectEdit.DeleteRoom(project, "pump-hall");
        Assert.Empty(project.Rooms["porch"].Exits);
        Assert.Empty(Validator.Check(project));
        Assert.Same(project, ProjectEdit.DeleteRoom(project, "porch")); // the game starts here
    }

    [Theory]
    [InlineData("Pump hall", "pump-hall-2")] [InlineData("3rd room", "room-3rd-room")] [InlineData("!!!", "room")]
    public void Names_become_ids(string name, string id) => Assert.Equal(id, ProjectEdit.NewId(name, Project.Rooms.ContainsKey, "room"));

    [Fact]
    public void Reference_images_are_saved_but_never_reach_the_game()
    {
        var picture = PngImage.EncodeRgba(2, 2, [.. Enumerable.Repeat((byte)0xC7, 16)]);
        var traced = (Project with { References = Project.References.Add("plan.png", [.. picture]) })
            .EditRoom("porch", r => r with { Position = new(2, 1), Reference = new("plan.png") { Opacity = 40, CropLeft = 0.25, Under = true } });
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, traced);
        var loaded = ProjectStore.Load(folder.Path).Project!;
        Assert.Equal(traced.Rooms["porch"].Reference, loaded.Rooms["porch"].Reference);
        Assert.Equal(new MapPosition(2, 1), loaded.Rooms["porch"].Position);
        Assert.Equal(picture, loaded.References["plan.png"]);
        Assert.Equal(CodeGenerator.Generate(GameData.Convert(Project, Target.GameGear)), CodeGenerator.Generate(GameData.Convert(loaded, Target.GameGear)));

        File.Delete(Path.Combine(folder.Path, "reference", "plan.png"));
        var without = ProjectStore.Load(folder.Path);
        Assert.Equal("GGS060", Assert.Single(without.Diagnostics).Code);
        Assert.NotNull(without.Project);
    }
}

public class RecoveryTests
{
    private static readonly Project Project = Support.LoadSample("first-steps");

    [Fact]
    public void A_complete_copy_comes_back_and_a_cut_short_one_does_not()
    {
        using var folder = new TempFolder();
        Assert.Null(Recovery.Read(folder.Path));
        var (bigger, id) = ProjectEdit.AddRoom(Project, "Extra", "porch");
        Recovery.Write(folder.Path, bigger);
        Recovery.Write(folder.Path, Project with { Settings = Project.Settings with { Name = "Changed" } });
        var back = Recovery.Read(folder.Path)!;
        Assert.Equal("Changed", back.Settings.Name);
        Assert.DoesNotContain(id, back.Rooms.Keys);
        File.Delete(Path.Combine(folder.Path, ".ggs", "recovery", "complete"));
        Assert.Null(Recovery.Read(folder.Path));
        Recovery.Clear(folder.Path);
        Assert.False(Directory.Exists(Path.Combine(folder.Path, ".ggs", "recovery")));
    }

    [Fact]
    public void Play_from_a_room_starts_at_its_door_or_in_free_space()
    {
        var start = ProjectEdit.StartIn(Project, "pump-hall").Settings.Player;
        var door = Project.Rooms["porch"].Exits[0];
        Assert.Equal(("pump-hall", door.ToX, door.ToY), (start.Room, start.X, start.Y));
        var (alone, id) = ProjectEdit.AddRoom(Project, "Alone", "porch");
        var moved = ProjectEdit.StartIn(alone, id);
        Assert.Equal((1, 1), (moved.Settings.Player.X, moved.Settings.Player.Y));
        Assert.Empty(Validator.Check(moved));
    }

    [Fact]
    public void Rooms_on_the_map_never_share_a_place()
    {
        var project = Project;
        foreach (string name in new[] { "A", "B", "C" }) project = ProjectEdit.AddRoom(project, name, "porch").Project;
        var layout = ProjectEdit.MapLayout(ProjectEdit.Connect(project, "porch", "b"));
        Assert.Equal(5, layout.Values.Distinct().Count());
        Assert.Equal(new(0, 0), layout["porch"]);
        Assert.Equal(1, layout["b"].X);
    }

    [Fact]
    public void Blocking_only_stores_exceptions()
    {
        var room = Project.Rooms["porch"];
        var set = Project.Tilesets[room.Tileset];
        Assert.Same(room, RoomEdit.SetBlocked(room, set, [(0, 0)], true)); // already a wall
        var open = RoomEdit.SetBlocked(room, set, [(0, 0), (5, 5)], false);
        Assert.Equal(1, open.Solid.Count(s => s is not null));
    }

    [Fact]
    public void A_new_room_keeps_a_border_of_large_blocks()
    {
        var p = Support.LoadSample("starters/empty");
        var meadow = p.Rooms["meadow"];
        var (project, id) = ProjectEdit.AddRoom(p, "Clearing", "meadow");
        Assert.Equal(meadow.Tiles, project.Rooms[id].Tiles);

        // The way between them goes through the whole wall, on both sides.
        project = ProjectEdit.Connect(project, "meadow", id);
        Assert.Empty(Validator.Check(project));
        var set = project.Tilesets[meadow.Tileset];
        Assert.All([(19, 8), (18, 8), (19, 9), (18, 9)], c => Assert.False(project.Rooms["meadow"].IsSolid(c.Item1, c.Item2, set)));
        Assert.All([(0, 8), (1, 8), (0, 9), (1, 9)], c => Assert.False(project.Rooms[id].IsSolid(c.Item1, c.Item2, set)));
        Assert.True(project.Rooms[id].IsSolid(1, 10, set));
    }
}
