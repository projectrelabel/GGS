using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Everything can be reached in a small window and with large text: it is inside the window, or in something that scrolls.</summary>
public class FitTests
{
    /// <summary>The controls that stick out of the window, or out of a panel that hides what sticks out.</summary>
    internal static List<string> OutOfReach(Window window, Visual? within = null)
    {
        var found = new List<string>();
        foreach (var one in (within ?? window).GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or CheckBox or RadioButton or Slider or ListBox && c.IsEffectivelyVisible && c.TemplatedParent is null))
        {
            var place = new Rect(one.Bounds.Size);
            Visual from = one, at = one;
            while (at != window && at.GetVisualParent() is { } parent)
            {
                if (from.TransformToVisual(parent) is not { } way) break;
                var here = place.TransformToAABB(way);
                if (parent is ScrollViewer s)
                {
                    // What scrolls is as good as inside, if enough of it shows to use it.
                    bool down = s.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && s.Extent.Height > s.Viewport.Height + 1;
                    bool across = s.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && s.Extent.Width > s.Viewport.Width + 1;
                    if (s.Viewport.Height < Math.Min(40, here.Height)) { Add(here, parent); break; }
                    here = new(across ? 0 : here.X, down ? 0 : here.Y, across ? 1 : here.Width, down ? 1 : here.Height);
                    (from, place) = (parent, here);
                }
                if ((parent == window || parent.ClipToBounds) && parent is not ScrollContentPresenter && !new Rect(parent.Bounds.Size).Inflate(1.5).Contains(here)) { Add(here, parent); break; }
                at = parent;
            }
            void Add(Rect here, Visual parent)
            {
                string name = one is ContentControl { Content: string words } ? words : one.Name ?? Avalonia.Automation.AutomationProperties.GetName(one) ?? "";
                found.Add($"{one.GetType().Name} \"{name}\" at {here} in {parent.GetType().Name} {parent.Bounds.Size}");
            }
        }
        // Nor may two controls of one bar lie on top of each other.
        foreach (var bar in (within ?? window).GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("bar") && b.IsEffectivelyVisible))
        {
            var all = bar.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or CheckBox or RadioButton && c.IsEffectivelyVisible && c.TemplatedParent is null)
                .Select(c => (Control: c, Place: new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(bar)!.Value).Deflate(1))).ToList();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    if (all[i].Place.Intersects(all[j].Place)) found.Add($"{(all[i].Control as ContentControl)?.Content} and {(all[j].Control as ContentControl)?.Content} overlap");
        }
        return [.. found.Distinct()];
    }

    [AvaloniaTheory]
    [InlineData(1440, 900, 100)]
    [InlineData(1280, 680, 100)]
    [InlineData(900, 600, 100)]
    [InlineData(1280, 680, 150)]
    [InlineData(1440, 900, 200)]
    public async Task Everything_can_be_reached(int width, int height, int scale)
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = scale, project: false);
        (desk.Window.Width, desk.Window.Height) = (width, height);
        desk.Settle();
        string size = $"{width}x{height}-{scale}";
        var problems = new List<string>();
        void Look(string what, Visual? within = null) { desk.Shot($"fit-{size}-{what}"); problems.AddRange(OutOfReach(desk.Window, within).Select(p => $"{what}: {p}")); if (desk.Window.FindControl<ScrollViewer>("Around") is { IsEffectivelyVisible: true } around && around.Extent.Width > around.Viewport.Width + 1) problems.Add($"{what}: scrolls sideways"); }
        Look("welcome");
        async Task DialogAsync(string what, DialogModel model)
        {
            var shown = ((IShell)desk.Window).ShowDialogAsync(model);
            desk.Settle();
            desk.Settle();
            Look(what, desk.Window.FindControl<Control>("Dialogs"));
            model.Close();
            await desk.WaitAsync(() => shown.IsCompleted, what);
        }
        await DialogAsync("news", new NewsDialog(desk.Studio, News.All));
        await DialogAsync("history", new HistoryDialog(desk.Studio));
        await DialogAsync("new-project", new NewProjectDialog(desk.Studio) { Error = "This folder is in use already. Choose another name or another place to keep it." });
        using var folder = new Scratch();
        Assert.Null(await desk.Studio.CreateAsync("Tide house", folder.Path, [Target.GameGear, Target.MasterSystem]));
        desk.Settle();
        await DialogAsync("import", new ImportDialog(desk.Studio, "sea", new SourcePicture(64, 64, new byte[64 * 64 * 4]), true));
        await DialogAsync("project", new ProjectDialog(desk.Studio));
        await DialogAsync("preferences", new PreferencesDialog(desk.Studio) { ThemeIndex = 6 });
        await DialogAsync("keys", new ButtonsDialog(desk.Studio));
        await DialogAsync("search", new SearchDialog(desk.Studio));
        await DialogAsync("question", new QuestionDialog("Save the changes to a game with quite a long name?", "If you do not save, what you changed since the last time is lost. " + string.Concat(Enumerable.Repeat("The rooms, events and pictures that you changed are kept only in memory for now. ", 6)), "Save", "Do not save", false));
        foreach (var section in Enum.GetValues<Section>())
        {
            desk.Studio.Section = section;
            desk.Settle();
            Look($"section-{section}");
        }
        // And with something in each of them.
        desk.Studio.Section = Section.Rooms;
        desk.Rooms.ShowMap = true;
        Look("map");
        desk.Rooms.ShowMap = false;
        desk.Studio.Events.Add(desk.Rooms.RoomId);
        await desk.Studio.Events.CopySheetAsync();
        desk.Studio.Section = Section.Events;
        Look("event");
        desk.Studio.Section = Section.Music;
        desk.Studio.Music.NewSong();
        Look("song");
        desk.Studio.Section = Section.Screens;
        desk.Studio.Screens.Open(0);
        desk.Studio.Screens.Add();
        Look("title-screen");
        Assert.True(problems.Count == 0, string.Join('\n', problems));
    }

    [AvaloniaFact]
    public async Task Windows_open_no_larger_than_the_screen()
    {
        // 1920 by 1080 with Windows at 125% and at 150%, less the bar at the bottom.
        foreach (var free in new[] { new Size(1536, 816), new Size(1280, 672) })
        {
            await using var desk = await Desk.OpenAsync(project: false);
            Assert.True(desk.Window.Fit(Fitting.Room(free)));
            Assert.True(desk.Window.Width <= free.Width - 16 && desk.Window.Height <= free.Height - 40);
            Assert.True(desk.Window.MinHeight <= desk.Window.Height);
            Assert.False(desk.Window.Fit(Fitting.Room(free)));
            desk.Settle();
            var shown = ((IShell)desk.Window).ShowDialogAsync(new NewsDialog(desk.Studio, News.All));
            desk.Settle();
            desk.Settle();
            var ok = desk.Button("OK");
            Assert.True(desk.At(ok).Y + 20 < free.Height - 40);
            // The last words of the oldest version can be scrolled to.
            var page = desk.Get<NewsView>().GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(page.Extent.Height > page.Viewport.Height);
            desk.Window.MouseWheel(desk.At(page), new Vector(0, -500));
            desk.Settle();
            Assert.Equal(page.Extent.Height, page.Offset.Y + page.Viewport.Height, 1.0);
            desk.Shot($"news-end-{free.Width}");
            desk.Click(ok);
            await shown;
        }
    }

    [AvaloniaFact]
    public async Task Every_version_can_be_read_about()
    {
        await using var desk = await Desk.OpenAsync(project: false);
        desk.Studio.WhatsNew.Execute();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<NewsView>().Any(), "what is new");
        desk.Click(desk.Button("Version history"));
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<HistoryView>().Any(), "the history");
        var view = desk.Get<HistoryView>();
        var list = desk.Get<ListBox>("First");
        Assert.Equal(News.All.Length, list.ItemCount);
        Assert.StartsWith(Updates.Version, (string)list.Items[0]!, StringComparison.Ordinal);
        desk.Shot("history");
        list.SelectedIndex = News.All.Length - 1;
        desk.Settle();
        string[] words = [.. view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
        Assert.Contains($"Version {News.All[^1].Version}", words);
        Assert.All(News.All[^1].Changes, c => Assert.Contains(c.Text, words));
        desk.Press(Key.Escape);
        await desk.WaitAsync(() => !desk.Window.GetVisualDescendants().OfType<HistoryView>().Any(), "the history to close");
    }

    [AvaloniaFact]
    public async Task Esc_closes_every_dialog()
    {
        await using var desk = await Desk.OpenAsync();
        var left = new List<string>();
        foreach (var model in new DialogModel[] { new NewsDialog(desk.Studio, News.All), new HistoryDialog(desk.Studio), new NewProjectDialog(desk.Studio), new ProjectDialog(desk.Studio), new PreferencesDialog(desk.Studio), new ButtonsDialog(desk.Studio), new SearchDialog(desk.Studio), new QuestionDialog("Sure?", "Really?", "Yes", "No", false) })
        {
            var shown = ((IShell)desk.Window).ShowDialogAsync(model);
            desk.Settle();
            desk.Settle();
            desk.Press(Key.Escape);
            for (int i = 0; i < 20 && !shown.IsCompleted; i++) { await Task.Delay(20); desk.Settle(); }
            if (!shown.IsCompleted) { left.Add($"{model.Title}, focus on {desk.Window.FocusManager?.GetFocusedElement()}"); model.Close(); await desk.WaitAsync(() => shown.IsCompleted, "it to close"); }
        }
        Assert.Empty(left);
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ggs-ui-" + Guid.NewGuid().ToString("n"));
        public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } }
    }
}
