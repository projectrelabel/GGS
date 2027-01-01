using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Long levels in the editor, trying jumps, the keyboard sheet, hiding the panels, and the speed of every room.</summary>
public class LevelTests
{
    private static async Task<Desk> LongAsync(int width = 200)
    {
        var desk = await Desk.OpenAsync();
        desk.Rooms.ViewIndex = 1; desk.Settle();
        desk.Rooms.RoomWidth = width; desk.Settle(); desk.Settle();
        int floor = desk.Rooms.Tileset.Tiles.ToList().FindIndex(t => t.Solid), air = desk.Rooms.Tileset.Tiles.ToList().FindIndex(t => !t.Solid);
        desk.Studio.Edit("x", p => p.EditRoom(desk.Rooms.RoomId, r => r with
        {
            Tiles = [.. Enumerable.Range(0, r.Width * r.Height).Select(i => new Cell(i / r.Width >= r.Height - 2 || i / r.Width == r.Height - 5 && i % r.Width % 20 < 5 ? floor : air))],
            Objects = [], Triggers = [], Exits = [], Solid = [],
        }));
        desk.Settle(); desk.Settle();
        return desk;
    }

    [AvaloniaFact]
    public async Task A_long_level_has_a_strip_that_goes_anywhere_in_it()
    {
        await using var desk = await LongAsync();
        Assert.Equal(200, desk.Rooms.Room.Width);
        var strip = desk.Get<LevelStrip>();
        Assert.True(strip.Bounds.Height >= 24);
        Assert.InRange(desk.Canvas.Seen.X, -40, 8);
        desk.Shot("level-start");
        desk.Click(strip, new(strip.Bounds.Width * 0.5, strip.Bounds.Height / 2));
        Assert.InRange(desk.Canvas.Seen.Center.X, 780, 820);
        desk.Shot("level-middle");
        strip.Focus();
        desk.Press(Key.End); desk.Settle();
        Assert.True(desk.Canvas.Seen.Right >= 1600 - 1);
        desk.Press(Key.Home); desk.Settle();
        desk.Canvas.Focus();
        desk.Press(Key.PageDown); desk.Settle();
        Assert.True(desk.Canvas.Seen.X > 100);

        // Painting works in a part that was scrolled to.
        desk.Click(strip, new(strip.Bounds.Width * 0.75, strip.Bounds.Height / 2));
        int x = (int)desk.Canvas.Seen.Center.X / 8;
        desk.Rooms.Tool = Tool.Paint;
        desk.Rooms.Brush = new(desk.Rooms.Tileset.Tiles.ToList().FindIndex(t => t.Solid));
        desk.Drag((x, 2), (x + 3, 2));
        Assert.Equal(desk.Rooms.Brush.Index, desk.Rooms.Room[x + 2, 2].Index);

        // It stops drawing when nothing changes.
        int drawn = 0;
        desk.Canvas.Drawn += () => drawn++;
        for (int i = 0; i < 10; i++) desk.Settle();
        Assert.True(drawn <= 2, $"drawn {drawn} times");

        desk.Studio.Section = Section.Sprites; desk.Settle();
        desk.Shot("level-sprites"); // the map below shows its picture
        desk.Studio.Section = Section.Rooms; desk.Settle();
        desk.Rooms.ShowMap = true; desk.Settle(); desk.Settle();
        desk.Shot("level-map");
    }

    [AvaloniaFact]
    public async Task A_long_level_cannot_be_turned_to_be_seen_from_above()
    {
        await using var desk = await LongAsync(100);
        desk.Rooms.ViewIndex = 0; desk.Settle();
        Assert.True(desk.Rooms.Room.Side);
        desk.Rooms.RoomWidth = 30; desk.Settle(); desk.Settle();
        Assert.DoesNotContain(desk.Window.GetVisualDescendants().OfType<LevelStrip>(), s => s.IsEffectivelyVisible);
        desk.Rooms.ViewIndex = 0; desk.Settle();
        Assert.False(desk.Rooms.Room.Side);
        desk.Rooms.RoomWidth = 100; desk.Settle();
        Assert.Equal(32, desk.Rooms.Room.Width);
    }

    [AvaloniaFact]
    public async Task The_editor_shows_where_the_player_can_jump_to()
    {
        await using var desk = await LongAsync(60);
        var button = desk.Get<Avalonia.Controls.Primitives.ToggleButton>("JumpsButton");
        desk.Click(button);
        Assert.True(desk.Rooms.ShowsJumps);
        desk.Window.MouseMove(desk.At(desk.Canvas, desk.Canvas.CentreOf(9, desk.Rooms.Room.Height - 4)));
        desk.Settle();
        Assert.Contains("high", desk.Canvas.CursorText);
        desk.Shot("level-jumps");
        desk.Canvas.Focus();
        desk.Press(Key.J); desk.Settle();
        Assert.False(desk.Rooms.ShowsJumps);
        Assert.DoesNotContain("high", desk.Canvas.CursorText);
        desk.Rooms.RoomWidth = 30; desk.Rooms.ViewIndex = 0; desk.Settle();
        Assert.False(button.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task A_checkpoint_is_ready_made()
    {
        await using var desk = await LongAsync(60);
        desk.Studio.Edit("x", p => ReadyKind.All.First(r => r.Name == "Checkpoint").AddTo(p).Project);
        string id = desk.Studio.Project.Objects.First(o => o.Value.Touch == TouchAction.Checkpoint).Key;
        desk.Rooms.Layer = Layer.Objects;
        desk.Studio.Edit("x", p => p.EditRoom(desk.Rooms.RoomId, r => r with { Objects = [new("flag-1", id, 12, r.Height - 4), new("flag-2", desk.Studio.Project.Objects[id].Leaves!, 15, r.Height - 4)] }));
        desk.Rooms.Chosen = new(Thing.Object, 0); desk.Settle(); desk.Settle();
        Assert.True(desk.Rooms.KindIsCheckpoint);
        Assert.Contains("Raised flag", desk.Rooms.LeavesNames[desk.Rooms.KindLeaves]);
        desk.Shot("level-checkpoint");
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
        // Another kind can become one, and it counts nothing.
        desk.Rooms.KindTouch = (int)TouchAction.Collect; desk.Settle();
        desk.Rooms.KindTouch = (int)TouchAction.Checkpoint; desk.Settle();
        Assert.False(desk.Rooms.KindSolid);
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
    }

    [AvaloniaFact]
    public async Task One_key_hides_the_panels_and_brings_them_back()
    {
        await using var desk = await Desk.OpenAsync();
        var canvas = desk.Canvas;
        bool Side() => desk.Window.GetVisualDescendants().OfType<Inspector>().Any(i => i.IsEffectivelyVisible);
        var size = canvas.Bounds.Size;
        Assert.True(Side());
        desk.Press(Key.F11); desk.Settle(); desk.Settle();
        Assert.False(Side());
        Assert.True(canvas.Bounds.Width > size.Width + 300 && canvas.Bounds.Height > size.Height + 100, $"{canvas.Bounds.Size} after {size}");
        Assert.Same(canvas, desk.Canvas);
        desk.Shot("panels-hidden");
        desk.Studio.Section = Section.Sprites; desk.Settle(); desk.Settle();
        Assert.False(Side());
        desk.Studio.Section = Section.Rooms; desk.Settle(); desk.Settle();
        desk.Click(desk.Get<Avalonia.Controls.Primitives.ToggleButton>("PanelsButton")); desk.Settle(); desk.Settle();
        Assert.True(Side());
        Assert.Same(canvas, desk.Canvas);
        Assert.Equal(size.Width, canvas.Bounds.Width, 3.0);
        Assert.Equal(size.Height, canvas.Bounds.Height, 3.0);
        desk.Shot("panels-back");
        // Twice more, and through a reset.
        for (int i = 0; i < 4; i++) { desk.Press(Key.F11); desk.Settle(); desk.Settle(); }
        Assert.Equal(size.Width, canvas.Bounds.Width, 3.0);
        desk.Press(Key.F11); desk.Settle();
        new PreferencesDialog(desk.Studio).ResetLayoutCommand.Execute(null); desk.Settle(); desk.Settle();
        Assert.False(desk.Studio.PanelsHidden);
        Assert.True(Side());
    }

    [AvaloniaFact]
    public async Task The_sheet_tells_every_key()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.F1, RawInputModifiers.Shift); desk.Settle(); desk.Settle();
        var view = desk.Get<ShortcutsView>();
        var sheet = (ShortcutsDialog)view.DataContext!;
        Assert.Equal(desk.Studio.Commands.Count(c => c.Key is not null), sheet.Everywhere.Lines.Length);
        Assert.Equal("In a room", sheet.Sections[0].Title);
        Assert.Contains(sheet.Sections[^1].Lines, l => l is { Does: "Button 1", Keys: "Z" });
        // No two commands share a key.
        Assert.Equal(sheet.Everywhere.Lines.Length, sheet.Everywhere.Lines.Select(l => l.Keys).Distinct().Count());
        desk.Shot("keys-sheet");
        desk.Press(Key.Escape); desk.Settle(); desk.Settle();
        Assert.Empty(desk.Window.GetVisualDescendants().OfType<ShortcutsView>());
    }

    [AvaloniaFact]
    public async Task Every_room_is_measured_and_shown_with_the_fullest_first()
    {
        await using var desk = await Desk.OpenAsync();
        var studio = desk.Studio;
        studio.Section = Section.Build; desk.Settle(); desk.Settle();
        desk.Click(desk.Get<Button>("MeasureButton"));
        await desk.WaitAsync(() => !studio.Speed.IsMeasuring && studio.Speed.Note.Length > 0, "the speed", 90);
        Assert.Equal(studio.Project.Rooms.Count, studio.Speed.Lines.Length);
        Assert.All(studio.Speed.Lines, l => Assert.InRange(l.Most, 3, 80));
        Assert.Contains("keeps up", studio.Speed.Note);
        desk.Shot("speed");
        studio.Edit("x", p => p.EditRoom(studio.Rooms.RoomId, r => r with { Name = "Another" })); desk.Settle();
        Assert.Contains("changed", studio.Speed.Note);
    }
}
