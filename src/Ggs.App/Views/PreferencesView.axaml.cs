using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Theme;

namespace Ggs.App.Views;

public sealed partial class PreferencesView : UserControl
{
    private readonly List<ThemePreview> _previews = [];

    public PreferencesView()
    {
        InitializeComponent();
        foreach (var (choice, name) in Looks.Choices)
        {
            var preview = new ThemePreview { Look = choice, Width = 94, Height = 58 };
            _previews.Add(preview);
            var item = new ListBoxItem { Content = new StackPanel { Spacing = 4, Children = { preview, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center } } } };
            AutomationProperties.SetName(item, name);
            First.Items.Add(item);
        }
        // Up and down move by a whole row of cards.
        First.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down)) return;
            int next = First.SelectedIndex + (e.Key == Key.Down ? 4 : -4);
            if (next >= 0 && next < First.ItemCount) (First.SelectedIndex, _) = (next, First.ContainerFromIndex(next)?.Focus());
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PreferencesDialog.LookChanged += Refresh;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        PreferencesDialog.LookChanged -= Refresh;
    }

    private void Refresh() => _previews.ForEach(p => p.InvalidateVisual());
}
