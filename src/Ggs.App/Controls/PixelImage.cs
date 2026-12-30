using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Services;

namespace Ggs.App.Controls;

/// <summary>A picture in whole multiples of its size, so that every dot is square and sharp.</summary>
public sealed class PixelImage : Control
{
    private WriteableBitmap? _picture;

    public void Show((uint[] Pixels, int Width, int Height)? picture)
    {
        _picture = picture is { } p ? Pictures.From(p.Pixels, p.Width, p.Height) : null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_picture is null) return;
        var size = _picture.PixelSize;
        double scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
        if (scale >= 1) scale = Math.Floor(Math.Min(scale, 16));
        var place = new Rect(Bounds.Size).CenterRect(new(0, 0, size.Width * scale, size.Height * scale));
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = scale < 1 ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.None })) context.DrawImage(_picture, place);
    }
}
