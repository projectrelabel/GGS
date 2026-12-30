using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;
using Ggs.Core.Editing;

namespace Ggs.App.Views;

public sealed partial class LeftPanel : UserControl
{
    public LeftPanel()
    {
        InitializeComponent();
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        void Offer(string name, string about, ReadyKind? ready)
        {
            var item = new MenuItem { Header = new StackPanel { Spacing = 2, Margin = new(0, 4), Children = { new TextBlock { Text = name }, new TextBlock { Text = about, Classes = { "muted" } } } } };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => ((Studio)DataContext!).Rooms.AddKind(ready);
            menu.Items.Add(item);
        }
        foreach (var ready in ReadyKind.All) Offer(ready.Name, ready.About, ready);
        menu.Items.Add(new Separator());
        Offer("Something else", "Stands still until you say what it does", null);
        NewKind.Flyout = menu;

        var cards = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
        void OfferCard(string name, string about, Action<ScreensEditor> add)
        {
            var item = new MenuItem { Header = new StackPanel { Spacing = 2, Margin = new(0, 4), Children = { new TextBlock { Text = name }, new TextBlock { Text = about, Classes = { "muted" } } } } };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => add(((Studio)DataContext!).Screens);
            cards.Items.Add(item);
        }
        OfferCard("Story page", "Words before a chapter, or at any time", s => s.AddStory());
        OfferCard("List of chapters", "Things to choose from, with stars and locks", s => s.AddList());
        NewCard.Flyout = cards;
    }

    private void DrawTile(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.DrawTile();
    private void FlipAcross(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.FlipBrush(across: true);
    private void FlipDown(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.FlipBrush(across: false);
}
