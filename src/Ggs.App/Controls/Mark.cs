using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Ggs.App.Controls;

/// <summary>
/// Puts an icon beside the words of a button or a line in a list: c:Mark.Icon="Paint". The content stays the words alone,
/// so whatever looks a control up by its words still finds it.
/// </summary>
public static class Mark
{
    public static readonly AttachedProperty<string?> IconProperty = AvaloniaProperty.RegisterAttached<ContentControl, string?>("Icon", typeof(Mark));
    public static string? GetIcon(ContentControl control) => control.GetValue(IconProperty);
    public static void SetIcon(ContentControl control, string? icon) => control.SetValue(IconProperty, icon);

    static Mark() => IconProperty.Changed.AddClassHandler<ContentControl>((control, e) => control.ContentTemplate = e.NewValue is string icon
        ? new FuncDataTemplate<object>((words, _) => Build(icon, words?.ToString() ?? "", above: control.Classes.Contains("nav"))) : null);

    private static StackPanel Build(string icon, string words, bool above) => new()
    {
        Orientation = above ? Orientation.Vertical : Orientation.Horizontal, Spacing = above ? 4 : 7,
        Children =
        {
            above ? new Panel { HorizontalAlignment = HorizontalAlignment.Center, Children = { Picture(icon), new Avalonia.Controls.Shapes.Path { Classes = { "dot" } } } } : Picture(icon),
            new TextBlock { Text = words, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static Icon Picture(string icon) => new() { Kind = icon, Classes = { "mark" }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
}
