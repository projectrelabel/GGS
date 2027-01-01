using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Ggs.App.Controls;

/// <summary>A handle that moves a line within its list, by dragging it or with the arrow keys. The others make space while it is dragged.</summary>
public sealed class Grip : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    private readonly Func<IReadOnlyList<Control>> _lines;
    private readonly int _index;
    private readonly Action<int> _move;
    private readonly DispatcherTimer _scroll;
    private List<Rect> _places = [];
    private Point _start, _at;
    private Vector _offset;
    private bool _held, _dragging;
    private int _to;

    /// <param name="lines">Everything in the list, in its order.</param>
    /// <param name="index">Which of them this handle moves.</param>
    /// <param name="move">Told the new place.</param>
    public Grip(string what, int index, Func<IReadOnlyList<Control>> lines, Action<int> move)
    {
        (_lines, _index, _move) = (lines, index, move);
        Classes.Add("icon");
        Classes.Add("quiet");
        Content = new Icon { Kind = "Grip" };
        Cursor = new(StandardCursorType.SizeNorthSouth);
        ToolTip.SetTip(this, $"Drag to move {what}. The up and down arrows do it too.");
        AutomationProperties.SetName(this, $"Move {what}");
        _scroll = new(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) => ScrollAlong());
        _scroll.Stop();
    }

    private ScrollViewer? Around => this.FindAncestorOfType<ScrollViewer>();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Up or Key.Down)
        {
            int to = _index + (e.Key == Key.Up ? -1 : 1);
            if (to >= 0 && to < _lines().Count) _move(to);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _dragging) { Stop(); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Around is not { } around) return;
        e.Pointer.Capture(this);
        (_held, _dragging, _start, _at, _offset, _to) = (true, false, e.GetPosition(around), e.GetPosition(around), around.Offset, _index);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_held || Around is not { } around) return;
        _at = e.GetPosition(around);
        if (!_dragging && Math.Abs(_at.Y - _start.Y) < 5) return;
        if (!_dragging)
        {
            _dragging = true;
            _places = [.. _lines().Select(l => l.Bounds)];
            _lines()[_index].ZIndex = 1;
            _lines()[_index].Opacity = 0.8;
            _scroll.Start();
        }
        Follow(around);
    }

    private void Follow(ScrollViewer around)
    {
        var lines = _lines();
        if (lines.Count != _places.Count) { Stop(); return; }
        double by = _at.Y - _start.Y + around.Offset.Y - _offset.Y;
        var mine = _places[_index];
        // It lands where its middle, in the direction it goes, passes the middle of another.
        double top = mine.Top + by, bottom = mine.Bottom + by;
        _to = by < 0 ? _places.Take(_index).TakeWhile(p => p.Center.Y < top).Count()
            : _index + _places.Skip(_index + 1).TakeWhile(p => p.Center.Y < bottom).Count();
        double space = _places.Count < 2 ? 0 : mine.Height + (_places[1].Top - _places[0].Bottom);
        for (int i = 0; i < lines.Count; i++)
        {
            double shift = i == _index ? by : i > _index && i <= _to ? -space : i < _index && i >= _to ? space : 0;
            lines[i].RenderTransform = shift == 0 ? null : new TranslateTransform(0, shift);
        }
    }

    private void ScrollAlong()
    {
        if (!_dragging || Around is not { } around) { _scroll.Stop(); return; }
        const double edge = 32, step = 12;
        double by = _at.Y < edge ? -step : _at.Y > around.Bounds.Height - edge ? step : 0;
        if (by == 0) return;
        double y = Math.Clamp(around.Offset.Y + by, 0, Math.Max(0, around.Extent.Height - around.Viewport.Height));
        around.Offset = around.Offset.WithY(y);
        Follow(around);
    }

    private void Stop()
    {
        _scroll.Stop();
        foreach (var line in _lines()) line.RenderTransform = null;
        if (_index < _lines().Count) (_lines()[_index].ZIndex, _lines()[_index].Opacity) = (0, 1);
        (_held, _dragging) = (false, false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool moved = _dragging && _to != _index;
        int to = _to;
        if (_held) Stop();
        if (moved) _move(to);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); if (_held) Stop(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _scroll.Stop(); }
}
