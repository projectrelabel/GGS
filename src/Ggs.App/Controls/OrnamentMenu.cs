using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>The ornaments that a screen can have: those that come with GGS, and the project's own sprites, in the colours they would have there.</summary>
internal static class OrnamentMenu
{
    public static Control For(ScreensEditor editor, Action close)
    {
        var panel = new StackPanel { Spacing = 8, Width = 7 * 44 };
        if (editor.Current is not { } screen || editor.Colours is null) return panel;
        var project = editor.Studio.Project;
        var palette = project.Palettes[ScreenStage.Colours(project, screen).Palette];
        var colours = Picture.Colours(palette, editor.Studio.Target);
        panel.Children.Add(new TextBlock { Text = "Pictures", Classes = { "muted" } });
        panel.Children.Add(Grid(Enum.GetValues<OrnamentPicture>().Select(p => (new Ornament(p, 0, 0), p.ToString()))));
        if (project.Sprites.Count > 0)
        {
            panel.Children.Add(new TextBlock { Text = "Your sprites, in the nearest colours", Classes = { "muted" } });
            panel.Children.Add(new ScrollViewer { MaxHeight = 180, Content = Grid(project.Sprites.Keys.Select(id => (new Ornament(OrnamentPicture.Star, 0, 0, Sprite: id), id))) });
        }
        return panel;

        WrapPanel Grid(IEnumerable<(Ornament Ornament, string Name)> all)
        {
            var grid = new WrapPanel();
            foreach (var (ornament, name) in all)
            {
                var (pixels, width) = ScreenArt.Draw(project, ornament, palette);
                var image = new Image { Source = Pictures.From([.. pixels.Select(p => p < 0 ? 0u : colours[p])], width, pixels.Length / width), Width = 32, Height = 32 };
                Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
                // On the colour that will be behind it, because a dark picture could vanish on the menu's own.
                var back = editor.Colours!.Value is var c ? c.Palette[c.Paper] : default;
                var button = new Button { Classes = { "quiet" }, Width = 44, Height = 44, Padding = new(4), Content = new Border { CornerRadius = new(4), Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(back.R, back.G, back.B)), Child = image }, HorizontalContentAlignment = HorizontalAlignment.Center };
                ToolTip.SetTip(button, name);
                AutomationProperties.SetName(button, name);
                button.Click += (_, _) => { close(); editor.AddOrnament(ornament.Picture, ornament.Sprite); };
                grid.Children.Add(button);
            }
            return grid;
        }
    }
}
