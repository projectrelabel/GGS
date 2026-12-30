using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>A screen of the game at the console's own size, in whole steps so that every dot is square.</summary>
public sealed class ScreenPreview : Control
{
    private ScreensEditor? _editor;
    private WriteableBitmap? _picture;

    static ScreenPreview()
    {
        ClipToBoundsProperty.OverrideDefaultValue<ScreenPreview>(true);
        FocusableProperty.OverrideDefaultValue<ScreenPreview>(true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) _editor.Redraw -= Redraw;
        _editor = DataContext as ScreensEditor;
        if (_editor is not null) _editor.Redraw += Redraw;
        Redraw();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty) InvalidateVisual();
    }

    private void Redraw() { _picture = null; InvalidateVisual(); }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        if (_editor is not { HasPreview: true, Studio.IsOpen: true } editor) return;
        var (w, h) = ScreenPicture.Size(editor.Studio.Target);
        if (_picture is null)
            try
            {
                var (project, target) = (editor.Studio.Project, editor.Studio.Target);
                _picture = Pictures.From(editor.IsPlay ? ScreenPicture.DrawPlay(project, target) : ScreenPicture.Draw(project, editor.Key, target, project.Saves), w, h);
            }
            catch (Exception e) when (e is KeyNotFoundException or IndexOutOfRangeException or ArgumentException) { return; } // it names a room that is gone; the problem is written under the settings
        var (place, zoom) = Place();
        var shadow = Application.Current!.TryGetResource("FloatShadow", ActualThemeVariant, out object? found) && found is BoxShadows s ? s : default;
        context.DrawRectangle(Brushes.Black, null, new RoundedRect(place), shadow);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = zoom >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
            context.DrawImage(_picture, place);
        if (editor.HasChosen)
        {
            var box = Box(editor, editor.Chosen).Inflate(1);
            context.DrawRectangle(new Pen(this.Token("Canvas"), 4), box); // so that it shows on any picture
            context.DrawRectangle(new Pen(this.Token("Accent"), 2), box);
        }
    }

    private (Rect Place, double Zoom) Place()
    {
        var (w, h) = ScreenPicture.Size(_editor!.Studio.Target);
        double most = Math.Min((Bounds.Width - 48) / w, (Bounds.Height - 48) / h), zoom = most >= 1 ? Math.Floor(most) : Math.Max(0.25, most);
        return (new(Math.Round((Bounds.Width - w * zoom) / 2), Math.Round((Bounds.Height - h * zoom) / 2), w * zoom, h * zoom), zoom);
    }

    // ---- Ornaments can be chosen, dragged, and moved with the arrow keys.

    private Point? _hold; // where in the ornament it was picked up, in tiles

    /// <summary>Where an ornament is in this control.</summary>
    internal Rect Box(ScreensEditor editor, int ornament)
    {
        var (place, zoom) = Place();
        var o = editor.Ornaments[ornament];
        var (x, y) = Ornament.On(editor.Studio.Target, o.X, o.Y);
        var (w, h) = ScreenArt.Size(editor.Studio.Project, o);
        return new(place.X + x * 8 * zoom, place.Y + y * 8 * zoom, w * 8 * zoom, h * 8 * zoom);
    }

    private int Under(Point at)
    {
        for (int i = _editor!.Ornaments.Length - 1; i >= 0; i--) if (Box(_editor, i).Contains(at)) return i; // the last one is on top
        return -1;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_editor is not { HasScreen: true } editor || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        var at = e.GetPosition(this);
        editor.Chosen = Under(at);
        if (!editor.HasChosen) return;
        editor.StartDrag();
        _hold = (at - Box(editor, editor.Chosen).Position) / (8 * Place().Zoom);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_editor is not { HasScreen: true } editor) return;
        var at = e.GetPosition(this);
        if (_hold is not { } hold || !editor.HasChosen) { Cursor = Under(at) >= 0 ? new(StandardCursorType.SizeAll) : Cursor.Default; return; }
        var (place, zoom) = Place();
        var tile = (at - place.Position) / (8 * zoom) - hold;
        Put(editor, (int)Math.Round(tile.X), (int)Math.Round(tile.Y));
    }

    private static void Put(ScreensEditor editor, int x, int y)
    {
        var target = editor.Studio.Target;
        var (px, py) = Ornament.From(target, x, y);
        editor.PutChosen(px, py);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _hold = null; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _hold = null; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_editor is not { HasChosen: true } editor) return;
        if (e.Key is Key.Delete or Key.Back) editor.RemoveChosen();
        else if (e.Key == Key.Escape) editor.Chosen = -1;
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            // In the Game Gear's tiles, so that every press moves it by one on either console.
            var o = editor.Ornaments[editor.Chosen];
            editor.StartDrag();
            editor.PutChosen(Math.Clamp(o.X + (e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0), 0, Ornament.Right), Math.Clamp(o.Y + (e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0), 0, Ornament.Bottom));
        }
        else return;
        e.Handled = true;
    }
}
