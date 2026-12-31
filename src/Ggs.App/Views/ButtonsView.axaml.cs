using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class ButtonsView : UserControl
{
    public ButtonsView()
    {
        InitializeComponent();
        // Before anything else sees it, so that Enter, Esc and the arrows can be chosen or refused here.
        AddHandler(KeyDownEvent, (_, e) => e.Handled = Model?.Press(e.Key) == true, RoutingStrategies.Tunnel);
    }

    private ButtonsDialog? Model => DataContext as ButtonsDialog;
    private void ChooseKey(object? sender, RoutedEventArgs e) => Wait(sender, false);
    private void ChoosePad(object? sender, RoutedEventArgs e) => Wait(sender, true);
    private void Wait(object? sender, bool pad)
    {
        if ((sender as Control)?.DataContext is not ButtonRow row) return;
        Model?.Wait(row.Button, pad);
        // The rows are made again, and the key has to arrive here.
        Focusable = true;
        Focus();
    }
}
