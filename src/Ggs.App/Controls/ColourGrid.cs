using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>
/// Every colour a console has, to click. The Master System's 64 fit in four rows. The Game Gear has 4096, so red runs
/// across and green down for one strength of blue, and the row below holds the sixteen strengths of blue.
/// </summary>
public sealed class ColourGrid : ArtControl
{
    private const int Across = 16;
    private const double Gap = 8;
    private (int X, int Y)? _hover;
    private bool _dragging, _onStrip;

    static ColourGrid() => FocusableProperty.OverrideDefaultValue<ColourGrid>(true);

    /// <summary>Whose colours these are.</summary>
    public Target Console { get; set; }
    private bool Gear => Console == Target.GameGear;
    private int Rows => Gear ? 16 : 4;

    private double Side => Math.Max(1, Math.Floor(Bounds.Width / Across));
    // The row of blues is row 16, a little apart.
    private Rect Place(int x, int y) => new(x * Side, y * Side + (Gear && y == Rows ? Gap : 0), Side, Side);
    internal Point CentreOf(Rgb colour) => Gear ? Place(colour.R / 17, colour.G / 17).Center : Place(colour.B / 85 * 4 + colour.R / 85, colour.G / 85).Center;
    internal Point CentreOfBlue(int blue) => Place(blue, Rows).Center;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 232 : available.Width, side = Math.Max(1, Math.Floor(width / Across));
        return new(width, Rows * side + (Gear ? Gap + side : 0));
    }

    private Rgb ColourAt(int x, int y)
    {
        static byte Part(int step, int size) => (byte)(step * size);
        if (!Gear) return new(Part(x % 4, 85), Part(y, 85), Part(x / 4, 85));
        var now = Editor!.ColourOn(Console);
        return y == Rows ? now with { B = Part(x, 17) } : new(Part(x, 17), Part(y, 17), now.B);
    }

    private (int X, int Y) Now()
    {
        var c = Editor!.ColourOn(Console);
        return Gear ? (c.R / 17, c.G / 17) : (c.B / 85 * 4 + c.R / 85, c.G / 85);
    }

    public override void Render(DrawingContext context)
    {
        if (Editor?.Palette is null) return;
        context.FillRectangle(Brushes.Transparent, new(Bounds.Size));
        for (int y = 0; y < Rows + (Gear ? 1 : 0); y++)
            for (int x = 0; x < Across; x++)
            {
                var c = ColourAt(x, y);
                context.FillRectangle(new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)), Place(x, y));
            }
        if (_hover is { } h) { context.DrawRectangle(null, new Pen(Brushes.Black, 1), Place(h.X, h.Y).Inflate(0.5)); context.DrawRectangle(null, new Pen(Brushes.White, 1), Place(h.X, h.Y).Deflate(0.5)); }
        var at = Now();
        Ring(Place(at.X, at.Y));
        if (Gear) Ring(Place(Editor.ColourOn(Console).B / 17, Rows));
        if (IsKeyboardFocused) context.DrawRectangle(null, new Pen(this.Token("Accent"), 2), new Rect(0, 0, Side * Across, Bounds.Height).Inflate(3), 4, 4);

        // White inside black, so that it shows on every colour.
        void Ring(Rect r)
        {
            context.DrawRectangle(null, new Pen(Brushes.Black, 2), r.Inflate(1), 2, 2);
            context.DrawRectangle(null, new Pen(Brushes.White, 2), r.Deflate(1), 1, 1);
        }
    }
    private bool IsKeyboardFocused => IsFocused && _byKeys;
    private bool _byKeys;

    private (int X, int Y) At(Point p, bool? strip = null)
    {
        int x = Math.Clamp((int)Math.Floor(p.X / Side), 0, Across - 1);
        bool low = strip ?? Gear && p.Y >= Rows * Side + Gap / 2;
        return (x, low ? Rows : Math.Clamp((int)Math.Floor(p.Y / Side), 0, Rows - 1));
    }

    private void Choose((int X, int Y) at) => Editor?.SetColour(Console, ColourAt(at.X, at.Y));

    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); _byKeys = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional; InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor?.Palette is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        Editor.Studio.Session?.EndGroup(); // each press is a change of its own in the undo history
        var at = At(e.GetPosition(this));
        (_dragging, _onStrip) = (true, at.Y == Rows);
        e.Pointer.Capture(this);
        Choose(at);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Editor?.Palette is null) return;
        var at = At(e.GetPosition(this), _dragging ? _onStrip : null);
        if (at == _hover) return;
        _hover = at;
        if (_dragging) Choose(at);
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _dragging = false; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _dragging = false; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = null; InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor?.Palette is null || e.KeyModifiers != KeyModifiers.None) return;
        var (x, y) = Now();
        int blue = Editor.ColourOn(Console).B / 17;
        switch (e.Key)
        {
            case Key.Left: x--; break;
            case Key.Right: x++; break;
            case Key.Up: y--; break;
            case Key.Down: y++; break;
            case Key.PageUp when Gear: (x, y) = (blue + 1, Rows); break;
            case Key.PageDown when Gear: (x, y) = (blue - 1, Rows); break;
            default: return;
        }
        e.Handled = true;
        _byKeys = true;
        if (x is >= 0 and < Across && y >= 0 && (y < Rows || e.Key is Key.PageUp or Key.PageDown)) Choose((x, y));
    }
}
