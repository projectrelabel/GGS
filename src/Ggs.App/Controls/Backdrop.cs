using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Ggs.App.Controls;

/// <summary>The soft lights behind a see-through theme. Drawing the picture itself is quicker than a brush, which makes a copy as big as the window for every frame.</summary>
public sealed class Backdrop : Control
{
    public Backdrop()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality); // smooth enough for something with no edges
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (this.Token("Backdrop") is ImageBrush { Source: Bitmap picture }) context.DrawImage(picture, new(picture.Size), new(Bounds.Size));
    }
}
