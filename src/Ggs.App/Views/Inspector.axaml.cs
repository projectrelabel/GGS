using Avalonia.Controls;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class Inspector : UserControl
{
    public Inspector() => InitializeComponent();
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not Studio studio) return;
        Look.Studio = studio;
        void Draw() => Look.Sprite = studio.IsOpen ? studio.Rooms.ChosenSprite : null;
        studio.Rooms.PropertyChanged += (_, c) => { if (string.IsNullOrEmpty(c.PropertyName)) Draw(); };
        Draw();
    }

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
    private async void ShowKindUses(object? sender, RoutedEventArgs e) { if (Rooms.ChosenKind is { } kind) await Rooms.Studio.ShowUsesAsync(Ggs.Core.Editing.Sought.Kind, kind); }
    private void DeleteKind(object? sender, RoutedEventArgs e) => Rooms.DeleteKind();
    private void MakeEvent(object? sender, RoutedEventArgs e) => Rooms.MakeEvent();
    private void PlayHere(object? sender, RoutedEventArgs e) => Rooms.Studio.PlayHere.Execute();
}

/// <summary>A line for each rule that mentions the chosen object or area. A click opens its event.</summary>
public sealed class AboutEvents : StackPanel
{
    private RoomEditor? _rooms;
    private IReadOnlyList<(string Event, string Words)> _shown = [];

    public AboutEvents() => (Spacing, IsVisible) = (4, false);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_rooms is not null) _rooms.PropertyChanged -= OnChanged;
        _rooms = DataContext as RoomEditor;
        if (_rooms is not null) _rooms.PropertyChanged += OnChanged;
        Show();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (string.IsNullOrEmpty(e.PropertyName)) Show(); }

    private void Show()
    {
        var now = _rooms is { HasRoom: true } rooms ? rooms.EventsAbout : [];
        if (now.SequenceEqual(_shown)) return;
        (_shown, IsVisible) = (now, now.Count > 0);
        Children.Clear();
        Children.Add(new TextBlock { Classes = { "muted" }, Text = "In events" });
        foreach (var (sheet, words) in now)
        {
            var line = new Button { Classes = { "row" }, Content = new TextBlock { Text = words, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis } };
            ToolTip.SetTip(line, words);
            line.Click += (_, _) => { _rooms!.Studio.Events.Open(sheet); _rooms.Studio.Section = Section.Events; };
            Children.Add(line);
        }
    }
}
