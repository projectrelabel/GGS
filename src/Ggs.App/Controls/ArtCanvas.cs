using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Controls;

/// <summary>A control that draws from the art editor and follows its changes.</summary>
public abstract class ArtControl : Control
{
    public ArtEditor? Editor
    {
        get;
        set
        {
            if (field is not null) field.Changed -= OnChanged;
            field = value;
            if (field is not null) field.Changed += OnChanged;
            OnChanged();
        }
    }

    protected virtual void OnChanged() { InvalidateMeasure(); InvalidateVisual(); }

    /// <summary>A checker behind see-through pixels, so that they cannot be mistaken for black.</summary>
    protected void DrawChecker(DrawingContext context, Rect area, double size)
    {
        context.FillRectangle(this.Token("Raised"), area);
        for (int y = 0; y * size < area.Height; y++)
            for (int x = y % 2; x * size < area.Width; x += 2)
                context.FillRectangle(this.Token("Track"), new Rect(area.X + x * size, area.Y + y * size, size, size).Intersect(area));
    }

    protected static uint[] Paint(ArtEditor editor, ReadOnlySpan<byte> pixels)
    {
        var colours = editor.Palette is { } p ? Picture.Colours(p, editor.Studio.Target) : new uint[16];
        var result = new uint[pixels.Length];
        for (int i = 0; i < result.Length; i++) result[i] = pixels[i] == 0 && !editor.IsTiles ? 0 : colours[pixels[i]];
        return result;
    }

    protected static void DrawSharp(DrawingContext context, Bitmap picture, Rect where)
    {
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None })) context.DrawImage(picture, where);
    }
}

/// <summary>The enlarged picture that is drawn on, by mouse or by keys.</summary>
public sealed class ArtCanvas : ArtControl
{
    private (int X, int Y) _cursor, _anchor, _last;
    private bool _drawing, _inside, _keys, _boxFromKeys;
    private byte _colour;
    private WriteableBitmap? _picture, _previous;
    /// <summary>How much of the picture before this one shows: under a sprite, or over a tile, which has no see-through parts.</summary>
    private const double UnderSprite = 0.5, OverTile = 0.35;

    static ArtCanvas() => FocusableProperty.OverrideDefaultValue<ArtCanvas>(true);
    public ArtCanvas() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    private double Zoom => Editor is null ? 1 : Math.Max(1, Math.Floor(Math.Min((Bounds.Width - 48) / Editor.Width, (Bounds.Height - 48) / Editor.Height)));
    private Point Origin => Editor is null ? default : new(Math.Floor((Bounds.Width - Editor.Width * Zoom) / 2), Math.Floor((Bounds.Height - Editor.Height * Zoom) / 2));
    internal Point CentreOf(int x, int y) => Origin + new Point((x + 0.5) * Zoom, (y + 0.5) * Zoom);
    private (int X, int Y) At(Point p) => ((int)Math.Floor((p.X - Origin.X) / Zoom), (int)Math.Floor((p.Y - Origin.Y) / Zoom));
    private bool IsShape => Editor?.Tool is ArtTool.Line or ArtTool.Rectangle;

    private static IEnumerable<(int X, int Y)> Shape(ArtTool tool, (int X, int Y) a, (int X, int Y) b)
    {
        if (tool == ArtTool.Line) { foreach (var c in RoomEdit.Line(a.X, a.Y, b.X, b.Y)) yield return c; yield break; }
        var (l, r, t, m) = (Math.Min(a.X, b.X), Math.Max(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));
        for (int y = t; y <= m; y++)
            for (int x = l; x <= r; x++)
                if (y == t || y == m || x == l || x == r) yield return (x, y);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        if (Editor is not { HasArt: true } editor || Bounds.Width < 60) return;
        var (w, h) = (editor.Width, editor.Height);
        var area = new Rect(Origin, new Size(w * Zoom, h * Zoom));
        if (editor.IsSprite) DrawChecker(context, area, Zoom / 2);
        var pixels = editor.Pixels;
        if ((_drawing || _boxFromKeys) && IsShape) pixels = ArtEdit.Draw(pixels, w, Shape(editor.Tool, _anchor, _cursor), _colour);
        if (_picture?.PixelSize != new PixelSize(w, h)) _picture = Pictures.Create(w, h);
        Pictures.Fill(_picture!, Paint(editor, pixels.AsSpan()));
        var before = editor.SeesPrevious ? editor.PreviousPixels : [];
        if (before.Length > 0)
        {
            if (_previous?.PixelSize != new PixelSize(w, h)) _previous = Pictures.Create(w, h);
            Pictures.Fill(_previous!, Paint(editor, before.AsSpan()));
            if (editor.IsSprite) using (context.PushOpacity(UnderSprite)) DrawSharp(context, _previous!, area);
        }
        DrawSharp(context, _picture!, area);
        if (before.Length > 0 && editor.IsTiles) using (context.PushOpacity(OverTile)) DrawSharp(context, _previous!, area);
        if (Zoom >= 8)
        {
            var pen = new Pen(this.Token("Line"), 1);
            for (int x = 1; x < w; x++) context.DrawLine(x % 8 == 0 ? new Pen(this.Token("Connector"), 1) : pen, new(area.X + x * Zoom + 0.5, area.Y), new(area.X + x * Zoom + 0.5, area.Bottom));
            for (int y = 1; y < h; y++) context.DrawLine(y % 8 == 0 ? new Pen(this.Token("Connector"), 1) : pen, new(area.X, area.Y + y * Zoom + 0.5), new(area.Right, area.Y + y * Zoom + 0.5));
        }
        context.DrawRectangle(new Pen(this.Token("Accent"), 1), area.Inflate(0.5));
        if ((_inside || _keys && IsFocused) && Inside(_cursor))
        {
            var cell = new Rect(area.X + _cursor.X * Zoom, area.Y + _cursor.Y * Zoom, Zoom, Zoom);
            context.DrawRectangle(new Pen(this.Token("Window"), 3), cell);
            context.DrawRectangle(new Pen(this.Token("Text"), 1.5), cell);
        }
    }

    private bool Inside((int X, int Y) c) => Editor is { } e && c.X >= 0 && c.Y >= 0 && c.X < e.Width && c.Y < e.Height;

    /// <param name="second">The right button always takes the colour under it, as in the room editor.</param>
    private void Begin(ArtEditor editor, bool second)
    {
        if (second || editor.Tool == ArtTool.Pick) { Pick(editor); return; }
        _colour = editor.Tool == ArtTool.Erase ? (byte)0 : editor.Colour;
        if (editor.Tool == ArtTool.Fill) { if (Inside(_cursor)) editor.Edit("Fill", (p, w) => ArtEdit.Fill(p, w, _cursor.X, _cursor.Y, _colour)); return; }
        _drawing = true;
        _anchor = _last = _cursor;
        if (IsShape) { InvalidateVisual(); return; }
        editor.Studio.Session!.BeginGroup(editor.Tool == ArtTool.Erase ? "Erase" : "Draw");
        editor.Edit("Draw", (p, w) => ArtEdit.Draw(p, w, [_cursor], _colour));
    }

    private void Pick(ArtEditor editor)
    {
        if (!Inside(_cursor)) return;
        editor.Colour = editor.Pixels[_cursor.Y * editor.Width + _cursor.X];
    }

    private void Move(ArtEditor editor)
    {
        if (_drawing && !IsShape) editor.Edit("Draw", (p, w) => ArtEdit.Draw(p, w, RoomEdit.Line(_last.X, _last.Y, _cursor.X, _cursor.Y), _colour));
        _last = _cursor;
        InvalidateVisual();
    }

    private void End(ArtEditor editor)
    {
        if (!_drawing) return;
        _drawing = false;
        if (IsShape) editor.Edit(editor.Tool == ArtTool.Line ? "Draw a line" : "Draw a rectangle", (p, w) => ArtEdit.Draw(p, w, Shape(editor.Tool, _anchor, _cursor), _colour));
        else editor.Studio.Session!.EndGroup();
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor is not { HasArt: true } editor) return;
        Focus();
        (_keys, _cursor) = (false, At(e.GetPosition(this)));
        var button = e.GetCurrentPoint(this).Properties;
        if (!button.IsLeftButtonPressed && !button.IsRightButtonPressed) return;
        e.Pointer.Capture(this);
        Begin(editor, button.IsRightButtonPressed);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Editor is not { HasArt: true } editor || At(e.GetPosition(this)) is var at && at == _cursor && _inside) return;
        (_inside, _keys, _cursor) = (true, false, at);
        Move(editor);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (Editor is { } editor) End(editor); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); if (Editor is { } editor && _drawing) End(editor); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _inside = false; InvalidateVisual(); }
    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Editor is not { HasArt: true } editor || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0) return;
        (int X, int Y) step = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        e.Handled = true;
        if (step != (0, 0))
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { editor.Shift(step.X, step.Y); return; }
            (_keys, _cursor) = (true, (Math.Clamp(_cursor.X + step.X, 0, editor.Width - 1), Math.Clamp(_cursor.Y + step.Y, 0, editor.Height - 1)));
            InvalidateVisual();
            return;
        }
        switch (e.Key)
        {
            case Key.Enter or Key.Space:
                _keys = true;
                if (_boxFromKeys) { (_boxFromKeys, _drawing) = (false, true); End(editor); }
                else
                {
                    Begin(editor, false);
                    if (IsShape && _drawing) (_boxFromKeys, _drawing) = (true, false);
                    else End(editor);
                }
                break;
            case Key.Escape: (_boxFromKeys, _drawing) = (false, false); InvalidateVisual(); break;
            case Key.B: editor.Tool = ArtTool.Pencil; break;
            case Key.L: editor.Tool = ArtTool.Line; break;
            case Key.R: editor.Tool = ArtTool.Rectangle; break;
            case Key.G: editor.Tool = ArtTool.Fill; break;
            case Key.I: editor.Tool = ArtTool.Pick; break;
            case Key.E: editor.Tool = ArtTool.Erase; break;
            case Key.X: editor.Flip(across: true); break;
            case Key.Y: editor.Flip(across: false); break;
            case Key.O: editor.SeesPrevious = !editor.SeesPrevious; break;
            case Key.OemOpenBrackets: editor.Colour = (byte)((editor.Colour + 15) % 16); break;
            case Key.OemCloseBrackets: editor.Colour = (byte)((editor.Colour + 1) % 16); break;
            case Key.OemComma: editor.Index--; break;
            case Key.OemPeriod: editor.Index++; break;
            default: e.Handled = false; break;
        }
    }
}

/// <summary>A row or grid of small pictures: the frames of a sprite, the tiles of a set, or the steps of an animation.</summary>
public sealed class ArtSheet : ArtControl
{
    private const double Gap = 4;
    private readonly Dictionary<int, Bitmap> _pictures = [];
    private object? _drawn;
    private int _hover = -1;

    static ArtSheet() => FocusableProperty.OverrideDefaultValue<ArtSheet>(true);
    public ArtSheet() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public double Size { get; init; } = 40;
    /// <summary>Shows the steps of the chosen animation instead of everything.</summary>
    public bool Steps { get; init; }

    private int Count => Editor is not { HasArt: true } e ? 0 : Steps ? e.Steps.Length : e.Count;
    private int Chosen => Steps ? Editor!.Step : Editor!.Index;
    private void Choose(int i) { if (Editor is null || i < 0 || i >= Count) return; if (Steps) Editor.Step = i; else Editor.Index = i; this.BringIntoView(Place(i)); }
    private int Columns(double width) => Math.Max(1, (int)((width + Gap) / (Size + Gap)));
    private Rect Place(int i) => new(i % Columns(Bounds.Width) * (Size + Gap), i / Columns(Bounds.Width) * (Size + Gap), Size, Size);
    internal Point CentreOf(int i) => Place(i).Center;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 400 : available.Width;
        return new(width, Math.Max(Steps ? Size : 0, (Count + Columns(width) - 1) / Columns(width) * (Size + Gap) - Gap));
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new(Bounds.Size));
        if (Editor is not { HasArt: true } editor) return;
        // Pictures are kept until something they depend on changes.
        object now = (editor.Sprite?.Frames, editor.Set?.Tiles, editor.Palette, editor.Studio.Target);
        if (!now.Equals(_drawn)) { _pictures.Clear(); _drawn = now; }
        for (int i = 0; i < Count; i++)
        {
            var cell = Steps ? editor.Steps[i] : new Cell(i);
            if (!_pictures.TryGetValue(cell.Index, out var picture)) _pictures[cell.Index] = picture = Pictures.From(Paint(editor, editor.PixelsOf(cell.Index).AsSpan()), editor.Width, editor.Height);
            var place = Place(i);
            using (context.PushClip(new RoundedRect(place, 4)))
            {
                if (editor.IsSprite) DrawChecker(context, place, Size / 4);
                using (context.PushTransform(cell.FlipX ? Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(place.X * 2 + Size, 0) : Matrix.Identity)) DrawSharp(context, picture, place);
            }
            if (i == Chosen)
            {
                context.DrawRectangle(null, new Pen(this.Token("Window"), 2), place.Deflate(3), 2, 2);
                context.DrawRectangle(null, new Pen(this.Token("Accent"), 2), place.Deflate(1), 4, 4);
            }
            else if (i == _hover) context.DrawRectangle(null, new Pen(this.Token("Muted"), 2), place.Deflate(1), 4, 4);
        }
    }

    private int At(Point p) { for (int i = 0; i < Count; i++) if (Place(i).Contains(p)) return i; return -1; }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Focus(); Choose(At(e.GetPosition(this))); }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        int at = At(e.GetPosition(this));
        if (at == _hover) return;
        _hover = at;
        ToolTip.SetTip(this, at < 0 || Editor is null ? null : Editor.Set is { } set && !Steps ? set.Tiles[at].Name ?? $"Tile {at}" : Steps ? $"Step {at + 1}" : $"Frame {at + 1}");
        InvalidateVisual();
    }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = -1; InvalidateVisual(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int by = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -Columns(Bounds.Width), Key.Down => Columns(Bounds.Width), _ => 0 };
        if (by == 0 || Count == 0) return;
        Choose(Chosen + by);
        e.Handled = true;
    }
}

/// <summary>The sixteen colours, as the chosen console shows them.</summary>
public sealed class PaletteGrid : ArtControl
{
    private const double Gap = 4;
    static PaletteGrid() => FocusableProperty.OverrideDefaultValue<PaletteGrid>(true);
    public PaletteGrid() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    private double Side => Math.Floor((Bounds.Width - Gap * 7) / 8);
    private Rect Place(int i) => new(i % 8 * (Side + Gap), i / 8 * (Side + Gap), Side, Side);
    internal Point CentreOf(int i) => Place(i).Center;
    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 240 : available.Width;
        return new(width, 2 * Math.Floor((width - Gap * 7) / 8) + Gap);
    }

    public override void Render(DrawingContext context)
    {
        if (Editor?.Palette is not { } palette) return;
        for (int i = 0; i < 16; i++)
        {
            var c = palette.For(Editor.Studio.Target)[i];
            var place = Place(i);
            if (i == 0 && Editor.IsSprite) using (context.PushClip(new RoundedRect(place, 4))) DrawChecker(context, place, Side / 4);
            else context.DrawRectangle(new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)), new Pen(this.Token("Line"), 1), place.Deflate(0.5), 4, 4);
            if (i != Editor.Colour) continue;
            context.DrawRectangle(null, new Pen(this.Token("Window"), 2), place.Deflate(3), 2, 2);
            context.DrawRectangle(null, new Pen(this.Token("Accent"), 2), place.Deflate(1), 4, 4);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        for (int i = 0; i < 16; i++) if (Editor is not null && Place(i).Contains(e.GetPosition(this))) Editor.Colour = (byte)i;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int by = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -8, Key.Down => 8, _ => 0 };
        if (by == 0 || Editor is null || Editor.Colour + by is < 0 or > 15) return;
        Editor.Colour = (byte)(Editor.Colour + by);
        e.Handled = true;
    }
}

/// <summary>The animation playing at the speed of the game, or a tile repeated so that its joins can be seen.</summary>
public sealed class ArtPreview : ArtControl
{
    private readonly DispatcherTimer _timer;
    private int _tick;
    public ArtPreview()
    {
        (Width, Height) = (96, 96);
        _timer = new(TimeSpan.FromMilliseconds(16 * 16), DispatcherPriority.Background, (_, _) => { _tick++; if (IsEffectivelyVisible && Editor is { IsSprite: true, Steps.Length: > 1 } or { IsMoving: true }) InvalidateVisual(); });
        _timer.Stop();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _timer.Start(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _timer.Stop(); }

    public override void Render(DrawingContext context)
    {
        if (Editor is not { HasArt: true } editor) return;
        var area = new Rect(Bounds.Size);
        using var clip = context.PushClip(new RoundedRect(area, 6));
        if (editor.IsTiles)
        {
            int step = editor.TilePace switch { 0 => _tick / 2, 1 => _tick, _ => _tick * 2 } % editor.PictureCount;
            var tile = Pictures.From(Paint(editor, editor.PixelsOf(Math.Min(editor.Index + step, editor.Count - 1)).AsSpan()), 8, 8);
            for (int i = 0; i < 16; i++) DrawSharp(context, tile, new(i % 4 * 24, i / 4 * 24, 24, 24));
            return;
        }
        DrawChecker(context, area, 12);
        var cell = editor.HasSteps ? editor.Steps[_tick % editor.Steps.Length] : new Cell(editor.Index);
        var pixels = TileConverter.Flip(editor.PixelsOf(cell.Index), editor.Width, cell.FlipX, cell.FlipY);
        double zoom = Math.Floor(96.0 / Math.Max(editor.Width, editor.Height));
        DrawSharp(context, Pictures.From(Paint(editor, pixels.AsSpan()), editor.Width, editor.Height), new((96 - editor.Width * zoom) / 2, (96 - editor.Height * zoom) / 2, editor.Width * zoom, editor.Height * zoom));
    }
}
