using System.Collections.Immutable;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>One colour out of a palette, or the one that GGS chooses.</summary>
public sealed class SwatchPicker : UserControl
{
    private readonly string _name;
    private readonly Border _now = Swatch(32);
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _open;
    private readonly UniformGrid _grid = new() { Columns = 5 };
    private readonly Flyout _flyout;
    private ImmutableArray<Rgb> _palette = [];

    public event Action<int?>? Picked;

    public SwatchPicker(string name)
    {
        _name = name;
        var own = new Button { Content = "Let GGS choose", HorizontalAlignment = HorizontalAlignment.Stretch };
        own.Click += (_, _) => Pick(null);
        _flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, Content = new StackPanel { Spacing = 8, Children = { _grid, own } } };
        _open = new() { Padding = new(8, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Flyout = _flyout, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _now, _label } } };
        Content = _open;
        _label.Text = name;
    }

    private static Border Swatch(double width)
    {
        var made = new Border { Width = width, Height = 16, CornerRadius = new(4), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center };
        made.Bind(Border.BorderBrushProperty, made.GetResourceObservable("ConnectorBrush"));
        return made;
    }

    private void Pick(int? colour) { _flyout.Hide(); Picked?.Invoke(colour); }

    /// <param name="chosen">The user's own choice, if there is one.</param>
    /// <param name="shown">What is used now.</param>
    public void Show(ImmutableArray<Rgb> palette, int? chosen, int shown)
    {
        static SolidColorBrush Brush(Rgb c) => new(Color.FromRgb(c.R, c.G, c.B));
        if (!_palette.SequenceEqual(palette))
        {
            _palette = palette;
            _grid.Children.Clear();
            for (int i = 1; i < 16; i++)
            {
                int colour = i;
                var swatch = Swatch(28);
                swatch.Background = Brush(palette[i]);
                var button = new Button { Classes = { "quiet" }, Padding = new(4, 0), Content = swatch };
                AutomationProperties.SetName(button, $"Colour {i}, {palette[i]}");
                button.Click += (_, _) => Pick(colour);
                _grid.Children.Add(button);
            }
        }
        _now.Background = Brush(palette[Math.Clamp(shown, 0, 15)]);
        AutomationProperties.SetName(_open, $"{_name}, {(chosen is null ? "chosen by GGS" : $"colour {chosen}")}");
    }
}
