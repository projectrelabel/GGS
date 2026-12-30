using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Ggs.App.Controls;

/// <summary>A Lucide icon by name, drawn as strokes in the surrounding text colour.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<Icon, string>(nameof(Kind), "");
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();
    private Geometry? _shape;

    static Icon() => AffectsRender<Icon>(KindProperty, ForegroundProperty);

    public Icon() => (Width, Height, IsHitTestVisible) = (16, 16, false);

    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty)
            _shape = Kind.Length == 0 ? null
                : Application.Current!.TryGetResource("Icon." + Kind, null, out object? found) && found is Geometry g ? g
                : throw new KeyNotFoundException($"There is no icon called {Kind}.");
    }

    public override void Render(DrawingContext context)
    {
        if (_shape is null || Foreground is null) return;
        double scale = Bounds.Width / 24;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
            // 1.5 pixels on screen at the standard size.
            context.DrawGeometry(null, new Pen(Foreground, 1.5 * 24 / 16) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, _shape);
    }
}
