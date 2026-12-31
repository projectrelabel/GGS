using Avalonia;
using Avalonia.Controls;

namespace Ggs.App.Controls;

/// <summary>A bar with one group of controls at the left and others at the right. When they do not fit side by side, each gets a line of its own.</summary>
public sealed class SpreadPanel : Panel
{
    private const double Gap = 8, LineGap = 4;
    private bool _together;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var c in Children) c.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        var shown = Shown;
        double side = shown.Sum(c => c.DesiredSize.Width) + Gap * Math.Max(0, shown.Count - 1);
        _together = shown.Count == 0 || side <= availableSize.Width;
        if (_together) return new(side, shown.Count == 0 ? 0 : shown.Max(c => c.DesiredSize.Height));
        foreach (var c in Children) c.Measure(new(availableSize.Width, double.PositiveInfinity)); // a group may wrap inside its own line
        return new(shown.Max(c => c.DesiredSize.Width), shown.Sum(c => c.DesiredSize.Height) + LineGap * (shown.Count - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Shown;
        if (_together)
        {
            double right = finalSize.Width;
            for (int i = shown.Count - 1; i > 0; i--)
            {
                right -= shown[i].DesiredSize.Width;
                shown[i].Arrange(new(right, 0, shown[i].DesiredSize.Width, finalSize.Height));
                right -= Gap;
            }
            if (shown.Count > 0) shown[0].Arrange(new(0, 0, shown[0].DesiredSize.Width, finalSize.Height));
            return finalSize;
        }
        double y = 0;
        foreach (var c in shown)
        {
            c.Arrange(new(0, y, Math.Min(c.DesiredSize.Width, finalSize.Width), c.DesiredSize.Height));
            y += c.DesiredSize.Height + LineGap;
        }
        return finalSize;
    }

    private List<Control> Shown => [.. Children.Where(c => c.IsVisible && c.DesiredSize.Width > 0)];
}
