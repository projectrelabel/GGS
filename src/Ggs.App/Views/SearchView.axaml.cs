using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();
        // The text box keeps the focus, and the arrow keys move through the list below it.
        First.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        List.AddHandler(PointerReleasedEvent, async (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is SearchResult result) await ((SearchDialog)DataContext!).RunAsync(result);
        }, handledEventsToo: true);
        List.SelectionChanged += (_, _) => { if (List.SelectedItem is { } item) List.ScrollIntoView(item); };
    }

    private async void OnKey(object? sender, KeyEventArgs e)
    {
        var model = (SearchDialog)DataContext!;
        switch (e.Key)
        {
            case Key.Down: model.Move(1); break;
            case Key.Up: model.Move(-1); break;
            case Key.Enter: e.Handled = true; await model.RunAsync(); return;
            default: return;
        }
        e.Handled = true;
    }
}
