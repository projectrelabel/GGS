using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Controls;

/// <summary>A picture with a frame around the part that is used. Drag to draw a new frame, or drag its edges. Arrow keys move it, and with Shift they change its size.</summary>
public sealed class PartPicker : Control
{
    private const double Reach = 8;
    private PortTool? _tool;
    private SourcePicture? _source;
    private WriteableBitmap? _picture;
    private Area? _drawn; // while the mouse is down
    private Point _from;
    private Area _start;
    private int _edgeX, _edgeY; // -1 for left or top, 1 for right or bottom
    private bool _new;

    static PartPicker()
    {
        ClipToBoundsProperty.OverrideDefaultValue<PartPicker>(true);
        FocusableProperty.OverrideDefaultValue<PartPicker>(true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_tool is not null) _tool.PropertyChanged -= OnChanged;
        _tool = DataContext as PortTool;
        if (_tool is not null) _tool.PropertyChanged += OnChanged;
        InvalidateVisual();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(PortTool.Source) or nameof(PortTool.Part)) InvalidateVisual(); }

    /// <summary>Where the picture is, and how large one of its pixels is shown.</summary>
    private (Rect Place, double Scale) Layout()
    {
        if (_tool?.Source is not { } s) return (default, 1);
        double scale = Math.Min((Bounds.Width - 2 * Reach) / s.Width, (Bounds.Height - 2 * Reach) / s.Height);
        scale = Math.Clamp(scale, 0.01, 16);
        return (new Rect(Bounds.Size).CenterRect(new(0, 0, s.Width * scale, s.Height * scale)), scale);
    }

    /// <summary>The middle of one of the picture's pixels, for tests.</summary>
    public Point PointOf(double x, double y) { var (place, scale) = Layout(); return new(place.X + x * scale, place.Y + y * scale); }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        if (_tool?.Source is not { } s) return;
        if (_source != s)
        {
            var pixels = new uint[s.Width * s.Height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (uint)(s.Rgba[i * 4 + 3] << 24 | s.Rgba[i * 4] << 16 | s.Rgba[i * 4 + 1] << 8 | s.Rgba[i * 4 + 2]);
            (_source, _picture) = (s, Pictures.From(pixels, s.Width, s.Height));
        }
        var (place, scale) = Layout();
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = scale > 2 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality })) context.DrawImage(_picture!, place);
        var part = _drawn ?? _tool.Part;
        var frame = new Rect(place.X + part.X * scale, place.Y + part.Y * scale, part.Width * scale, part.Height * scale);
        var shade = new SolidColorBrush(Colors.Black, 0.6);
        context.FillRectangle(shade, new(place.X, place.Y, place.Width, frame.Y - place.Y));
        context.FillRectangle(shade, new(place.X, frame.Bottom, place.Width, Math.Max(0, place.Bottom - frame.Bottom)));
        context.FillRectangle(shade, new(place.X, frame.Y, frame.X - place.X, frame.Height));
        context.FillRectangle(shade, new(frame.Right, frame.Y, Math.Max(0, place.Right - frame.Right), frame.Height));
        // Dark under light can be seen on any picture.
        context.DrawRectangle(null, new Pen(Brushes.Black, 3), frame);
        var line = this.Token("Accent");
        context.DrawRectangle(null, new Pen(line, IsFocused ? 2 : 1), frame);
        foreach (double x in new[] { frame.X, frame.Center.X, frame.Right })
            foreach (double y in new[] { frame.Y, frame.Center.Y, frame.Bottom })
                if ((x, y) != (frame.Center.X, frame.Center.Y)) context.DrawRectangle(line, new Pen(Brushes.Black, 1), new Rect(x - 4, y - 4, 8, 8));
    }

    private (int X, int Y) EdgeAt(Point p)
    {
        var (place, scale) = Layout();
        var part = _tool!.Part;
        double left = place.X + part.X * scale, top = place.Y + part.Y * scale, right = left + part.Width * scale, bottom = top + part.Height * scale;
        if (p.X < left - Reach || p.X > right + Reach || p.Y < top - Reach || p.Y > bottom + Reach) return (0, 0);
        // A very small frame keeps some room inside to start a new one.
        double reachX = Math.Min(Reach, (right - left) / 4), reachY = Math.Min(Reach, (bottom - top) / 4);
        return (p.X < left + reachX ? -1 : p.X > right - reachX ? 1 : 0, p.Y < top + reachY ? -1 : p.Y > bottom - reachY ? 1 : 0);
    }

    private Point InPicture(Point p) { var (place, scale) = Layout(); return new((p.X - place.X) / scale, (p.Y - place.Y) / scale); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_tool?.Source is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        (_edgeX, _edgeY) = EdgeAt(e.GetPosition(this));
        _new = _edgeX == 0 && _edgeY == 0;
        (_from, _start, _drawn) = (InPicture(e.GetPosition(this)), _tool.Part, _tool.Part);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_tool?.Source is not { } s) return;
        var at = e.GetPosition(this);
        if (_drawn is null)
        {
            var (x, y) = EdgeAt(at);
            Cursor = new(x == 0 && y == 0 ? StandardCursorType.Cross : x == 0 ? StandardCursorType.SizeNorthSouth : y == 0 ? StandardCursorType.SizeWestEast : x == y ? StandardCursorType.TopLeftCorner : StandardCursorType.TopRightCorner);
            return;
        }
        var to = InPicture(at);
        double left = _new ? Math.Min(_from.X, to.X) : _start.X + (_edgeX < 0 ? to.X - _from.X : 0), right = _new ? Math.Max(_from.X, to.X) : _start.X + _start.Width + (_edgeX > 0 ? to.X - _from.X : 0);
        double top = _new ? Math.Min(_from.Y, to.Y) : _start.Y + (_edgeY < 0 ? to.Y - _from.Y : 0), bottom = _new ? Math.Max(_from.Y, to.Y) : _start.Y + _start.Height + (_edgeY > 0 ? to.Y - _from.Y : 0);
        int l = (int)Math.Round(Math.Clamp(left, 0, s.Width - 1)), t = (int)Math.Round(Math.Clamp(top, 0, s.Height - 1));
        // A click without a drag is not a new frame.
        if (_new && (right - left < 4 || bottom - top < 4)) _drawn = _start;
        else _drawn = new(l, t, Math.Max(1, (int)Math.Round(Math.Clamp(right, 0, s.Width)) - l), Math.Max(1, (int)Math.Round(Math.Clamp(bottom, 0, s.Height)) - t));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drawn is { } part && _tool is not null) { _drawn = null; _tool.Part = part; }
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _drawn = null; InvalidateVisual(); }
    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var (x, y) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if ((x, y) == (0, 0) || _tool?.Source is not { } s) return;
        var p = _tool.Part;
        _tool.Part = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            ? p with { Width = Math.Clamp(p.Width + x, 1, s.Width - p.X), Height = Math.Clamp(p.Height + y, 1, s.Height - p.Y) }
            : p with { X = Math.Clamp(p.X + x, 0, s.Width - p.Width), Y = Math.Clamp(p.Y + y, 0, s.Height - p.Height) };
        e.Handled = true;
    }
}
