using Avalonia;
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
using Ursa.Controls;

namespace Ggs.App.Tests;

/// <summary>The room map that folds, messages out of the way, the menu in rooms, icons, the welcome screen, and a side panel that follows.</summary>
public class EaseTests
{
    private static double High(Desk desk) => desk.Window.GetVisualDescendants().OfType<CentreView>().First().Bounds.Height;
    private static MapButton Fold(Desk desk) => desk.Get<MapButton>();

    private static MenuFlyout Menu(Desk desk, int x, int y)
    {
        var p = desk.At(desk.Canvas, desk.Canvas.CentreOf(x, y));
        desk.Window.MouseMove(p);
        desk.Window.MouseDown(p, MouseButton.Right);
        desk.Window.MouseUp(p, MouseButton.Right);
        desk.Settle();
        return desk.Canvas.Menu!;
    }
    private static string[] Words(MenuFlyout menu) => [.. menu.Items.OfType<MenuItem>().Select(i => (string)i.Header!)];
    private static void Choose(Desk desk, MenuFlyout menu, string words)
    {
        menu.Items.OfType<MenuItem>().First(i => (string)i.Header! == words).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task The_map_folds_where_it_is_seldom_needed_and_keeps_to_what_was_chosen()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        var add = () => desk.Window.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Add a room" && b.IsEffectivelyVisible);
        double rooms = High(desk);
        Assert.True(add());
        desk.Studio.Section = Section.Sprites; desk.Settle(); desk.Settle();
        Assert.True(High(desk) > rooms + 100, $"{High(desk)} and {rooms}");
        Assert.False(add());
        desk.Shot("ease-sprites");
        desk.Click(Fold(desk)); desk.Settle();
        Assert.Equal(rooms, High(desk), 2.0);
        Assert.True(add());
        desk.Studio.Section = Section.Music; desk.Settle(); desk.Settle();
        Assert.False(add());
        desk.Studio.Section = Section.Sprites; desk.Settle(); desk.Settle();
        Assert.True(add());
        desk.Studio.Section = Section.Rooms; desk.Settle(); desk.Settle();
        Assert.Equal(rooms, High(desk), 2.0);
        desk.Click(Fold(desk)); desk.Settle();
        Assert.False(add());
        desk.Shot("ease-rooms-folded");
        // The lesson points at what is in the map, so it opens.
        desk.Studio.Lesson.Begin();
        for (int i = 0; i < 5; i++) desk.Studio.Lesson.NextCommand.Execute(null);
        desk.Studio.Lesson.ShowCommand.Execute(null);
        desk.Settle(); desk.Settle();
        Assert.True(add());
        var kept = desk.Studio.Settings;
        desk.Studio.Section = Section.Music; desk.Settle();
        desk.Window.Close(); desk.Settle();
        // What was folded is no part of the arrangement that is saved.
        Assert.DoesNotContain("\"MaxHeight\": 38", kept.Layout);
        await using var later = await Desk.OpenAsync(s => { s.Layout = kept.Layout; s.Folded = kept.Folded; });
        later.Settle();
        Assert.Equal(rooms, High(later), 12.0);
        later.Studio.Section = Section.Music; later.Settle(); later.Settle();
        Assert.True(High(later) > rooms + 100);
    }

    [AvaloniaFact]
    public async Task Messages_stay_off_the_top_bar_and_can_offer_something()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        desk.Rooms.Layer = Layer.Objects;
        desk.Studio.Edit("x", p => ReadyKind.All[0].AddTo(p).Project);
        desk.Rooms.AddObject(desk.Studio.Project.Objects.Keys.First(), 4, 4);
        int before = desk.Rooms.Room.Objects.Length;
        await desk.Rooms.CopyAsync();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<ToastCard>().Any(), "the message");
        for (int i = 0; i < 20; i++) { await Task.Delay(20); desk.Settle(); }
        var card = desk.Get<ToastCard>();
        var at = card.TranslatePoint(default, desk.Window)!.Value;
        desk.Shot("ease-message");
        Assert.True(at.Y > desk.Window.Bounds.Height - 120, at.ToString());
        Assert.True(at.X + card.Bounds.Width <= desk.Window.GetVisualDescendants().OfType<Inspector>().First().TranslatePoint(default, desk.Window)!.Value.X);
        desk.Click(desk.Button("Paste"));
        await desk.WaitAsync(() => desk.Rooms.Room.Objects.Length == before + 1, "the copy");
    }

    [AvaloniaFact]
    public async Task A_right_click_offers_what_can_be_done_with_what_is_there()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        desk.Studio.Edit("x", p => ReadyKind.All[0].AddTo(p).Project);
        string kind = desk.Studio.Project.Objects.Keys.First();
        desk.Rooms.AddObject(kind, 5, 11); desk.Rooms.Layer = Layer.Tiles; desk.Settle();
        string name = desk.Rooms.Room.Objects[^1].Name;
        var brush = desk.Rooms.Brush;

        var menu = Menu(desk, 5, 11);
        Assert.Contains($"Edit {name}", Words(menu));
        desk.Shot("ease-menu-object");
        // Looking changes nothing.
        menu.Hide(); desk.Settle();
        Assert.Equal((Layer.Tiles, brush, ObjectChoice.None), (desk.Rooms.Layer, desk.Rooms.Brush, desk.Rooms.Chosen));

        Choose(desk, Menu(desk, 5, 11), $"Edit {name}");
        Assert.Equal((Layer.Objects, Thing.Object), (desk.Rooms.Layer, desk.Rooms.Chosen.Thing));
        desk.Shot("ease-inspector");
        Choose(desk, Menu(desk, 5, 11), "Give it a path");
        Assert.NotEmpty(desk.Rooms.Room.Objects[^1].Path);
        Choose(desk, Menu(desk, 5, 11), "Make an event for it");
        Assert.Equal(Section.Events, desk.Studio.Section);
        desk.Studio.Section = Section.Rooms; desk.Settle();
        Assert.Single(desk.Rooms.EventsAbout);

        var floor = Menu(desk, 9, 5);
        desk.Shot("ease-menu-floor");
        var here = floor.Items.OfType<MenuItem>().First(i => (string)i.Header! == "Put here");
        here.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        floor.Hide(); desk.Settle();
        Assert.Equal((9, 5), (desk.Rooms.Room.Objects[^1].X, desk.Rooms.Room.Objects[^1].Y));
        Choose(desk, Menu(desk, 9, 5), $"Delete {desk.Rooms.Room.Objects[^1].Name}");
        Assert.DoesNotContain(desk.Rooms.Room.Objects, o => (o.X, o.Y) == (9, 5));
        Choose(desk, Menu(desk, 9, 5), "Start the player here");
        Assert.Equal((9, 5), (desk.Studio.Project.Settings.Player.X, desk.Studio.Project.Settings.Player.Y));
        Choose(desk, Menu(desk, 0, 0), "Pick up this tile, or Alt+click it");
        Assert.Equal((Layer.Tiles, desk.Rooms.Room[0, 0]), (desk.Rooms.Layer, desk.Rooms.Brush));

        // From the keyboard
        desk.Canvas.Focus();
        desk.Press(Key.Right); desk.Press(Key.F10, RawInputModifiers.Shift);
        Assert.NotNull(desk.Canvas.Menu);
        desk.Shot("ease-menu-keys");
        desk.Canvas.Menu!.Hide();
        desk.Settle();
        desk.Studio.Rooms.Layer = Layer.Tiles;
        desk.Rooms.Brush = new(2);
        var p = desk.At(desk.Canvas, desk.Canvas.CentreOf(0, 0));
        desk.Window.MouseDown(p, MouseButton.Left, RawInputModifiers.Alt); desk.Window.MouseUp(p, MouseButton.Left, RawInputModifiers.Alt);
        Assert.Equal(desk.Rooms.Room[0, 0], desk.Rooms.Brush);
    }

    [AvaloniaFact]
    public async Task The_side_panel_starts_with_what_is_chosen()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        Fold F(string key) => desk.Window.GetVisualDescendants().OfType<Fold>().First(f => f.Key == key);
        Assert.Equal((true, false), (F("room-room").IsOpen, F("room-reference").IsOpen));
        desk.Studio.Edit("x", p => ReadyKind.All[1].AddTo(ReadyKind.All[0].AddTo(p).Project).Project);
        var kinds = desk.Studio.Project.Objects.Keys.ToList();
        desk.Rooms.AddObject(kinds[0], 5, 8); desk.Settle();
        Assert.Equal((false, false), (F("room-room").IsOpen, F("room-reference").IsOpen));
        Assert.Contains(desk.Window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "PART_Title" && t.Text == desk.Rooms.ObjectName);
        // Of another kind now, with the same name and place.
        desk.Get<ComboBox>("PlacedKind").SelectedIndex = 1; desk.Settle();
        Assert.Equal(desk.Studio.Project.Objects.Keys.ElementAt(1), desk.Rooms.Room.Objects[^1].Kind);
        // The words on "More" stand in the middle of its button.
        desk.Studio.Settings.ReferenceNoteSeen = true;
        desk.Rooms.Chosen = ObjectChoice.None;
        await desk.Rooms.SetReferenceAsync("a.png", PngImage.EncodeRgba(8, 8, Enumerable.Repeat((byte)255, 256).ToArray()));
        desk.Settle(); desk.Settle();
        Assert.True(F("room-reference").IsOpen);
        var more = desk.Window.GetVisualDescendants().OfType<Expander>().First(x => x.Header as string == "More" && x.IsEffectivelyVisible);
        more.BringIntoView(); desk.Settle();
        var head = more.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First();
        var words = head.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "More");
        desk.Shot("ease-more");
        Assert.InRange(words.TranslatePoint(new(0, words.Bounds.Height / 2), head)!.Value.Y, head.Bounds.Height / 2 - 1.5, head.Bounds.Height / 2 + 1.5);
        desk.Rooms.Chosen = new(Thing.Object, 0); desk.Settle();
        // Opened by hand, it stays open, for the next one too.
        desk.Click(F("room-room").GetVisualDescendants().OfType<Button>().First());
        Assert.True(F("room-room").IsOpen);
        desk.Rooms.Chosen = ObjectChoice.None; desk.Settle();
        Assert.True(F("room-room").IsOpen);
        desk.Rooms.Chosen = new(Thing.Object, 0); desk.Settle();
        Assert.True(F("room-room").IsOpen);
    }

    [AvaloniaTheory]
    [InlineData(1440, 900, 100), InlineData(900, 600, 100), InlineData(1920, 1040, 200)]
    public async Task The_welcome_screen_shows_games_by_picture(int width, int height, int scale)
    {
        string folder = Path.Combine(Path.GetTempPath(), "ggs-ease-" + Guid.NewGuid().ToString("n"));
        try
        {
            var made = new List<string>();
            foreach (var s in Starter.All)
            {
                string at = Path.Combine(folder, s.Id);
                ProjectStore.Save(at, s.Named($"My {s.Name.ToLowerInvariant()}", [Target.GameGear]));
                made.Add(at);
            }
            await using var desk = await Desk.OpenAsync(s => { s.Theme = LookChoice.Glass; s.Recent = [.. made, Path.Combine(folder, "gone")]; s.Scale = scale; }, project: false);
            (desk.Window.Width, desk.Window.Height) = (width, height);
            var cards = desk.Window.GetVisualDescendants().OfType<GameCard>().ToList();
            Assert.Equal(2 * Starter.All.Length + 2, cards.Count);
            await desk.WaitAsync(() => cards.Take(5).All(c => c.Title.Text!.StartsWith("My ")), "the pictures");
            for (int i = 0; i < 20; i++) { await Task.Delay(20); desk.Settle(); }
            desk.Shot($"ease-welcome-{width}-{scale}");
            Assert.All(cards, c => Assert.True(c.Bounds.Width >= 150));
            // A starter opens the question for a name, with itself chosen. A recent game opens.
            desk.Click(cards.First(c => c.Title.Text == "Puzzle"));
            Assert.Equal(3, desk.Get<NewProjectView>().GetVisualDescendants().OfType<ListBox>().First().SelectedIndex);
            desk.Press(Key.Escape);
            await desk.WaitAsync(() => !desk.Window.GetVisualDescendants().OfType<NewProjectView>().Any(), "the dialog to close");
            desk.Click(cards[0]);
            await desk.WaitAsync(() => desk.Studio.IsOpen, "the game");
            Assert.Equal("My two rooms", desk.Studio.ProjectName);
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    [Theory]
    [InlineData("2027-01-10", "Changed today"), InlineData("2027-01-09", "Changed yesterday"), InlineData("2027-01-06", "Changed 4 days ago"), InlineData("2027-01-01", "Changed last week"), InlineData("2026-12-20", "Changed 20 December 2026")]
    public void Says_when_a_game_was_changed(string then, string words) =>
        Assert.Equal(words, WelcomeView.Ago(DateTime.Parse(then, System.Globalization.CultureInfo.InvariantCulture), new DateTime(2027, 1, 10, 9, 0, 0)));

    [AvaloniaFact]
    public async Task Sections_are_built_before_they_are_opened_and_stay_hidden_until_then()
    {
        await using var desk = await Desk.OpenAsync(project: false);
        Assert.Null(await desk.Studio.OpenAsync(Studio.ExampleFolder(Studio.Annex)));
        desk.Settle();
        T Part<T>() where T : Control => desk.Window.GetVisualDescendants().OfType<T>().First();
        int Inside(Control c) => c.GetVisualDescendants().Count();
        int rules = desk.Studio.Project.Events.Values.First().Rules.Length;
        int before = Inside(Part<EventsView>());
        // It waits for as long as the user is busy.
        var busy = Environment.TickCount64;
        while (Environment.TickCount64 - busy < 900) { desk.Window.Readiness.Touch(); await Task.Delay(20); desk.Settle(); }
        Assert.Equal(before, Inside(Part<EventsView>()));
        await desk.WaitAsync(() => desk.Window.Readiness.IsDone, "the sections", 60);
        var pages = new Control[] { Part<ArtView>(), Part<EventsView>(), Part<MusicView>(), Part<CodeView>(), Part<ArtSide>(), Part<EventsSide>(), Part<MusicSide>(), Part<ArtInspector>(), Part<MusicInspector>(), Part<ScreensInspector>() };
        Assert.All(pages, p => Assert.False(p.IsVisible));
        Assert.Equal(Section.Rooms, desk.Studio.Section);
        Assert.False(desk.Studio.Session!.IsChanged);
        Assert.True(Inside(Part<EventsView>()) > before);
        // Opening one adds next to nothing, and shows all of it.
        int built = Inside(Part<EventsView>());
        desk.Studio.Section = Section.Events; desk.Settle(); desk.Settle();
        Assert.True(Part<EventsView>().IsEffectivelyVisible);
        Assert.InRange(Inside(Part<EventsView>()), built, built * 1.1);
        var panel = Part<EventsView>().GetVisualDescendants().OfType<StackPanel>().First(p => p.Classes.Contains("pieces"));
        Assert.Equal(rules, panel.Children.Count);
        Assert.All(panel.Children, c => Assert.True(c.IsEffectivelyVisible && c.Bounds.Height > 40));
        desk.Studio.Section = Section.Sprites; desk.Settle(); desk.Settle();
        Assert.False(Part<EventsView>().IsVisible);
        Assert.True(Part<ArtView>().IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Sections_and_tools_have_icons_that_give_way_in_a_narrow_window()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        int Icons(string name) => desk.Window.GetVisualDescendants().OfType<Border>().First(b => b.Name == name && b.IsEffectivelyVisible).GetVisualDescendants().OfType<Icon>().Count(i => i.Classes.Contains("mark") && i.IsEffectivelyVisible);
        Assert.Equal(5, Icons("Tools"));
        Assert.Equal(4, Icons("LayerBar"));
        Assert.Equal(7, desk.Window.GetVisualDescendants().OfType<RadioButton>().Where(r => r.Classes.Contains("nav")).Sum(r => r.GetVisualDescendants().OfType<Icon>().Count()));
        desk.Studio.Section = Section.Sprites; desk.Settle();
        Assert.Equal(7, Icons("Tools"));
        desk.Window.Width = 1000; desk.Settle(); desk.Settle();
        Assert.Equal(0, Icons("Tools"));
    }
}
