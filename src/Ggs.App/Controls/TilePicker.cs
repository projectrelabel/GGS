using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>The tileset as a grid of swatches, drawn as one control however many tiles there are.</summary>
public sealed class TilePicker : Control
{
    public static readonly StyledProperty<RoomEditor?> EditorProperty = AvaloniaProperty.Register<TilePicker, RoomEditor?>(nameof(Editor));
    private const double Gap = 4;
    private Bitmap? _sheet;
    private (Tileset? Set, Palette? Palette, Target Target) _drawn;
    private int _hover = -1;

    static TilePicker() => FocusableProperty.OverrideDefaultValue<TilePicker>(true);
    public RoomEditor? Editor { get => GetValue(EditorProperty); set => SetValue(EditorProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != EditorProperty) return;
        if (change.OldValue is RoomEditor old) old.Redraw -= Refresh;
        if (change.NewValue is RoomEditor now) now.Redraw += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private int Count => Editor is { HasRoom: true } e ? e.Tileset.Tiles.Length : 0;
    // A few tiles get big swatches; a large set gets small ones, still at whole multiples of a pixel.
    private double Swatch => Count <= 12 ? 56 : Count <= 40 ? 40 : 32;
    private int Columns(double width) => Math.Max(1, (int)((width + Gap) / (Swatch + Gap)));

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 196 : available.Width;
        int rows = (Count + Columns(width) - 1) / Columns(width);
        return new(width, Math.Max(0, rows * (Swatch + Gap) - Gap));
    }

    private Rect Place(int index) => new(index % Columns(Bounds.Width) * (Swatch + Gap), index / Columns(Bounds.Width) * (Swatch + Gap), Swatch, Swatch);
    internal Point CentreOf(int index) => Place(index).Center;

    public override void Render(DrawingContext context)
    {
        if (Editor is not { HasRoom: true } editor) return;
        var set = editor.Tileset;
        var palette = editor.Studio.Project.Palettes[set.Palette];
        if (_drawn != (set, palette, editor.Studio.Target))
        {
            var pixels = new uint[set.Tiles.Length * 64];
            var colours = Picture.Colours(palette, editor.Studio.Target);
            for (int i = 0; i < set.Tiles.Length; i++) Picture.DrawTile(set.Tiles[i].Pixels.AsSpan(), default, colours, pixels, 8, 0, i * 8);
            _sheet = Pictures.From(pixels, 8, set.Tiles.Length * 8);
            _drawn = (set, palette, editor.Studio.Target);
        }
        context.FillRectangle(Brushes.Transparent, new(Bounds.Size)); // so the gaps take clicks too
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            for (int i = 0; i < set.Tiles.Length; i++)
                using (context.PushClip(new RoundedRect(Place(i), 4))) context.DrawImage(_sheet!, new(0, i * 8, 8, 8), Place(i));
        if (_hover >= 0 && _hover < Count) context.DrawRectangle(null, new Pen(this.Token("Muted"), 2), Place(_hover).Deflate(1), 4, 4);
        if (editor.Stamp is null && editor.Brush.Index < Count)
        {
            var chosen = Place(editor.Brush.Index);
            context.DrawRectangle(null, new Pen(this.Token("Window"), 2), chosen.Deflate(3), 2, 2);
            context.DrawRectangle(null, new Pen(this.Token("Accent"), 2), chosen.Deflate(1), 4, 4);
        }
    }

    private int At(Point p)
    {
        for (int i = 0; i < Count; i++) if (Place(i).Contains(p)) return i;
        return -1;
    }

    private void Choose(int index)
    {
        if (Editor is not { } editor || index < 0 || index >= Count) return;
        editor.Brush = new(index);
        editor.Stamp = null; // the same tile again still puts a group down
        if (editor.Tool is Tool.Erase or Tool.Select) editor.Tool = Tool.Paint;
        this.BringIntoView(Place(index));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Choose(At(e.GetPosition(this))); }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        int at = At(e.GetPosition(this));
        if (at == _hover) return;
        _hover = at;
        ToolTip.SetTip(this, at >= 0 ? Editor!.Tileset.Tiles[at].Name ?? $"Tile {at}" : null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = -1; InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int by = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -Columns(Bounds.Width), Key.Down => Columns(Bounds.Width), _ => 0 };
        if (by == 0 || Editor is null) return;
        Choose(Editor.Brush.Index + by);
        e.Handled = true;
    }
}
