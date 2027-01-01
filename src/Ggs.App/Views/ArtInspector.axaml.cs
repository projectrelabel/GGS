using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class ArtInspector : UserControl
{
    private ArtEditor? _art;
    public ArtInspector()
    {
        InitializeComponent();
        // A tile's name is used by events, so it changes once the name is finished.
        TileName.LostFocus += (_, _) => _art?.RenameTile(TileName.Text ?? "");
        TileName.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _art?.RenameTile(TileName.Text ?? ""); e.Handled = true; } };
        // The same goes for the name of the whole sprite or set.
        ArtName.LostFocus += (_, _) => Rename();
        ArtName.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); e.Handled = true; } };
    }

    private void Rename()
    {
        if (_art is null) return;
        _art.Rename(ArtName.Text ?? "");
        ArtName.Text = _art.Id;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_art is not null) _art.Changed -= Show;
        _art = Palette.Editor = GearGrid.Editor = MasterGrid.Editor = Steps.Editor = Preview.Editor = (DataContext as Studio)?.Art;
        if (_art is not null) _art.Changed += Show;
        Show();
    }

    private string _shown = "";
    private void Show()
    {
        if (_art is null) return;
        if (!TileName.IsKeyboardFocusWithin) TileName.Text = _art.TileName;
        // Another one was opened while its name was being typed: the new name was not meant for that one.
        if (!ArtName.IsKeyboardFocusWithin || _shown != _art.Id) ArtName.Text = _art.Id;
        _shown = _art.Id;
    }
    private void Match(object? sender, RoutedEventArgs e) => _art?.MatchMasterSystem();
    private void AddStep(object? sender, RoutedEventArgs e) => _art?.AddStep();
    private void AddPicture(object? sender, RoutedEventArgs e) => _art?.AddPicture();
    private void RemovePicture(object? sender, RoutedEventArgs e) => _art?.RemovePicture();
    private void MirrorStep(object? sender, RoutedEventArgs e) => _art?.MirrorStep();
    private void RemoveStep(object? sender, RoutedEventArgs e) => _art?.RemoveStep();
    private async void ShowUses(object? sender, RoutedEventArgs e) { if (_art is not null) await _art.ShowUsesAsync(); }
    private async void ShowTileUses(object? sender, RoutedEventArgs e) { if (_art is not null) await _art.ShowTileUsesAsync(); }
    private async void DeleteArt(object? sender, RoutedEventArgs e) { if (_art is not null) await _art.DeleteArtAsync(); }
}
