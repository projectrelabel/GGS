using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Ggs.App.Controls;

internal static class Tokens
{
    /// <summary>A colour brush from Tokens.axaml for the theme this control is in.</summary>
    public static IBrush Token(this Control control, string name) =>
        Application.Current!.TryGetResource(name + "Brush", control.ActualThemeVariant, out object? value) && value is IBrush brush ? brush
        : throw new KeyNotFoundException($"There is no brush called {name}.");

    public static FormattedText Words(this Control control, string text, string brush, double size = 12) =>
        new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface((FontFamily)Application.Current!.FindResource("UiFont")!, weight: FontWeight.Medium), size, control.Token(brush));
}
