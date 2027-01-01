using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class ArtView : UserControl
{
    public ArtView() 
    {
        InitializeComponent();
        SizeChanged += (_, e) => Tools.Classes.Set("slim", e.NewSize.Width < 780);
    }
    private ArtEditor Art => ((Studio)DataContext!).Art;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Canvas.Editor = Sheet.Editor = (DataContext as Studio)?.Art;
    }

    private void FlipAcross(object? sender, RoutedEventArgs e) => Art.Flip(across: true);
    private void FlipDown(object? sender, RoutedEventArgs e) => Art.Flip(across: false);
    private void Clear(object? sender, RoutedEventArgs e) => Art.Clear();
    private void Add(object? sender, RoutedEventArgs e) => Art.Add(copy: false);
    private void Copy(object? sender, RoutedEventArgs e) => Art.Add(copy: true);
    private async void Remove(object? sender, RoutedEventArgs e) => await Art.RemoveAsync();
}
