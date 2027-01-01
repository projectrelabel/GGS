using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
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
using Role = Avalonia.Input.WindowDecorationsElementRole;

namespace Ggs.App.Tests;

/// <summary>The top of the window that GGS draws. What Windows makes of it, such as snapping, cannot be tried here.</summary>
public sealed class BarTests
{
    /// <summary>What Windows is told about a place: the nearest control around it that has a role.</summary>
    private static Role RoleAt(Window window, Point at)
    {
        for (var v = window.GetVisualAt(at, c => c is IInputElement { IsHitTestVisible: true, IsEffectivelyVisible: true }); v is not null; v = v.GetVisualParent())
            if (WindowDecorationProperties.GetElementRole(v) is not Role.None and var role) return role;
        return Role.None;
    }

    private static Button WindowButton(Window window, string name) => window.GetVisualDescendants().OfType<WindowButtons>().Single(b => b.IsEffectivelyVisible).Children.OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);
    private static Rect Place(Window window, Control c) => new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(window)!.Value);

    [AvaloniaTheory]
    [InlineData(1440, 900, 100, false)]
    [InlineData(900, 600, 100, true)]
    [InlineData(1280, 680, 150, false)]
    [InlineData(1280, 680, 150, true)]
    [InlineData(1440, 900, 200, false)]
    public async Task The_header_is_a_title_bar_that_can_still_be_clicked(int width, int height, int scale, bool update)
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = scale, updates: new FakeUpdates { Newer = update ? "9.9.9" : null });
        (desk.Window.Width, desk.Window.Height) = (width, height);
        if (update) await desk.Studio.Updates.StartAsync();
        desk.Settle();
        desk.Settle();
        desk.Shot($"bar-{width}x{height}-{scale}{(update ? "-update" : "")}");
        var header = desk.Window.FindControl<Grid>("Header")!;
        var all = header.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox && c.IsEffectivelyVisible && c.TemplatedParent is null).Concat(desk.Get<WindowButtons>().Children).ToList();
        // These are there at any size. What else fits is for TopBarTests.
        foreach (string name in (string[])["ProjectButton", "UndoButton", "RedoButton", "SaveButton", "SearchBox", "TargetBox", "PlayButton", .. update ? ["UpdateButton"] : Array.Empty<string>()]) Assert.Contains(all, c => c.Name == name);
        foreach (var c in all)
        {
            var place = Place(desk.Window, c);
            Assert.True(new Rect(desk.Window.Bounds.Size).Inflate(1).Contains(place), $"{c.Name} is at {place}");
            Assert.Equal(c.Parent is WindowButtons ? WindowDecorationProperties.GetElementRole(c) : Role.User, RoleAt(desk.Window, place.Center));
            Assert.All(all.Where(o => o != c), o => Assert.False(Place(desk.Window, o).Deflate(1).Intersects(place.Deflate(1)), $"{c.Name} and {o.Name} overlap"));
        }
        Assert.All(desk.Get<WindowButtons>().Children, b => Assert.True(b.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single() is { Data: not null, Stroke: not null, IsEffectivelyVisible: true }));
        // Somewhere to take hold of the window, and the very corner closes it.
        int free = Enumerable.Range(0, width).Count(x => RoleAt(desk.Window, new(x, 22 * scale / 100.0)) == Role.TitleBar);
        Assert.True(free >= 40 * scale / 100, $"{free} to hold");
        Assert.Equal(Role.CloseButton, RoleAt(desk.Window, new(desk.Window.Bounds.Width - 1, 0)));
        Assert.Equal(default, desk.Window.FindControl<ScrollViewer>("Around")!.Offset); // the panels start at their top
        // Below the bar nothing is part of it.
        Assert.Equal(Role.User, RoleAt(desk.Window, new(width / 2.0, height / 2.0)));
    }

    [AvaloniaFact]
    public async Task The_window_buttons_work()
    {
        await using var desk = await Desk.OpenAsync();
        var window = desk.Window;
        window.MouseMove(Place(window, WindowButton(window, "Close")).Center);
        desk.Shot("bar-close");
        desk.Click(WindowButton(window, "Maximise"));
        Assert.Equal(WindowState.Maximized, window.WindowState);
        desk.Shot("bar-maximised");
        desk.Click(WindowButton(window, "Restore"));
        Assert.Equal(WindowState.Normal, window.WindowState);
        desk.Click(WindowButton(window, "Minimise"));
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.WindowState = WindowState.Normal;
        desk.Studio.Session!.MarkSaved(desk.Studio.Project);
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        desk.Click(WindowButton(window, "Close"));
        await desk.WaitAsync(() => closed, "the window to close");
    }

    [AvaloniaTheory]
    [InlineData(1440, 900, 200)]
    [InlineData(900, 600, 100)]
    public async Task Dialogs_leave_the_window_buttons_free(int width, int height, int scale)
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = scale);
        (desk.Window.Width, desk.Window.Height) = (width, height);
        foreach (var model in new DialogModel[] { new NewsDialog(desk.Studio, News.All), new HistoryDialog(desk.Studio), new PreferencesDialog(desk.Studio), new SearchDialog(desk.Studio), new ImportDialog(desk.Studio, "sea", new SourcePicture(64, 64, new byte[64 * 64 * 4]), true) })
        {
            var shown = ((IShell)desk.Window).ShowDialogAsync(model);
            for (int i = 0; i < 5; i++) { desk.Settle(); await Task.Delay(30); }
            var view = desk.Window.GetVisualDescendants().OfType<UserControl>().Last(v => v.DataContext == model);
            var (place, buttons) = (Place(desk.Window, view), Place(desk.Window, desk.Get<WindowButtons>()));
            desk.Shot($"bar-{scale}-{model.GetType().Name}");
            Assert.False(place.Intersects(buttons), $"{model.Title} at {place} meets the buttons at {buttons}");
            Assert.Equal(Role.CloseButton, RoleAt(desk.Window, buttons.TopRight + new Point(-5, 5)));
            Assert.Equal(Role.TitleBar, RoleAt(desk.Window, new(width / 2.0, 3)));
            Assert.Equal(Role.User, RoleAt(desk.Window, place.Center));
            model.Close();
            await desk.WaitAsync(() => shown.IsCompleted, model.Title);
        }
        desk.Settle();
        Assert.False(desk.Window.FindControl<Border>("Grip")!.IsVisible);
    }

    [AvaloniaFact]
    public async Task Windows_can_draw_the_top_instead()
    {
        await using var desk = await Desk.OpenAsync();
        ((IShell)desk.Window).ShowGuide();
        desk.Settle();
        var guide = desk.Window.OwnedWindows.OfType<GuideWindow>().Single();
        Shots.Save(guide, "bar-guide");
        Assert.True(desk.Window.ExtendClientAreaToDecorationsHint && guide.ExtendClientAreaToDecorationsHint);
        Assert.Equal(Role.TitleBar, RoleAt(guide, new(200, 10)));
        Assert.Equal(Role.User, RoleAt(guide, new(200, 200)));
        Assert.Equal(Role.CloseButton, RoleAt(guide, new(guide.Bounds.Width - 3, 3)));

        var choice = new PreferencesDialog(desk.Studio) { BarIndex = 1 };
        desk.Settle();
        Assert.False(desk.Window.ExtendClientAreaToDecorationsHint || guide.ExtendClientAreaToDecorationsHint);
        Assert.DoesNotContain(desk.Window.GetVisualDescendants().Concat(guide.GetVisualDescendants()).OfType<WindowButtons>(), b => b.IsEffectivelyVisible);
        Assert.Equal(new Thickness(8, 0), desk.Window.FindControl<Grid>("Header")!.Margin);
        desk.Shot("bar-windows");

        choice.BarIndex = 0;
        desk.Settle();
        Assert.True(desk.Window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(2, desk.Window.GetVisualDescendants().Concat(guide.GetVisualDescendants()).OfType<WindowButtons>().Count(b => b.IsEffectivelyVisible));
        desk.Click(desk.Get<Button>("SearchBox"));
        Assert.NotNull(desk.Window.GetVisualDescendants().OfType<SearchView>().FirstOrDefault());
        desk.Press(Key.Escape);
        WindowButton(guide, "Close").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        desk.Settle();
        Assert.Empty(desk.Window.OwnedWindows);
    }
}
