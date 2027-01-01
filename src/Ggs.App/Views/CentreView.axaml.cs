using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class CentreView : UserControl
{
    public CentreView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Tools.Classes.Set("slim", e.NewSize.Width < 780);
        Canvas.AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } || e.DataTransfer.TryGetBitmap() is not null ? DragDropEffects.Copy : DragDropEffects.None);
        Canvas.AddHandler(DragDrop.DropEvent, OnDrop);
        Strip.Canvas = Canvas;
        // In a narrow editor the view buttons make way for the tools; the wheel and the +, - and 0 keys still zoom.
        SizeChanged += (_, e) => { foreach (var c in ViewTools.Children.Skip(2)) c.IsVisible = e.NewSize.Width >= 660; };
    }

    private Studio Studio => (Studio)DataContext!;
    private void ZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(1);
    private void ZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomBy(-1);
    private void ZoomFit(object? sender, RoutedEventArgs e) => Canvas.Fit();
    private void AddScreen(object? sender, RoutedEventArgs e) => Studio.Screens.Add();
    private async void MeasureSpeed(object? sender, RoutedEventArgs e) => await Studio.Speed.MeasureAsync();
    private void OpenRoom(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: SpeedLine line } || !Studio.IsOpen || !Studio.Project.Rooms.ContainsKey(line.Id)) return;
        Studio.Section = Section.Rooms;
        Studio.Rooms.ShowMap = false;
        Studio.Rooms.Open(line.Id);
    }
    private async void InstallCompiler(object? sender, RoutedEventArgs e) => await Studio.InstallCompilerAsync();

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        // The dragged data is only valid until the first await, so take what is needed from it now.
        var file = e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault();
        var picture = file is null ? e.DataTransfer.TryGetBitmap() : null;
        try
        {
            if (file is not null) await Studio.Rooms.SetReferenceAsync(file.Name, await MainWindow.ReadAsync(file));
            else if (picture is not null)
            {
                var bytes = new MemoryStream();
                picture.Save(bytes, new PngBitmapEncoderOptions());
                await Studio.Rooms.SetReferenceAsync("dropped", bytes.ToArray());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Studio.Shell.Notify($"That file could not be read: {error.Message}", isError: true); }
        finally { picture?.Dispose(); }
    }
}
