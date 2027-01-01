using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Ggs.App.Controls;

/// <summary>A question mark that explains the thing beside it, for those who want to know.</summary>
public sealed class HelpMark : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<HelpMark, string?>(nameof(Text));
    public static readonly StyledProperty<string?> AboutProperty = AvaloniaProperty.Register<HelpMark, string?>(nameof(About));
    private readonly TextBlock _words = new() { Classes = { "body" }, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 };

    public HelpMark()
    {
        Classes.Add("icon");
        Classes.Add("quiet");
        Classes.Add("help");
        Content = new Icon { Kind = "Help" };
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Flyout = new Flyout { Content = _words, Placement = PlacementMode.BottomEdgeAlignedRight };
        Tell();
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    /// <summary>What it explains, for those who hear the window instead of seeing it.</summary>
    public string? About { get => GetValue(AboutProperty); set => SetValue(AboutProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == AboutProperty) Tell();
    }

    private void Tell()
    {
        if (_words is null) return;
        _words.Text = Text;
        IsVisible = !string.IsNullOrEmpty(Text);
        string name = string.IsNullOrEmpty(About) ? "Explain this" : $"About {char.ToLowerInvariant(About[0])}{About[1..]}";
        AutomationProperties.SetName(this, name);
        ToolTip.SetTip(this, name);
    }
}
