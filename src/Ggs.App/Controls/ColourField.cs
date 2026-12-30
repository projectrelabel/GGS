using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ggs.App.Controls;

/// <summary>A colour to choose: a swatch that opens hue, strength and brightness sliders, and its code to type.</summary>
public sealed class ColourField : UserControl
{
    public static readonly StyledProperty<Color> ValueProperty = AvaloniaProperty.Register<ColourField, Color>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public Color Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Label { get; init; } = "";

    private readonly Border _swatch = new() { Width = 32, Height = 16, CornerRadius = new(4), BorderThickness = new(1) };
    private readonly TextBox _code = new() { Width = 96, MaxLength = 9 };
    private readonly Slider[] _sliders;
    private bool _busy;

    public ColourField()
    {
        _sliders = [new() { Maximum = 359 }, new() { Maximum = 100 }, new() { Maximum = 100 }];
        _swatch.Bind(Border.BorderBrushProperty, _swatch.GetResourceObservable("ConnectorBrush"));
        _code.Bind(TextBox.FontFamilyProperty, _code.GetResourceObservable("CodeFont"));
        foreach (var slider in _sliders)
        {
            (slider.SmallChange, slider.LargeChange) = (1, 10);
            slider.ValueChanged += (_, _) =>
            {
                if (_busy) return;
                // The sliders keep their places, because grey has no hue to work back from.
                _busy = true;
                var c = HsvColor.ToRgb(_sliders[0].Value, _sliders[1].Value / 100, _sliders[2].Value / 100);
                Value = new(255, c.R, c.G, c.B);
                Show(sliders: false);
                _busy = false;
            };
        }
        _code.TextChanged += (_, _) =>
        {
            string text = (_code.Text ?? "").Trim().TrimStart('#');
            if (_busy || text.Length != 6 || !Color.TryParse("#" + text, out var c)) return;
            _busy = true;
            Value = c;
            Show(code: false);
            _busy = false;
        };
        _code.LostFocus += (_, _) => Update(); // puts a real colour back if what was typed is not one
        Update();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        var panel = new StackPanel { Spacing = 8, Width = 240, Margin = new(4) };
        foreach (var (slider, name) in _sliders.Zip(["Hue", "Strength", "Brightness"]))
        {
            AutomationProperties.SetName(slider, $"{name}, {Label.ToLowerInvariant()}");
            var row = new Grid { ColumnDefinitions = new("76,*") };
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(slider);
            Grid.SetColumn(slider, 1);
            panel.Children.Add(row);
        }
        var open = new Button { Content = _swatch, Padding = new(8, 0), Flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedRight } };
        AutomationProperties.SetName(open, $"Choose {Label.ToLowerInvariant()}");
        AutomationProperties.SetName(_code, $"{Label}, colour code");
        var line = new DockPanel { HorizontalSpacing = 8 };
        DockPanel.SetDock(_code, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(open, Avalonia.Controls.Dock.Right);
        line.Children.AddRange([_code, open, new TextBlock { Text = Label, VerticalAlignment = VerticalAlignment.Center }]);
        Content = line;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty && !_busy) Update();
    }

    private void Update()
    {
        _busy = true;
        Show();
        _busy = false;
    }

    private void Show(bool sliders = true, bool code = true)
    {
        _swatch.Background = new SolidColorBrush(Value);
        if (code) _code.Text = $"#{Value.R:X2}{Value.G:X2}{Value.B:X2}";
        if (!sliders) return;
        var hsv = Value.ToHsv();
        (_sliders[0].Value, _sliders[1].Value, _sliders[2].Value) = (hsv.H, hsv.S * 100, hsv.V * 100);
    }
}
