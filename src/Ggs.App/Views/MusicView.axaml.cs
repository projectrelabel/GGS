using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class MusicView : UserControl
{
    private MusicEditor? _music;
    private string _order = "";

    public MusicView()
    {
        InitializeComponent();
        FirstSound.Flyout = MusicSide.Starters(s => _music?.NewSound(s));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_music is not null) _music.Changed -= Show;
        _music = Tracks.Editor = Piano.Editor = Shape.Editor = Recorded.Editor = (DataContext as Studio)?.Music;
        if (_music is not null) _music.Changed += Show;
        Show();
    }

    /// <summary>One button for each place in the order. The buttons are made again only when the order changes.</summary>
    private void Show()
    {
        if (_music is not { HasTracks: true, Song: { } song } music) return;
        string order = string.Join(',', song.Order) + "/" + song.LoopTo;
        if (order != _order)
        {
            _order = order;
            Order.Children.Clear();
            for (int i = 0; i < song.Order.Length; i++)
            {
                int step = i;
                bool loop = song.LoopTo == i && i > 0;
                var button = new RadioButton { Classes = { "tool" }, GroupName = "Order", Content = loop ? $"{song.Order[i] + 1} (repeats)" : $"{song.Order[i] + 1}", MinWidth = 32 };
                AutomationProperties.SetName(button, $"Place {i + 1}, pattern {song.Order[i] + 1}{(loop ? ", repeats from here" : "")}");
                button.Click += (_, _) => { music.Stop(); music.Step = step; };
                var repeat = new MenuItem { Header = "Repeat from here" };
                repeat.Click += (_, _) => { music.Step = step; music.RepeatFromHere(); };
                button.ContextMenu = new() { Items = { repeat } };
                Order.Children.Add(button);
            }
        }
        for (int i = 0; i < Order.Children.Count; i++) ((RadioButton)Order.Children[i]).IsChecked = i == music.Step;
    }

    private void Toggle(object? sender, RoutedEventArgs e) => _music?.Toggle();
    private async void ShowUses(object? sender, RoutedEventArgs e) { if (_music is not null) await _music.ShowUsesAsync(); }
    private async void Delete(object? sender, RoutedEventArgs e) { if (_music is not null) await _music.DeleteAsync(); }
    private void Earlier(object? sender, RoutedEventArgs e) => _music?.MoveStep(-1);
    private void Later(object? sender, RoutedEventArgs e) => _music?.MoveStep(1);
    private void AddPattern(object? sender, RoutedEventArgs e) => _music?.AddPattern();
    private void CopyPattern(object? sender, RoutedEventArgs e) => _music?.CopyPattern();
    private void RepeatPattern(object? sender, RoutedEventArgs e) => _music?.RepeatPattern();
    private void RemoveStep(object? sender, RoutedEventArgs e) => _music?.RemoveStep();
    private void NewSong(object? sender, RoutedEventArgs e) => _music?.NewSong();
    private async void Import(object? sender, RoutedEventArgs e) { if (_music is not null) await _music.ImportAsync(); }
}
