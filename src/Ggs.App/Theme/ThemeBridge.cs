using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Ggs.App.Theme;

/// <summary>
/// Feeds our tokens to the library themes, and applies density and motion settings.
/// Semi and Ursa define a few palette brushes that thousands of control keys point to, so
/// recolouring those brush objects recolours everything. Sizes are copied, not shared, so
/// each library key that holds a stock size gets an override instead.
/// </summary>
public sealed class ThemeBridge
{
    private readonly Application _app;
    private readonly Dictionary<object, Func<double, object>> _sizes = [];

    // Semi's palette key, our token, and how opaque it is.
    private static readonly (string Key, string Token, double Opacity)[] Colours =
    [
        ("Primary", "Accent", 1), ("PrimaryPointerover", "AccentText", 1), ("PrimaryActive", "AccentText", 1), ("PrimaryDisabled", "Disabled", 1),
        ("PrimaryLight", "Selection", 1), ("PrimaryLightPointerover", "Selection", 1), ("PrimaryLightActive", "Selection", 1),
        ("Secondary", "Accent", 1), ("SecondaryPointerover", "AccentText", 1), ("SecondaryActive", "AccentText", 1), ("SecondaryDisabled", "Disabled", 1),
        ("SecondaryLight", "Raised", 1), ("SecondaryLightPointerover", "Hover", 1), ("SecondaryLightActive", "Hover", 1),
        ("Tertiary", "Muted", 1), ("TertiaryPointerover", "Text", 1), ("TertiaryActive", "Text", 1),
        ("TertiaryLight", "Raised", 1), ("TertiaryLightPointerover", "Hover", 1), ("TertiaryLightActive", "Hover", 1),
        ("Information", "Accent", 1), ("InformationPointerover", "AccentText", 1), ("InformationActive", "AccentText", 1), ("InformationDisabled", "Disabled", 1),
        ("InformationLight", "Raised", 1), ("InformationLightPointerover", "Hover", 1), ("InformationLightActive", "Hover", 1),
        ("Success", "Success", 1), ("SuccessPointerover", "Success", 1), ("SuccessActive", "Success", 1), ("SuccessDisabled", "Disabled", 1),
        ("SuccessLight", "Raised", 1), ("SuccessLightPointerover", "Hover", 1), ("SuccessLightActive", "Hover", 1),
        ("Warning", "Warning", 1), ("WarningPointerover", "Warning", 1), ("WarningActive", "Warning", 1), ("WarningDisabled", "Disabled", 1),
        ("WarningLight", "Raised", 1), ("WarningLightPointerover", "Hover", 1), ("WarningLightActive", "Hover", 1),
        ("Danger", "Error", 1), ("DangerPointerover", "Error", 1), ("DangerActive", "Error", 1), ("DangerDisabled", "Disabled", 1),
        ("DangerLight", "Raised", 1), ("DangerLightPointerover", "Hover", 1), ("DangerLightActive", "Hover", 1),
        ("Text0", "Text", 1), ("Text1", "Text", 1), ("Text2", "Muted", 1), ("Text3", "Muted", 1),
        ("Link", "AccentText", 1), ("LinkPointerover", "Accent", 1), ("LinkActive", "Accent", 1), ("LinkVisited", "AccentText", 1),
        ("Background0", "Window", 1), ("Background1", "Panel", 1), ("Background2", "Panel", 1), ("Background3", "Panel", 1), ("Background4", "Raised", 1),
        ("Fill0", "Raised", 1), ("Fill1", "Hover", 1), ("Fill2", "Hover", 1), ("Border", "Line", 1),
        ("DisabledText", "Disabled", 1), ("DisabledBorder", "Line", 1), ("DisabledBackground", "Panel", 1), ("DisabledFill", "Panel", 1),
        ("NavBackground", "Panel", 1), ("FocusBorder", "Accent", 1), ("White", "OnAccent", 1),
    ];

    public ThemeBridge(Application app)
    {
        _app = app;
        foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light }) Recolour(variant);
        foreach (var style in app.Styles.OfType<Styles>().Where(s => s.GetType().Name is "SemiTheme" or "UrsaSemiTheme")) CollectSizes(style.Resources);
        Apply(comfortable: false, reduceMotion: false);
    }

    public Color Colour(string token, ThemeVariant variant) =>
        _app.Resources.TryGetResource(token + "Color", variant, out object? value) && value is Color c ? c : throw new KeyNotFoundException($"There is no colour token called {token}.");

    public bool ReduceMotion { get; private set; }

    public void Apply(bool comfortable, bool reduceMotion)
    {
        ReduceMotion = reduceMotion;
        double height = comfortable ? 36 : 30;
        _app.Resources["ControlHeight"] = height;
        _app.Resources["MotionFast"] = TimeSpan.FromMilliseconds(reduceMotion ? 0 : 120);
        _app.Resources["MotionNormal"] = TimeSpan.FromMilliseconds(reduceMotion ? 0 : 180);
        foreach (var (key, value) in _sizes) _app.Resources[key] = value(height);
    }

    private void Recolour(ThemeVariant variant)
    {
        foreach (var (key, token, opacity) in Colours)
        {
            if (!TryLibrary("SemiColor" + key, variant, out object? found) || found is not SolidColorBrush brush) continue;
            brush.Color = Colour(token, variant);
            brush.Opacity = opacity;
        }
    }

    private bool TryLibrary(object key, ThemeVariant variant, out object? value)
    {
        value = null;
        foreach (var style in _app.Styles)
            if (style.TryGetResource(key, variant, out value)) return true;
        return false;
    }

    private void CollectSizes(IResourceDictionary dictionary)
    {
        foreach (object key in dictionary.Keys.ToList())
        {
            if (key is not string name || !dictionary.TryGetResource(key, null, out object? value)) continue;
            switch (value)
            {
                case double size when name.EndsWith("DefaultHeight", StringComparison.Ordinal) && size == 32: _sizes[key] = h => h; break;
                // Nothing below 12, and the stock 14 becomes our label size.
                case double size when name.EndsWith("FontSize", StringComparison.Ordinal) && size is < 12 or 14 && name.Contains("Font"): _sizes[key] = _ => 12d; break;
                case CornerRadius radius when radius == new CornerRadius(3): _sizes[key] = _ => new CornerRadius(6); break;
                case FontWeight weight when name.StartsWith("Button", StringComparison.Ordinal) && weight == FontWeight.SemiBold: _sizes[key] = _ => FontWeight.Medium; break;
            }
        }
        foreach (var merged in dictionary.MergedDictionaries)
            if (merged is IResourceDictionary inner) CollectSizes(inner);
            else if (merged is Avalonia.Markup.Xaml.Styling.ResourceInclude { Loaded: IResourceDictionary loaded }) CollectSizes(loaded);
    }
}
