using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class PortWindow : Window
{
    private readonly PortTool _tool;

    public PortWindow(PortTool tool, double scale)
    {
        InitializeComponent();
        DataContext = _tool = tool;
        Zoom.LayoutTransform = new ScaleTransform(scale, scale);
        // As large as it needs to be at this size of text, but never larger than the screen.
        var free = Screens.Primary is { } screen ? screen.WorkingArea.Size.ToSize(screen.Scaling) : new(1920, 1040);
        (MinWidth, MinHeight) = (Math.Min(MinWidth * scale, free.Width), Math.Min(MinHeight * scale, free.Height));
        (Width, Height) = (Math.Min(Width * scale, free.Width * 0.95), Math.Min(Height * scale, free.Height * 0.9));
        tool.Redraw += () => Result.Show(tool.Result);
        Activated += (_, _) => tool.Refresh();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control && e.Source is not TextBox) { _ = tool.PasteAsync(); e.Handled = true; }
        };
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault() is not { } file) return;
        try
        {
            await using var from = await file.OpenReadAsync();
            var bytes = new MemoryStream();
            await from.CopyToAsync(bytes);
            _tool.Load(file.Name, bytes.ToArray());
        }
        catch (IOException) { _tool.Load(file.Name, []); } // says that it cannot be read
        catch (UnauthorizedAccessException) { _tool.Load(file.Name, []); }
    }
}
