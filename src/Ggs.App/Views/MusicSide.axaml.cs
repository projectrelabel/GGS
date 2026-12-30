using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;
using Ggs.Core.Sound;

namespace Ggs.App.Views;

public sealed partial class MusicSide : UserControl
{
    public MusicSide()
    {
        InitializeComponent();
        NewSound.Flyout = Starters(s => Music.NewSound(s));
    }

    private MusicEditor Music => ((Studio)DataContext!).Music;
    private void NewSong(object? sender, RoutedEventArgs e) => Music.NewSong();
    private async void Import(object? sender, RoutedEventArgs e) => await Music.ImportAsync();

    internal static MenuFlyout Starters(Action<SoundEffect> choose)
    {
        var menu = new MenuFlyout();
        foreach (var starter in SoundEffect.Starters)
        {
            var item = new MenuItem { Header = starter.Name };
            item.Click += (_, _) => choose(starter);
            menu.Items.Add(item);
        }
        return menu;
    }
}
