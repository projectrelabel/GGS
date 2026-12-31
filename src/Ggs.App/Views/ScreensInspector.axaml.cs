using System.ComponentModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

public sealed partial class ScreensInspector : UserControl
{
    private readonly List<Action> _updates = [];
    private ScreensEditor? _screens;
    private bool _updating;

    private readonly List<Action> _entryUpdates = [];
    private readonly SwatchPicker _paper = new("Behind the words"), _ink = new("Words and letters"), _line = new("Frame");

    public ScreensInspector()
    {
        InitializeComponent();
        Swatches.Children.AddRange([_paper, _ink, _line]);
        _paper.Picked += c => _screens?.SetPaper(c);
        _ink.Picked += c => _screens?.SetInk(c);
        _line.Picked += c => _screens?.SetLine(c);
        var flyout = new Flyout { Placement = PlacementMode.LeftEdgeAlignedTop };
        flyout.Opening += (_, _) => flyout.Content = OrnamentMenu.For(_screens!, flyout.Hide);
        AddOrnamentButton.Flyout = flyout;
        // The name is taken when it is finished, because two screens may not share one.
        CardNameBox.LostFocus += (_, _) => TakeName();
        CardNameBox.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) TakeName(); };
    }
    private void TakeName()
    {
        if (_screens is not { IsCard: true } screens) return;
        screens.CardName = CardNameBox.Text ?? "";
        CardNameBox.Text = screens.CardName;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_screens is not null) _screens.PropertyChanged -= OnChanged;
        _screens = (DataContext as Studio)?.Screens;
        if (_screens is not null) _screens.PropertyChanged += OnChanged;
        Show();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Show();

    /// <summary>Rows are only made anew when their number changes, so that choosing something keeps the focus.</summary>
    private void Show()
    {
        if (_screens is not { } screens) return;
        _updating = true;
        if (Counts.Children.Count != screens.Counts.Length)
        {
            Counts.Children.Clear();
            _updates.Clear();
            for (int i = 0; i < screens.Counts.Length; i++) Counts.Children.Add(Row(screens, i));
        }
        foreach (var update in _updates) update();
        if (EntryRows.Children.Count != screens.Entries.Length)
        {
            EntryRows.Children.Clear();
            _entryUpdates.Clear();
            for (int i = 0; i < screens.Entries.Length; i++) EntryRows.Children.Add(EntryRow(screens, i));
        }
        foreach (var update in _entryUpdates) update();
        if (!CardNameBox.IsKeyboardFocusWithin) CardNameBox.Text = screens.CardName;
        if (screens.Colours is { } c)
        {
            _paper.Show(c.Palette, screens.Look.Paper, c.Paper);
            _ink.Show(c.Palette, screens.Look.Ink, c.Ink);
            _line.Show(c.Palette, screens.Look.Line, c.Line);
        }
        Swatches.IsVisible = screens.Colours is not null;
        _line.IsVisible = screens.HasFrame;
        _updating = false;
    }

    private Border EntryRow(ScreensEditor screens, int i)
    {
        var text = new TextBox { MaxLength = ScreenEntry.Width, PlaceholderText = "Its name" };
        AutomationProperties.SetName(text, $"Name of entry {i + 1}");
        text.TextChanged += (_, _) => { if (!_updating) screens.SetEntryText(i, text.Text); };
        _entryUpdates.Add(() => { if (text.Text != screens.Entries[i].Text) text.Text = screens.Entries[i].Text; });
        ComboBox Choice(string name, Func<IReadOnlyList<string>> all, Func<int, int> get, Action<int, int> set)
        {
            var box = new ComboBox { PlaceholderText = "Choose", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            AutomationProperties.SetName(box, $"{name} of entry {i + 1}");
            box.SelectionChanged += (_, _) => { if (!_updating && box.SelectedIndex >= 0) set(i, box.SelectedIndex); };
            _entryUpdates.Add(() => { box.ItemsSource = all(); box.SelectedIndex = get(i); });
            return box;
        }
        Grid Labelled(string label, Control control)
        {
            Grid.SetColumn(control, 1);
            return new() { ColumnDefinitions = new("76,*"), ColumnSpacing = 4, Children = { new TextBlock { Text = label, Classes = { "muted" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, control } };
        }
        Button Small(string icon, string tip, Action run)
        {
            var button = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = icon } };
            ToolTip.SetTip(button, tip);
            AutomationProperties.SetName(button, $"{tip}, entry {i + 1}");
            button.Click += (_, _) => run();
            return button;
        }
        var up = Small("ArrowUp", "Move up", () => screens.MoveEntry(i, -1));
        var delete = Small("Delete", "Remove it", () => screens.RemoveEntry(i));
        up.IsEnabled = i > 0;
        Grid.SetColumn(up, 1);
        Grid.SetColumn(delete, 2);
        return new()
        {
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 4, Children = { text, up, delete } },
                    Choice("Way on", () => screens.GoesNames, screens.GoesIndex, screens.SetGoes),
                    Labelled("Star after", Choice("Star", () => screens.DoneNames, screens.DoneIndex, screens.SetDone)),
                    Labelled("Locked until", Choice("Lock", () => screens.NeedsNames, screens.NeedsIndex, screens.SetNeeds)),
                },
            },
        };
    }

    private Grid Row(ScreensEditor screens, int i)
    {
        var icon = new ComboBox { ItemsSource = ScreensEditor.IconNames };
        var variable = new ComboBox { PlaceholderText = "Choose" };
        AutomationProperties.SetName(icon, $"Picture of count {i + 1}");
        AutomationProperties.SetName(variable, $"Variable of count {i + 1}");
        icon.SelectionChanged += (_, _) => { if (!_updating && icon.SelectedIndex >= 0) screens.SetCount(i, screens.Counts[i] with { Icon = (HudIcon)icon.SelectedIndex }); };
        variable.SelectionChanged += (_, _) => { if (!_updating && variable.SelectedIndex >= 0) screens.SetCount(i, screens.Counts[i] with { Variable = screens.VariableNames[variable.SelectedIndex] }); };
        _updates.Add(() =>
        {
            icon.SelectedIndex = (int)screens.Counts[i].Icon;
            variable.ItemsSource = screens.VariableNames;
            variable.SelectedIndex = screens.VariableNames.ToList().IndexOf(screens.Counts[i].Variable);
        });
        var delete = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Delete" } };
        ToolTip.SetTip(delete, "Take it off the screen");
        AutomationProperties.SetName(delete, $"Take count {i + 1} off the screen");
        delete.Click += (_, _) => screens.RemoveCount(i);
        Grid.SetColumn(variable, 1);
        Grid.SetColumn(delete, 2);
        return new Grid { ColumnDefinitions = new("92,*,Auto"), ColumnSpacing = 4, Children = { icon, variable, delete } };
    }

    private void AddEntry(object? sender, RoutedEventArgs e) => _screens?.AddEntry();
    private void ShowIt(object? sender, RoutedEventArgs e) => _screens?.ShowIt();
    private void RemoveOrnament(object? sender, RoutedEventArgs e) => _screens?.RemoveChosen();
    private void CopyLook(object? sender, RoutedEventArgs e) => _screens?.CopyLook();
    private void DrawWeapon(object? sender, RoutedEventArgs e) => _screens?.DrawWeapon();
    private void Remove(object? sender, RoutedEventArgs e) => _screens?.Remove();
    private void AddCount(object? sender, RoutedEventArgs e) => _screens?.AddCount();
}
