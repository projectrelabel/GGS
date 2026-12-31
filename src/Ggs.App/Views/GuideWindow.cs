using Ggs.App.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;

namespace Ggs.App.Views;

/// <summary>Shows docs/GUIDE.md. It knows only what that file uses: headings, lists, bold, code and paragraphs.</summary>
public sealed class GuideWindow : Window
{
    public GuideWindow(double scale)
    {
        (Title, Width, Height, MinWidth, MinHeight) = ("User guide", 900, 760, 480, 320);
        this.FitItsScreen();
        var page = new StackPanel { Spacing = 8, Margin = new(24, 16, 24, 32), MaxWidth = 640 };
        var contents = new StackPanel { Spacing = 4, Margin = new(12) };
        using var reader = new StreamReader(AssetLoader.Open(new("avares://Ggs.App/Assets/GUIDE.md")));
        List<string>? code = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                if (code is not null) page.Children.Add(new Border { Classes = { "panel" }, Padding = new(12), Child = new SelectableTextBlock { Classes = { "code" }, Text = string.Join('\n', code) } });
                code = code is null ? [] : null;
            }
            else if (code is not null) code.Add(line);
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var heading = new TextBlock { Classes = { "heading" }, Text = line[3..], Margin = new(0, 16, 0, 0) };
                page.Children.Add(heading);
                var link = new Button { Classes = { "row", "quiet" }, Content = new TextBlock { Text = line[3..], TextTrimming = TextTrimming.CharacterEllipsis } };
                link.Click += (_, _) => { if (page.Parent is ScrollViewer scroll) scroll.Offset = new(0, heading.Bounds.Y); };
                contents.Children.Add(link);
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal)) page.Children.Add(new TextBlock { Classes = { "display" }, Text = line[2..] });
            else if (line.StartsWith("- ", StringComparison.Ordinal)) page.Children.Add(Item("\u2022", line[2..]));
            else if (line.IndexOf(". ", StringComparison.Ordinal) is var dot and > 0 and < 3 && char.IsAsciiDigit(line[0])) page.Children.Add(Item(line[..(dot + 1)], line[(dot + 2)..]));
            else if (line.Length > 0) page.Children.Add(Words(line));
        }
        var side = new ScrollViewer { Content = contents };
        var body = new ScrollViewer { Content = page };
        Grid.SetColumn(body, 1);
        Content = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale, scale), Child = new Grid { ColumnDefinitions = new("220,*"), Children = { side, body } } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private static Grid Item(string mark, string text)
    {
        var words = Words(text);
        Grid.SetColumn(words, 1);
        return new() { ColumnDefinitions = new("24,*"), Children = { new TextBlock { Classes = { "body", "muted" }, Text = mark }, words } };
    }

    private static SelectableTextBlock Words(string text)
    {
        var block = new SelectableTextBlock { Classes = { "body" }, TextWrapping = TextWrapping.Wrap };
        var bold = text.Split("**");
        for (int i = 0; i < bold.Length; i++)
        {
            var parts = bold[i].Split('`');
            for (int j = 0; j < parts.Length; j++)
                if (parts[j].Length > 0) block.Inlines!.Add(new Run(parts[j]) { FontWeight = i % 2 == 1 ? FontWeight.SemiBold : FontWeight.Normal });
        }
        return block;
    }
}
