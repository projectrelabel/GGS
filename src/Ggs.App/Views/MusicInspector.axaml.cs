using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;
using Ggs.Core.Sound;

namespace Ggs.App.Views;

public sealed partial class MusicInspector : UserControl
{
    private MusicEditor? _music;

    public MusicInspector()
    {
        InitializeComponent();
        foreach (var starter in SoundEffect.Starters)
        {
            var button = new Button { Classes = { "row" }, Content = starter.Name };
            button.Click += (_, _) => _music?.Use(starter);
            Starters.Children.Add(button);
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _music = Bars.Editor = (DataContext as Studio)?.Music;
    }

    private void Add(object? sender, RoutedEventArgs e) => _music?.AddInstrument();
    private void Remove(object? sender, RoutedEventArgs e) => _music?.RemoveInstrument();
    private void Hear(object? sender, RoutedEventArgs e) => _music?.HearInstrument();
}
