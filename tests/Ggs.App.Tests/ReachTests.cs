using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

/// <summary>Goes through the whole window and presses everything, as someone would who has just got it: each menu, list and question mark must show what it holds.</summary>
public sealed class ReachTests
{
    internal static List<T> All<T>(Visual within) where T : Visual => [.. within.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible)];
    private static string NameOf(Control c) => AutomationProperties.GetName(c) is { Length: > 0 } said ? said : (c as ContentControl)?.Content as string ?? (c as HeaderedItemsControl)?.Header as string ?? ((c as HeaderedItemsControl)?.Header as TextBlock)?.Text ?? c.Name ?? c.GetType().Name;
    private static string Problem(Control c, Window window) => !c.IsEffectivelyVisible ? "is not shown" : c.Bounds.Height < 8 || c.Bounds.Width < 8 ? $"is only {c.Bounds.Size} large" : TopLevel.GetTopLevel(c) is null ? "is in no window" : "";

    /// <summary>What is wrong with a menu or a panel that has just been opened.</summary>
    private static IEnumerable<string> Look(FlyoutBase? flyout, Window window)
    {
        if (flyout is not { IsOpen: true }) { yield return "did not open"; yield break; }
        if (flyout is MenuFlyout menu)
        {
            var items = menu.Items.OfType<MenuItem>().Where(i => i.IsVisible).ToList();
            if (items.Count == 0) yield return "is empty";
            foreach (var item in items)
                if (Problem(item, window) is { Length: > 0 } wrong) yield return $"\"{NameOf(item)}\" {wrong}";
        }
        else if (flyout is Flyout { Content: Control inside })
        {
            if (Problem(inside, window) is { Length: > 0 } wrong) yield return wrong;
            else if (!All<TextBlock>(inside).Append(inside as TextBlock).Any(t => t is { Text.Length: > 0, Bounds.Height: > 8 }) && All<Button>(inside).Count == 0) yield return "has nothing in it";
            else if (inside.Bounds.Height > window.Bounds.Height) yield return $"is higher than the window, {inside.Bounds.Height}";
        }
    }

    [AvaloniaFact] public Task Every_menu_shows_in_a_large_window() => OpenAll(1440, 900, 100, LookChoice.Dark);
    [AvaloniaFact] public Task Every_menu_shows_in_the_smallest_window() => OpenAll(900, 600, 100, LookChoice.Light);
    [AvaloniaFact] public Task Every_menu_shows_with_larger_text() => OpenAll(1280, 680, 150, LookChoice.Glass);
    [AvaloniaFact] public Task Every_menu_shows_with_the_largest_text() => OpenAll(1440, 900, 200, LookChoice.Contrast);

    private static async Task OpenAll(int width, int height, int scale, LookChoice look)
    {
        await using var desk = await FolderTests.Fair(width, height, scale, look);
        var s = desk.Studio;
        var found = new List<string>();
        int opened = 0;
        // Something to take back, so that undo and the history have something in them.
        s.Edit("Rename", p => p.EditRoom(s.Rooms.RoomId, r => r with { Name = r.Name + "s" }));
        foreach (var section in Enum.GetValues<Section>())
        {
            s.Section = section; desk.Settle(); desk.Settle();
            foreach (string side in (string[])["", "LeftTab", "RightTab"])
            {
                if (side.Length > 0)
                {
                    if (desk.Window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == side && b.IsEffectivelyVisible) is not { } tab) continue;
                    if (All<Border>(desk.Window).All(b => b.Name != side.Replace("Tab", "Drawer"))) desk.Click(tab);
                    desk.Settle();
                }
                var root = side.Length == 0 ? (Visual)desk.Window : All<Border>(desk.Window).First(b => b.Name == side.Replace("Tab", "Drawer"));
                foreach (var button in All<Button>(root).Where(b => b.IsEffectivelyEnabled && b.Focusable && (b.Flyout ?? FlyoutBase.GetAttachedFlyout(b)) is not null).ToList())
                {
                    if (!button.IsEffectivelyVisible) continue;
                    string name = $"{section} {side}: \"{NameOf(button)}\"";
                    button.BringIntoView(); desk.Settle();
                    button.Focus();
                    desk.Press(Key.Enter); desk.Settle(); // works for what is below the edge of a panel, too
                    var flyout = button.Flyout ?? FlyoutBase.GetAttachedFlyout(button);
                    var wrong = Look(flyout, desk.Window).ToList();
                    found.AddRange(wrong.Select(w => $"{name} {w}"));
                    opened++;
                    flyout?.Hide(); desk.Settle();
                }
                foreach (var box in All<ComboBox>(root).Where(b => b.IsEffectivelyEnabled).ToList())
                {
                    if (!box.IsEffectivelyVisible) continue;
                    box.BringIntoView();
                    box.IsDropDownOpen = true; desk.Settle(); desk.Settle();
                    var rows = Enumerable.Range(0, box.ItemCount).Select(box.ContainerFromIndex).OfType<Control>().ToList();
                    if (rows.Count == 0) found.Add($"{section} {side}: the list \"{NameOf(box)}\" is empty");
                    else if (rows.All(r => Problem(r, desk.Window).Length > 0)) found.Add($"{section} {side}: the list \"{NameOf(box)}\" does not show");
                    opened++;
                    box.IsDropDownOpen = false; desk.Settle();
                }
                foreach (var place in All<Control>(root).Where(c => c.ContextFlyout is MenuFlyout).ToList())
                {
                    place.ContextFlyout!.ShowAt(place); desk.Settle();
                    found.AddRange(Look(place.ContextFlyout, desk.Window).Select(w => $"{section} {side}: the menu of \"{NameOf(place)}\" {w}"));
                    opened++;
                    place.ContextFlyout.Hide(); desk.Settle();
                }
            }
        }
        Assert.True(found.Count == 0, string.Join('\n', found));
        Assert.True(opened > 60, $"Only {opened} were tried");
    }

    /// <summary>These start a program, ask for a file, or take longer than a click.</summary>
    private static readonly string[] Leave = ["Build ROM", "Export the game", "Play", "Play on both consoles", "Download SDCC", "Choose an image", "Measure every room", "Play from this room", "Close", "Maximise", "Minimise", "Restore", "More ways to play", "Import", "Import a picture", "Import music or a sound", "Port a screenshot"];

    // One test for each, so that they can run side by side.
    [AvaloniaFact] public Task Every_button_in_rooms_can_be_pressed() => PressAll(Section.Rooms);
    [AvaloniaFact] public Task Every_button_in_sprites_can_be_pressed() => PressAll(Section.Sprites);
    [AvaloniaFact] public Task Every_button_in_events_can_be_pressed() => PressAll(Section.Events);
    [AvaloniaFact] public Task Every_button_in_music_can_be_pressed() => PressAll(Section.Music);
    [AvaloniaFact] public Task Every_button_in_screens_can_be_pressed() => PressAll(Section.Screens);
    [AvaloniaFact] public Task Every_button_in_code_can_be_pressed() => PressAll(Section.Code);
    [AvaloniaFact] public Task Every_button_in_build_can_be_pressed() => PressAll(Section.Build);

    private static async Task PressAll(Section section)
    {
        await using var desk = await FolderTests.Fair(1440, 900, 100, LookChoice.Dark);
        var s = desk.Studio;
        s.Section = section; desk.Settle(); desk.Settle();
        var names = All<Button>(desk.Window).Where(b => b.TemplatedParent is null or Fold && b.IsEffectivelyEnabled).Select(NameOf).Distinct().ToList();
        int pressed = 0;
        foreach (string name in names.Where(n => !Leave.Any(l => n == l || n.StartsWith("Import", StringComparison.Ordinal) || n.Contains("indow", StringComparison.Ordinal))))
        {
            var before = s.Project;
            s.Section = section; s.PanelsHidden = false; desk.Settle();
            if (All<Button>(desk.Window).FirstOrDefault(b => NameOf(b) == name && b.IsEffectivelyEnabled) is not { } button) continue;
            desk.Click(button); desk.Settle();
            pressed++;
            (button.Flyout ?? FlyoutBase.GetAttachedFlyout(button))?.Hide();
            desk.Press(Key.Escape); desk.Settle();
            Assert.True(s.IsOpen, $"\"{name}\" closed the project");
            Assert.True(desk.Window.IsVisible, name);
            for (int i = 0; i < 4 && !ReferenceEquals(s.Project, before) && s.Undo.CanExecute(); i++) s.Undo.Execute();
            desk.Settle();
        }
        Assert.True(pressed > 15, $"Only {pressed} were pressed");
    }

    [AvaloniaFact]
    public async Task A_narrow_window_keeps_the_panels_at_hand()
    {
        await using var desk = await FolderTests.Fair(1280, 680, 150, LookChoice.Dark);
        var s = desk.Studio;
        Button? Tab(string name) => desk.Window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name && b.IsEffectivelyVisible);
        ScrollViewer around = desk.Get<ScrollViewer>("Around");
        desk.Shot("narrow-150");
        Assert.True(around.Extent.Width <= around.Viewport.Width + 1, $"{around.Extent} in {around.Viewport}");
        Assert.NotNull(Tab("RightTab"));
        Assert.Null(Tab("LeftTab"));
        Assert.Empty(All<Inspector>(desk.Window));
        desk.Click(Tab("RightTab")!); desk.Settle();
        desk.Shot("narrow-open");
        var name = All<TextBox>(desk.Window).First(t => AutomationProperties.GetName(t) == "Room name");
        Assert.Equal(s.Rooms.RoomName, name.Text);
        // The keys put it away, and so does going on with the work.
        desk.Press(Key.Escape);
        name.Focus(); desk.Press(Key.Escape); desk.Settle();
        Assert.Empty(All<Inspector>(desk.Window));
        desk.Click(Tab("RightTab")!); desk.Settle();
        s.Rooms.Layer = Layer.Tiles; desk.Settle();
        var at = desk.At(desk.Canvas, new(12, desk.Canvas.Bounds.Height / 2));
        desk.Window.MouseDown(at, MouseButton.Left); desk.Window.MouseUp(at, MouseButton.Left); desk.Settle();
        Assert.Empty(All<Inspector>(desk.Window));

        desk.Window.Width = 900; desk.Settle(); desk.Settle();
        Assert.NotNull(Tab("LeftTab"));
        desk.Click(Tab("LeftTab")!); desk.Settle();
        desk.Shot("narrow-left");
        Assert.NotEmpty(All<TilePicker>(desk.Window));
        desk.Click(Tab("RightTab")!); desk.Settle();
        Assert.Empty(All<TilePicker>(desk.Window)); // one at a time

        // Wide again, everything is back beside the editor, as large as it was.
        desk.Window.Width = 1900; desk.Settle(); desk.Settle();
        Assert.Null(Tab("LeftTab"));
        Assert.Null(Tab("RightTab"));
        Assert.Single(All<Inspector>(desk.Window));
        Assert.Single(All<LeftPanel>(desk.Window));
        Assert.True(All<LeftPanel>(desk.Window)[0].TranslatePoint(default, desk.Window)!.Value.X < desk.At(desk.Canvas).X);
        desk.Shot("narrow-wide-again");
        // Hiding all of them, and being narrow, do not get in each other's way.
        s.PanelsHidden = true; desk.Settle();
        desk.Window.Width = 900; desk.Settle(); desk.Settle();
        Assert.Null(Tab("RightTab"));
        s.PanelsHidden = false; desk.Settle(); desk.Settle();
        Assert.NotNull(Tab("RightTab"));
        desk.Window.Width = 1900; desk.Settle(); desk.Settle();
        Assert.Single(All<Inspector>(desk.Window));
        Assert.Single(All<LeftPanel>(desk.Window));
    }

    // ---- The build page

    [AvaloniaFact]
    public async Task The_build_page_says_whether_the_game_is_ready()
    {
        await using var desk = await FolderTests.Fair(1440, 900, 100, LookChoice.Dark);
        var s = desk.Studio;
        string Head() => desk.Get<TextBlock>("ReadyHead").Text!;
        s.Section = Section.Build; desk.Settle(); desk.Settle();
        await desk.WaitAsync(() => s.HasBudget, "the budget"); desk.Settle();
        Assert.Equal("Ready to build", Head());
        desk.Shot("build-ready");
        var line = s.Budget.First(l => l.Room is not null && l.Advice is not null);
        desk.Click(All<Button>(desk.Get<StackPanel>("ReadyThings")).First(b => b.Content as string == $"Open {s.Project.Rooms[line.Room!].Name}")); desk.Settle();
        Assert.Equal((Section.Rooms, line.Room), (s.Section, s.Rooms.RoomId));

        // Something that stops it, with a button that leads there.
        string id = s.Project.Events.Keys.First();
        s.Edit("Break it", p => p with { Events = p.Events.SetItem(id, p.Events[id] with { Rules = p.Events[id].Rules.Add(new(EventCatalogue.Find("room-starts")!.Create(), [], [EventCatalogue.Find("go-to")!.Create().With("room", "nowhere")])) }) });
        await desk.WaitAsync(() => s.Findings.HasErrors(), "the problem");
        s.Section = Section.Build; desk.Settle(); desk.Settle();
        Assert.Equal("Not ready yet", Head());
        desk.Shot("build-stopped");
        desk.Click(All<Button>(desk.Get<StackPanel>("ReadyThings")).First(b => b.Content as string == "Show me")); desk.Settle();
        Assert.Equal((Section.Events, id), (s.Section, s.Events.SheetId));
        s.Undo.Execute(); desk.Settle();
        await desk.WaitAsync(() => !s.Findings.HasErrors(), "the repair");

        await s.BuildAsync(); desk.Settle();
        s.Section = Section.Build; desk.Settle(); desk.Settle();
        Assert.Equal("Your game is ready", Head());
        Assert.Equal("Export the game", desk.Get<Button>("ReadyNext").Content);
        desk.Shot("build-done");
    }

    // ---- The map

    [AvaloniaFact]
    public async Task The_map_shows_every_room_and_can_be_zoomed()
    {
        await using var desk = await FolderTests.Fair(1280, 720, 100, LookChoice.Dark);
        var s = desk.Studio;
        desk.Press(Key.M, RawInputModifiers.Control); desk.Settle(); desk.Settle();
        var map = desk.Get<RoomMap>();
        desk.Shot("map-fit");
        var view = new Rect(map.Bounds.Size).Inflate(1);
        bool Inside(RoomCard c) => view.Contains(new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(map)!.Value));
        Assert.Equal(s.Project.Rooms.Count, All<RoomCard>(map).Count(Inside));
        double fit = map.Zoom;
        Assert.InRange(fit, 0.1, 0.99);
        desk.Click(desk.Get<Button>("MapIn")); desk.Click(desk.Get<Button>("MapIn"));
        Assert.True(map.Zoom > fit);
        // With the wheel, what is under the pointer stays there.
        var card = All<RoomCard>(map).First(Inside);
        var at = desk.At(card);
        desk.Window.MouseWheel(at, new(0, 1), RawInputModifiers.Control); desk.Settle();
        Assert.InRange((desk.At(card) - at) is var by ? Math.Abs(by.X) + Math.Abs(by.Y) : 99, 0, 60);
        desk.Shot("map-zoomed");
        // A card can be moved at any size.
        string id = card.RoomId;
        desk.Click(desk.Get<Button>("MapFit")); desk.Settle();
        Assert.Equal(fit, map.Zoom);
        var position = ProjectEdit.MapLayout(s.Project)[id];
        at = desk.At(card);
        desk.Window.MouseDown(at, MouseButton.Left);
        for (int i = 1; i <= 4; i++) desk.Window.MouseMove(at + new Vector(0, 158 * map.Zoom * i / 4));
        desk.Window.MouseUp(at + new Vector(0, 158 * map.Zoom), MouseButton.Left); desk.Settle();
        Assert.Equal(position.Y + 1, ProjectEdit.MapLayout(s.Project)[id].Y);
        Assert.True(s.Rooms.ShowMap);
    }

    // ---- Dragging into folders

    [AvaloniaFact]
    public async Task Things_are_dragged_into_folders_and_out()
    {
        await using var desk = await FolderTests.Fair(1440, 900, 100, LookChoice.Dark);
        var s = desk.Studio;
        s.Section = Section.Sprites; desk.Settle(); desk.Settle();
        var list = desk.Get<PlaceList>("Sprites");
        ListBoxItem Row(string id) => All<ListBoxItem>(list).First(i => (string)i.DataContext! == id);
        string Folder(string id) => s.Project.Sprites[id].Folder;
        void Hold(string id, Func<Control> onto)
        {
            var at = desk.At(Row(id));
            desk.Window.MouseMove(at);
            desk.Window.MouseDown(at, MouseButton.Left);
            desk.Window.MouseMove(at + new Vector(0, 6)); desk.Window.MouseMove(at + new Vector(0, 14)); desk.Settle();
            var to = desk.At(onto());
            desk.Window.MouseMove(to); desk.Settle();
            desk.Shot("folders-dragging");
            desk.Window.MouseUp(to, MouseButton.Left); desk.Settle(); desk.Settle();
        }
        Button Head(string folder) => All<Button>(list).First(b => AutomationProperties.GetName(b)!.StartsWith($"Folder {folder},", StringComparison.Ordinal));
        // Fold two of them, so that all of it is in sight.
        desk.Click(Head("People")); desk.Click(Head("Machines")); desk.Settle();
        Assert.Equal("", Folder("blue-parcel"));
        Hold("blue-parcel", () => Head("Prizes"));
        Assert.Equal("Prizes", Folder("blue-parcel"));
        Hold("red-parcel", () => Row("coin")); // onto something in the folder
        Assert.Equal("Prizes", Folder("red-parcel"));
        // A folder that is folded takes it, too.
        Hold("red-parcel", () => Head("Machines"));
        Assert.Equal("Machines", Folder("red-parcel"));
        Hold("blue-parcel", () => All<Border>(list).First(b => b.Classes.Contains("drop") && b.Child is TextBlock { Text: "No folder" }));
        Assert.Equal("", Folder("blue-parcel"));
        // Let go of it anywhere else, and nothing happens.
        var project = s.Project;
        Hold("blue-parcel", () => desk.Get<Button>("PlayButton"));
        Assert.Same(project, s.Project);
        Hold("blue-parcel", () => All<Border>(list).First(b => b.Classes.Contains("drop") && b.Child is TextBlock { Text: "New folder" }));
        list.Asking!.Text = "Post";
        list.Asking.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter }); desk.Settle();
        Assert.Equal("Post", Folder("blue-parcel"));
        // A click is still a click.
        desk.Click(Row("coin")); desk.Settle();
        Assert.Equal("coin", s.Art.Id);
    }
}
