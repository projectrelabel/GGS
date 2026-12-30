using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.App.Views;

/// <summary>The running game. Arrow keys move, Z and X are the two buttons, Enter is Start or Pause.</summary>
public sealed class PlayWindow : Window
{
    private static readonly Dictionary<Key, Keys> Pad = new()
    {
        [Key.Up] = Keys.Up, [Key.Down] = Keys.Down, [Key.Left] = Keys.Left, [Key.Right] = Keys.Right,
        [Key.Z] = Keys.One, [Key.X] = Keys.Two, [Key.Enter] = Keys.Start,
    };
    private readonly PlaySession _session;
    private readonly Screen _screen = new();
    private readonly TextBlock _hint = new() { Classes = { "muted" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private Keys _held;
    private int _waiting;

    private sealed class Screen : Control
    {
        public WriteableBitmap? Picture;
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
    }

    public PlayWindow(PlaySession session)
    {
        _session = session;
        var hw = HardwareProfile.For(session.Target);
        (Title, Width, Height) = (session.Title, hw.ViewWidth * (hw.ViewWidth < 200 ? 4 : 3) + 32, hw.ViewHeight * (hw.ViewWidth < 200 ? 4 : 3) + 76);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _hint.Text = $"Arrows move, Z is 1, X is 2, Enter is {(session.Target == Target.GameGear ? "Start" : "Pause")}";
        var pause = new ToggleButton { Classes = { "quiet" }, Content = "Freeze", Focusable = false };
        pause.IsCheckedChanged += (_, _) => session.Paused = pause.IsChecked == true;
        var reset = new Button { Classes = { "quiet" }, Content = "Restart", Focusable = false };
        reset.Click += (_, _) => session.Reset();
        var bar = new DockPanel { Margin = new(12, 4), Children = { reset, pause, _hint } };
        DockPanel.SetDock(reset, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(pause, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Bottom);
        AutomationProperties.SetName(_screen, "Game screen");
        Content = new DockPanel { Children = { bar, new Border { Classes = { "canvas" }, Padding = new(8), Child = _screen } } };
        session.FrameReady += frame =>
        {
            Frames++;
            // Drop frames instead of queueing them if the window falls behind.
            if (Interlocked.Exchange(ref _waiting, 1) == 0) Dispatcher.UIThread.Post(() => { _waiting = 0; Show(frame); }, DispatcherPriority.Render);
        };
        session.Failed += message => Dispatcher.UIThread.Post(() => _hint.Text = message);
        Deactivated += (_, _) => { _held = Keys.None; session.Hold(_held); }; // a key let go elsewhere is never reported here
    }

    /// <summary>How many frames the emulator has sent.</summary>
    internal int Frames { get; private set; }

    private void Show(Frame frame)
    {
        if (_screen.Picture is null || _screen.Picture.PixelSize != new Avalonia.PixelSize(frame.Width, frame.Height)) _screen.Picture = Pictures.Create(frame.Width, frame.Height);
        var pixels = new uint[frame.Width * frame.Height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = 0xFF000000u | (uint)frame.Rgba[i * 4] << 16 | (uint)frame.Rgba[i * 4 + 1] << 8 | frame.Rgba[i * 4 + 2];
        Pictures.Fill(_screen.Picture, pixels);
        _screen.InvalidateVisual();
    }

    protected override void OnOpened(EventArgs e) { base.OnOpened(e); _session.Start(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) { Close(); return; }
        if (!Pad.TryGetValue(e.Key, out var key)) return;
        _session.Hold(_held |= key);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (Pad.TryGetValue(e.Key, out var key)) _session.Hold(_held &= ~key);
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        await _session.DisposeAsync();
    }
}
