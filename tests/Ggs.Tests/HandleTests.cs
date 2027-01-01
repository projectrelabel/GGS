using System.Collections.Immutable;
using System.Diagnostics;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.Tests;

/// <summary>The history of changes, groups of tiles, and finding where something is used.</summary>
public class HandleTests
{
    private static readonly Project Start = Support.LoadSample("first-steps");
    private static readonly Project Fair = Support.LoadSample("clockwork-fair");
    private static Project Rename(Project p, string name) => p with { Settings = p.Settings with { Name = name } };

    [Fact]
    public void History_lists_every_change_with_the_project_before_and_after_it()
    {
        var s = new EditSession(Start);
        Assert.Empty(s.History);
        foreach (string n in new[] { "a", "b", "c", "d" }) s.Apply("Name it " + n, p => Rename(p, n));
        s.Undo(); s.Undo();
        Assert.Equal(["Name it a", "Name it b", "Name it c", "Name it d"], s.History.Select(h => h.Label));
        Assert.Equal(2, s.Done);
        Assert.Equal(["a", "b", "c", "d"], s.History.Select(h => h.After.Settings.Name));
        Assert.Same(Start, s.History[0].Before);
        Assert.All(s.History.Zip(s.History.Skip(1)), pair => Assert.Same(pair.First.After, pair.Second.Before));
    }

    [Fact]
    public void Going_to_a_point_is_the_same_as_undoing_or_redoing_to_it_but_told_once()
    {
        var s = new EditSession(Start);
        foreach (string n in new[] { "a", "b", "c", "d" }) s.Apply(n, p => Rename(p, n));
        var states = s.History.Select(h => h.After).Prepend(Start).ToArray();
        int told = 0;
        s.Changed += _ => told++;
        foreach (int to in new[] { 1, 4, 0, 3, 2 })
        {
            told = 0;
            s.GoTo(to);
            Assert.Same(states[to], s.Project);
            Assert.Equal(to, s.Done);
            Assert.Equal(4, s.History.Length);
            Assert.Equal(1, told);
        }
        s.GoTo(2);
        Assert.Equal(1, told); // already there
        s.Undo(); Assert.Same(states[1], s.Project);
        s.Redo(); s.Redo(); Assert.Same(states[3], s.Project);
        s.GoTo(99); Assert.Same(states[4], s.Project);
        s.GoTo(1);
        s.Apply("new", p => Rename(p, "new")); // what came after is gone, as with undo
        Assert.Equal(["a", "new"], s.History.Select(h => h.Label));
    }

    [Fact]
    public void A_stroke_that_is_not_finished_is_in_the_history_too()
    {
        var s = new EditSession(Start);
        s.BeginGroup("Paint");
        Assert.Empty(s.History);
        s.Apply("x", p => Rename(p, "1"));
        Assert.Equal(1, s.Done);
        s.GoTo(0);
        Assert.Same(Start, s.Project);
        Assert.Equal("Paint", Assert.Single(s.History).Label);
    }

    [Fact]
    public void A_change_is_told_by_the_name_of_what_it_changed()
    {
        string room = Fair.Rooms.Keys.First(), sprite = Fair.Sprites.Keys.First();
        Assert.Equal(Fair.Rooms[room].Name, Uses.Changed(Fair, Fair.EditRoom(room, r => r with { Music = Room.Silence })));
        Assert.Equal(sprite, Uses.Changed(Fair, Fair.EditSprite(sprite, s => s with { Frames = s.Frames.Add(s.Frames[0]) })));
        Assert.Null(Uses.Changed(Fair, Rename(Fair, "x")));
        Assert.Null(Uses.Changed(Fair, Fair));
    }

    // ---- Groups of tiles

    private static (Project Project, string Set, string Room) WithGroup(string name = "Corner")
    {
        string room = Start.Settings.Player.Room, set = Start.Rooms[room].Tileset;
        var stamp = RoomEdit.Flip(RoomEdit.Copy(RoomEdit.SetSolid(Start.Rooms[room], [(1, 0)], false), new(0, 0, 3, 2)), true);
        return (ArtEdit.AddGroup(Start, set, name, stamp), set, room);
    }

    [Fact]
    public void A_group_is_saved_with_its_set_and_read_back_the_same()
    {
        var (p, set, _) = WithGroup();
        p = ArtEdit.AddGroup(p, set, "Corner", new(1, 1, [new(1)], [null]));
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, p);
        var back = ProjectStore.Load(folder.Path);
        Assert.Empty(back.Diagnostics);
        var (was, now) = (p.Tilesets[set].Groups, back.Project!.Tilesets[set].Groups);
        Assert.Equal(["Corner", "Corner 2"], now.Select(g => g.Name));
        foreach (var (a, b) in was.Zip(now))
        {
            Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
            Assert.Equal(a.Tiles.AsEnumerable(), b.Tiles);
            Assert.Equal(a.Solid.AsEnumerable(), b.Solid);
        }
        Assert.Contains(false, now[0].Solid);
        // A set without groups is written as it always was.
        Assert.DoesNotContain("groups", System.Text.Encoding.UTF8.GetString(ProjectStore.ToFiles(Start)[$"tiles/{set}.json"]));
    }

    [Theory]
    [InlineData("\"tiles\": [\"floor wall\", \"floor\"]", "same length")]
    [InlineData("\"tiles\": []", "same length")]
    [InlineData("\"tiles\": [\"floor nowhere\"]", "\"nowhere\"")]
    [InlineData("\"tiles\": [\"floor wall\"], \"solid\": [\"#\"]", "same length")]
    public void A_group_that_makes_no_sense_is_a_plain_problem(string json, string says)
    {
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, Start);
        string file = Directory.GetFiles(Path.Combine(folder.Path, "tiles"), "*.json")[0];
        File.WriteAllText(file, File.ReadAllText(file).TrimEnd().TrimEnd('}').TrimEnd() + $",\n  \"groups\": [{{ \"name\": \"Tree\", {json} }}]\n}}\n");
        var problem = Assert.Single(ProjectStore.Load(folder.Path).Diagnostics, d => d.Code == "GGS039");
        Assert.Contains(says, problem.Message);
    }

    [Fact]
    public void Groups_keep_their_pictures_when_tiles_come_and_go()
    {
        var (p, set, _) = WithGroup();
        ImmutableArray<byte>[] Look(Project q) => [.. q.Tilesets[set].Groups[0].Tiles.Select(c => q.Tilesets[set].Tiles[c.Index].Pixels)];
        var before = Look(p);
        int unused = Enumerable.Range(0, p.Tilesets[set].Tiles.Length).First(i => p.Tilesets[set].Groups[0].Tiles.All(c => c.Index != i));
        Assert.Equal(before, Look(ArtEdit.RemoveTile(p, set, unused)));
        int used = p.Tilesets[set].Groups[0].Tiles.Max(c => c.Index);
        var gone = ArtEdit.RemoveTile(p, set, used);
        Assert.All(gone.Tilesets[set].Groups[0].Tiles, c => Assert.InRange(c.Index, 0, gone.Tilesets[set].Tiles.Length - 1));
        var renamed = ArtEdit.RenameGroup(ArtEdit.AddGroup(p, set, "House", new(1, 1, [default], [null])), set, 1, "Corner");
        Assert.Equal("Corner 2", renamed.Tilesets[set].Groups[1].Name);
        Assert.Same(renamed, ArtEdit.RenameGroup(renamed, set, 1, "  "));
        Assert.Equal("Corner 2", Assert.Single(ArtEdit.RemoveGroup(renamed, set, 0).Tilesets[set].Groups).Name);
    }

    [Fact]
    public void Groups_add_nothing_to_the_game()
    {
        var (p, _, _) = WithGroup();
        Assert.DoesNotContain(Validator.Check(p), d => d.Severity == Severity.Error);
        Assert.Equal(Budget.Measure(Start, Target.GameGear), Budget.Measure(p, Target.GameGear));
    }

    // ---- Where something is used

    [Fact]
    public void Uses_agree_with_what_may_be_deleted()
    {
        foreach (var p in new[] { Start, Fair, Support.LoadSample("tidewick-annex") })
        {
            foreach (string s in p.Sprites.Keys) Assert.Equal(ArtEdit.UserOf(p, s) is null, Uses.Of(p, Sought.Sprite, s).IsEmpty);
            foreach (string k in p.Objects.Keys) Assert.Equal(ProjectEdit.IsKindUnused(p, k), !Uses.Of(p, Sought.Kind, k).Any(u => u.Place != UsePlace.Code));
            foreach (string s in p.Sounds.Keys) Assert.Equal(SongEdit.CountUses(p, s, false) == 0, !Uses.Of(p, Sought.Sound, s).Any(u => u.Place != UsePlace.Code));
            foreach (string s in p.Songs.Keys) Assert.Equal(SongEdit.CountUses(p, s, true) == 0, !Uses.Of(p, Sought.Song, s).Any(u => u.Place != UsePlace.Code));
            foreach (var v in p.Variables) if (ProjectEdit.CountVariableUses(p, v.Name) > 0) Assert.NotEmpty(Uses.Of(p, Sought.Variable, v.Name));
            foreach (var (id, set) in p.Tilesets)
                for (int i = 0; i < set.Tiles.Length; i++) Assert.Equal(ArtEdit.CountUses(p, id, i) == 0, !Uses.Of(p, Sought.Tile, id, i).Any(u => u.Place == UsePlace.Event || u.Place == UsePlace.Room && u.Name == p.Rooms[u.Id].Name));
        }
    }

    [Fact]
    public void Every_use_says_where_it_is_and_points_at_something_that_exists()
    {
        var p = Fair;
        var all = p.Sprites.Keys.SelectMany(s => Uses.Of(p, Sought.Sprite, s)).Concat(p.Objects.Keys.SelectMany(s => Uses.Of(p, Sought.Kind, s)))
            .Concat(p.Sounds.Keys.SelectMany(s => Uses.Of(p, Sought.Sound, s))).Concat(p.Rooms.Keys.SelectMany(s => Uses.Of(p, Sought.Room, s))).ToArray();
        Assert.All(all, u => { Assert.NotEmpty(u.Name); Assert.NotEmpty(u.How); Assert.DoesNotContain("...", u.How); });
        Assert.All(all.Where(u => u.Place == UsePlace.Event), u => Assert.InRange(u.Index, -1, p.Events[u.Id].Rules.Length - 1));
        Assert.All(all.Where(u => u.Place == UsePlace.Room), u => Assert.InRange(u.Index, -1, p.Rooms[u.Id].Objects.Length - 1));
        Assert.Contains(all, u => u.Place == UsePlace.Event);
        Assert.Contains(all, u => u.Place == UsePlace.Room);
    }

    [Fact]
    public void Code_that_names_something_counts_as_a_use()
    {
        string kind = Fair.Objects.Keys.First();
        string word = "KIND_" + kind.ToUpperInvariant().Replace('-', '_');
        Project With(string code) => Fair with { Scripts = Fair.Scripts.SetItem("mine", code) };
        Assert.Contains(Uses.Of(With($"x = {word};"), Sought.Kind, kind), u => u is { Place: UsePlace.Code, Name: "mine.c" });
        Assert.DoesNotContain(Uses.Of(With($"x = {word}S;"), Sought.Kind, kind), u => u.Name == "mine.c");
    }

    [Fact]
    public void Looking_for_uses_is_quick()
    {
        var clock = Stopwatch.StartNew();
        foreach (string s in Fair.Sprites.Keys) _ = Uses.Of(Fair, Sought.Sprite, s);
        Assert.True(clock.ElapsedMilliseconds < 500, $"{clock.ElapsedMilliseconds} ms for every sprite");
    }
}
