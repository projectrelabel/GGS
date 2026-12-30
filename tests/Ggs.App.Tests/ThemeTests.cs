using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Ggs.App.Views;

namespace Ggs.App.Tests;

public class ThemeTests
{
    [AvaloniaFact]
    public void Gallery_draws_every_control()
    {
        foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = variant;
            var window = new GalleryWindow();
            window.Show();
            Shots.Save(window, $"gallery-{variant}".ToLowerInvariant());
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Colours_have_enough_contrast()
    {
        var pairs = new List<(string Front, string Back, double Least)> { ("OnAccent", "Accent", 4.5), ("OnSelection", "Selection", 4.5), ("Text", "Hover", 4.5) };
        foreach (string surface in new[] { "Window", "Panel", "Raised", "Input", "Canvas" })
            foreach (string text in new[] { "Text", "Muted", "AccentText", "Success", "Warning", "Error" }) pairs.Add((text, surface, 4.5));
        foreach (string surface in new[] { "Window", "Panel", "Raised" }) pairs.Add(("Accent", surface, 3)); // focus outline

        var look = ((App)Application.Current!).Look;
        var weak = from p in pairs from v in new[] { ThemeVariant.Dark, ThemeVariant.Light }
                   let ratio = Contrast(look.Colour(p.Front, v), look.Colour(p.Back, v))
                   where ratio < p.Least select $"{p.Front} on {p.Back} in {v} is {ratio:0.00}:1, below {p.Least}:1";
        Assert.Empty(weak);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Part(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }
}
