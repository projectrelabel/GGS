using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Compiler;

namespace Ggs.App.Views;

/// <summary>What the game takes up, always in view. Anything close to its limit says what to do about it.</summary>
public sealed class BudgetPanel : UserControl
{
    private readonly StackPanel _lines = new() { Spacing = 8 };
    private readonly StackPanel _alerts = new() { Spacing = 8 };
    private readonly Fold _fold;
    private readonly ScrollViewer _scroll = new() { Margin = new(0, 0, -12, 0) };
    private Studio? _studio;

    public BudgetPanel()
    {
        _lines.Margin = new(0, 0, 12, 0); // room for the scroll bar
        _scroll.Content = _lines;
        _fold = new() { Header = "Hardware budget", Key = "budget", Content = _scroll };
        _fold.PropertyChanged += (_, e) => { if (e.Property == Fold.IsOpenProperty) Show(); };
        Content = new StackPanel
        {
            Margin = new(12),
            Spacing = 8,
            Children = { new Border { Classes = { "divider" }, Margin = new(0, 0, 0, 4) }, _fold, _alerts },
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_studio is not null) _studio.PropertyChanged -= OnChanged;
        _studio = DataContext as Studio;
        if (_studio is not null) _studio.PropertyChanged += OnChanged;
        Show();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName is nameof(Studio.ColourBudget) or nameof(Studio.Section) or nameof(Studio.Budget) or nameof(Studio.CannotMeasure)) Show(); }

    private void Show()
    {
        _lines.Children.Clear();
        _alerts.Children.Clear();
        _scroll.MaxHeight = _studio?.IsBuild == true ? 520 : 300;
        if (_studio is null) return;
        if (_studio.Budget.IsEmpty) { _lines.Children.Add(new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = _studio.CannotMeasure ? "Fix the problems in the project to measure it." : "Measuring" }); return; }
        // What is too much is said even when the rest is folded away.
        if (!_fold.IsOpen) { foreach (var line in _studio.Budget.Where(l => l.Level == BudgetLevel.Over)) _alerts.Children.Add(Row(line)); return; }
        // The build page has room for everything. Elsewhere, what is fine and rarely matters stays out of the way.
        foreach (var line in _studio.Budget)
            if (_studio.IsBuild || line.Level != BudgetLevel.Fine || line.Name is not ("Sprites in a room" or "Work RAM")) _lines.Children.Add(Row(line));
        if (_studio.IsBuild && !_studio.ColourBudget.IsDefaultOrEmpty) foreach (var line in _studio.ColourBudget) _lines.Children.Add(Row(line));
    }

    private static StackPanel Row(BudgetLine line)
    {
        string? state = line.Level switch { BudgetLevel.Over => "error", BudgetLevel.Close when line.Advice is not null => "warning", _ => null };
        var text = new TextBlock { Classes = { "number" }, Text = line.Text };
        DockPanel.SetDock(text, Avalonia.Controls.Dock.Right);
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (state is not null) name.Children.Add(new Icon { Kind = state == "error" ? "Error" : "Warning", Classes = { state }, Width = 14, Height = 14 });
        name.Children.Add(new TextBlock { Classes = { "muted" }, Text = line.Name });
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = line.Share };
        if (state is not null) bar.Classes.Add(state);
        AutomationProperties.SetName(bar, $"{line.Name}, {line.Text}");
        var row = new StackPanel { Spacing = 4, Children = { new DockPanel { Children = { text, name } }, bar } };
        if (line.Advice is not null) row.Children.Add(new TextBlock { Classes = { "body" }, TextWrapping = TextWrapping.Wrap, Text = line.Advice });
        return row;
    }
}
