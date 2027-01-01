using System.Collections.Immutable;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.Tests;

/// <summary>Walls that pick their own corners and edges from an example.</summary>
public class JoinTests
{
    // Tile 0 is the floor. Letters a to i are a block of three by three, from its top left; the capitals are its inner corners.
    private const string Names = ".abcdefghiABCDx";
    private static Tileset Set(bool solid = true) => new("t.png", "p", 8, [.. Names.Select(c => new Tile(null, solid && c != '.' && c != 'x', [.. new byte[64]]))]);

    private static TileGroup Example(params string[] rows) => new("Wall", rows[0].Length, rows.Length, [.. rows.SelectMany(r => r).Select(c => new Cell(Names.IndexOf(c)))], [.. new bool?[rows.Length * rows[0].Length]]) { Joins = true };
    private static readonly string[] Block = ["abc", "def", "ghi"];

    private static Room Empty(int width, int height) => new() { Name = "R", Tileset = "t", Width = width, Height = height, Tiles = [.. new Cell[width * height]] };
    private static string[] Seen(Room room) => [.. Enumerable.Range(0, room.Height).Select(y => string.Concat(Enumerable.Range(0, room.Width).Select(x => room[x, y] is { FlipX: false } c ? Names[c.Index].ToString() : Names[room[x, y].Index] + "'")))];

    [Fact]
    public void A_block_of_any_size_gets_its_corners_and_edges()
    {
        var wall = new Joining(Example(Block), Set());
        var room = wall.Paint(Empty(8, 6), RoomEdit.Cells(new(1, 1, 5, 4)));
        Assert.Equal(["........", ".abbbc..", ".deeef..", ".deeef..", ".ghhhi..", "........"], Seen(room));
        // More of it joins what is there, in any order of cells.
        room = wall.Paint(room, [(6, 4), (6, 3), (6, 2), (6, 1)]);
        Assert.Equal(["........", ".abbbbc.", ".deeeef.", ".deeeef.", ".ghhhhi.", "........"], Seen(room));
    }

    [Fact]
    public void Inner_corners_are_used_where_the_example_shows_them()
    {
        // A cross has all four inner corners.
        string[] cross = ["..abc..", "..def..", "abDeCbc", "deeeeef", "ghBeAhi", "..def..", "..ghi.."];
        var wall = new Joining(Example(cross), Set());
        var cells = RoomEdit.Cells(new(0, 0, 7, 7)).Where(c => cross[c.Y][c.X] != '.');
        Assert.Equal([".........", .. cross.Select(r => $".{r}."), "........."], Seen(wall.Paint(Empty(9, 9), cells.Select(c => (c.X + 1, c.Y + 1)))));
    }

    [Fact]
    public void Without_inner_corners_the_middle_is_used_and_thin_walls_take_what_is_nearest()
    {
        var wall = new Joining(Example(Block), Set());
        var room = wall.Paint(Empty(9, 9), [.. RoomEdit.Cells(new(1, 4, 7, 3)), .. RoomEdit.Cells(new(1, 1, 3, 3))]);
        Assert.Equal('e', Seen(room)[4][3]);
        var thin = wall.Paint(Empty(9, 3), [(2, 1), (3, 1), (4, 1)]);
        Assert.All(Enumerable.Range(2, 3), x => Assert.True(wall.IsPart(thin[x, 1])));
        Assert.Equal('b', Seen(thin)[1][3]);
    }

    [Fact]
    public void One_side_of_an_example_serves_for_the_other()
    {
        // Only the inner corner at the upper left is drawn. At the upper right it is the same one, mirrored.
        var wall = new Joining(Example("..abc", "..def", "abDef", "deeef", "ghhhi"), Set());
        var room = wall.Paint(Empty(7, 7), [.. RoomEdit.Cells(new(1, 1, 3, 2)), .. RoomEdit.Cells(new(1, 3, 5, 3))]);
        Assert.Equal(new Cell(Names.IndexOf('D'), true), room[3, 3]);
    }

    [Fact]
    public void A_gap_closes_when_part_of_the_wall_is_taken_away()
    {
        var wall = new Joining(Example(Block), Set());
        var full = wall.Paint(Empty(9, 5), RoomEdit.Cells(new(1, 1, 7, 3)));
        var cut = RoomEdit.Paint(full, RoomEdit.Cells(new(4, 0, 1, 5)), new Cell(Names.IndexOf('x')));
        Assert.Equal(["....x....", ".abcxabc.", ".defxdef.", ".ghixghi.", "....x...."], Seen(wall.Mend(full, cut)));
        // Nothing else is touched, such as a piece that someone chose by hand.
        var byHand = RoomEdit.Paint(full, [(2, 2)], new Cell(Names.IndexOf('a')));
        Assert.Same(byHand, wall.Mend(full, byHand));
    }

    [Fact]
    public void The_wall_goes_on_beyond_the_edge_of_the_room()
    {
        var wall = new Joining(Example(Block), Set());
        Assert.Equal(["eef..", "hhi..", "....."], Seen(wall.Paint(Empty(5, 3), RoomEdit.Cells(new(0, 0, 3, 2)))));
    }

    [Fact]
    public void The_walls_round_a_room_can_be_the_example()
    {
        string[] round = ["ehhhe", "f...d", "f...d", "ebbbe"];
        var room = new Joining(Example(round), Set()).Paint(Empty(7, 5), RoomEdit.Cells(new(0, 0, 7, 5)).Where(c => c.X is 0 or 6 || c.Y is 0 or 4));
        Assert.Equal(["ehhhhhe", "f.....d", "f.....d", "f.....d", "ebbbbbe"], Seen(room));
    }

    [Fact]
    public void What_blocks_the_player_comes_along()
    {
        var example = Example(Block) with { Solid = [.. Enumerable.Repeat((bool?)true, 9)] };
        var set = Set(solid: false);
        var room = new Joining(example, set).Paint(Empty(5, 5), RoomEdit.Cells(new(1, 1, 3, 3)));
        Assert.True(room.IsSolid(2, 2, set));
        Assert.False(room.IsSolid(0, 0, set));
    }

    [Fact]
    public void It_is_kept_in_the_files()
    {
        var project = Support.LoadSample("first-steps");
        var tiles = ImmutableArray.CreateRange(Enumerable.Repeat(new Cell(2), 9));
        project = ArtEdit.AddGroup(project, "annex", "Wall", new(3, 3, tiles, [.. new bool?[9]]), joins: true);
        project = ArtEdit.AddGroup(project, "annex", "Small", new(2, 2, [.. tiles.Take(4)], [.. new bool?[4]]), joins: true);
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, project);
        Assert.Equal([true, false], ProjectStore.Load(folder.Path).Project!.Tilesets["annex"].Groups.Select(g => g.Joins));
    }
}
