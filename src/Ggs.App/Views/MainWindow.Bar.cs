using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;

namespace Ggs.App.Views;

/// <summary>The bar at the top of the window.</summary>
public sealed partial class MainWindow
{
    private void PrepareBar()
    {
        ((MenuFlyout)PlaceButton.Flyout!).Opening += (_, _) => ListPlaces((MenuFlyout)PlaceButton.Flyout);
        ((MenuFlyout)ProjectButton.Flyout!).Opening += (_, _) => ListRecent();

        var list = new StackPanel { Spacing = 4, Width = 420, Margin = new(4) };
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight, Content = new ScrollViewer { MaxHeight = 420, Content = list } };
        flyout.Opening += (_, _) =>
        {
            list.Children.Clear();
            foreach (var problem in Studio.AllProblems) list.Children.Add(new ProblemRow { Go = p => { flyout.Hide(); Studio.GoTo(p); }, DataContext = problem });
        };
        ProblemsButton.Flyout = flyout;

        // The project is told to have changed in many ways. The bar is cheap to bring up to date.
        Studio.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName)) { ShowSaved(); ShowProblems(); FitDesk(); }
            else if (e.PropertyName is nameof(Studio.SavedText)) { ShowSaved(); FitDesk(); }
            else if (e.PropertyName is nameof(Studio.Context) or nameof(Studio.ProjectName) or nameof(Studio.Section) or nameof(Studio.PanelsHidden)) FitDesk();
        };
        // The side buttons of a mouse go back and forward, as in a browser.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (_dialogs > 0) return;
            var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            if (kind is not (PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed)) return;
            (kind == PointerUpdateKind.XButton1Pressed ? Studio.Back : Studio.Forward).Execute();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Loaded += (_, _) => FitDesk();
        ShowSaved();
        ShowProblems();
    }

    private void ShowSaved()
    {
        bool changed = Studio.Session?.IsChanged == true;
        SaveButton.Classes.Set("unsaved", changed);
        SaveIcon.Kind = changed ? "Save" : "Check";
        SaveWords.Text = changed ? "Save" : "Saved";
        ToolTip.SetTip(SaveButton, changed ? Studio.Settings.AutoSave ? $"{Studio.Save.Tip}. GGS also saves by itself." : Studio.Save.Tip : "Everything is saved");
    }

    private void ShowProblems()
    {
        var all = Studio.AllProblems;
        bool was = ProblemsButton.IsVisible;
        ProblemsButton.IsVisible = !all.IsEmpty;
        ProblemsIcon.Kind = all.HasErrors() ? "Error" : "Warning";
        ProblemsIcon.Classes.Set("error", all.HasErrors());
        ProblemsIcon.Classes.Set("warning", !all.HasErrors());
        ProblemsCount.Text = $"{all.Length}";
        string told = all.Length == 1 ? "1 problem" : $"{all.Length} problems";
        ToolTip.SetTip(ProblemsButton, $"{told}{(all.HasErrors() ? " to fix before the game can be built" : ". The game still builds")}");
        AutomationProperties.SetName(ProblemsButton, told);
        if (was != ProblemsButton.IsVisible) FitDesk();
    }

    /// <summary>Everything in the section that is open, with a tick at what is open now.</summary>
    private void ListPlaces(MenuFlyout menu)
    {
        menu.Items.Clear();
        var here = Studio.Places.Here;
        string kind = "";
        foreach (var (place, name) in Studio.Places.In(Studio.Section))
        {
            if (kind.Length > 0 && kind != place.Kind) menu.Items.Add(new Separator());
            kind = place.Kind;
            // An underscore in a name is no shortcut.
            var item = new MenuItem { Header = new TextBlock { Text = name }, ToggleType = MenuItemToggleType.Radio, IsChecked = place == here };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => Studio.Places.Open(place);
            menu.Items.Add(item);
        }
    }

    private void ListRecent()
    {
        RecentMenu.Items.Clear();
        foreach (string folder in Studio.Settings.Recent.Where(f => f != Studio.Folder && File.Exists(Path.Combine(f, ProjectStore.ProjectFile))).Take(8))
        {
            var item = new MenuItem { Header = new TextBlock { Text = Path.GetFileName(folder) } };
            AutomationProperties.SetName(item, Path.GetFileName(folder));
            ToolTip.SetTip(item, folder);
            item.Click += async (_, _) => { if (await Studio.OpenAsync(folder) is { } error) ((IShell)this).Notify(error, isError: true); };
            RecentMenu.Items.Add(item);
        }
        RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
    }

    private object? _fitted;

    /// <summary>What is needed most stays at any size. The rest comes in by its worth, as far as there is space, so that nothing is ever cut off.</summary>
    private void FitBar(double room)
    {
        // Words come from here and not from a binding, which could bring them only after they were measured.
        var now = (room, IsLoaded, Studio.ProjectName, Studio.Context, Studio.Section, Studio.PanelsHidden, UpdateButton.IsVisible, UpdateWords.Text, ProblemsButton.IsVisible ? ProblemsCount.Text : null, SaveWords.Text);
        if (now.Equals(_fitted)) return;
        _fitted = now;
        (ProjectTitle.Text, ContextText.Text) = (Studio.ProjectName, Studio.Context);

        // Widths come from the words, and every control is shown or hidden once: hiding one to try the rest would take the focus from it.
        const double grip = 40; // to take hold of the window
        const double icon = 16, edges = 2, step = 30 + 4, button = 30 + 8;
        static double Words(TextBlock t, double most = double.PositiveInfinity)
        {
            using var line = new TextLayout(t.Text ?? "", new Typeface(t.FontFamily, t.FontStyle, t.FontWeight), t.FontSize, null);
            return Math.Min(Math.Ceiling(line.WidthIncludingTrailingWhitespace) + 1, most);
        }
        static double Around(Button b) => b.Padding.Left + b.Padding.Right + edges;
        const double tightTitle = 90, tightName = 100, wideWords = 220;
        bool open = Studio.IsOpen, places = Studio.Section != Section.Build;
        double left = room - 8 - grip - (Around(ProjectButton) + Words(ProjectTitle, tightTitle) + 8 + icon) - 34;
        if (UpdateButton.IsVisible) left -= Around(UpdateButton) + icon + 8;
        if (ProblemsButton.IsVisible) left -= Around(ProblemsButton) + icon + 6 + Words(ProblemsCount) + 8;
        if (Studio.PanelsHidden) left -= button; // the way back is always there
        if (open) left -= TargetBox.Width + 8 + 84 + 8;
        bool Take(bool wanted, double width)
        {
            if (!wanted || left < width) return false;
            left -= width;
            return true;
        }

        UndoButton.IsVisible = RedoButton.IsVisible = Take(open, 2 * step);
        SaveButton.IsVisible = Take(open, step + edges);
        UpdateWords.IsVisible = UpdateButton.IsVisible && Take(true, 8 + Words(UpdateWords));
        PlayMore.IsVisible = Take(open, 1 + 12 + icon + edges);
        // Play and the arrow beside it look like one button.
        if (this.TryFindResource("ControlRadius", out var found) && found is CornerRadius r)
            (PlayButton.CornerRadius, PlayMore.CornerRadius) = (PlayMore.IsVisible ? new(r.TopLeft, 0, 0, r.BottomLeft) : r, new(0, r.TopRight, r.BottomRight, 0));
        PlaceArrow.IsVisible = PlaceButton.IsHitTestVisible = places;
        PlaceButton.IsVisible = Take(open, Around(PlaceButton) + Words(ContextText, tightName) + (places ? 6 + icon : 0) + 4);
        HelpButton.IsVisible = Take(true, button);
        WayLine.IsVisible = BackButton.IsVisible = ForwardButton.IsVisible = Take(open, 2 * step + 13);
        PastButton.IsVisible = Take(open, step);
        bool searchWords = Take(true, 150 - 34);
        PanelsButton.IsVisible = Studio.PanelsHidden || searchWords && Take(open, button);
        SaveWords.IsVisible = searchWords && SaveButton.IsVisible && Take(true, 6 + Words(SaveWords));
        double More(TextBlock t, double tight, bool shown) => searchWords && shown && Take(true, Words(t, wideWords) - Words(t, tight)) ? wideWords : tight;
        ContextText.MaxWidth = More(ContextText, tightName, PlaceButton.IsVisible);
        ProjectTitle.MaxWidth = More(ProjectTitle, tightTitle, true);
        bool wide = searchWords && Take(true, 260 - 150);
        SearchWords.IsVisible = SearchKey.IsVisible = searchWords;
        SearchWords.Text = wide ? "Search everything" : "Search";
        (SearchBox.Width, SearchBox.Padding) = (wide ? 260 : searchWords ? 150 : 34, searchWords ? new(10, 0) : new(8, 0));
    }
}
