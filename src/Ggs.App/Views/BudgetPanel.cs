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

/// <summary>
/// What the game takes up, always in view: one line while all is well, and a bar with advice for anything close to its
/// limit. The line opens to show everything, and the build page always does.
/// </summary>
public sealed class BudgetPanel : UserControl
{
    private readonly StackPanel _lines = new() { Spacing = 8 };
    private readonly StackPanel _alerts = new() { Spacing = 8 };
    private readonly Fold _fold;
    private readonly ScrollViewer _scroll = new() { Margin = new(0, 0, -12, 0) };
    private Studio? _studio;
    private string? _room;

    public BudgetPanel()
    {
        _lines.Margin = new(0, 0, 12, 0); // room for the scroll bar
        _scroll.Content = _lines;
        _fold = new() { Header = "Hardware budget", Key = "budget-all", StartsFolded = true, Content = _scroll };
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

    private void OnChanged(object? sender, PropertyChangedEventArgs e) { if (string.IsNullOrEmpty(e.PropertyName) && _studio?.Rooms.RoomId != _room || e.PropertyName is nameof(Studio.ColourBudget) or nameof(Studio.Section) or nameof(Studio.Budget) or nameof(Studio.CannotMeasure)) Show(); }

    private void Show()
    {
        bool build = _studio?.IsBuild == true;
        _room = _studio?.Rooms.RoomId;
        // Each page keeps its own folding: the build page starts open.
        if (_fold.Key != (build ? "budget" : "budget-all")) { (_fold.Key, _fold.StartsFolded) = (build ? "budget" : "budget-all", !build); }
        _lines.Children.Clear();
        _alerts.Children.Clear();
        _scroll.MaxHeight = _studio?.IsBuild == true ? 520 : 300;
        if (_studio is null) return;
        var tight = _studio.Budget.Where(NeedsCare).ToArray();
        int over = tight.Count(l => l.Level == BudgetLevel.Over);
        _fold.Header = _fold.IsOpen || build ? "Hardware budget"
            : _studio.Budget.IsEmpty ? _studio.CannotMeasure ? "Hardware: cannot be measured" : "Hardware: measuring"
            : over > 0 ? $"Hardware: {over} over the limit" : tight.Length > 0 ? $"Hardware: {tight.Length} near the limit" : "Hardware: all within limits";
        if (_studio.Budget.IsEmpty) { _lines.Children.Add(new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = _studio.CannotMeasure ? "Fix the problems in the project to measure it." : "Measuring" }); return; }
        // What needs care is said even when the rest is folded away.
        // Advice comes where it can be followed. Elsewhere the one line has to do.
        if (!_fold.IsOpen) { foreach (var line in tight.Where(l => IsFixedHere(_studio, l))) _alerts.Children.Add(Row(line)); return; }
        // The build page has room for everything. Elsewhere, what is fine and rarely matters stays out of the way.
        foreach (var line in _studio.Budget)
            if (_studio.IsBuild || line.Level != BudgetLevel.Fine || line.Name is not ("Sprites in a room" or "Work RAM")) _lines.Children.Add(Row(line));
        if (_studio.IsBuild && !_studio.ColourBudget.IsDefaultOrEmpty) foreach (var line in _studio.ColourBudget) _lines.Children.Add(Row(line));
    }

    /// <summary>Over its limit, or close enough to it that there is something to do about it.</summary>
    private static bool NeedsCare(BudgetLine line) => line.Level == BudgetLevel.Over || line.Level == BudgetLevel.Close && line.Advice is not null;

    private static bool IsFixedHere(Studio studio, BudgetLine line) => studio.Section switch
    {
        Section.Rooms => line.Room is not null && line.Room == studio.Rooms.RoomId,
        Section.Sprites => line.Name is "Background tiles" or "Sprite tiles",
        Section.Code => line.Name == "Work RAM",
        Section.Build => true,
        _ => false,
    };

    private StackPanel Row(BudgetLine line)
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
        if (_studio is { } studio && line.Advice is not null && line.Room is { } room && studio.IsOpen && studio.Project.Rooms.TryGetValue(room, out var there) && !(studio.IsRooms && studio.Rooms.RoomId == room))
        {
            var go = new Button { Content = $"Open {there.Name}", Classes = { "link" }, HorizontalAlignment = HorizontalAlignment.Left };
            go.Click += (_, _) => studio.Rooms.Open(room);
            row.Children.Add(go);
        }
        return row;
    }
}
