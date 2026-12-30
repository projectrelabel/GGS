using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ggs.App.Services;
using Ggs.App.Theme;

namespace Ggs.App.Controls;

/// <summary>A small drawing of the main window in one theme's colours.</summary>
public sealed class ThemePreview : Control
{
    public LookChoice Look { get; init; }

    public override void Render(DrawingContext context)
    {
        var look = ((App)Application.Current!).Look;
        var all = new Rect(Bounds.Size);
        if (Look == LookChoice.System)
        {
            Draw(context, look.Palette(Avalonia.Styling.ThemeVariant.Dark), all);
            using (context.PushClip(new Rect(all.Width / 2, 0, all.Width / 2, all.Height))) Draw(context, look.Palette(Avalonia.Styling.ThemeVariant.Light), all);
        }
        else Draw(context, Look == LookChoice.Own ? look.Own : look.Palette(Looks.Fixed(Look)!), all);
    }

    private void Draw(DrawingContext context, Palette p, Rect all)
    {
        IBrush Brush(string token) => new SolidColorBrush(p[token]);
        using var clip = context.PushClip(new RoundedRect(all, 4));
        context.FillRectangle(Brush("Window"), all);
        if (p.IsSeeThrough)
            for (double x = 0; x < all.Width; x += 4)
                for (double y = 0; y < all.Height; y += 4)
                    context.FillRectangle(new SolidColorBrush(p.Backdrop(x / all.Width, y / all.Height)), new(x, y, 4, 4));
        var edge = p["PanelLine"].A > 0 ? new Pen(Brush("PanelLine")) : null;
        Rect left = new(5, 12, all.Width * 0.26, all.Height - 17), right = new(left.Right + 4, 12, all.Width - left.Right - 9, all.Height - 17);
        foreach (var panel in new[] { left, right }) context.DrawRectangle(Brush("Panel"), edge, edge is null ? panel : panel.Deflate(0.5), 3, 3);
        context.DrawRectangle(new SolidColorBrush(p.Buttons["PrimaryFill"][0]), p.IsSeeThrough ? new Pen(new SolidColorBrush(p.Buttons["PrimaryEdge"][0])) : null, new Rect(all.Width - 21, 4, 16, 5), 2, 2);
        context.DrawRectangle(Brush("Text"), null, new Rect(5, 5, 18, 3), 1, 1);
        context.DrawRectangle(new SolidColorBrush(p.Buttons["ChosenFill"][0]), null, new Rect(left.X + 3, left.Y + 4, left.Width - 6, 6), 2, 2);
        for (int i = 0; i < 2; i++) context.DrawRectangle(Brush("Muted"), null, new Rect(left.X + 5, left.Y + 14 + i * 7, left.Width - 12, 2), 1, 1);
        context.DrawRectangle(Brush("Text"), null, new Rect(right.X + 5, right.Y + 6, right.Width * 0.6, 3), 1, 1);
        context.DrawRectangle(Brush("Raised"), null, new Rect(right.X + 5, right.Y + 13, right.Width - 10, Math.Max(4, right.Height - 18)), 2, 2);
        context.DrawRectangle(null, new Pen(this.Token("Line")), all.Deflate(0.5), 4, 4);
    }
}
