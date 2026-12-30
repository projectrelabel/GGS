using Avalonia.Controls;
using Ggs.App.Models;
using Ggs.App.Services;

namespace Ggs.App.Views;

public sealed partial class ImportView : UserControl
{
    private ImportDialog? _dialog;
    public ImportView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_dialog is not null) _dialog.PropertyChanged -= OnChanged;
        _dialog = DataContext as ImportDialog;
        if (_dialog is null) return;
        _dialog.PropertyChanged += OnChanged;
        var s = _dialog.Source;
        Before.Source = Pictures.From([.. Enumerable.Range(0, s.Width * s.Height).Select(i => (uint)(s.Rgba[i * 4 + 3] << 24 | s.Rgba[i * 4] << 16 | s.Rgba[i * 4 + 1] << 8 | s.Rgba[i * 4 + 2]))], s.Width, s.Height);
        Show();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(ImportDialog.Result)) Show(); }
    private void Show() => After.Source = _dialog?.Result is { } r ? Pictures.From(r.Draw(_dialog.Target), r.Width, r.Height) : null;
}
