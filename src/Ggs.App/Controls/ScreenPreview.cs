using Avalonia;
using Avalonia.Controls;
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

    static ScreenPreview() => ClipToBoundsProperty.OverrideDefaultValue<ScreenPreview>(true);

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
                _picture = Pictures.From(editor.IsPlay ? ScreenPicture.DrawPlay(project, target) : ScreenPicture.Draw(project, editor.Kind, target, project.Saves), w, h);
            }
            catch (KeyNotFoundException) { return; } // it names a room that is gone; the problem is written under the settings
        double most = Math.Min((Bounds.Width - 48) / w, (Bounds.Height - 48) / h), zoom = most >= 1 ? Math.Floor(most) : Math.Max(0.25, most);
        var place = new Rect(Math.Round((Bounds.Width - w * zoom) / 2), Math.Round((Bounds.Height - h * zoom) / 2), w * zoom, h * zoom);
        var shadow = Application.Current!.TryGetResource("FloatShadow", ActualThemeVariant, out object? found) && found is BoxShadows s ? s : default;
        context.DrawRectangle(Brushes.Black, null, new RoundedRect(place), shadow);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = zoom >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
            context.DrawImage(_picture, place);
    }
}
