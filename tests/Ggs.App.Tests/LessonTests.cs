using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>The games to start from, and the first game made step by step.</summary>
public class LessonTests
{
    [AvaloniaFact]
    public async Task A_new_project_can_start_as_a_game()
    {
        await using var desk = await Desk.OpenAsync(project: false);
        desk.Shot("welcome");
        desk.Press(Key.N, RawInputModifiers.Control);
        desk.Settle();
        var list = desk.Get<Avalonia.Controls.ListBox>("Starters");
        Assert.Equal(Starter.All.Length, list.ItemCount);
        desk.Shot("new-project");
        desk.Click((Control)list.Items[2]!);
        Assert.Equal(2, list.SelectedIndex);
        desk.Shot("new-project-adventure");
    }

    [AvaloniaTheory]
    [InlineData(150)]
    [InlineData(200)]
    public async Task Starting_fits_at_large_sizes(int scale)
    {
        await using var desk = await Desk.OpenAsync(s => (s.Scale, s.Theme) = (scale, Services.LookChoice.Light));
        await desk.Studio.SaveAsync();
        Assert.Null(await desk.Studio.StartLessonAsync(Path.GetDirectoryName(desk.Folder)!));
        desk.Settle();
        desk.Click(desk.Get<Button>("ShowMe"));
        desk.Shot($"lesson-{scale}");
        foreach (string name in new[] { "ShowMe", "SkipStep", "LeaveLesson" })
        {
            var b = desk.Get<Button>(name);
            var end = b.TranslatePoint(new(b.Bounds.Width, b.Bounds.Height), desk.Window)!.Value;
            Assert.True(end.X <= desk.Window.Bounds.Width && end.Y <= desk.Window.Bounds.Height, $"{name} ends at {end}");
        }
        desk.Press(Key.N, RawInputModifiers.Control);
        desk.Shot($"new-project-{scale}");
        Assert.True(desk.Get<Avalonia.Controls.ListBox>("Starters").Bounds.Width > 300);
        var create = desk.Button("Create project");
        Assert.True(create.TranslatePoint(new(0, create.Bounds.Height), desk.Window)!.Value.Y <= desk.Window.Bounds.Height);
    }

    [AvaloniaFact]
    public async Task Every_starter_makes_a_project_that_is_sound()
    {
        foreach (var starter in Starter.All)
        {
            await using var desk = await Desk.OpenAsync();
            string parent = Path.GetDirectoryName(desk.Folder)!;
            await desk.Studio.SaveAsync();
            Assert.Null(await desk.Studio.CreateAsync("Moon base", parent, [Target.GameGear], starter));
            desk.Settle();
            var p = desk.Studio.Project;
            Assert.Equal("Moon base", p.Settings.Name);
            Assert.Equal([Target.GameGear], p.Settings.Targets);
            Assert.Empty(ProjectStore.Load(desk.Folder).Diagnostics);
            Assert.False(desk.Studio.Lesson.IsOn);
            Assert.Equal("Saved ", desk.Studio.SavedText + " " + desk.Studio.Session!.UndoLabel);
            var music = desk.Window.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>().First(c => AutomationProperties.GetName(c) == "Music of the room");
            Assert.Equal(desk.Rooms.MusicIndex, music.SelectedIndex);
            Assert.False(desk.Studio.CannotMeasure); // it is still being measured, or done already on a fast computer
            await desk.WaitAsync(() => desk.Studio.HasBudget, "the budget");
            if (p.Screens.TryGetValue(ScreenKind.Title, out var title)) Assert.Contains("Moon", title.Heading);
            desk.Shot($"starter-{starter.Id}");
        }
    }

    [AvaloniaFact]
    public async Task The_first_game_can_be_made_step_by_step()
    {
        await using var desk = await Desk.OpenAsync();
        var (studio, lesson) = (desk.Studio, desk.Studio.Lesson);
        string parent = Path.GetDirectoryName(desk.Folder)!;
        Assert.True(await studio.SaveAsync());
        Assert.Null(await studio.StartLessonAsync(parent));
        desk.Settle();
        Assert.True(lesson.IsOn);
        string folder = desk.Folder;
        var ring = desk.Window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Ring");

        // What "Show me" points at has to be there, and what the step asks for has to be noticed.
        void Shown(int step, string? pictured = null)
        {
            Assert.Equal((step, false), (lesson.Index, lesson.IsDone));
            Assert.False(desk.Get<Button>("SkipStep") is null);
            desk.Click(desk.Get<Button>("ShowMe"));
            desk.Settle();
            Assert.True(ring.IsVisible, $"Nothing is pointed at in step {step + 1}, {lesson.Title}.");
            Assert.True(ring.Width > 20 && ring.Height > 20, $"{ring.Width} by {ring.Height} in step {step + 1}");
            desk.Shot($"lesson-{step + 1}");
        }
        void Next(int step)
        {
            Assert.True(lesson.IsDone, $"Step {step + 1}, {lesson.Title}, was not noticed.");
            desk.Click(desk.Get<Button>("NextStep"));
            Assert.Equal(step + 1, lesson.Index);
            Assert.False(ring.IsVisible);
        }
        async Task PlayAsync()
        {
            desk.Click(desk.Get<Button>("PlayButton"));
            await desk.WaitAsync(() => lesson.IsDone, "the game to run", 120);
            desk.Window.PlayWindow!.Close();
            desk.Settle();
        }
        void Ready(string name)
        {
            var menu = (MenuFlyout)desk.Get<Button>("ReadyMade").Flyout!;
            menu.Items.OfType<MenuItem>().First(i => AutomationProperties.GetName(i) == name).RaiseEvent(new(MenuItem.ClickEvent));
            desk.Settle();
        }

        Shown(0);
        await PlayAsync();
        Next(0);

        Shown(1);
        var tiles = studio.Project.Tilesets[desk.Rooms.Room.Tileset].Tiles;
        desk.Rooms.Brush = new(Enumerable.Range(0, tiles.Length).First(i => tiles[i].Name?.StartsWith("path") == true));
        desk.Drag((3, 9), (12, 9));
        Assert.False(lesson.IsDone);
        desk.Drag((3, 10), (12, 10));
        desk.Shot("lesson-2-done");
        Next(1);

        Shown(2);
        ScreensTests.AddReady(desk, "Coin");
        foreach (int x in new[] { 4, 8, 12 }) { Assert.False(lesson.IsDone); desk.Drag((x, 5), (x, 5)); }
        Next(2);

        Shown(3);
        Ready("Someone to talk to");
        Next(3);

        Shown(4);
        var box = desk.Window.GetVisualDescendants().OfType<Avalonia.Controls.TextBox>().First(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == "Text");
        box.Text = "The coins fell from the moon!";
        desk.Settle();
        Next(4);

        Shown(5);
        string first = desk.Rooms.RoomId;
        desk.Click(desk.Button("Add a room"));
        string second = desk.Rooms.RoomId;
        Shown(5);
        desk.Click(desk.Button("Open full map"));
        var cards = desk.Get<RoomMap>().GetVisualDescendants().OfType<RoomCard>().ToDictionary(c => c.RoomId);
        var handle = desk.At(cards[first], new(RoomCard.CardWidth, RoomCard.CardHeight / 2));
        desk.Window.MouseMove(handle);
        desk.Window.MouseDown(handle, MouseButton.Left);
        desk.Window.MouseMove(desk.At(cards[second]));
        desk.Window.MouseUp(desk.At(cards[second]), MouseButton.Left);
        desk.Settle();
        desk.Shot("lesson-6-map");
        Next(5);

        desk.Rooms.Open(second);
        Shown(6);
        Assert.Equal(second, desk.Rooms.RoomId);
        ScreensTests.AddReady(desk, "Enemy");
        desk.Drag((12, 4), (12, 4));
        Next(6);

        Shown(7);
        Ready("The end of the game");
        Next(7);
        Assert.Contains(studio.Project.Rooms[second].Triggers, t => t.Name.StartsWith("The end"));

        Shown(8);
        var canvas = desk.Get<ArtCanvas>();
        var middle = desk.At(canvas);
        studio.Art.Colour = (byte)(studio.Art.Colour == 2 ? 3 : 2);
        desk.Window.MouseMove(middle);
        desk.Window.MouseDown(middle, MouseButton.Left);
        desk.Window.MouseMove(middle + new Vector(40, 0));
        desk.Window.MouseUp(middle + new Vector(40, 0), MouseButton.Left);
        desk.Settle();
        Next(8);

        Shown(9);
        desk.Click(desk.Get<Button>("AddScreenButton"));
        Assert.False(lesson.IsDone);
        Shown(9);
        desk.Get<Avalonia.Controls.TextBox>("HeadingBox").Text = "Moon coins";
        desk.Settle();
        Next(9);

        // It is remembered with the project, and goes on where it was.
        Assert.True(await studio.SaveAsync());
        Assert.Null(await studio.OpenAsync(Path.Combine(parent, "tide-house")));
        desk.Settle();
        Assert.False(lesson.IsOn);
        Assert.Null(await studio.StartLessonAsync(parent));
        desk.Settle();
        Assert.Equal((folder, 10), (desk.Folder, lesson.Index));

        Shown(10);
        await PlayAsync();
        Next(10);
        Assert.True(lesson.IsOver);
        desk.Shot("lesson-over");
        Assert.Empty(Validator.Check(studio.Project));
        var built = await studio.BuildAsync();
        Assert.True(built?.Succeeded);
        Assert.Empty(built!.Diagnostics);
        desk.Click(desk.Get<Button>("LeaveLesson"));
        Assert.False(lesson.IsOn);
        Assert.Empty(studio.Settings.Lessons);
    }

    [AvaloniaFact]
    public async Task A_step_can_be_skipped_and_gone_back_to()
    {
        await using var desk = await Desk.OpenAsync();
        await desk.Studio.SaveAsync();
        Assert.Null(await desk.Studio.StartLessonAsync(Path.GetDirectoryName(desk.Folder)!));
        desk.Settle();
        desk.Click(desk.Get<Button>("SkipStep"));
        desk.Click(desk.Get<Button>("SkipStep"));
        Assert.Equal(2, desk.Studio.Lesson.Index);
        desk.Click(desk.Button("Back"));
        Assert.Equal(1, desk.Studio.Lesson.Index);
        // Undoing the work takes the tick away again.
        ScreensTests.AddReady(desk, "Coin");
        desk.Click(desk.Get<Button>("SkipStep"));
        foreach (int x in new[] { 4, 8, 12 }) desk.Drag((x, 5), (x, 5));
        Assert.True(desk.Studio.Lesson.IsDone);
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.False(desk.Studio.Lesson.IsDone);
    }
}
