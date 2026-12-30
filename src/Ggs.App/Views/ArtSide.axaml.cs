using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class ArtSide : UserControl
{
    public ArtSide() => InitializeComponent();
    private ArtEditor Art => ((Studio)DataContext!).Art;
    private void NewSprite(object? sender, RoutedEventArgs e) => Art.NewSprite();
    private void NewSet(object? sender, RoutedEventArgs e) => Art.NewTileset();
    private async void Import(object? sender, RoutedEventArgs e) => await Art.ImportAsync();
    private void Port(object? sender, RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as MainWindow)?.ShowPortWindow();
}
