using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Theme;
using Ursa.Controls;

namespace Ggs.App.Views;

public sealed partial class MainWindow : Window, IShell
{
    private readonly string _host = Guid.NewGuid().ToString("n");
    private readonly Workbench _workbench;
    private WindowToastManager? _toasts;
    private int _dialogs;
    private bool _mayClose;

    public MainWindow() : this(new Studio(AppSettings.Load())) { }

    public MainWindow(Studio studio)
    {
        Studio = studio;
        studio.Shell = this;
        InitializeComponent();
        DataContext = studio;
        Dialogs.HostId = _host;
        _workbench = new(studio, Docks);
        ApplyLook();
        PreferencesDialog.LookChanged += ApplyLook;
        PreferencesDialog.LayoutReset += _workbench.Reset;
        // The first handler to see a key, so that Tab order and shortcuts agree whatever has the focus.
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Bubble);
        studio.Lesson.Point += PointAt;
        AddHandler(PointerPressedEvent, (_, _) => Ring.IsVisible = false, RoutingStrategies.Tunnel);
    }

    public Studio Studio { get; }
    public PlayWindow? PlayWindow { get; private set; }

    private void ApplyLook()
    {
        var s = Studio.Settings;
        if (((App)Application.Current!).Look.Apply(s)) foreach (var window in OwnedWindows.Prepend(this)) ThemeBridge.Redraw(window);
        Frost();
        Scaler.LayoutTransform = s.Scale == 100 ? null : new ScaleTransform(s.Scale / 100.0, s.Scale / 100.0);
    }

    /// <summary>Draws a ring round something, until the next click. It is found by its name or by the words on it.</summary>
    private void PointAt(string? name)
    {
        Ring.IsVisible = false;
        // The section that holds it may only now have been opened, and has no size yet.
        if (name is not null) Dispatcher.UIThread.Post(() =>
        {
            var all = Desk.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
            if ((all.FirstOrDefault(c => c.Name == name) ?? all.FirstOrDefault(c => c is Button { Content: string words } && words == name || AutomationProperties.GetName(c) == name)) is not { } control) return;
            control.BringIntoView();
            UpdateLayout();
            if (control.TranslatePoint(default, Pointing) is not { } at) return;
            const double gap = 5;
            // Something that scrolls can be larger than the part of it that shows.
            var place = new Rect(at, control.Bounds.Size).Inflate(gap).Intersect(new(Pointing.Bounds.Size));
            Canvas.SetLeft(Ring, place.X);
            Canvas.SetTop(Ring, place.Y);
            (Ring.Width, Ring.Height, Ring.IsVisible) = (place.Width, place.Height, true);
        }, DispatcherPriority.Background);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _toasts = new WindowToastManager(this) { MaxItems = 3 };
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (_dialogs > 0 || e.Handled) return;
        var modifiers = e.KeyModifiers.HasFlag(KeyModifiers.Meta) ? e.KeyModifiers & ~KeyModifiers.Meta | KeyModifiers.Control : e.KeyModifiers;
        if (e.Key == Key.Z && modifiers == (KeyModifiers.Control | KeyModifiers.Shift)) { Studio.Redo.Execute(); e.Handled = true; return; }
        foreach (var command in Studio.Commands)
        {
            if (command.Key is not { } key || key.Key != e.Key || key.KeyModifiers != modifiers || !command.CanExecute()) continue;
            command.Execute();
            e.Handled = true;
            return;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_mayClose || e.Cancel) return;
        e.Cancel = Studio.Session is { IsChanged: true };
        if (e.Cancel)
        {
            if (!await Studio.MayLeaveAsync()) { Studio.Updates.CloseCancelled(); return; }
            _mayClose = true;
            Dispatcher.UIThread.Post(Close); // a window may not be closed while it is closing
            return;
        }
        Studio.Settings.Layout = _workbench.Save();
        Studio.Settings.Save();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        PreferencesDialog.LookChanged -= ApplyLook;
        PreferencesDialog.LayoutReset -= _workbench.Reset;
        PlayWindow?.Close();
        Studio.Dispose();
        Studio.Updates.Closed();
    }

    // ---- What the models ask for

    public async Task<string?> PickFolderAsync(string title) =>
        (await StorageProvider.OpenFolderPickerAsync(new() { Title = title })).FirstOrDefault()?.TryGetLocalPath();

    public async Task<(string Name, byte[] Bytes)?> PickPictureAsync(string title)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        return files.Count == 0 ? null : (files[0].Name, await ReadAsync(files[0]));
    }

    public async Task<(string Name, byte[] Bytes)?> PickFileAsync(string title, string kind, IReadOnlyList<string> patterns)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = [new(kind) { Patterns = patterns }] });
        return files.Count == 0 ? null : (files[0].Name, await ReadAsync(files[0]));
    }

    internal static async Task<byte[]> ReadAsync(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes);
        return bytes.ToArray();
    }

    public async Task<byte[]?> ReadClipboardPictureAsync()
    {
        if (Clipboard is null) return null;
        if (await Clipboard.TryGetBitmapAsync() is { } picture)
            using (picture)
            {
                var bytes = new MemoryStream();
                picture.Save(bytes, new PngBitmapEncoderOptions());
                return bytes.ToArray();
            }
        if ((await Clipboard.TryGetFilesAsync())?.OfType<IStorageFile>().FirstOrDefault() is { } file) return await ReadAsync(file);
        return null;
    }

    public async Task CopyWordsAsync(string words)
    {
        // Another program can be holding the clipboard. The copy inside GGS still works then.
        try { if (Clipboard is not null) await Clipboard.SetTextAsync(words); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TimeoutException or InvalidOperationException) { }
    }

    public async Task<Answer> AskAsync(string title, string message, string yes, string? no = null, bool danger = false) =>
        await ShowAsync(new QuestionDialog(title, message, yes, no, danger)) is Answer answer ? answer : Answer.Cancel;

    public Task ShowDialogAsync(object model) => ShowAsync(model);

    /// <summary>In a see-through theme, a dialog blurs what is behind it.</summary>
    private void Frost()
    {
        if (Application.Current is App app) Desk.Effect = _dialogs > 0 && app.Look.Palette(ActualThemeVariant).IsSeeThrough ? new BlurEffect { Radius = 14 } : null;
    }

    private async Task<object?> ShowAsync(object model)
    {
        var before = FocusManager?.GetFocusedElement();
        _dialogs++;
        Frost();
        try
        {
            var search = model is SearchDialog;
            var view = Application.Current!.DataTemplates.First(t => t.Match(model)).Build(model)!;
            // A dialog that is taller than the window scrolls inside, so its buttons stay in reach.
            view.Bind(MaxHeightProperty, new Avalonia.Data.Binding("Bounds.Height") { Source = Dialogs, Converter = new Avalonia.Data.Converters.FuncValueConverter<double, double>(h => Math.Max(200, h - 32)) });
            // Start where typing or Enter is most useful.
            view.Loaded += (_, _) => (view.FindControl<Control>("First") is { IsEffectivelyVisible: true } first ? first : null)?.Focus();
            return await OverlayDialog.ShowCustomAsync<object>(view, model, _host, new()
            {
                IsCloseButtonVisible = false, // every dialog has its own way out, and Esc
                CanLightDismiss = search, CanDragMove = false,
                VerticalAnchor = search ? VerticalPosition.Top : VerticalPosition.Center, VerticalOffset = search ? 72 : null,
            });
        }
        finally
        {
            _dialogs--;
            Frost();
            before?.Focus();
        }
    }

    public void Notify(string message, bool isError = false) =>
        _toasts?.Show(message, isError ? NotificationType.Error : NotificationType.Information, TimeSpan.FromSeconds(isError ? 8 : 4), showIcon: true, showClose: true);

    private GuideWindow? _guide;
    public void ShowGuide()
    {
        if (_guide is null)
        {
            _guide = new(Studio.Settings.Scale / 100.0);
            _guide.Closed += (_, _) => _guide = null;
            _guide.Show(this);
        }
        _guide.Activate();
    }

    public PortWindow? PortWindow { get; private set; }
    public void ShowPortWindow()
    {
        if (PortWindow is null)
        {
            PortWindow = new(new PortTool(Studio), Studio.Settings.Scale / 100.0);
            PortWindow.Closed += (_, _) => PortWindow = null;
            PortWindow.Show(this);
        }
        PortWindow.Activate();
    }

    public void ShowPlayWindow(IReadOnlyList<PlaySession> sessions)
    {
        PlayWindow?.Close();
        PlayWindow = new PlayWindow(sessions, Studio.StopPoints, Studio.OpenPads(), Studio.Settings.Buttons);
        PlayWindow.Closed += (sender, _) => { if (PlayWindow == sender) PlayWindow = null; };
        PlayWindow.Show(this);
    }
}
