using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;

namespace Ggs.App.Controls;

/// <summary>A bar of tools that stays on one line. What does not fit is in a menu at its end, called "More".</summary>
public sealed class ToolRow : Panel
{
    /// <summary>Stands at the right, and makes way before the others do.</summary>
    public static readonly AttachedProperty<bool> AtEndProperty = AvaloniaProperty.RegisterAttached<ToolRow, Control, bool>("AtEnd");
    public static bool GetAtEnd(Control c) => c.GetValue(AtEndProperty);
    public static void SetAtEnd(Control c, bool value) => c.SetValue(AtEndProperty, value);

    private const double Gap = 4, Between = 8;
    private readonly Button _more = new() { Name = "MoreTools", Content = "More", Classes = { "quiet" } };
    private readonly MenuFlyout _menu = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
    private readonly Dictionary<Control, IDisposable> _away = [];
    private readonly Dictionary<Control, double> _widths = [];

    public ToolRow()
    {
        Mark.SetIcon(_more, "More");
        ToolTip.SetTip(_more, "The tools that do not fit here");
        _more.Flyout = _menu;
        _menu.Opening += (_, _) => { _menu.Items.Clear(); foreach (var c in Tools.Where(_away.ContainsKey)) Offer(c); };
        Children.Add(_more);
    }

    private IEnumerable<Control> Tools => Children.Where(c => c != _more);
    /// <summary>Whether the tool is meant to be seen, leaving aside that there may be no space for it.</summary>
    private static bool Wanted(Control c) => c.GetBaseValue(IsVisibleProperty).GetValueOrDefault(true);

    protected override Size MeasureOverride(Size availableSize)
    {
        var all = Tools.Where(Wanted).ToList();
        foreach (var c in Tools.Where(c => !_widths.ContainsKey(c))) Keep(c);
        foreach (var c in Tools.Where(c => !_away.ContainsKey(c) && c.IsVisible)) Keep(c);
        double Width(Control c) => _widths.GetValueOrDefault(c) is > 0 and var w ? w + Gap : 0;
        void Keep(Control c) { c.Measure(Size.Infinity); if (c.IsVisible) _widths[c] = c.DesiredSize.Width; }

        // What is in use stays, and so does the first tool.
        var away = new List<Control>();
        double left = availableSize.Width - all.Sum(Width) + Gap - Between;
        if (left < 0)
        {
            _more.IsVisible = true;
            _more.Measure(Size.Infinity);
            left -= _more.DesiredSize.Width + Gap;
            foreach (var c in all.Where(GetAtEnd).Reverse().Concat(all.Where(c => !GetAtEnd(c)).Skip(1).Reverse()))
            {
                if (left >= 0) break;
                if (Width(c) == 0 || c is RadioButton { IsChecked: true }) continue;
                away.Add(c);
                left += Width(c);
            }
        }
        else _more.IsVisible = false;

        // This outranks what the tool's own binding says, and gives way to it again when it is taken back.
        foreach (var c in Tools)
            if (away.Contains(c) && !_away.ContainsKey(c)) _away[c] = c.SetValue(IsVisibleProperty, false, BindingPriority.Animation)!;
            else if (!away.Contains(c) && _away.Remove(c, out var held)) { held.Dispose(); Keep(c); }
        double high = Children.Where(c => c.IsVisible).Select(c => c.DesiredSize.Height).DefaultIfEmpty(0).Max();
        return new(Math.Min(availableSize.Width, all.Except(away).Sum(Width) + (_more.IsVisible ? _more.DesiredSize.Width : 0) + Between), high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0, right = finalSize.Width;
        void Put(Control c, double at) => c.Arrange(new(at, 0, c.DesiredSize.Width, finalSize.Height));
        foreach (var c in Tools.Where(c => c.IsVisible && !GetAtEnd(c))) { Put(c, x); x += c.DesiredSize.Width + (c.DesiredSize.Width > 0 ? Gap : 0); }
        foreach (var c in Tools.Where(c => c.IsVisible && GetAtEnd(c)).Reverse().Prepend(_more).Where(c => c.IsVisible)) { right -= c.DesiredSize.Width; Put(c, right); right -= c.DesiredSize.Width > 0 ? Gap : 0; }
        return finalSize;
    }

    private void Offer(Control tool)
    {
        if (tool is Panel group) { foreach (var c in group.Children.Where(c => c.IsVisible)) Offer(c); return; }
        if (tool is not Button button) return;
        string name = AutomationProperties.GetName(button) is { Length: > 0 } said ? said : button.Content as string ?? "";
        string? icon = Mark.GetIcon(button) ?? (button.Content as Icon)?.Kind;
        var item = new MenuItem { Header = name, IsEnabled = button.IsEffectivelyEnabled, Icon = icon is null ? null : new Icon { Kind = icon } };
        ToolTip.SetTip(item, ToolTip.GetTip(button));
        AutomationProperties.SetName(item, name);
        if (button is ToggleButton { IsChecked: true }) item.Icon = new Icon { Kind = "Check" };
        item.Click += (_, _) =>
        {
            if (button is RadioButton choice) choice.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            else if (button is ToggleButton toggle) toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, toggle.IsChecked != true);
            else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            InvalidateMeasure(); // what is in use now comes out of the menu
        };
        _menu.Items.Add(item);
    }
}
