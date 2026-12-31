using Avalonia.Automation;
using Avalonia.Controls;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

public sealed partial class NewProjectView : UserControl
{
    private static readonly Lazy<Project[]> Games = new(() => [.. Starter.All.Select(s => s.Load())]);

    public NewProjectView()
    {
        InitializeComponent();
        foreach (var (starter, game) in Starter.All.Zip(Games.Value))
        {
            var picture = new RoomPicture { Height = 76 };
            picture.Show(game, game.Rooms[game.Settings.Player.Room], Target.GameGear);
            var item = new ListBoxItem { Content = new StackPanel { Spacing = 4, Children = { picture, new TextBlock { Text = starter.Name } } } };
            AutomationProperties.SetName(item, starter.Name);
            Starters.Items.Add(item);
        }
    }
}
