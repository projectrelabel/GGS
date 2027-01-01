using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Emulation;
using Ursa.Controls;

namespace Ggs.App.Views;

/// <summary>
/// The running game, on one console or on both side by side with the same buttons held.
/// Unless the preferences say otherwise, arrow keys move, Z and X are the two buttons and Enter is Start or Pause.
/// Game controllers work too.
/// </summary>
public sealed class PlayWindow : Window
{
    private readonly Buttons _buttons;
    private const double PanelWidth = 280;
    private readonly IReadOnlyList<PlaySession> _sessions;
    private readonly HashSet<string> _stops;
    private readonly TextBlock _hint = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ToggleButton _freeze = new() { Classes = { "quiet" }, Content = "Freeze", Focusable = false };
    private readonly ToggleButton _fast = new() { Classes = { "quiet" }, Content = "Fast", Focusable = false };
    private readonly Button _return;
    private readonly ProgressBar _load = new() { Minimum = 0, Maximum = 100, MinWidth = 0 };
    private readonly TextBlock _loadText = new() { Classes = { "number", "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly Queue<int> _loads = [];
    private readonly TextBlock _where = new() { Classes = { "number" } };
    private readonly List<NumericIntUpDown> _values = [];
    private readonly Border _inside;
    private readonly string _keyboard;
    private string _keys;
    private readonly IPads? _pads;
    private Keys _held, _padHeld;
    private bool _showing;

    /// <summary>One console's picture.</summary>
    private sealed class Screen : Control
    {
        public WriteableBitmap? Picture;
        public int Waiting;

        public override void Render(DrawingContext context)
        {
            if (Picture is null) return;
            var size = Picture.PixelSize;
            // Whole multiples keep every pixel square and sharp.
            double scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
            if (scale >= 1) scale = Math.Floor(scale);
            var place = new Avalonia.Rect(Bounds.Size).CenterRect(new(0, 0, size.Width * scale, size.Height * scale));
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None })) context.DrawImage(Picture, place);
        }

        public void Show(Frame frame)
        {
            if (Picture is null || Picture.PixelSize != new Avalonia.PixelSize(frame.Width, frame.Height)) Picture = Pictures.Create(frame.Width, frame.Height);
            var pixels = new uint[frame.Width * frame.Height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 0xFF000000u | (uint)frame.Rgba[i * 4] << 16 | (uint)frame.Rgba[i * 4 + 1] << 8 | frame.Rgba[i * 4 + 2];
            Pictures.Fill(Picture, pixels);
            InvalidateVisual();
        }
    }

    /// <param name="stops">The names of the places to stop at. The window changes this, so that they last until the next play.</param>
    public PlayWindow(IReadOnlyList<PlaySession> sessions, HashSet<string> stops, IPads? pads = null, Buttons? buttons = null)
    {
        (_sessions, _stops, _pads, _buttons) = (sessions, stops, pads, buttons ?? new());
        bool both = sessions.Count > 1;
        var screens = new Grid { ColumnDefinitions = new(string.Join(',', sessions.Select(s => $"{HardwareProfile.For(s.Target).ViewWidth}*"))) };
        double wide = 0, high = 0;
        for (int i = 0; i < sessions.Count; i++)
        {
            var (session, hw) = (sessions[i], HardwareProfile.For(sessions[i].Target));
            int zoom = both ? 2 : hw.ViewWidth < 200 ? 4 : 3;
            wide += hw.ViewWidth * zoom + 16;
            high = Math.Max(high, hw.ViewHeight * zoom);
            var screen = new Screen();
            AutomationProperties.SetName(screen, both ? $"Game screen, {hw.DisplayName}" : "Game screen");
            var place = new DockPanel { Margin = new(8) };
            if (both)
            {
                // The same keys go to both, so only one is heard. Two almost in step would sound like an echo.
                session.Muted = i > 0;
                var name = new TextBlock { Text = hw.DisplayName + (i > 0 ? ", silent" : ""), Classes = { "muted" }, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 8) };
                DockPanel.SetDock(name, Avalonia.Controls.Dock.Top);
                place.Children.Add(name);
            }
            place.Children.Add(screen);
            Grid.SetColumn(place, i);
            screens.Children.Add(place);
            bool first = i == 0;
            session.FrameReady += frame =>
            {
                if (first) Frames++;
                // Drop frames instead of queueing them if the window falls behind.
                if (Interlocked.Exchange(ref screen.Waiting, 1) == 0) Dispatcher.UIThread.Post(() => { screen.Waiting = 0; screen.Show(frame); }, DispatcherPriority.Render);
            };
            session.Failed += message => Dispatcher.UIThread.Post(() => _hint.Text = message);
            session.Stopped += point => Dispatcher.UIThread.Post(() => OnStopped(session, point));
        }
        Title = both ? $"{sessions[0].Title} and {HardwareProfile.For(sessions[1].Target).DisplayName}" : sessions[0].Title;
        (Width, Height) = (wide + 16, high + (both ? 128 : 104));
        this.FitItsScreen(); // the picture then takes the largest whole size that fits
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _hint.Text = _keys = _keyboard = _buttons.Line(both ? "Start or Pause" : sessions[0].Target == Target.GameGear ? "Start" : "Pause");

        _freeze.IsCheckedChanged += (_, _) => Freeze(_freeze.IsChecked == true);
        ToolTip.SetTip(_freeze, "F8");
        _fast.IsCheckedChanged += (_, _) => { foreach (var s in sessions) s.Fast = _fast.IsChecked == true; };
        ToolTip.SetTip(_fast, $"Run {PlaySession.FastTimes} times as fast, without sound (F7)");
        var keep = Quiet("Keep moment", "Remember this moment of the game, in place of the last one (F2)", Keep);
        _return = Quiet("Go back", "Go back to the moment you kept (F3)", Return);
        _return.IsEnabled = false;
        var step = Quiet("Step", "Run one more frame, then freeze (F9)", Step);
        var reset = Quiet("Restart", "Switch the console off and on. Its saved game is kept.", () => { foreach (var s in sessions) s.Reset(); });
        var look = new ToggleButton { Classes = { "quiet" }, Content = "Look inside", Focusable = false };
        ToolTip.SetTip(look, "Watch and change the game's variables, and choose where it stops");
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Children = { look, keep, _return, _fast, _freeze, step, reset } };
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        var bar = new StackPanel { Margin = new(12, 4, 12, 8), Spacing = 4, Children = { row, _hint } };
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Bottom);
        _inside = new() { Classes = { "panel" }, Width = PanelWidth, IsVisible = false, CornerRadius = default, Child = Inside() };
        DockPanel.SetDock(_inside, Avalonia.Controls.Dock.Right);
        look.IsCheckedChanged += (_, _) => { _inside.IsVisible = look.IsChecked == true; Width += _inside.IsVisible ? PanelWidth : -PanelWidth; };
        Content = new DockPanel { Children = { bar, _inside, new Border { Classes = { "canvas" }, Child = screens } } };
        sessions[0].Looked += inside => Dispatcher.UIThread.Post(() => { Show(inside); Looked?.Invoke(inside); }, DispatcherPriority.Background);
        Deactivated += (_, _) => { _held = _padHeld = Keys.None; Hold(); }; // a key let go elsewhere is never reported here
        foreach (var s in sessions) s.StopAt(s.StopPoints.Where(p => stops.Contains(p.Symbol)));
        if (pads is null) return;
        pads.Held += keys => Dispatcher.UIThread.Post(() => { _padHeld = IsActive ? keys : Keys.None; Hold(); }, DispatcherPriority.Input);
        pads.Found += about => Dispatcher.UIThread.Post(() =>
        {
            bool showing = _hint.Text == _keys;
            _keys = about ?? _keyboard;
            if (showing) _hint.Text = _keys;
            ToolTip.SetTip(_hint, about is null ? null : $"{about}. Its stick or arrows move, and Start is {(both ? "Start or Pause" : sessions[0].Target == Target.GameGear ? "Start" : "Pause")}. {_keyboard}");
        });
    }

    private static Button Quiet(string words, string tip, Action run)
    {
        var button = new Button { Classes = { "quiet" }, Content = words, Focusable = false };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => run();
        return button;
    }

    /// <summary>How many frames the first emulator has sent.</summary>
    internal int Frames { get; private set; }
    internal bool IsFrozen => _freeze.IsChecked == true;
    internal string Hint => _hint.Text ?? "";
    /// <summary>Raised on the user interface thread each time the first game was looked into.</summary>
    internal event Action<Inside>? Looked;

    // ---- Looking inside

    private DockPanel Inside()
    {
        var session = _sessions[0];
        // These two stay in view while the rest scrolls.
        var top = new StackPanel { Margin = new(12, 12, 12, 4), Spacing = 16 };
        var all = new StackPanel { Margin = new(12), Spacing = 16 };
        // A number that changes would scroll itself into view, away from what the user looks at.
        all.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= e.TargetObject is not InputElement { IsKeyboardFocusWithin: true });
        top.Children.Add(new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "title" }, Text = "Player" }, _where } });
        AutomationProperties.SetName(_load, "How much of the time the game uses");
        top.Children.Add(new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "title" }, Text = "Speed" }, _load, _loadText } });
        var variables = new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "title" }, Text = "Variables" } } };
        for (int i = 0; i < session.Variables.Length; i++)
        {
            int index = i;
            var value = new NumericIntUpDown { Minimum = 0, Maximum = 255, Width = 90, Value = session.Variables[i].Start };
            AutomationProperties.SetName(value, session.Variables[i].Name);
            value.ValueChanged += (_, e) => { if (!_showing && e.NewValue is { } now) foreach (var s in _sessions) s.SetVariable(index, (byte)now); };
            _values.Add(value);
            DockPanel.SetDock(value, Avalonia.Controls.Dock.Right);
            variables.Children.Add(new DockPanel { Children = { value, new TextBlock { Text = session.Variables[i].Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } });
        }
        variables.Children.Add(new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = session.Variables.IsEmpty ? "This game has none yet. Events make them." : "Type a number to change one while the game runs." });
        all.Children.Add(variables);
        var stops = new StackPanel { Spacing = 4, Children = { new TextBlock { Classes = { "title" }, Text = "Stop when this runs", Margin = new(0, 0, 0, 4) } } };
        foreach (var point in session.StopPoints)
        {
            var box = new CheckBox { IsChecked = _stops.Contains(point.Symbol), Content = new TextBlock { Text = point.Name, TextWrapping = TextWrapping.Wrap }, Focusable = false };
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _stops.Add(point.Symbol); else _stops.Remove(point.Symbol);
                foreach (var s in _sessions) s.StopAt(s.StopPoints.Where(p => _stops.Contains(p.Symbol)));
            };
            stops.Children.Add(box);
        }
        stops.Children.Add(new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = session.StopPoints.IsEmpty ? "Events and script functions can be chosen here once the game has some." : "The game freezes when it is about to run, before its conditions are looked at." });
        all.Children.Add(stops);
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        return new() { Children = { top, new ScrollViewer { Content = all } } };
    }

    private void Show(Inside inside)
    {
        if (!_inside.IsVisible) return;
        _where.Text = $"{inside.Room}\nColumn {(inside.X + 4) / 8}, row {(inside.Y + 4) / 8}";
        // The busiest of about the last second, because single frames go by too fast to read.
        _loads.Enqueue(inside.Load);
        while (_loads.Count > 60) _loads.Dequeue();
        int most = _loads.Max();
        _load.Value = Math.Min(most, 100);
        _load.Classes.Set("error", most >= 100);
        _load.Classes.Set("warning", most is >= 85 and < 100);
        _loadText.Text = $"{most}% of the time for a frame{(most >= 100 ? ", so the game slows down" : most >= 85 ? ", nearly full" : "")}";
        _showing = true;
        for (int i = 0; i < _values.Count && i < inside.Variables.Length; i++)
            if (!_values[i].IsKeyboardFocusWithin && _values[i].Value != inside.Variables[i]) _values[i].Value = inside.Variables[i];
        _showing = false;
    }

    private void OnStopped(PlaySession session, StopPoint point)
    {
        // Both consoles run the same game, so when one stops the other waits for it.
        foreach (var other in _sessions) if (other != session) other.Frozen = true;
        _freeze.IsChecked = true;
        _hint.Text = $"Stopped at {point.Name}";
    }

    private void Freeze(bool frozen)
    {
        foreach (var s in _sessions) s.Frozen = frozen;
        _freeze.Content = frozen ? "Continue" : "Freeze";
        if (!frozen) _hint.Text = _keys;
    }

    private void Step()
    {
        if (!IsFrozen) _freeze.IsChecked = true;
        foreach (var s in _sessions) s.Step();
    }

    private void Keep()
    {
        foreach (var s in _sessions) s.KeepMoment();
        _return.IsEnabled = true;
        _hint.Text = "Kept this moment. F3 goes back to it.";
    }

    private void Return()
    {
        if (!_return.IsEnabled) return;
        foreach (var s in _sessions) s.ReturnToMoment();
        _hint.Text = _keys;
    }

    private void Hold() { foreach (var s in _sessions) s.Hold(_held | _padHeld); }

    protected override void OnOpened(EventArgs e) { base.OnOpened(e); foreach (var s in _sessions) s.Start(); _pads?.Start(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        switch (e.Key)
        {
            case Key.Escape: Close(); return;
            case Key.F2: Keep(); return;
            case Key.F3: Return(); return;
            case Key.F7: _fast.IsChecked = _fast.IsChecked != true; return;
            case Key.F8: _freeze.IsChecked = !IsFrozen; return;
            case Key.F9: Step(); return;
        }
        if (_buttons.ButtonOf(e.Key) is var key && key == Keys.None) return;
        _held |= key;
        Hold();
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_buttons.ButtonOf(e.Key) is var key && key == Keys.None) return;
        _held &= ~key;
        Hold();
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _pads?.Dispose();
        foreach (var s in _sessions) await s.DisposeAsync();
    }
}
