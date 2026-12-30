using Avalonia.Controls;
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

/// <summary>Enemies, coins, doors, screens and counts, all made without code.</summary>
public class ScreensTests
{
    internal static void AddReady(Desk desk, string name)
    {
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        var menu = (MenuFlyout)desk.Get<Button>("NewKind").Flyout!;
        var item = menu.Items.OfType<MenuItem>().First(i => Avalonia.Automation.AutomationProperties.GetName(i) == name);
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task Ready_made_things_work_as_soon_as_they_are_placed()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        desk.Click(desk.Get<Button>("NewKind"));
        desk.Shot("ready-menu");
        desk.Press(Key.Escape);
        (string, int, int)[] places = [("Enemy", 14, 3), ("Coin", 8, 5), ("Key", 4, 13), ("Locked door", 12, 10), ("Heart", 15, 13)];
        foreach (var (name, x, y) in places)
        {
            AddReady(desk, name);
            Assert.Equal(name, desk.Rooms.Adding.Name);
            desk.Drag((x, y), (x, y));
        }
        var p = desk.Studio.Project;
        Assert.Equal(["Enemy", "Coin", "Key", "Locked door", "Heart"], desk.Rooms.Room.Objects.Select(o => o.Name));
        Assert.Equal(("health", (byte)3), (p.Health, p.Variables.First(v => v.Name == "health").Start));
        Assert.Equal([new("health", HudIcon.Heart), new("coins", HudIcon.Coin), new("keys", HudIcon.Key)], p.Hud);
        Assert.Empty(Validator.Check(p));
        desk.Rooms.Chosen = new(Thing.Object, 3);
        desk.Shot("ready-room");
        Assert.True(await desk.Studio.SaveAsync());
        Assert.Empty(ProjectStore.Load(desk.Folder).Diagnostics);
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));

        // Adding one is a single undo, with everything that came along.
        int undone = 0;
        while (desk.Studio.Session!.CanUndo) { desk.Studio.Session.Undo(); undone++; }
        Assert.Equal(places.Length * 2, undone);
        Assert.Null(desk.Studio.Project.Health);
    }

    [AvaloniaFact]
    public async Task A_guard_is_given_a_path_with_the_mouse_and_the_keys()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Rooms.AddKind();
        desk.Rooms.KindName = "Guard";
        desk.Rooms.KindMoves = (int)Movement.Path;
        desk.Settle();
        desk.Drag((3, 4), (3, 4));
        Assert.True(desk.Rooms.HasPath);
        Assert.Equal([new(8, 4)], desk.Rooms.Stops); // it starts with somewhere to go
        desk.Drag((9, 5), (13, 5));
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);
        desk.Click(desk.Button("Add a stop"));
        Assert.Equal([new(12, 4), new(12, 9)], desk.Rooms.Stops);
        Assert.Equal(1, desk.Rooms.ChosenStop);
        desk.Canvas.Focus();
        desk.Press(Key.Left);
        desk.Press(Key.Left);
        desk.Press(Key.Up);
        Assert.Equal(new(10, 8), desk.Rooms.Stops[1]);
        desk.Shot("path");
        desk.Press(Key.Delete);
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);
        Assert.Single(desk.Rooms.Room.Objects);
        // The guard itself is still there to be moved, and its stops stay where they are.
        desk.Drag((3, 4), (4, 6));
        Assert.Equal((4, 6), (desk.Rooms.Room.Objects[0].X, desk.Rooms.Room.Objects[0].Y));
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);

        // Pushing and walking do not mix, and one gives way to the other.
        desk.Rooms.KindPushable = true;
        Assert.Equal(0, desk.Rooms.KindMoves);
        desk.Rooms.KindMoves = (int)Movement.Chase;
        Assert.False(desk.Rooms.KindPushable);
        desk.Settle();
        desk.Shot("chase");
    }

    [AvaloniaFact]
    public async Task What_a_touch_does_is_chosen_from_lists()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Rooms.AddKind();
        ObjectKind Kind() => desk.Studio.Project.Objects["object"];
        desk.Rooms.KindTouch = (int)TouchAction.Collect;
        Assert.Equal((TouchAction.Collect, "coins", false), (Kind().Touch, Kind().Counter, Kind().Solid));
        desk.Rooms.KindCounter = desk.Rooms.CounterNames.ToList().IndexOf("gems (new)");
        Assert.Equal("gems", Kind().Counter);
        Assert.Equal(["coins", "gems"], desk.Studio.Project.Variables.Select(v => v.Name));
        desk.Rooms.KindTouch = (int)TouchAction.Unlock;
        Assert.Equal(("keys", true), (Kind().Counter, Kind().Solid));
        desk.Rooms.KindTouch = (int)TouchAction.Hurt;
        Assert.Equal("health", desk.Studio.Project.Health);
        desk.Settle();
        desk.Shot("touch");
        Assert.Empty(Validator.Check(desk.Studio.Project));

        // The event list can name the kind, and reads it back by its name.
        desk.Studio.Events.Add(null);
        desk.Studio.Events.ChooseWhen(0, EventCatalogue.Find("player-touches-any")!);
        desk.Settle();
        Assert.StartsWith("When the player touches any Crate,", desk.Studio.Events.Reading);
        Assert.Empty(desk.Studio.Events.Problems);
    }

    [AvaloniaFact]
    public async Task Screens_are_added_edited_and_seen()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.D5, Avalonia.Input.RawInputModifiers.Control);
        Assert.True(desk.Studio.IsScreens);
        desk.Shot("screens-none");
        desk.Click(desk.Get<Button>("AddScreenButton"));
        Assert.Equal("Tide house", desk.Studio.Project.Screens[ScreenKind.Title].Heading);
        var heading = desk.Get<TextBox>("HeadingBox");
        desk.Click(heading);
        heading.SelectAll();
        desk.Type("The ");
        desk.Type("tide");
        Assert.True(heading.IsKeyboardFocusWithin, "typing must not lose the focus");
        Assert.Equal("The tide", desk.Studio.Project.Screens[ScreenKind.Title].Heading);
        desk.Studio.Screens.Words = "A night at the pump house";
        desk.Studio.Screens.RoomIndex = 1;
        Assert.Equal("porch", desk.Studio.Project.Screens[ScreenKind.Title].Room);
        desk.Shot("screens-title");

        // What cannot be shown is explained beside it, and a build leads back here.
        desk.Studio.Screens.Heading = "Extraordinary";
        desk.Settle();
        Assert.Contains("does not fit", desk.Get<TextBlock>("ProblemText").Text);
        desk.Shot("screens-problem");
        desk.Studio.Section = Section.Rooms;
        await desk.Studio.BuildAsync();
        desk.Studio.GoTo(desk.Studio.Problems.First(d => d.Severity == Severity.Error));
        Assert.Equal((true, 0), (desk.Studio.IsScreens, desk.Studio.Screens.Index));
        desk.Studio.Session!.Undo();

        foreach (int i in new[] { 1, 2 })
        {
            desk.Studio.Screens.Index = i;
            desk.Studio.Screens.Add();
            desk.Settle();
            desk.Shot($"screens-{i}");
        }
        var list = desk.Get<ListBox>("ScreenList");
        desk.Click(list.ContainerFromIndex(ScreensEditor.Play)!);
        desk.Studio.Screens.HasHealth = true;
        desk.Studio.Screens.FullHealth = 5;
        desk.Studio.Screens.AddCount();
        desk.Settle();
        Assert.Equal([new("health", HudIcon.Heart), new("coins", HudIcon.Coin)], desk.Studio.Project.Hud);
        Assert.Equal(5, desk.Studio.Project.Variables.First(v => v.Name == "health").Start);
        desk.Shot("screens-play");
        desk.Studio.Target = Target.MasterSystem;
        desk.Shot("screens-play-sms");
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
        desk.Studio.Screens.Remove(); // nothing to remove here
        Assert.Equal(3, desk.Studio.Project.Screens.Count);
    }

    [AvaloniaFact]
    public async Task A_project_from_the_version_before_opens_and_the_original_is_kept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ggs-old-" + Guid.NewGuid().ToString("n"));
        foreach (string file in Directory.EnumerateFiles(Studio.ExampleFolder(Studio.Annex), "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(folder, Path.GetRelativePath(Studio.ExampleFolder(Studio.Annex), file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (file.EndsWith(".json")) File.WriteAllText(to, File.ReadAllText(file).Replace("\"format\": 2", "\"format\": 1"));
            else File.Copy(file, to);
        }
        try
        {
            string old = File.ReadAllText(Path.Combine(folder, "project.json"));
            Assert.Contains("\"format\": 1", old);
            await using var desk = await Desk.OpenAsync(project: false);
            Assert.Null(await desk.Studio.OpenAsync(folder));
            desk.Settle();
            Assert.Equal(5, desk.Studio.Project.Rooms.Count);
            Assert.Empty(desk.Studio.Problems);
            Assert.Contains("\"format\": 2", File.ReadAllText(Path.Combine(folder, "project.json")));
            Assert.Contains(Directory.EnumerateFiles(folder, "project.json", SearchOption.AllDirectories), f => File.ReadAllText(f) == old);
        }
        finally { Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task Playing_from_a_room_skips_the_title()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Screens.Open(0);
        desk.Studio.Screens.Add();
        await desk.Studio.PlayAsync("pump-hall");
        Assert.NotNull(desk.Window.PlayWindow);
        string Built() => File.ReadAllText(Directory.EnumerateFiles(Path.Combine(desk.Folder, ProjectStore.WorkFolder), "ggs_data.h", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc)!);
        Assert.Contains("#define ggs_screen_count 0", Built());
        await desk.Studio.BuildAsync();
        Assert.Contains("#define ggs_screen_count 1", Built());
        Assert.True(desk.Studio.Project.Screens.ContainsKey(ScreenKind.Title)); // only that run goes without
    }

    [AvaloniaFact]
    public async Task News_is_told_once_after_an_update_and_never_to_a_new_user()
    {
        Assert.Equal(Updates.Version, News.All[0].Version);
        Assert.Equal(["0.4.0", "0.3.1", "0.3.0"], News.Since("0.2.0").Select(n => n.Version));
        Assert.Equal(["0.4.0", "0.3.1", "0.3.0"], News.Since(null).Select(n => n.Version)); // 0.2.0 and older did not say
        Assert.Equal(["0.4.0", "0.3.1", "0.3.0", "0.2.0"], News.Since("0.1.0").Select(n => n.Version));
        Assert.Equal(["0.4.0", "0.3.1"], News.Since("0.3.0").Select(n => n.Version));
        Assert.Empty(News.Since("0.4.0"));

        await using var desk = await Desk.OpenAsync(project: false);
        var shown = desk.Studio.ShowNewsAsync();
        desk.Settle();
        Assert.Equal("What's new in GGS", ((NewsDialog)desk.Get<NewsView>().DataContext!).Title);
        desk.Shot("news");
        desk.Press(Key.Enter);
        await shown;
        Assert.Equal(Updates.Version, desk.Studio.Settings.LastVersion);
        await desk.Studio.ShowNewsAsync(); // not again

        await using var fresh = new Fresh();
        await fresh.Studio.ShowNewsAsync();
        Assert.Equal(Updates.Version, fresh.Studio.Settings.LastVersion);
    }

    /// <summary>A studio on a computer that never had GGS. Its shell would fail if anything were shown.</summary>
    private sealed class Fresh : IAsyncDisposable
    {
        public Studio Studio { get; } = new(new AppSettings { IsFirstRun = true }, () => null);
        public ValueTask DisposeAsync() { Studio.Dispose(); return ValueTask.CompletedTask; }
    }
}
