using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class LeftPanel : UserControl
{
    public LeftPanel() => InitializeComponent();
    private void NewKind(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.AddKind();
    private void DrawTile(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.DrawTile();
    private void FlipAcross(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.FlipBrush(across: true);
    private void FlipDown(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.FlipBrush(across: false);
}
