using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;

namespace Ggs.App.Tests;

public sealed class TopBarTests
{
    private static MenuItem[] Open(Desk desk, string button)
    {
        var at = desk.Get<Button>(button);
        desk.Click(at); desk.Settle();
        var menu = MenuOf(at);
        Assert.True(menu.IsOpen);
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
        // Being in the menu is not enough: each has to be there to click.
        Assert.NotEmpty(items);
        Assert.All(items.Where(i => i.IsVisible), i => Assert.True(i.IsEffectivelyVisible && i.Bounds.Height > 10, $"{NameOf(i)} does not show"));
        return items;
    }
    private static MenuFlyout MenuOf(Button button) => (MenuFlyout)(button.Flyout ?? Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(button))!;
    private static string NameOf(MenuItem item) => AutomationProperties.GetName(item) ?? item.Header as string ?? "";
    private static void Choose(Desk desk, string button, string name)
    {
        Open(desk, button).Single(i => NameOf(i) == name).RaiseEvent(new(MenuItem.ClickEvent));
        MenuOf(desk.Get<Button>(button)).Hide();
        desk.Settle(); desk.Settle();
    }

    [AvaloniaFact]
    public async Task Back_and_forward_go_through_what_was_open()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        string porch = s.Rooms.RoomId, other = s.Project.Rooms.Keys.First(r => r != porch);
        Assert.False(s.Back.CanExecute());
        s.Rooms.Open(other); desk.Settle();
        s.Section = Section.Sprites; desk.Settle();
        string sprite = s.Art.Id;
        s.Art.Open(s.Project.Tilesets.Keys.First(), true); desk.Settle();
        s.Screens.Open(1); desk.Settle();
        var seen = s.Places.Here;

        desk.Click(desk.Get<Button>("BackButton")); desk.Settle();
        Assert.Equal(new Place(Section.Sprites, "Set of tiles", s.Project.Tilesets.Keys.First()), s.Places.Here);
        desk.Press(Key.Left, RawInputModifiers.Alt); desk.Settle();
        Assert.Equal(new Place(Section.Sprites, "Sprite", sprite), s.Places.Here);
        desk.Window.MouseDown(new(700, 500), MouseButton.XButton1); desk.Window.MouseUp(new(700, 500), MouseButton.XButton1); desk.Settle(); desk.Settle();
        Assert.Equal(new Place(Section.Rooms, "Room", other), s.Places.Here);
        desk.Click(desk.Get<Button>("BackButton")); desk.Settle();
        Assert.Equal(porch, s.Rooms.RoomId);
        Assert.False(s.Back.CanExecute());
        for (int i = 0; i < 4; i++) { Assert.True(s.Forward.CanExecute()); desk.Click(desk.Get<Button>("ForwardButton")); desk.Settle(); }
        Assert.Equal(seen, s.Places.Here);
        Assert.False(s.Forward.CanExecute());

        // Going somewhere else ends the way forward.
        s.Back.Execute(); desk.Settle();
        s.Section = Section.Music; desk.Settle(); desk.Settle();
        Assert.False(s.Forward.CanExecute());
    }

    /// <summary>As after Ctrl+2, when what had the focus is gone with its section. Alt by itself comes first, as on a real keyboard.</summary>
    [AvaloniaFact]
    public async Task The_keys_for_back_and_forward_work_with_nothing_focused()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Click(desk.Get<RoomCanvas>("Canvas")); desk.Settle();
        desk.Press(Key.D2, RawInputModifiers.Control); desk.Settle(); desk.Settle();
        void Alt(Key key)
        {
            desk.Window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            desk.Window.KeyPress(key, RawInputModifiers.Alt, key == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight, null);
            desk.Window.KeyRelease(key, RawInputModifiers.Alt, key == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight, null);
            desk.Window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            desk.Settle(); desk.Settle();
        }
        Alt(Key.Left);
        Assert.Equal(Section.Rooms, desk.Studio.Section);
        Alt(Key.Right);
        Assert.Equal(Section.Sprites, desk.Studio.Section);
    }

    [AvaloniaFact]
    public async Task A_room_that_was_deleted_is_passed_over()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        string first = s.Rooms.RoomId;
        s.Rooms.AddRoom(); desk.Settle(); desk.Settle();
        string added = s.Rooms.RoomId;
        Assert.NotEqual(first, added);
        s.Section = Section.Events; desk.Settle(); desk.Settle();
        s.Undo.Execute(); desk.Settle(); desk.Settle();
        Assert.DoesNotContain(added, s.Project.Rooms.Keys);
        s.Back.Execute(); desk.Settle(); desk.Settle();
        Assert.Equal(new Place(Section.Rooms, "Room", first), s.Places.Here);
    }

    [AvaloniaFact]
    public async Task The_name_of_what_is_open_lists_the_rest()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        var rooms = Open(desk, "PlaceButton");
        desk.Shot("top-places");
        Assert.Equal(s.Project.Rooms.Values.Select(r => r.Name), rooms.Select(NameOf));
        Assert.Equal(s.Rooms.RoomName, NameOf(rooms.Single(r => r.IsChecked)));
        MenuOf(desk.Get<Button>("PlaceButton")).Hide(); desk.Settle();
        var other = s.Project.Rooms.First(r => r.Key != s.Rooms.RoomId);
        Choose(desk, "PlaceButton", other.Value.Name);
        Assert.Equal(other.Key, s.Rooms.RoomId);
        foreach (var section in new[] { Section.Sprites, Section.Screens, Section.Code })
        {
            s.Section = section; desk.Settle(); desk.Settle();
            var (last, name) = s.Places.In(section)[^1];
            Choose(desk, "PlaceButton", name);
            Assert.Equal(last, s.Places.Here);
        }
        s.Section = Section.Build; desk.Settle(); desk.Settle();
        Assert.False(desk.Get<Button>("PlaceButton").IsHitTestVisible);
    }

    [AvaloniaFact]
    public async Task Save_tells_whether_there_is_anything_to_save()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Window.Width = 1440; desk.Settle();
        string Words() => desk.Get<TextBlock>("SaveWords").Text!;
        Assert.Equal("Saved", Words());
        desk.Studio.Edit("Rename", p => p with { Settings = p.Settings with { Author = "Someone" } }); desk.Settle();
        Assert.Equal("Save", Words());
        desk.Shot("top-unsaved");
        desk.Click(desk.Get<Button>("SaveButton"));
        await desk.WaitAsync(() => Words() == "Saved", "the project to be saved");
        Assert.False(desk.Studio.Session!.IsChanged);
    }

    [AvaloniaFact]
    public async Task Problems_are_counted_and_lead_to_their_cause()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        Assert.False(desk.Window.FindControl<Button>("ProblemsButton")!.IsVisible);
        string room = s.Project.Rooms.Keys.First(r => r != s.Rooms.RoomId);
        s.Edit("Break an exit", p => p with { Rooms = p.Rooms.SetItem(room, p.Rooms[room] with { Exits = [.. p.Rooms[room].Exits.Select(e => e with { To = "nowhere" })] }) });
        s.Section = Section.Music;
        await desk.WaitAsync(() => !s.AllProblems.IsEmpty, "the problem"); desk.Settle();
        Assert.Equal($"{s.AllProblems.Length}", desk.Get<TextBlock>("ProblemsCount").Text);
        var button = desk.Get<Button>("ProblemsButton");
        desk.Click(button); desk.Settle();
        desk.Shot("top-problems");
        var row = ((StackPanel)((ScrollViewer)((Flyout)button.Flyout!).Content!).Content!).Children.OfType<ProblemRow>().First();
        ((Button)row.Content!).RaiseEvent(new(Button.ClickEvent)); desk.Settle(); desk.Settle();
        Assert.Equal((Section.Rooms, room), (s.Section, s.Rooms.RoomId));
        Assert.False(button.Flyout.IsOpen);
    }

    [AvaloniaFact]
    public async Task Play_has_other_ways_beside_it_and_help_is_one_click_away()
    {
        await using var desk = await Desk.OpenAsync();
        var ways = Open(desk, "PlayMore");
        desk.Shot("top-play");
        Assert.Equal(["Play from the start", "Play from this room", "Play from a spot you click", "Play on both consoles", "Build ROM", "Measure the speed of every room", "Export the game"], ways.Select(NameOf));
        Assert.All(ways, w => Assert.True(w.Command!.CanExecute(null)));
        desk.Get<Button>("PlayMore").Flyout!.Hide(); desk.Settle();
        Assert.Contains("Keyboard shortcuts", Open(desk, "HelpButton").Select(NameOf));
        desk.Shot("top-help");
        desk.Get<Button>("HelpButton").Flyout!.Hide(); desk.Settle();
        Assert.Contains("Recent projects", Open(desk, "ProjectButton").Select(NameOf));
        desk.Shot("top-project");
    }

    [AvaloniaFact]
    public async Task The_search_finds_everything_that_can_be_opened()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        foreach (var section in Enum.GetValues<Section>())
            foreach (var (place, name) in s.Places.In(section))
            {
                var search = new SearchDialog(s) { Query = name };
                var found = search.Results.FirstOrDefault(r => r.Title == name && r.Kind == place.Kind);
                Assert.True(found is not null, $"{place.Kind} {name}");
                await found.Open();
                Assert.Equal(place, s.Places.Here);
            }
        var kind = s.Project.Objects.First();
        await new SearchDialog(s) { Query = kind.Value.Name }.Results.First(r => r.Kind == "Kind of object").Open();
        Assert.Equal((Section.Rooms, Layer.Objects), (s.Section, s.Rooms.Layer));
    }

    /// <summary>At any width, with the most that can be in it, everything in the bar is whole.</summary>
    [AvaloniaTheory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(150, true)]
    [InlineData(200, false)]
    [InlineData(200, true)]
    public async Task Nothing_is_cut_off_at_any_width(int scale, bool full)
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = scale, updates: new FakeUpdates { Newer = full ? "9.9.9" : null });
        if (full)
        {
            await desk.Studio.Updates.StartAsync();
            desk.Studio.Edit("Rename", p => p with { Settings = p.Settings with { Name = "The very long tale of the lighthouse" }, Rooms = p.Rooms.ToImmutableDictionary(r => r.Key, r => r.Value with { Name = "The room with the longest name in the house" }) is var all ? p.Rooms.SetItems(all) : p.Rooms });
        }
        desk.Window.Height = 900;
        for (int width = scale == 200 ? 1440 : scale == 150 ? 1280 : 900; width <= 1920; width += 60)
        {
            desk.Window.Width = width; desk.Settle(); desk.Settle();
            if (width is 900 or 1440 or 1920 || width == 1280) desk.Shot($"top-{scale}-{width}{(full ? "-full" : "")}");
            var header = desk.Window.FindControl<Grid>("Header")!;
            var shown = header.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox && c.IsEffectivelyVisible && c.TemplatedParent is null).Select(c => (c.Name, Place: new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(header)!.Value), Whole: c.DesiredSize.Width <= c.Bounds.Width + c.Margin.Left + c.Margin.Right + 0.5)).OrderBy(c => c.Place.X).ToList();
            Assert.Contains(shown, c => c.Name == "PlayButton");
            Assert.All(shown, c => Assert.True(c.Whole && c.Place.X >= 0 && c.Place.Right <= header.Bounds.Width + 0.5, $"{c.Name} at {c.Place} in {header.Bounds.Width}, window {width}"));
            foreach (var (a, b) in shown.Zip(shown.Skip(1))) Assert.True(b.Place.X >= a.Place.Right - 0.5, $"{a.Name} {a.Place} meets {b.Name} {b.Place}, window {width}");
        }
    }
}
