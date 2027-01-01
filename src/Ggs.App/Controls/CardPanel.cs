using Avalonia;
using Avalonia.Controls;

namespace Ggs.App.Controls;

/// <summary>Cards of equal size in as many columns as fit, or one fewer where a single card would be left over.</summary>
public sealed class CardPanel : Panel
{
    private const double Gap = 16;
    public double LeastWidth { get; set; } = 200;

    private int Columns(double width)
    {
        int fit = Math.Clamp((int)((width + Gap) / (LeastWidth + Gap)), 1, Math.Max(1, Children.Count));
        return fit > 2 && Children.Count % fit == 1 ? fit - 1 : fit;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count == 0) return default;
        double width = double.IsInfinity(availableSize.Width) ? Children.Count * (LeastWidth + Gap) - Gap : availableSize.Width;
        int columns = Columns(width);
        double each = (width - Gap * (columns - 1)) / columns;
        foreach (var c in Children) c.Measure(new(each, double.PositiveInfinity));
        int rows = (Children.Count + columns - 1) / columns;
        return new(width, rows * Children.Max(c => c.DesiredSize.Height) + Gap * (rows - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count == 0) return finalSize;
        int columns = Columns(finalSize.Width);
        double each = (finalSize.Width - Gap * (columns - 1)) / columns, high = Children.Max(c => c.DesiredSize.Height);
        for (int i = 0; i < Children.Count; i++) Children[i].Arrange(new(i % columns * (each + Gap), i / columns * (high + Gap), each, high));
        return finalSize;
    }
}
