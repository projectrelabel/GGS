using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>The whole of a long level in one strip. A frame shows which part is in the editor above, and can be dragged along.</summary>
public sealed class LevelStrip : Control
{
    private RoomCanvas? _canvas;
    private bool _drag;
    private const double Edge = 12;

    public LevelStrip()
    {
        Focusable = true;
        Cursor = new(StandardCursorType.Hand);
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public RoomCanvas? Canvas
    {
        get => _canvas;
        set
        {
            if (_canvas is not null) _canvas.Drawn -= Changed;
            _canvas = value;
            if (_canvas is not null) _canvas.Drawn += Changed;
        }
    }
    private void Changed()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private Room? Level => _canvas?.Editor is { HasRoom: true } editor && editor.Room.IsLong ? editor.Room : null;

    protected override Size MeasureOverride(Size available)
    {
        if (Level is not { } room || double.IsInfinity(available.Width)) return default;
        return new(0, Math.Clamp((available.Width - Edge * 2) * room.Height / room.Width, 24, 72) + Edge);
    }

    /// <summary>Where the picture of the level is on this control.</summary>
    private Rect Place(Room room)
    {
        double scale = Math.Min((Bounds.Width - Edge * 2) / (room.Width * 8), (Bounds.Height - Edge) / (room.Height * 8));
        var size = new Size(room.Width * 8, room.Height * 8) * scale;
        return new(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2), size);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Panel"), new(Bounds.Size)); // also what makes all of it take clicks
        if (Level is not { } room || _canvas is not { Whole: { } picture } || picture.PixelSize.Width != room.Width * 8) return;
        var (place, project) = (Place(room), _canvas.Editor!.Studio.Project);
        double scale = place.Width / (room.Width * 8);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
            context.DrawImage(picture, new(0, 0, room.Width * 8, room.Height * 8), place);
        void Dot(int x, int y, IBrush brush)
        {
            var at = place.TopLeft + new Point((x * 8 + 8) * scale, (y * 8 + 8) * scale);
            context.DrawEllipse(Brushes.Black, null, at, 3.5, 3.5);
            context.DrawEllipse(brush, null, at, 2.5, 2.5);
        }
        foreach (var o in room.Objects) Dot(o.X, o.Y, project.Objects.GetValueOrDefault(o.Kind)?.Touch == TouchAction.Checkpoint ? this.Token("Success") : Brushes.White);
        if (project.Settings.Player is var start && start.Room == _canvas.Editor.RoomId) Dot(start.X, start.Y, this.Token("Accent"));

        var seen = _canvas.Seen;
        var frame = new Rect(place.X + seen.X * scale, place.Y, seen.Width * scale, place.Height).Intersect(place.Inflate(2));
        var dim = new SolidColorBrush(Colors.Black, 0.45);
        if (frame.X > place.X) context.FillRectangle(dim, new(place.TopLeft, new Point(frame.X, place.Bottom)));
        if (frame.Right < place.Right) context.FillRectangle(dim, new(new Point(frame.Right, place.Y), place.BottomRight));
        context.DrawRectangle(new Pen(Brushes.Black, 4), frame);
        context.DrawRectangle(new Pen(IsFocused ? this.Token("Accent") : Brushes.White, 2), frame);
    }

    private void GoTo(Point at)
    {
        if (Level is { } room && Place(room) is var place) _canvas!.CentreOn((at.X - place.X) / place.Width * room.Width * 8);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus(NavigationMethod.Pointer);
        e.Pointer.Capture(this);
        _drag = e.Handled = true;
        GoTo(e.GetPosition(this));
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); if (_drag) GoTo(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag = false; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _drag = false; }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_canvas is null || Level is null) return;
        _canvas.CentreOn(_canvas.Seen.Center.X - (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * 64);
        e.Handled = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || Level is not { } room) return;
        var seen = _canvas!.Seen;
        double? to = e.Key switch
        {
            Key.Left => seen.Center.X - 64, Key.Right => seen.Center.X + 64, Key.PageUp => seen.Center.X - seen.Width * 0.8, Key.PageDown => seen.Center.X + seen.Width * 0.8,
            Key.Home => 0, Key.End => room.Width * 8, _ => null,
        };
        if (to is not { } x) return;
        _canvas.CentreOn(x);
        e.Handled = true;
    }
}
