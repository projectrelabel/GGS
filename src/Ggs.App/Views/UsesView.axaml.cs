using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core.Editing;

namespace Ggs.App.Views;

public sealed partial class UsesView : UserControl
{
    public UsesView() => InitializeComponent();
}

/// <summary>One place that uses something. Clicking it goes there.</summary>
public sealed class UseRow : UserControl
{
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not Use use) return;
        var icon = new Icon { Kind = IconOf(use.Place), Classes = { "muted" }, Margin = new(0, 2, 12, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
        var words = new StackPanel
        {
            Spacing = 2,
            Children = { new TextBlock { Text = use.Name, TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Classes = { "muted" }, Text = char.ToUpperInvariant(use.How[0]) + use.How[1..], TextWrapping = TextWrapping.Wrap } },
        };
        var button = new Button { Classes = { "row", "problem" }, Margin = new(0, 0, 0, 4), Content = new DockPanel { Children = { icon, words } } };
        AutomationProperties.SetName(button, $"{PlaceOf(use.Place)} {use.Name}, {use.How}");
        button.Click += (_, _) => (this.FindAncestorOfType<UsesView>()?.DataContext as UsesDialog)?.OpenCommand.Execute(use);
        Content = button;
    }

    private static string IconOf(UsePlace place) => place switch
    {
        UsePlace.Room => "Rooms", UsePlace.Event => "Events", UsePlace.Kind => "Box", UsePlace.Player => "Gamepad", UsePlace.Person => "Message", UsePlace.Code => "Code", _ => "Image",
    };
    private static string PlaceOf(UsePlace place) => place switch
    {
        UsePlace.Room => "Room", UsePlace.Event => "Event", UsePlace.Kind => "Kind of object", UsePlace.Person => "Person", UsePlace.Code => "Script", UsePlace.Screen => "Screen", _ => "",
    };
}
