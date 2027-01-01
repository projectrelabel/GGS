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
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Layers over the room, tools on one line, advice where it can be followed, events that fold and move, and lists with folders.</summary>
public sealed class FolderTests
{
    private static List<T> All<T>(Visual within) where T : Visual => [.. within.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible)];
    private static string[] Shown(PlaceList list) => [.. All<ListBoxItem>(list).Select(i => (string)i.DataContext!)];
    private static void Choose(MenuFlyout menu, string name) => menu.Items.OfType<MenuItem>().First(i => (AutomationProperties.GetName(i) ?? i.Header as string) == name || i.Header as string == name).RaiseEvent(new(MenuItem.ClickEvent));
    internal static async Task<Desk> Fair(int width = 1440, int height = 900, int scale = 100, LookChoice? look = null)
    {
        var desk = await Desk.OpenAsync(s => { s.Scale = scale; if (look is { } l) s.Theme = l; }, project: false);
        (desk.Window.Width, desk.Window.Height) = (width, height);
        string folder = Path.Combine(Path.GetTempPath(), "ggs-fair-" + Guid.NewGuid().ToString("N"));
        foreach (string file in Directory.EnumerateFiles(Sample, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(folder, Path.GetRelativePath(Sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        Assert.Null(await desk.Studio.OpenAsync(folder));
        desk.Settle(); desk.Settle();
        return desk;
    }
    private static string Sample
    {
        get
        {
            var at = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(at!.FullName, "global.json"))) at = at.Parent;
            return Path.Combine(at.FullName, "samples", "clockwork-fair");
        }
    }

    // ---- Lists

    [AvaloniaFact]
    public async Task A_long_list_has_a_filter_and_folders()
    {
        await using var desk = await Fair();
        var s = desk.Studio;
        s.Edit("No folders", p => p with { Sprites = p.Sprites.SetItems(p.Sprites.Select(x => KeyValuePair.Create(x.Key, x.Value with { Folder = "" }))) });
        s.Section = Section.Sprites; desk.Settle(); desk.Settle();
        var list = desk.Get<PlaceList>("Sprites");
        Assert.Equal(s.Project.Sprites.Keys, Shown(list));
        var filter = All<TextBox>(list).Single();
        filter.Focus();
        desk.Window.KeyTextInput("par"); desk.Settle();
        Assert.Equal(["blue-parcel", "red-parcel"], Shown(list));
        desk.Press(Key.Enter); desk.Settle();
        Assert.Equal("blue-parcel", s.Art.Id);
        filter.Focus();
        desk.Press(Key.Escape); desk.Settle();
        Assert.Equal(s.Project.Sprites.Count, Shown(list).Length);

        // A new folder, by way of the button.
        desk.Click(desk.Window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "FolderButton" && b.IsEffectivelyVisible)); desk.Settle();
        desk.Press(Key.Escape); desk.Settle();
        var folders = list.Folders(s.Places.Here);
        folders.ShowAt(list); desk.Settle();
        Assert.All(folders.Items.OfType<MenuItem>(), i => Assert.True(i.IsEffectivelyVisible && i.Bounds.Height > 10));
        folders.Hide(); desk.Settle();
        Choose(folders, "New folder"); desk.Settle(); desk.Settle();
        var name = list.Asking!;
        name.Text = "Prizes";
        name.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        desk.Settle(); desk.Settle();
        Assert.Equal("Prizes", s.Project.Sprites["blue-parcel"].Folder);
        Assert.Equal("blue-parcel", Shown(list)[0]);
        Choose(list.Folders(new(Section.Sprites, "Sprite", "red-parcel")), "Prizes"); desk.Settle();
        Assert.Equal(["blue-parcel", "red-parcel"], Shown(list)[..2]);
        desk.Shot("folders-sprites");

        // Fold it, and open what is in it from elsewhere.
        s.Art.Open("bear", false); desk.Settle();
        desk.Click(All<Button>(list).First(b => AutomationProperties.GetName(b)!.StartsWith("Folder Prizes", StringComparison.Ordinal))); desk.Settle();
        Assert.DoesNotContain("red-parcel", Shown(list));
        s.Art.Open("red-parcel", false); desk.Settle(); desk.Settle();
        Assert.Contains("red-parcel", Shown(list));
        Assert.Equal("red-parcel", All<ListBoxItem>(list).Single(i => i.IsSelected).DataContext);

        // Saved with the project, kept through a new name, and undone like anything else.
        Assert.True(await s.SaveAsync());
        Assert.Equal("Prizes", ProjectStore.Load(s.Folder!).Project!.Sprites["red-parcel"].Folder);
        s.Places.RenameFolder("Sprite", "Prizes", "Parcels"); desk.Settle();
        Assert.Equal(["Parcels"], s.Places.FoldersOf("Sprite"));
        s.Places.RenameFolder("Sprite", "Parcels", ""); desk.Settle();
        Assert.Empty(s.Places.FoldersOf("Sprite"));
        s.Undo.Execute(); s.Undo.Execute(); desk.Settle();
        Assert.Equal(["Prizes"], s.Places.FoldersOf("Sprite"));
    }

    [AvaloniaFact]
    public async Task Every_kind_of_list_can_have_folders()
    {
        await using var desk = await Fair();
        var s = desk.Studio;
        foreach (var (section, kind) in new[] { (Section.Sprites, "Set of tiles"), (Section.Events, "Event"), (Section.Music, "Music"), (Section.Music, "Sound") })
        {
            var place = s.Places.In(section).Last(p => p.Place.Kind == kind).Place;
            s.Places.PutIn(place, "Mine");
            s.Places.Open(place); desk.Settle(); desk.Settle();
            desk.Shot($"folders-{kind.Replace(' ', '-')}");
            Assert.Contains(All<Button>(desk.Window), b => AutomationProperties.GetName(b)?.StartsWith("Folder Mine, 1", StringComparison.Ordinal) == true);
        }
        Assert.True(await s.SaveAsync());
        var now = ProjectStore.Load(s.Folder!).Project!;
        Assert.Equal("Mine", now.Tilesets.Values.Last().Folder);
        Assert.Equal("Mine", now.Events.Values.Last().Folder);
        Assert.Equal("Mine", now.Songs.Values.Last().Folder);
        Assert.Equal("Mine", now.Sounds.Values.Last().Folder);
    }

    // ---- Layers and tools

    [AvaloniaTheory]
    [InlineData(1440, 900, 100)]
    [InlineData(900, 600, 100)]
    [InlineData(1280, 680, 150)]
    [InlineData(1440, 900, 200)]
    public async Task Tools_stay_on_one_line_and_the_rest_is_under_More(int width, int height, int scale)
    {
        await using var desk = await Fair(width, height, scale);
        var s = desk.Studio;
        foreach (var section in new[] { Section.Rooms, Section.Sprites })
        {
            s.Section = section; desk.Settle(); desk.Settle();
            desk.Shot($"tools-{section}-{width}-{scale}");
            var row = All<ToolRow>(desk.Window).Single();
            var seen = All<Button>(row).Where(b => b.TemplatedParent is null).ToList();
            Assert.Single(seen.Select(b => Math.Round(b.TranslatePoint(new(0, b.Bounds.Height / 2), row)!.Value.Y)).Distinct());
            Assert.All(seen, b => Assert.InRange(b.TranslatePoint(new(b.Bounds.Width, 0), row)!.Value.X, 0, row.Bounds.Width + 0.5));
            if (seen.FirstOrDefault(b => b.Name == "MoreTools") is not { } more) continue;
            desk.Click(more); desk.Settle();
            var menu = (MenuFlyout)Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(more)!;
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.All(items, i => Assert.True(i.IsEffectivelyVisible && i.Bounds.Height > 10, $"{AutomationProperties.GetName(i)} does not show"));
            Assert.NotEmpty(items);
            Assert.All(items, i => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(i))));
            desk.Shot($"tools-more-{section}-{width}-{scale}");
            if (items.FirstOrDefault(i => AutomationProperties.GetName(i) == "Erase") is { } erase)
            {
                erase.RaiseEvent(new(MenuItem.ClickEvent));
                Assert.True(section == Section.Rooms ? s.Rooms.IsErase : s.Art.IsErase);
                menu.Hide(); desk.Settle(); desk.Settle();
                // What is in use is always in sight.
                Assert.Contains(All<RadioButton>(row), b => b.Content as string == "Erase" && b.IsChecked == true);
            }
            menu.Hide(); desk.Settle();
        }
        // The layers are over the room, at any size.
        s.Section = Section.Rooms; desk.Settle(); desk.Settle();
        var layers = desk.Get<ListBox>("Layers");
        var canvas = desk.Get<RoomCanvas>("Canvas");
        Assert.True(layers.TranslatePoint(default, desk.Window)!.Value.Y < canvas.TranslatePoint(default, desk.Window)!.Value.Y);
        desk.Click(All<ListBoxItem>(layers)[0]); desk.Settle();
        Assert.Equal(Layer.Objects, s.Rooms.Layer);
        desk.Click(All<ListBoxItem>(layers)[2]); desk.Settle();
        Assert.Equal(Layer.Collision, s.Rooms.Layer);
        desk.Shot($"tools-layers-{width}-{scale}");
    }

    // ---- Hardware

    [AvaloniaFact]
    public async Task Advice_about_a_room_is_given_in_that_room_only()
    {
        await using var desk = await Fair();
        var s = desk.Studio;
        await desk.WaitAsync(() => s.HasBudget, "the budget"); desk.Settle();
        var line = s.Budget.First(l => l.Room is not null && l.Advice is not null);
        int Bars() => All<ProgressBar>(All<BudgetPanel>(desk.Window).First()).Count;
        string Head() => (string)All<Fold>(desk.Window).First(f => f.Key == "budget-all").Header!;
        s.Rooms.Open(s.Project.Rooms.Keys.First(r => r != line.Room)); desk.Settle(); desk.Settle();
        Assert.Equal(0, Bars());
        Assert.Contains("near the limit", Head());
        foreach (var section in new[] { Section.Events, Section.Music, Section.Screens }) { s.Section = section; desk.Settle(); desk.Settle(); Assert.Equal(0, Bars()); }
        desk.Shot("hardware-elsewhere");
        desk.Click(All<Fold>(desk.Window).First(f => f.Key == "budget-all").GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head")); desk.Settle();
        desk.Shot("hardware-open");
        desk.Click(All<Button>(desk.Window).First(b => b.Content as string == $"Open {s.Project.Rooms[line.Room!].Name}")); desk.Settle(); desk.Settle();
        Assert.Equal((Section.Rooms, line.Room), (s.Section, s.Rooms.RoomId));
        desk.Click(All<Fold>(desk.Window).First(f => f.Key == "budget-all").GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head")); desk.Settle();
        Assert.True(Bars() > 0);
    }

    // ---- Events

    private static StackPanel Rules(Desk desk) => All<EventsView>(desk.Window).Single().GetVisualDescendants().OfType<Grip>().First().GetVisualAncestors().OfType<StackPanel>().Last(p => p.Classes.Contains("pieces"));
    private static void Drag(Desk desk, Control from, double by)
    {
        var at = from.TranslatePoint(new(from.Bounds.Width / 2, from.Bounds.Height / 2), desk.Window)!.Value;
        desk.Window.MouseMove(at);
        desk.Window.MouseDown(at, MouseButton.Left);
        for (int i = 1; i <= 4; i++) { desk.Window.MouseMove(at + new Vector(0, by * i / 4)); desk.Settle(); }
        desk.Shot("events-dragging");
        desk.Window.MouseUp(at + new Vector(0, by), MouseButton.Left);
        desk.Settle(); desk.Settle();
    }

    [AvaloniaFact]
    public async Task Rules_fold_and_are_dragged_into_order()
    {
        await using var desk = await Fair();
        var s = desk.Studio;
        string id = s.Project.Events.First(e => e.Value.Rules.Length >= 4).Key;
        s.Events.Open(id); desk.Settle(); desk.Settle();
        var before = s.Events.Sheet!.Rules;
        desk.Click(desk.Get<Button>("FoldRules")); desk.Settle(); desk.Settle();
        desk.Shot("events-folded");
        Assert.True(s.Events.AllFolded);
        var rules = Rules(desk);
        Assert.Equal(before.Length, rules.Children.Count);
        Assert.All(rules.Children, r => Assert.InRange(r.Bounds.Height, 20, 60));
        double step = rules.Children[1].Bounds.Top - rules.Children[0].Bounds.Top;

        Drag(desk, All<Grip>(rules.Children[0])[0], step * 2);
        Assert.Equal([before[1], before[2], before[0]], s.Events.Sheet!.Rules.Take(3));
        Assert.True(s.Events.AllFolded);
        Drag(desk, All<Grip>(rules.Children[2])[0], -step * 2);
        Assert.Equal(before, s.Events.Sheet!.Rules.AsEnumerable());

        // With the keys, again and again.
        All<Grip>(rules.Children[0])[0].Focus();
        desk.Press(Key.Down); desk.Settle(); desk.Settle();
        desk.Press(Key.Down); desk.Settle(); desk.Settle();
        Assert.Equal([before[1], before[2], before[0]], s.Events.Sheet!.Rules.Take(3));
        s.Undo.Execute(); s.Undo.Execute(); desk.Settle();
        Assert.Equal(before, s.Events.Sheet!.Rules.AsEnumerable());

        // A problem or a use that leads to a rule opens it.
        s.Events.Open(id, 2); desk.Settle(); desk.Settle();
        Assert.False(s.Events.IsFolded(s.Events.Sheet!.Rules[2]));
        Assert.True(s.Events.IsFolded(s.Events.Sheet!.Rules[0]));
    }

    [AvaloniaFact]
    public async Task Actions_are_dragged_into_order()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        string room = s.Rooms.RoomId;
        EventPart Say(string words) => EventCatalogue.Find("say")!.Create().With("text", words);
        s.Edit("Add", p => p with { Events = p.Events.SetItem("talk", new("Talk", room, [new(EventCatalogue.Find("room-starts")!.Create(), [], [Say("one"), Say("two"), Say("three")])])) });
        s.Events.Open("talk"); desk.Settle(); desk.Settle();
        string[] Words() => [.. s.Events.Sheet!.Rules[0].Then.Select(t => t["text"])];
        var grips = All<Grip>(Rules(desk));
        Assert.Equal(4, grips.Count); // the rule, and three actions
        double step = grips[2].TranslatePoint(default, desk.Window)!.Value.Y - grips[1].TranslatePoint(default, desk.Window)!.Value.Y;
        Drag(desk, grips[1], step);
        Assert.Equal(["two", "one", "three"], Words());
        // A click alone moves nothing.
        desk.Click(All<Grip>(Rules(desk))[1]); desk.Settle();
        Assert.Equal(["two", "one", "three"], Words());
    }

    [AvaloniaFact]
    public async Task A_place_is_chosen_by_a_click_in_the_room()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        string room = s.Rooms.RoomId, other = s.Project.Rooms.Keys.First(r => r != room);
        s.Edit("Add", p => p with { Events = p.Events.SetItem("walk", new("Walk", room,
        [
            new(EventCatalogue.Find("room-starts")!.Create(), [], [EventCatalogue.Find("walk-player")!.Create()]),
            new(EventCatalogue.Find("room-starts")!.Create(), [], [EventCatalogue.Find("go-to")!.Create().With("room", other)]),
        ])) });
        s.Events.Open("walk"); desk.Settle(); desk.Settle();
        Button[] Picks() => [.. All<Button>(desk.Window).Where(b => b.Content as string == "Show in the room")];
        Assert.Equal(2, Picks().Length);
        desk.Shot("events-place");
        desk.Click(Picks()[0]); desk.Settle(); desk.Settle();
        Assert.Equal((Section.Rooms, room), (s.Section, s.Rooms.RoomId));
        Assert.True(s.Rooms.IsPicking);
        var canvas = desk.Get<RoomCanvas>("Canvas");
        desk.Window.MouseMove(canvas.TranslatePoint(canvas.CentreOf(8, 7), desk.Window)!.Value); desk.Settle();
        desk.Shot("events-picking");
        var project = s.Project;
        desk.Window.MouseDown(canvas.TranslatePoint(canvas.CentreOf(8, 7), desk.Window)!.Value, MouseButton.Left);
        desk.Window.MouseUp(canvas.TranslatePoint(canvas.CentreOf(8, 7), desk.Window)!.Value, MouseButton.Left);
        desk.Settle(); desk.Settle();
        Assert.Equal((Section.Events, "walk", false), (s.Section, s.Events.SheetId, s.Rooms.IsPicking));
        Assert.Equal(("8", "7"), (s.Events.Sheet!.Rules[0].Then[0]["x"], s.Events.Sheet!.Rules[0].Then[0]["y"]));
        s.Undo.Execute(); desk.Settle();
        Assert.Same(project, s.Project); // one step, and nothing was painted

        // The other room, and a change of mind.
        desk.Click(Picks()[1]); desk.Settle(); desk.Settle();
        Assert.Equal(other, s.Rooms.RoomId);
        desk.Press(Key.Escape); desk.Settle(); desk.Settle();
        Assert.Equal((Section.Events, false), (s.Section, s.Rooms.IsPicking));
        Assert.Same(project, s.Project);

        // Leaving in any other way ends it too.
        desk.Click(Picks()[0]); desk.Settle(); desk.Settle();
        s.Section = Section.Music; desk.Settle();
        Assert.False(s.Rooms.IsPicking);
    }
}
