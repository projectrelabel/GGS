using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Ggs.App.Controls;

/// <summary>Not a plain button, so that it has a look of its own.</summary>
public sealed class WindowButton : Button
{
    public static readonly StyledProperty<Geometry?> ShapeProperty = AvaloniaProperty.Register<WindowButton, Geometry?>(nameof(Shape));
    public Geometry? Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    protected override Type StyleKeyOverride => typeof(WindowButton);
}

/// <summary>Minimise, maximise and close, in the colours of the theme.</summary>
public sealed class WindowButtons : StackPanel
{
    public const double ButtonWidth = 46;
    private static readonly Geometry Grow = Geometry.Parse("M0.5 2.5 a2 2 0 0 1 2 -2 h6 a2 2 0 0 1 2 2 v6 a2 2 0 0 1 -2 2 h-6 a2 2 0 0 1 -2 -2 Z");
    private static readonly Geometry Shrink = Geometry.Parse("M0.5 4.5 a2 2 0 0 1 2 -2 h4 a2 2 0 0 1 2 2 v4 a2 2 0 0 1 -2 2 h-4 a2 2 0 0 1 -2 -2 Z M3.5 0.5 h4 a3 3 0 0 1 3 3 v4");
    private readonly WindowButton _grow;
    private Window? _window;

    public WindowButtons()
    {
        Orientation = Orientation.Horizontal;
        Add("Minimise", Geometry.Parse("M0.5 5.5 h10"), WindowDecorationsElementRole.MinimizeButton, w => w.WindowState = WindowState.Minimized);
        _grow = Add("Maximise", Grow, WindowDecorationsElementRole.MaximizeButton, w => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Add("Close", Geometry.Parse("M0.5 0.5 l10 10 M10.5 0.5 l-10 10"), WindowDecorationsElementRole.CloseButton, w => w.Close()).Classes.Add("close");
    }

    private WindowButton Add(string name, Geometry shape, WindowDecorationsElementRole role, Action<Window> run)
    {
        // Never in the Tab order, as in any other window. Alt+Space and Alt+F4 are the keys for these.
        var button = new WindowButton { Width = ButtonWidth, Shape = shape, Focusable = false, VerticalAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(button, name);
        // Windows then knows them: pointing at maximise shows its choice of layouts.
        WindowDecorationProperties.SetElementRole(button, role);
        button.Click += (_, _) => { if (_window is not null) run(_window); };
        Children.Add(button);
        return button;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if ((_window = TopLevel.GetTopLevel(this) as Window) is null) return;
        _window.PropertyChanged += OnWindowChanged;
        Show(_window);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null) _window.PropertyChanged -= OnWindowChanged;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == Window.WindowStateProperty && sender is Window window) Show(window); }

    private void Show(Window window)
    {
        bool full = window.WindowState == WindowState.Maximized;
        _grow.Shape = full ? Shrink : Grow;
        AutomationProperties.SetName(_grow, full ? "Restore" : "Maximise");
    }
}

/// <summary>The top of a window, drawn by GGS in place of the one that Windows draws.</summary>
public sealed class WindowBar : LayoutTransformControl
{
    public const double BarHeight = 32;

    /// <summary>Whether GGS can draw the top of its windows on this system.</summary>
    public static bool IsPossible { get; internal set; } = OperatingSystem.IsWindows();

    private WindowBar(Window window, double scale)
    {
        var words = new TextBlock { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        words[!TextBlock.TextProperty] = window[!Window.TitleProperty];
        var buttons = new WindowButtons();
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        Child = new DockPanel { Height = BarHeight, Background = Brushes.Transparent, Children = { buttons, words } };
        LayoutTransform = new ScaleTransform(scale, scale);
        WindowDecorationProperties.SetElementRole(this, WindowDecorationsElementRole.TitleBar);
    }

    /// <summary>Puts a bar above what the window holds, and makes the window that much higher.</summary>
    public static void AddTo(Window window, bool themed, double scale = 1)
    {
        if (!IsPossible) return;
        var (bar, rest) = (new WindowBar(window, scale), (Control)window.Content!);
        window.Content = null;
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        window.Content = new DockPanel { Children = { bar, rest } };
        if (themed) window.Height += BarHeight * scale;
        Use(window, themed, BarHeight * scale);
    }

    /// <summary>Chooses who draws the top of the window. This can change while it is open.</summary>
    public static void Use(Window window, bool themed, double height)
    {
        themed &= IsPossible;
        if ((window.Content as DockPanel)?.Children[0] is WindowBar bar) bar.IsVisible = themed;
        window.WindowDecorationsTheme = Nothing;
        // All of the window takes clicks, also right under its top edge, except what says that it is a title bar.
        WindowDecorationProperties.SetElementRole(window, themed ? WindowDecorationsElementRole.User : WindowDecorationsElementRole.None);
        window.ExtendClientAreaTitleBarHeightHint = themed ? height : -1;
        window.ExtendClientAreaToDecorationsHint = themed;
    }

    public static void Use(Window window, bool themed)
    {
        if ((window.Content as DockPanel)?.Children[0] is WindowBar { LayoutTransform: ScaleTransform s }) Use(window, themed, BarHeight * s.ScaleY);
    }

    /// <summary>Keeps the library from drawing its own title and buttons over these.</summary>
    private static readonly ControlTheme Nothing = new(typeof(WindowDrawnDecorations));
}
