using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Dir = Avalonia.Layout.Orientation;

namespace Ggs.App.Controls;

/// <summary>A side panel that a narrow window has no space for: a tab at the edge, which slides the panel over the editor.</summary>
public sealed class SideDrawer
{
    private readonly Func<Control> _make;
    private readonly TextBlock _name = new() { VerticalAlignment = VerticalAlignment.Center }, _title = new() { Classes = { "title" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Panel _inside = new();
    private bool _made;

    /// <param name="make">Makes what it holds, when it is first needed.</param>
    public SideDrawer(string name, bool right, Func<Control> make)
    {
        _make = make;
        Tab = new()
        {
            Name = name + "Tab", Classes = { "quiet", "edge" }, IsVisible = false, VerticalAlignment = VerticalAlignment.Top, Padding = new(6, 12), Margin = right ? new(4, 0, 0, 0) : new(0, 0, 4, 0),
            Content = new LayoutTransformControl { LayoutTransform = new RotateTransform(right ? 90 : -90), Child = _name },
        };
        var close = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Close" } };
        AutomationProperties.SetName(close, "Close the panel");
        ToolTip.SetTip(close, "Close the panel (Esc)");
        close.Click += (_, _) => Close(true);
        DockPanel.SetDock(close, Avalonia.Controls.Dock.Right);
        var head = new DockPanel { Margin = new(12, 6, 6, 0), Children = { close, _title } };
        DockPanel.SetDock(head, Avalonia.Controls.Dock.Top);
        Panel = new()
        {
            Name = name + "Drawer", Classes = { "drawer" }, IsVisible = false, Width = 288, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new DockPanel { Children = { head, _inside } },
        };
        KeyboardNavigation.SetTabNavigation(Panel, KeyboardNavigationMode.Continue);
        Tab.Click += (_, _) => { if (IsOpen) Close(false); else Open(); };
        Panel.KeyDown += (_, e) => { if (e is { Key: Key.Escape, Handled: false }) { Close(true); e.Handled = true; } };
    }

    public Button Tab { get; }
    public Border Panel { get; }
    public bool IsOpen => Panel.IsVisible;
    public event Action? Opened;

    public void Call(string title)
    {
        (_name.Text, _title.Text) = (title, title);
        AutomationProperties.SetName(Tab, $"Panel: {title}");
        ToolTip.SetTip(Tab, $"Show or hide the panel \"{title}\"");
    }

    /// <summary>Whether the panel lives here now, and not beside the editor.</summary>
    public void Use(bool here)
    {
        Tab.IsVisible = here;
        if (here) return;
        Close(false);
        // The one beside the editor takes over, and two would both follow every change.
        _inside.Children.Clear();
        _made = false;
    }

    public void Open()
    {
        if (!Tab.IsVisible || IsOpen) return;
        if (!_made) { _inside.Children.Add(_make()); _made = true; }
        Panel.IsVisible = true;
        Tab.Classes.Set("on", true);
        Opened?.Invoke();
    }

    public void Close(bool focus)
    {
        if (!IsOpen) return;
        Panel.IsVisible = false;
        Tab.Classes.Set("on", false);
        if (focus) Tab.Focus();
    }
}
