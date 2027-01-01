using System.Collections.Immutable;
using Avalonia.Media;

namespace Ggs.App.Theme;

/// <summary>The colours that a user picks for a theme of their own. Everything else is worked out from them.</summary>
public sealed record OwnColours
{
    public string Background { get; init; } = "#101A1C";
    public string Panels { get; init; } = "#1A282B";
    public string Text { get; init; } = "#E6F0EF";
    public string Accent { get; init; } = "#5FD6C0";
    public bool SeeThrough { get; init; }
}

/// <summary>One theme's colours by token name, with the sums that keep words readable.</summary>
public sealed class Palette(ImmutableDictionary<string, Color> colours)
{
    public Color this[string token] => colours.TryGetValue(token, out var c) ? c : throw new KeyNotFoundException($"There is no colour token called {token}.");
    public IEnumerable<KeyValuePair<string, Color>> All => colours;
    public ImmutableArray<Color> Glows { get; } = [.. from i in Enumerable.Range(1, 3) where colours.ContainsKey($"Glow{i}") select colours[$"Glow{i}"]];
    public bool IsSeeThrough => !Glows.IsEmpty;

    // Where each light sits, as parts of the window, and how far it reaches.
    private static readonly (double X, double Y, double Reach)[] Lights = [(0.12, 0.08, 0.62), (0.92, 0.30, 0.58), (0.52, 1.05, 0.60)];

    /// <summary>The colour behind the panels at a point given as parts of the window.</summary>
    public Color Backdrop(double x, double y)
    {
        var at = this["Window"];
        for (int i = 0; i < Glows.Length; i++)
        {
            var (lx, ly, reach) = Lights[i];
            double near = Math.Max(0, 1 - Math.Sqrt((x - lx) * (x - lx) + (y - ly) * (y - ly)) / reach);
            at = Mix(at, Glows[i], near * near * (3 - 2 * near));
        }
        return at;
    }

    /// <summary>What a surface can really look like: a see-through one differs with what is behind it.</summary>
    public ImmutableArray<Color> Seen(string surface)
    {
        ImmutableArray<Color> behind = IsSeeThrough ? [this["Window"], .. from x in Enumerable.Range(0, 9) from y in Enumerable.Range(0, 7) select Backdrop(x / 8.0, y / 6.0)] : [this["Window"]];
        if (surface == "Window") return behind;
        var panels = behind.Select(b => Over(this["Panel"], b));
        return surface == "Panel" ? [.. panels] : [.. behind.Concat(panels).Append(this["Float"]).Select(b => Over(this[surface], b)).Distinct()];
    }

    public double Worst(string words, string surface) => Seen(surface).Min(s => Contrast(this[words], s));

    /// <summary>
    /// A colour thin enough to see through, for a button of tinted glass: as strong as <paramref name="most"/>, or as strong
    /// as the theme's words stay readable on, wherever in the window it is.
    /// </summary>
    public Color Tint(Color colour, double most)
    {
        ImmutableArray<Color> under = [.. Seen("Window"), .. Seen("Panel"), this["Float"]];
        double part = most;
        while (part > 0 && under.Any(u => Contrast(this["Text"], Over(Thin(colour, part), u)) < 4.5)) part -= 0.02;
        return Thin(colour, Math.Max(part, 0));
    }
    public static Color Thin(Color colour, double part) => new((byte)Math.Round(part * 255), colour.R, colour.G, colour.B);

    /// <summary>
    /// How buttons are filled and edged. In a see-through theme they are glass: a sheen from the top, and an edge that
    /// catches the light at one corner. In others they are plain. Each is a list of colours from the first corner to the last.
    /// </summary>
    public ImmutableDictionary<string, ImmutableArray<Color>> Buttons => _buttons ??= MakeButtons();
    private ImmutableDictionary<string, ImmutableArray<Color>>? _buttons;
    private ImmutableDictionary<string, ImmutableArray<Color>> MakeButtons()
    {
        var made = ImmutableDictionary.CreateBuilder<string, ImmutableArray<Color>>();
        if (!IsSeeThrough)
        {
            void Plain(string part, Color c) => made[part] = [c];
            Plain("ButtonFill", this["Raised"]); Plain("ButtonHover", this["Hover"]); Plain("ButtonDown", this["Track"]); Plain("ButtonEdge", Colors.Transparent);
            Plain("PrimaryFill", this["Accent"]); Plain("PrimaryHover", this["AccentText"]); Plain("PrimaryEdge", Colors.Transparent); Plain("OnPrimary", this["OnAccent"]);
            Plain("ChosenFill", this["Selection"]); Plain("ChosenEdge", Colors.Transparent); Plain("OnChosen", this["OnSelection"]);
            return made.ToImmutable();
        }
        bool dark = Luminance(this["Float"]) < 0.18;
        Color shine = Colors.White, accent = this["Accent"], selection = this["Selection"], edge = dark ? shine : accent;
        Color deep = dark ? Mix(accent, Colors.Black, 0.35) : accent; // a pale accent would wash the words out
        made["ButtonFill"] = [Tint(shine, 0.17), Tint(shine, 0.03)];
        made["ButtonHover"] = [Tint(shine, 0.24), Tint(shine, 0.09)];
        made["ButtonDown"] = [Tint(shine, 0.05), Tint(shine, 0.14)];
        made["ButtonEdge"] = [Thin(edge, 0.75), Thin(edge, 0.16), Thin(accent, 0.7)];
        made["PrimaryFill"] = [Tint(deep, 0.6), Tint(deep, 0.28)];
        made["PrimaryHover"] = [Tint(deep, 0.72), Tint(deep, 0.45)];
        made["PrimaryEdge"] = [Thin(dark ? shine : accent, 0.95), Thin(accent, 0.5), Thin(accent, 1)];
        made["ChosenFill"] = [Tint(selection, 0.72), Tint(selection, 0.4)];
        made["ChosenEdge"] = [Thin(accent, 0.95), Thin(accent, 0.25), Thin(edge, 0.7)];
        made["OnPrimary"] = made["OnChosen"] = [this["Text"]];
        return made.ToImmutable();
    }

    /// <summary>A colour each for the three parts of a rule, as near to blue, pink and green as the theme's surfaces let words be read in.</summary>
    public ImmutableDictionary<string, Color> Parts => _parts ??= MakeParts();
    private ImmutableDictionary<string, Color>? _parts;
    private ImmutableDictionary<string, Color> MakeParts()
    {
        bool dark = Luminance(this["Float"]) < 0.18;
        Color far = dark ? Colors.White : Colors.Black;
        ImmutableArray<Color> under = [.. Seen("Window"), .. Seen("Panel"), .. Seen("Raised")];
        Color Read(string light, string shade)
        {
            var from = Color.Parse(dark ? light : shade);
            for (int i = 0; i < 50; i++) if (Mix(from, far, i / 50.0) is var c && under.All(u => Contrast(c, u) >= 4.5)) return c;
            return far;
        }
        return ImmutableDictionary<string, Color>.Empty.Add("When", Read("#6DB8FF", "#1459A6")).Add("If", Read("#FF9BD2", "#A12273")).Add("Then", Read("#86DB8C", "#22692E"));
    }

    public static Color Mix(Color a, Color b, double part)
    {
        byte Part(byte x, byte y) => (byte)Math.Round(x + (y - x) * part);
        return Color.FromArgb(Part(a.A, b.A), Part(a.R, b.R), Part(a.G, b.G), Part(a.B, b.B));
    }

    public static Color Over(Color top, Color under) => Mix(under, new Color(255, top.R, top.G, top.B), top.A / 255.0);

    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Part(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    /// <summary>
    /// Makes a whole theme from a few colours. Any colour that would make words hard to read is moved, by as little as
    /// is needed, towards black or white; <paramref name="moved"/> names those.
    /// </summary>
    public static Palette From(OwnColours own, Palette darkTheme, Palette lightTheme, out bool isDark, out ImmutableArray<string> moved)
    {
        Color Read(string text, string fallback) => Color.TryParse(text, out var c) ? new(255, c.R, c.G, c.B) : Color.Parse(fallback);
        OwnColours usual = new();
        Color background = Read(own.Background, usual.Background), panel = Read(own.Panels, usual.Panels), text = Read(own.Text, usual.Text), accent = Read(own.Accent, usual.Accent);
        Color chosenBackground = background, chosenPanel = panel, chosenText = text, chosenAccent = accent;

        isDark = Luminance(panel) < 0.18;
        Color far = isDark ? Colors.White : Colors.Black, near = isDark ? Colors.Black : Colors.White;
        const double hover = 0.14, raised = 0.07;
        Color Until(Color from, Color towards, Func<Color, bool> good)
        {
            for (int i = 0; i < 50; i++) if (Mix(from, towards, i / 50.0) is var c && good(c)) return c;
            return towards;
        }
        // Surfaces first: black or white words must stand out well even on the strongest of them.
        Color Surface(Color c) => Until(c, near, s => Contrast(far, Mix(s, far, hover)) >= 7);
        (background, panel) = (Surface(background), Surface(panel));

        var c = ImmutableDictionary.CreateBuilder<string, Color>();
        Color Veil(double part) => own.SeeThrough ? new((byte)Math.Round(part * 255), far.R, far.G, far.B) : Mix(panel, far, part);
        (c["Window"], c["Float"]) = (background, panel);
        c["Panel"] = own.SeeThrough ? new(153, panel.R, panel.G, panel.B) : panel;
        c["PanelLine"] = own.SeeThrough ? Veil(0.2) : Colors.Transparent;
        (c["Raised"], c["Hover"], c["Line"], c["Track"]) = (Veil(raised), Veil(hover), Veil(0.2), Veil(hover));
        c["Input"] = own.SeeThrough ? new(102, near.R, near.G, near.B) : Mix(panel, near, isDark ? 0.2 : 0.7);
        c["Canvas"] = own.SeeThrough ? new(115, near.R, near.G, near.B) : Mix(background, near, isDark ? 0.15 : 0.1);
        c["Scrim"] = isDark ? darkTheme["Scrim"] : lightTheme["Scrim"];
        if (own.SeeThrough)
        {
            var hsv = accent.ToHsv();
            for (int i = 0; i < 3; i++)
                c[$"Glow{i + 1}"] = Surface(Mix(background, HsvColor.ToRgb((hsv.H + new[] { 0, 50, 310 }[i]) % 360, hsv.S, hsv.V), isDark ? 0.45 : 0.55));
        }

        var surfaces = new Palette(c.ToImmutable());
        ImmutableArray<Color> all = [.. new[] { "Window", "Panel", "Float", "Raised", "Input", "Canvas" }.SelectMany(s => surfaces.Seen(s)).Distinct()];
        ImmutableArray<Color> withHover = [.. all, .. surfaces.Seen("Hover")];
        Color Words(Color from, ImmutableArray<Color> on) => Until(from, far, w => on.All(s => Contrast(w, s) >= 4.5));

        c["Text"] = text = Words(text, withHover);
        c["Muted"] = Words(Mix(text, panel, 0.35), all);
        c["OnAccent"] = isDark ? Mix(accent, Colors.Black, 0.88) : Colors.White;
        c["Accent"] = accent = Until(accent, far, a => Contrast(a, c["OnAccent"]) >= 4.5 && all.All(s => Contrast(a, s) >= 3));
        c["AccentText"] = Words(Mix(accent, far, 0.3), all);
        c["OnSelection"] = Colors.White;
        c["Selection"] = Until(isDark ? Mix(accent, Colors.Black, 0.35) : accent, Colors.Black, s => Contrast(s, Colors.White) >= 4.5);
        foreach (string status in new[] { "Success", "Warning", "Error" }) c[status] = Words((isDark ? darkTheme : lightTheme)[status], all);
        (c["Connector"], c["Dashed"], c["Disabled"]) = (Mix(panel, far, 0.42), Mix(panel, far, 0.36), Mix(panel, far, 0.46));

        moved = [.. new[] { ("Background", chosenBackground, background), ("Panels", chosenPanel, panel), ("Text", chosenText, text), ("Accent", chosenAccent, accent) }
            .Where(m => m.Item2 != m.Item3).Select(m => m.Item1)];
        return new(c.ToImmutable());
    }
}
