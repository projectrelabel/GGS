using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Theme;
using Ggs.App.Views;

namespace Ggs.App.Tests;

public class ThemeTests
{
    [AvaloniaFact]
    public void Gallery_draws_every_control()
    {
        foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light, Looks.Glass, Looks.Contrast })
        {
            Application.Current!.RequestedThemeVariant = variant;
            var window = new GalleryWindow();
            window.Show();
            Shots.Save(window, $"gallery-{variant}".ToLowerInvariant());
            window.Close();
        }
    }

    private static ThemeBridge Look => ((App)Application.Current!).Look;

    private static IEnumerable<string> Weak(string name, Palette p)
    {
        var pairs = new List<(string Front, string Back, double Least)> { ("OnAccent", "Accent", 4.5), ("OnSelection", "Selection", 4.5), ("OnAccent", "AccentText", 4.5) };
        foreach (string surface in new[] { "Window", "Panel", "Float", "Raised", "Input", "Canvas" })
            foreach (string text in new[] { "Text", "Muted", "AccentText", "Success", "Warning", "Error" }) pairs.Add((text, surface, 4.5));
        pairs.Add(("Text", "Hover", 4.5));
        pairs.Add(("Text", "Track", 4.5)); // a pressed button
        foreach (string surface in new[] { "Window", "Panel", "Raised" }) pairs.Add(("Accent", surface, 3)); // focus outline
        // Buttons: their words on every colour of their fill, over every place they can be.
        var fills = from b in new[] { ("ButtonFill", p["Text"]), ("ButtonHover", p["Text"]), ("ButtonDown", p["Text"]), ("ChosenFill", p.Buttons["OnChosen"][0]), ("PrimaryFill", p.Buttons["OnPrimary"][0]), ("PrimaryHover", p.Buttons["OnPrimary"][0]) }
                    let ratio = p.Buttons[b.Item1].SelectMany(f => p.Seen("Panel").Concat(p.Seen("Window")).Append(p["Float"]).Select(u => Palette.Contrast(b.Item2, Palette.Over(f, u)))).Min()
                    where ratio < 4.5 select $"The words on {b.Item1} in {name} are {ratio:0.00}:1";
        return fills.Concat(from x in pairs
               let ratio = x.Front.StartsWith("On", StringComparison.Ordinal) ? Palette.Contrast(p[x.Front], p[x.Back]) : p.Worst(x.Front, x.Back)
               where ratio < x.Least select $"{x.Front} on {x.Back} in {name} is {ratio:0.00}:1, below {x.Least}:1");
    }

    [AvaloniaFact]
    public void Colours_have_enough_contrast() => Assert.All(Looks.BuiltIn, v => Assert.True(!Weak(v.ToString(), Look.Palette(v)).Any(), string.Join("; ", Weak(v.ToString(), Look.Palette(v)))));

    [AvaloniaFact]
    public void Things_that_open_over_others_are_solid() =>
        Assert.All(Looks.BuiltIn, v => { foreach (string t in new[] { "Window", "Float", "Text", "Muted", "Accent", "Selection" }) Assert.Equal(255, Look.Palette(v)[t].A); });

    [AvaloniaFact]
    public void Buttons_are_glass_only_where_the_theme_is()
    {
        foreach (var v in Looks.BuiltIn)
        {
            Assert.True(Application.Current!.TryGetResource("PrimaryFillBrush", v, out object? fill));
            Assert.True(Application.Current!.TryGetResource("ButtonEdgeBrush", v, out object? edge));
            Assert.Equal(v == Looks.Glass, fill is IGradientBrush && edge is IGradientBrush);
        }
        // The tint still shows: a chosen button is not just another button.
        var glass = Look.Palette(Looks.Glass).Buttons;
        Assert.All(new[] { "PrimaryFill", "ChosenFill" }, part => Assert.InRange(glass[part][0].A, 80, 200));
    }

    [AvaloniaFact]
    public void Any_colours_a_user_picks_stay_readable()
    {
        Palette dark = Look.Palette(ThemeVariant.Dark), light = Look.Palette(ThemeVariant.Light);
        var random = new Random(7);
        string Any() => $"#{random.Next(0x1000000):X6}";
        var tries = new List<OwnColours>
        {
            new(), new() { SeeThrough = true },
            new() { Background = "#808080", Panels = "#808080", Text = "#808080", Accent = "#808080" },
            new() { Background = "#FFFFFF", Panels = "#000000", Text = "#000000", Accent = "#0000FF" },
            new() { Background = "#000000", Panels = "#FFFFFF", Text = "#FFFF00", Accent = "#FFFF00", SeeThrough = true },
            new() { Background = "nonsense", Panels = "", Text = "#12", Accent = "red" },
        };
        for (int i = 0; i < 120; i++) tries.Add(new() { Background = Any(), Panels = Any(), Text = Any(), Accent = Any(), SeeThrough = i % 2 == 0 });
        Assert.Empty(tries.SelectMany(t => Weak(t.ToString(), Palette.From(t, dark, light, out _, out _))).Take(10));
        Palette.From(new(), dark, light, out bool isDark, out var moved);
        Assert.True(isDark);
        Assert.Empty(moved); // the colours it starts with need no help
        Palette.From(new() { Text = "#1A282B" }, dark, light, out _, out moved);
        Assert.Equal(["Text"], moved);
    }

    [AvaloniaFact]
    public async Task Every_theme_changes_the_whole_studio()
    {
        await using var desk = await Desk.OpenAsync();
        var model = new PreferencesDialog(desk.Studio);
        for (int i = 0; i < Looks.Choices.Length; i++)
        {
            model.ThemeIndex = i;
            Assert.Equal(i, model.ThemeIndex);
            desk.Shot($"theme-{Looks.Choices[i].Choice}".ToLowerInvariant());
            if (Looks.Fixed(Looks.Choices[i].Choice) is not { } variant) continue;
            Assert.Equal(variant, desk.Canvas.ActualThemeVariant);
            Assert.True(Application.Current!.TryGetResource("PanelBrush", variant, out object? found));
            Assert.Equal(Look.Palette(variant)["Panel"], ((ISolidColorBrush)found!).Color);
        }
        model.ThemeIndex = 0;
    }

    [AvaloniaFact]
    public async Task The_users_own_theme_changes_as_colours_are_picked()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Own);
        desk.Studio.Preferences.Execute();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<PreferencesView>().Any(), "preferences");
        var view = desk.Get<PreferencesView>();
        var model = (PreferencesDialog)view.DataContext!;
        var panels = view.GetVisualDescendants().OfType<ColourField>().Single(f => f.Label == "Panels");
        Color Shown() => ((ISolidColorBrush)desk.Canvas.Token("Panel")).Color;

        var code = panels.GetVisualDescendants().OfType<TextBox>().Single();
        code.Text = "#402030";
        desk.Settle();
        Assert.Equal("#402030", desk.Studio.Settings.Own.Panels);
        Assert.Equal(Color.Parse("#402030"), Shown());
        code.Text = "#40";
        Assert.Equal("#402030", desk.Studio.Settings.Own.Panels); // half a code changes nothing
        desk.Shot("preferences-own");

        // The swatch opens sliders, and a grey keeps the hue that was set.
        var swatch = panels.GetVisualDescendants().OfType<Button>().First(b => b.Flyout is not null);
        desk.Click(swatch);
        var sliders = ((Panel)((Flyout)swatch.Flyout!).Content!).GetLogicalDescendants().OfType<Slider>().ToList();
        Assert.Equal(3, sliders.Count);
        (sliders[0].Value, sliders[1].Value, sliders[2].Value) = (200, 0, 25);
        Assert.Equal("#404040", desk.Studio.Settings.Own.Panels);
        sliders[1].Value = 50;
        Assert.Equal("#203540", desk.Studio.Settings.Own.Panels);
        desk.Shot("preferences-sliders");
        swatch.Flyout!.Hide();

        model.Panels = Color.Parse("#F4E8F0"); // from a dark theme to a light one
        desk.Settle();
        Assert.Equal(Looks.OwnLight, desk.Canvas.ActualThemeVariant);
        Assert.Contains("readable", model.OwnNote);
        Assert.True(view.FindControl<TextBlock>("OwnNote")!.IsVisible);
        desk.Shot("preferences-own-light");

        model.StartIndex = PreferencesDialog.StartNames.ToList().IndexOf("Glass");
        desk.Settle();
        Assert.True(model.SeeThrough);
        Assert.Equal(0, model.StartIndex);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) model.Accent = Color.FromRgb((byte)(120 + i * 10), 200, 160);
        TestContext.Current.TestOutputHelper?.WriteLine($"paint: one colour step takes {clock.Elapsed.TotalMilliseconds / 10:0.0} ms");
        desk.Shot("preferences-own-glass");
        desk.Window.Height = 600;
        desk.Studio.Settings.Scale = 150;
        model.Accent = Colors.Orange;
        desk.Shot("preferences-small");
        var done = desk.At(desk.Button("Done"));
        Assert.InRange(done.Y, 0, 600); // the middle scrolls, and the way out stays in reach
        (desk.Studio.Settings.Scale, desk.Window.Height) = (100, 900);
        model.StartIndex = 1;
        Assert.Equal(new OwnColours(), desk.Studio.Settings.Own);
        model.ThemeIndex = 0;
        model.Close();
    }
}
