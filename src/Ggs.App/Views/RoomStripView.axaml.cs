using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class RoomStripView : UserControl
{
    public RoomStripView() => InitializeComponent();
    private void AddRoom(object? sender, RoutedEventArgs e) => ((Studio)DataContext!).Rooms.AddRoom();
}
