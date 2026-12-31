using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class Inspector : UserControl
{
    public Inspector() => InitializeComponent();
    private RoomEditor Rooms => ((Studio)DataContext!).Rooms;
    private async void ImportReference(object? sender, RoutedEventArgs e) => await Rooms.ImportReferenceAsync();
    private void AlignReference(object? sender, RoutedEventArgs e) => Rooms.AlignReference();
    private void RemoveReference(object? sender, RoutedEventArgs e) => Rooms.RemoveReference();
    private void OpenExitRoom(object? sender, RoutedEventArgs e) => Rooms.OpenExitRoom();
    private void DeleteExit(object? sender, RoutedEventArgs e) => Rooms.DeleteChosen();
    private void DeleteObject(object? sender, RoutedEventArgs e) { Rooms.ChosenStop = -1; Rooms.DeleteChosen(); }
    private void AddStop(object? sender, RoutedEventArgs e) => Rooms.AddStop();
    private void RemoveStop(object? sender, RoutedEventArgs e) => Rooms.RemoveStop();
    private void DrawKind(object? sender, RoutedEventArgs e) => Rooms.DrawKind();
    private void AddAttack(object? sender, RoutedEventArgs e) => Rooms.AddAttack();
    private void DeleteKind(object? sender, RoutedEventArgs e) => Rooms.DeleteKind();
    private void MakeEvent(object? sender, RoutedEventArgs e) => Rooms.MakeEvent();
    private void PlayHere(object? sender, RoutedEventArgs e) => Rooms.Studio.PlayHere.Execute();
}
