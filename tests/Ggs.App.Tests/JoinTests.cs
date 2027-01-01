using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>A wall that picks its own corners: made from a selection, painted, cut and undone.</summary>
public class JoinTests
{
    /// <summary>The nine tiles of a block, drawn so that each edge has a light line.</summary>
    private static Project WithBlock(Project p, string id)
    {
        var tiles = new List<Tile>();
        for (int part = 0; part < 9; part++)
        {
            int px = part % 3, py = part / 3;
            tiles.Add(new($"wall-{part}", true, [.. Enumerable.Range(0, 64).Select(i => (i % 8, i / 8)).Select(c =>
                (byte)(px == 0 && c.Item1 < 2 || px == 2 && c.Item1 > 5 || py == 0 && c.Item2 < 2 || py == 2 && c.Item2 > 5 ? 13 : 8))]));
        }
        return p with { Tilesets = p.Tilesets.SetItem(id, p.Tilesets[id] with { Tiles = p.Tilesets[id].Tiles.AddRange(tiles) }) };
    }

    [AvaloniaFact]
    public async Task A_selected_wall_becomes_one_that_joins_itself()
    {
        await using var desk = await Desk.OpenAsync();
        var (studio, rooms) = (desk.Studio, desk.Rooms);
        string set = rooms.Room.Tileset;
        int first = studio.Project.Tilesets[set].Tiles.Length;
        studio.Edit("Draw", p => WithBlock(p, set));
        rooms.Layer = Layer.Tiles;
        studio.Edit("Example", p => p.EditRoom(rooms.RoomId, r => RoomEdit.Paste(r, new(3, 3, [.. Enumerable.Range(first, 9).Select(i => new Cell(i))], [.. new bool?[9]]), 2, 3)));
        int Part(int x, int y) => rooms.Room[x, y].Index - first;

        rooms.Tool = Tool.Select;
        desk.Drag((2, 3), (3, 4)); desk.Settle();
        Assert.DoesNotContain(desk.Window.GetVisualDescendants().OfType<Button>(), b => b.Name == "KeepWall" && b.IsEffectivelyVisible);
        desk.Drag((2, 3), (4, 5)); desk.Settle();
        desk.Click(desk.Get<Button>("KeepWall")); desk.Settle();
        Assert.True(Assert.Single(rooms.Groups).Joins);
        Assert.True(rooms.IsJoining);
        Assert.Equal("Wall, joins itself", rooms.BrushText);
        var name = desk.Get<TextBox>("GroupName");
        name.Text = "Hedge"; desk.Press(Key.Enter);

        // A stroke along the block makes it wider, and a rectangle beside it is one with it.
        desk.Drag((5, 3), (5, 5)); desk.Settle();
        Assert.Equal([0, 1, 1, 2], Enumerable.Range(2, 4).Select(x => Part(x, 3)));
        Assert.Equal([6, 7, 7, 8], Enumerable.Range(2, 4).Select(x => Part(x, 5)));
        rooms.Tool = Tool.Rectangle;
        desk.Drag((9, 8), (14, 12)); desk.Settle();
        Assert.Equal((0, 2, 6, 8, 4), (Part(9, 8), Part(14, 8), Part(9, 12), Part(14, 12), Part(11, 10)));
        desk.Shot("join-wall");

        // A way through it closes its ends, in one step to undo.
        rooms.Tool = Tool.Erase;
        desk.Drag((11, 7), (11, 13)); desk.Settle();
        Assert.Equal((2, 5, 8, 0, 3, 6), (Part(10, 8), Part(10, 10), Part(10, 12), Part(12, 8), Part(12, 10), Part(12, 12)));
        desk.Shot("join-cut");
        desk.Press(Key.Z, RawInputModifiers.Control); desk.Settle();
        Assert.Equal(1, Part(10, 8));

        // Without the tick it is placed whole, as any group.
        rooms.Group = 0; desk.Settle();
        desk.Get<CheckBox>("GroupJoins").IsChecked = false; desk.Settle();
        Assert.False(rooms.Groups[0].Joins);
        Assert.Equal((3, 3), (rooms.Stamp!.Width, rooms.Stamp.Height));
        desk.Press(Key.Z, RawInputModifiers.Control); desk.Settle();
        Assert.True(rooms.Groups[0].Joins && rooms.IsJoining);
    }
}
