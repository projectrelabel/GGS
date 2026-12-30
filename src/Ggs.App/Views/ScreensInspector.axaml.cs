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

    public ScreensInspector() => InitializeComponent();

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
        _updating = false;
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

    private void Remove(object? sender, RoutedEventArgs e) => _screens?.Remove();
    private void AddCount(object? sender, RoutedEventArgs e) => _screens?.AddCount();
}
