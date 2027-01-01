using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Ggs.App.Services;

namespace Ggs.App.Theme;

/// <summary>
/// Turns each theme's colours into brushes, feeds them to the library themes, and applies density and motion settings.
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
        ("Background0", "Window", 1), ("Background1", "Float", 1), ("Background2", "Float", 1), ("Background3", "Float", 1), ("Background4", "Raised", 1),
        ("Fill0", "Raised", 1), ("Fill1", "Hover", 1), ("Fill2", "Hover", 1), ("Border", "Line", 1),
        ("DisabledText", "Disabled", 1), ("DisabledBorder", "Line", 1), ("DisabledBackground", "Panel", 1), ("DisabledFill", "Panel", 1),
        ("NavBackground", "Panel", 1), ("FocusBorder", "Accent", 1), ("White", "OnAccent", 1),
    ];

    private readonly Dictionary<ThemeVariant, Palette> _palettes = [];

    public ThemeBridge(Application app)
    {
        _app = app;
        foreach (var variant in Looks.BuiltIn)
        {
            var dictionary = (ResourceDictionary)app.Resources.ThemeDictionaries[variant];
            var palette = new Palette(dictionary.Where(p => p is { Key: string k, Value: Color } && k.EndsWith("Color", StringComparison.Ordinal)).ToImmutableDictionary(p => ((string)p.Key)[..^5], p => (Color)p.Value!));
            _palettes[variant] = palette;
            AddBrushes(dictionary, palette);
        }
        foreach (var style in app.Styles.OfType<Styles>().Where(s => s.GetType().Name is "SemiTheme" or "UrsaSemiTheme")) CollectSizes(style.Resources);
        UseOwn(new());
        Recolour(ThemeVariant.Light);
        Recolour(ThemeVariant.Dark);
        app.ActualThemeVariantChanged += (_, _) => Recolour(app.ActualThemeVariant);
        Size(comfortable: false, reduceMotion: false);
    }

    /// <summary>The colours of a theme. For the user's own, those last worked out.</summary>
    public Palette Palette(ThemeVariant variant) => _palettes[variant];
    public Palette Own { get; private set; } = null!;
    /// <summary>Which of the user's own colours had to be changed to keep words readable.</summary>
    public ImmutableArray<string> Moved { get; private set; } = [];

    /// <summary>True if the colours changed under the same theme name, which no control hears about: use <see cref="Redraw"/>.</summary>
    public bool Apply(AppSettings s)
    {
        Size(s.Comfortable, s.ReduceMotion);
        var before = _own;
        bool own = s.Theme == LookChoice.Own;
        var variant = own ? UseOwn(s.Own) : Looks.Fixed(s.Theme) ?? ThemeVariant.Default;
        bool same = _app.RequestedThemeVariant == variant;
        _app.RequestedThemeVariant = variant;
        if (!own || !same || before == _own) return false;
        Recolour(variant);
        return true;
    }

    /// <summary>Draws a window's own-drawn controls again.</summary>
    public static void Redraw(Visual root)
    {
        root.InvalidateVisual();
        foreach (var part in root.GetVisualDescendants())
            if (part is AvaloniaEdit.Rendering.TextView code) code.Redraw(); // it keeps its coloured lines
            else part.InvalidateVisual();
    }

    private OwnColours? _own;
    private ThemeVariant _ownVariant = Looks.OwnDark;
    private ThemeVariant UseOwn(OwnColours colours)
    {
        if (_own == colours) return _ownVariant;
        _own = colours;
        Own = Theme.Palette.From(colours, _palettes[ThemeVariant.Dark], _palettes[ThemeVariant.Light], out bool dark, out var moved);
        Moved = moved;
        _ownVariant = dark ? Looks.OwnDark : Looks.OwnLight;
        _palettes[_ownVariant] = Own;
        var made = new ResourceDictionary();
        foreach (var (token, colour) in Own.All) made[token + "Color"] = colour;
        made["FloatShadow"] = ((ResourceDictionary)_app.Resources.ThemeDictionaries[dark ? ThemeVariant.Dark : ThemeVariant.Light])["FloatShadow"];
        AddBrushes(made, Own);
        _app.Resources.ThemeDictionaries[_ownVariant] = made; // in one step, so that windows are told once
        return _ownVariant;
    }

    private static void AddBrushes(ResourceDictionary dictionary, Palette palette)
    {
        foreach (var (token, colour) in palette.All) dictionary[token + "Brush"] = new SolidColorBrush(colour);
        foreach (var (part, colour) in palette.Parts) dictionary[part + "Brush"] = new SolidColorBrush(colour);
        foreach (var (part, colours) in palette.Buttons)
            dictionary[part + "Brush"] = colours.Length == 1 ? new SolidColorBrush(colours[0]) : new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(part.EndsWith("Edge", StringComparison.Ordinal) ? 1 : 0, 1, RelativeUnit.Relative),
                GradientStops = [.. colours.Select((c, i) => new GradientStop(c, i / (colours.Length - 1.0)))],
            };
        dictionary["BackdropBrush"] = palette.IsSeeThrough ? new ImageBrush(Backdrop(palette)) { Stretch = Stretch.Fill } : new SolidColorBrush(palette["Window"]);
        dictionary["PanelEdge"] = new Thickness(palette["PanelLine"].A > 0 ? 1 : 0);
    }

    /// <summary>Painted once and stretched, so soft lights cost no more to draw than a flat colour.</summary>
    private static WriteableBitmap Backdrop(Palette palette)
    {
        const int width = 384, height = 240;
        var picture = new WriteableBitmap(new(width, height), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var locked = picture.Lock();
        var row = new byte[width * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var c = palette.Backdrop(x / (width - 1.0), y / (height - 1.0));
                (row[x * 4], row[x * 4 + 1], row[x * 4 + 2], row[x * 4 + 3]) = (c.B, c.G, c.R, 255);
            }
            System.Runtime.InteropServices.Marshal.Copy(row, 0, locked.Address + y * locked.RowBytes, row.Length);
        }
        return picture;
    }

    public bool ReduceMotion { get; private set; }

    private (bool, bool)? _sized;
    private void Size(bool comfortable, bool reduceMotion)
    {
        if (_sized == (comfortable, reduceMotion)) return; // each size below is announced to every control, which takes a while
        _sized = (comfortable, reduceMotion);
        ReduceMotion = reduceMotion;
        double height = comfortable ? 36 : 30;
        _app.Resources["ControlHeight"] = height;
        _app.Resources["MotionFast"] = TimeSpan.FromMilliseconds(reduceMotion ? 0 : 120);
        _app.Resources["MotionNormal"] = TimeSpan.FromMilliseconds(reduceMotion ? 0 : 180);
        foreach (var (key, value) in _sizes) _app.Resources[key] = value(height);
    }

    // The libraries know only dark and light, so the theme in use lends its colours to the one it is based on.
    private void Recolour(ThemeVariant variant)
    {
        if (!_palettes.TryGetValue(variant, out var palette)) return;
        foreach (var (key, token, opacity) in Colours)
        {
            if (!TryLibrary("SemiColor" + key, variant, out object? found) || found is not SolidColorBrush brush) continue;
            brush.Color = palette[token];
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
