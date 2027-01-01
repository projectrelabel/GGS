using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.App.Theme;
using Ursa.Controls;

namespace Ggs.App.Views;

public sealed partial class MainWindow : Window, IShell
{
    private readonly string _host = Guid.NewGuid().ToString("n");
    private readonly Workbench _workbench;
    private readonly SideDrawer _left, _right;
    internal Readiness Readiness { get; }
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
        // On a small screen, or one that Windows enlarges, the lower part would otherwise hang below the edge.
        this.FitItsScreen(fill: true);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Around.SizeChanged += (_, _) => FitDesk();
        Desk.SizeChanged += (_, _) => FitDesk();
        UpdateButton.SizeChanged += (_, _) => FitDesk();
        // The header is also the title bar, except where it has something to click.
        WindowDecorationProperties.SetElementRole(Header, WindowDecorationsElementRole.TitleBar);
        foreach (var control in Header.GetLogicalDescendants().OfType<Control>().Where(c => c is Button or ComboBox)) WindowDecorationProperties.SetElementRole(control, WindowDecorationsElementRole.User);
        // A picture that gets the focus is mostly in sight already. Moving the panels for it would hide their tops. So would a list that only shows which line is chosen.
        Bench.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= e.TargetObject is RoomCanvas or ArtCanvas or TrackCanvas or ScreenPreview or ListBoxItem { IsFocused: false });
        Dialogs.HostId = _host;
        _workbench = new(studio, Docks);
        Readiness = new(studio, Docks);
        _left = new("Left", right: false, () => new LeftPanel { DataContext = studio });
        _right = new("Right", right: true, () => new Inspector { DataContext = studio });
        foreach (var (drawer, column) in new[] { (_left, 1), (_right, 3) })
        {
            Grid.SetColumn(drawer.Tab, column);
            Grid.SetColumn(drawer.Panel, 2);
            Bench.Children.Add(drawer.Tab);
            Bench.Children.Add(drawer.Panel);
        }
        _left.Opened += () => _right.Close(false);
        _right.Opened += () => _left.Close(false);
        void Names() { _left.Call(_workbench.LeftTitle); _right.Call(_workbench.RightTitle); }
        _workbench.Renamed += Names;
        Names();
        _workbench.AsideChanged += () => { _left.Use(_workbench.Aside.Left); _right.Use(_workbench.Aside.Right); };
        // Going back to the editor puts the panel away, and does there what it would have done.
        Docks.AddHandler(PointerPressedEvent, (_, _) => { _left.Close(false); _right.Close(false); }, RoutingStrategies.Tunnel, handledEventsToo: true);
        studio.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Studio.MapFolded)) FitDesk(); };
        foreach (var input in new RoutedEvent[] { PointerPressedEvent, PointerMovedEvent, PointerWheelChangedEvent, KeyDownEvent }) AddHandler(input, (object? _, RoutedEventArgs _) => Readiness.Touch(), RoutingStrategies.Tunnel, handledEventsToo: true);
        ApplyLook();
        PreferencesDialog.LookChanged += ApplyLook;
        PreferencesDialog.LayoutReset += _workbench.Reset;
        // The first handler to see a key, so that Tab order and shortcuts agree whatever has the focus.
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Bubble);
        // With nothing focused, an arrow key would only choose the first button, and go no further.
        AddHandler(KeyDownEvent, (sender, e) => { if (e is { KeyModifiers: KeyModifiers.Alt, Key: Key.Left or Key.Right }) OnShortcut(sender, e); }, RoutingStrategies.Tunnel);
        studio.Lesson.Point += PointAt;
        PastButton.Flyout = new Flyout { Content = new PastView(studio), Placement = PlacementMode.BottomEdgeAlignedLeft };
        studio.History.CanExecuteChanged += (_, _) => PastButton.IsEnabled = studio.History.CanExecute();
        PastButton.IsEnabled = studio.History.CanExecute();
        studio.PastAsked += () => PastButton.Flyout.ShowAt(PastButton.IsVisible ? PastButton : ProjectTitle);
        SmallBarItem.Click += (_, _) => { studio.Settings.SmallBar = !studio.Settings.SmallBar; studio.Settings.Save(); ApplyLook(); };
        studio.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Studio.Findings) or nameof(Studio.BuildWorked) or nameof(Studio.Problems)) { MarkSections(); ShowProblems(); } };
        PrepareBar();
        MarkSections();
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
        WindowButtons.IsVisible = !s.WindowsTitleBar && WindowBar.IsPossible;
        WindowBar.Use(this, !s.WindowsTitleBar, Header.Height * s.Scale / 100.0);
        foreach (var window in OwnedWindows) WindowBar.Use(window, !s.WindowsTitleBar);
        Sections.Classes.Set("slim", s.SmallBar);
        Sections[!WidthProperty] = s.SmallBar ? new Avalonia.Data.Binding { Source = 44d } : Sections.GetResourceObservable("NavWidth").ToBinding();
        SmallBarItem.IsChecked = s.SmallBar;
        _fitted = null; // another look can have other widths
        FitDesk();
    }

    /// <summary>Marks the sections that have something wrong in them. What it is, and the section's key, are told when the button is pointed at.</summary>
    private void MarkSections()
    {
        foreach (var (i, button) in Sections.Children.OfType<RadioButton>().Index())
        {
            var found = Studio.ProblemsIn((Section)i);
            bool wrong = found.HasErrors();
            button.Classes.Set("wrong", wrong);
            button.Classes.Set("warned", !wrong && !found.IsEmpty);
            string key = Studio.Commands.First(c => c.Key is { KeyModifiers: KeyModifiers.Control } k && k.Key == Key.D1 + i).KeyText;
            string told = found.Length switch { 0 => "", 1 => $"1 problem: {found[0].Message}", var n => $"{n} problems. The first: {found[0].Message}" };
            ToolTip.SetTip(button, $"{button.Content} ({key}){(told.Length == 0 ? "" : "\n" + told)}");
            ToolTip.SetPlacement(button, PlacementMode.Right);
            AutomationProperties.SetHelpText(button, told);
        }
    }

    /// <summary>The panels fill the window. In a narrow one the side panels become tabs that slide over the editor. Only where even the editor would be too small does it keep a size that works, and scroll.</summary>
    private void FitDesk()
    {
        if (_workbench is not null && Around.Bounds is { Width: > 0, Height: > 0 } around)
        {
            // First the panel on the right makes way, then the one on the left, and the map folds.
            const double three = 884, two = 640, least = 380, high = 470, low = 280;
            double wide = around.Width - 16, tall = around.Height - 8;
            _workbench.Squeeze(left: wide < two, right: wide < three);
            _workbench.Low = tall < high;
            bool whole = (_workbench.Aside.Right || Studio.PanelsHidden || wide >= three) && (_workbench.Aside.Left || Studio.PanelsHidden || wide >= two);
            Bench.Width = Math.Max(whole ? least : three, wide);
            Bench.Height = Math.Max(Studio.MapFolded || Studio.PanelsHidden ? low : high, tall);
        }
        double buttons = WindowButtons.IsVisible ? 3 * WindowButtons.ButtonWidth : 0;
        Header.Margin = new(8, 0, 8 + buttons, 0);
        double room = Desk.Bounds.Width - buttons;
        FitBar(room);
    }

    /// <summary>Draws a ring round something, until the next click. It is found by its name or by the words on it.</summary>
    private void PointAt(string? name)
    {
        Ring.IsVisible = false;
        if (name is "Open full map" or "Add a room" && Studio.MapFolded) _workbench.FoldMap(false);
        // The section that holds it may only now have been opened, and has no size yet.
        if (name is not null) Studio.PanelsHidden = false;
        if (name is not null) Dispatcher.UIThread.Post(() =>
        {
            Control? Seek()
            {
                var all = Desk.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
                return all.FirstOrDefault(c => c.Name == name) ?? all.FirstOrDefault(c => c is Button { Content: string words } && words == name || AutomationProperties.GetName(c) == name);
            }
            var control = Seek();
            // It may be in a panel that is put away.
            foreach (var drawer in new[] { _left, _right })
            {
                if (control is not null || !drawer.Tab.IsVisible || drawer.IsOpen) continue;
                drawer.Open();
                UpdateLayout();
                if ((control = Seek()) is null) drawer.Close(false);
            }
            if (control is null) return;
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
        if (e.Handled) return;
        if (_dialogs > 0)
        {
            if (e.Key == Key.Escape && _open.LastOrDefault() is { } top) { top.Close(); e.Handled = true; }
            return;
        }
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
        Readiness.Stop();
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
        Grip.IsVisible = _dialogs > 0 && WindowButtons.IsVisible;
        if (Application.Current is App app) Desk.Effect = _dialogs > 0 && app.Look.Palette(ActualThemeVariant).IsSeeThrough ? new BlurEffect { Radius = 14 } : null;
    }

    private readonly List<DialogModel> _open = [];
    /// <summary>What had the focus before the first dialog opened.</summary>
    private IInputElement? _before;

    private async Task<object?> ShowAsync(object model)
    {
        if (_dialogs++ == 0) _before = FocusManager?.GetFocusedElement();
        Frost();
        try
        {
            var search = model is SearchDialog;
            // In a narrow window a dialog could reach under the window's buttons, so it stays below them.
            double Lift() => WindowButtons.IsVisible && Dialogs.Bounds.Width < 1000 ? 28 : 0;
            double top = search ? 24 + Lift() : 0;
            var view = Application.Current!.DataTemplates.First(t => t.Match(model)).Build(model)!;
            // A dialog that is taller than the window scrolls inside, so its buttons stay in reach.
            view.Bind(MaxHeightProperty, new Avalonia.Data.Binding("Bounds.Height") { Source = Dialogs, Converter = new Avalonia.Data.Converters.FuncValueConverter<double, double>(h => Math.Max(200, h - 32 - (search ? top : 2 * Lift()))) });
            // Start where typing or Enter is most useful.
            view.Loaded += (_, _) =>
            {
                if (view.FindControl<Control>("First") is not { IsEffectivelyVisible: true } first) return;
                ((first as ListBox)?.ContainerFromIndex(((ListBox)first).SelectedIndex) ?? first).Focus();
            };
            if (model is DialogModel dialog) _open.Add(dialog);
            return await OverlayDialog.ShowCustomAsync<object>(view, model, _host, new()
            {
                IsCloseButtonVisible = false, // every dialog has its own way out, and Esc
                CanLightDismiss = search, CanDragMove = false,
                VerticalAnchor = search ? VerticalPosition.Top : VerticalPosition.Center, VerticalOffset = search ? top : null,
            });
        }
        finally
        {
            _dialogs--;
            _open.RemoveAll(d => d == model);
            Frost();
            // One dialog can open the next, which then has the focus.
            if (_dialogs == 0) { _before?.Focus(); _before = null; }
        }
    }

    public void Notify(string message, bool isError = false, Offer? offer = null)
    {
        if (_toasts is null) return;
        // Beside the panel on the right, where there is one, because its foot tells what the game takes up.
        var side = Docks.GetVisualDescendants().OfType<Inspector>().FirstOrDefault();
        double left = side?.TranslatePoint(default, this)?.X ?? 0;
        _toasts.Margin = new(0, 0, left > Bounds.Width * 0.6 ? Bounds.Width - left + 4 : 4, 4);
        object content = message;
        if (offer is not null)
        {
            var button = new Button { Classes = { "link" }, Content = offer.Words, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var line = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { new TextBlock { Text = message, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, button } };
            button.Click += (_, _) => { line.FindAncestorOfType<ToastCard>()?.Close(); offer.Run(); };
            content = line;
        }
        _toasts.Show(content, isError ? NotificationType.Error : NotificationType.Information, TimeSpan.FromSeconds(isError ? 8 : 4), showIcon: true, showClose: true);
    }

    private GuideWindow? _guide;
    public void ShowGuide()
    {
        if (_guide is null)
        {
            _guide = new(Studio.Settings.Scale / 100.0);
            WindowBar.AddTo(_guide, !Studio.Settings.WindowsTitleBar, Studio.Settings.Scale / 100.0);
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
            WindowBar.AddTo(PortWindow, !Studio.Settings.WindowsTitleBar, Studio.Settings.Scale / 100.0);
            PortWindow.Closed += (_, _) => PortWindow = null;
            PortWindow.Show(this);
        }
        PortWindow.Activate();
    }

    public void ShowPlayWindow(IReadOnlyList<PlaySession> sessions)
    {
        PlayWindow?.Close();
        PlayWindow = new PlayWindow(sessions, Studio.StopPoints, Studio.OpenPads(), Studio.Settings.Buttons);
        WindowBar.AddTo(PlayWindow, !Studio.Settings.WindowsTitleBar);
        PlayWindow.Closed += (sender, _) => { if (PlayWindow == sender) PlayWindow = null; };
        PlayWindow.Show(this);
    }
}
