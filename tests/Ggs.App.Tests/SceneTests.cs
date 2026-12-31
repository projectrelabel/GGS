using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Tiles that move and ready-made events, in the real window.</summary>
public class SceneTests
{
    private static void AddReady(Desk desk, string name)
    {
        var item = ((MenuFlyout)desk.Button("Ready-made event").Flyout!).Items.OfType<MenuItem>().First(i => AutomationProperties.GetName(i) == name);
        item.RaiseEvent(new(MenuItem.ClickEvent));
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task Ready_made_events_are_added_from_a_menu()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.D3, RawInputModifiers.Control);
        desk.Click(desk.Button("Ready-made event"));
        desk.Shot("ready-events-menu");
        desk.Press(Key.Escape);
        AddReady(desk, "A shop");
        var events = desk.Studio.Events;
        Assert.Equal("A shop", events.SheetName);
        Assert.Equal(desk.Rooms.RoomId, events.Sheet!.Room);
        Assert.Contains("\"Shop\"", desk.Get<TextBlock>("AddedNote").Text);
        desk.Shot("ready-events-shop");
        AddReady(desk, "Someone who comes to meet you");
        Assert.Contains("\"Robin\" and \"Meeting\"", desk.Get<TextBlock>("AddedNote").Text);
        desk.Shot("ready-events-scene");
        Assert.Empty(Validator.Check(desk.Studio.Project));
        // It is one step back, with everything it brought.
        desk.Studio.Session!.Undo();
        desk.Settle();
        Assert.DoesNotContain(desk.Rooms.Room.Objects, o => o.Name == "Robin");
        Assert.True(desk.Studio.Project.Events.ContainsKey("a-shop"));
    }

    [AvaloniaFact]
    public async Task A_tile_is_given_pictures_to_move_through()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Click(desk.Button("Draw a new tile"));
        var art = desk.Studio.Art;
        int tile = art.Index;
        desk.Click(desk.Button("Add a picture"));
        desk.Click(desk.Button("Add a picture"));
        Assert.Equal((3, tile + 3), (art.PictureCount, art.Count));
        art.TilePace = 2;
        art.Index = tile + 1;
        art.Colour = 6;
        art.Tool = ArtTool.Fill;
        desk.Settle();
        var canvas = desk.Get<Controls.ArtCanvas>();
        desk.Click(canvas);
        Assert.NotEqual(art.PixelsOf(tile), art.PixelsOf(tile + 1));
        art.Index = tile;
        desk.Settle();
        desk.Shot("moving-tile");
        desk.Click(desk.Button("Remove the last"));
        Assert.Equal((2, tile + 2), (art.PictureCount, art.Count));
        Assert.Equal((2, Pace.Fast), (desk.Studio.Project.Tilesets[art.Id].Tiles[tile].Frames, desk.Studio.Project.Tilesets[art.Id].Tiles[tile].Pace));
        Assert.Empty(Validator.Check(desk.Studio.Project));
    }
}
