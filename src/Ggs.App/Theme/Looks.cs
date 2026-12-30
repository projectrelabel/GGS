using System.Collections.Immutable;
using Avalonia.Styling;
using Ggs.App.Services;

namespace Ggs.App.Theme;

/// <summary>The themes that come with GGS, and the two forms that the user's own theme can take.</summary>
public static class Looks
{
    public static ThemeVariant Glass { get; } = new("Glass", ThemeVariant.Dark);
    public static ThemeVariant Arcade { get; } = new("Arcade", ThemeVariant.Dark);
    public static ThemeVariant Paper { get; } = new("Paper", ThemeVariant.Light);
    public static ThemeVariant Contrast { get; } = new("Contrast", ThemeVariant.Dark);
    public static ThemeVariant OwnDark { get; } = new("OwnDark", ThemeVariant.Dark);
    public static ThemeVariant OwnLight { get; } = new("OwnLight", ThemeVariant.Light);

    public static ImmutableArray<ThemeVariant> BuiltIn { get; } = [ThemeVariant.Dark, ThemeVariant.Light, Glass, Arcade, Paper, Contrast];

    /// <summary>In the order that Preferences shows them.</summary>
    public static ImmutableArray<(LookChoice Choice, string Name)> Choices { get; } =
    [
        (LookChoice.Dark, "Dark"), (LookChoice.Light, "Light"), (LookChoice.Glass, "Glass"), (LookChoice.Arcade, "Arcade"),
        (LookChoice.Paper, "Paper"), (LookChoice.Contrast, "High contrast"), (LookChoice.Own, "My colours"), (LookChoice.System, "Same as system"),
    ];

    public static ThemeVariant? Fixed(LookChoice choice) => choice switch
    {
        LookChoice.Dark => ThemeVariant.Dark, LookChoice.Light => ThemeVariant.Light, LookChoice.Glass => Glass,
        LookChoice.Arcade => Arcade, LookChoice.Paper => Paper, LookChoice.Contrast => Contrast, _ => null,
    };
}
