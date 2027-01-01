using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.Core;
using Dir = Avalonia.Layout.Orientation;

namespace Ggs.App.Controls;

/// <summary>
/// A list of things that can be opened, such as the sprites, with a filter when it is long and with
/// the folders that the user made. A folder is there for as long as something is in it.
/// </summary>
public sealed class PlaceList : UserControl
{
    private const int Long = 7;
    private readonly StackPanel _groups = new() { Spacing = 4 };
    private readonly TextBox _filter = new() { Name = "Filter", PlaceholderText = "Filter" };
    private readonly Button _folder = new() { Name = "FolderButton", Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Folder" } };
    private readonly Grid _top;
    private readonly TextBlock _nothing = new() { Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly List<(ListBox List, Place[] Places)> _lists = [];
    private Studio? _studio;
    private object? _shape;
    private Place? _shown;
    private bool _updating;

    public Section Section { get; set; } = Section.Sprites;
    /// <summary>As in <see cref="Place.Kind"/>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>What the list is called.</summary>
    public string Title { get; set; } = "";

    public PlaceList()
    {
        Grid.SetColumn(_folder, 1);
        _top = new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4, Children = { _filter, _folder } };
        ToolTip.SetTip(_folder, "Put what is open in a folder");
        AutomationProperties.SetName(_folder, "Put what is open in a folder");
        _folder.Click += (_, _) => { if (_studio is not null && Here is { } here) Folders(here).ShowAt(_folder); };
        _filter.TextChanged += (_, _) => Show();
        _filter.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _filter.Text is { Length: > 0 }) { _filter.Text = ""; e.Handled = true; }
            else if (e.Key is Key.Down or Key.Enter && _lists.FirstOrDefault(l => l.Places.Length > 0) is { List: { } list })
            {
                if (e.Key == Key.Enter) list.SelectedIndex = 0;
                else (list.ContainerFromIndex(Math.Max(0, list.SelectedIndex)) ?? list).Focus(NavigationMethod.Directional);
                e.Handled = true;
            }
        };
        Content = new StackPanel { Spacing = 8, Children = { _top, _nothing, _groups } };
    }

    private Place? Here => _studio is { IsOpen: true } s && s.Places.Here is var here && here.Kind == Kind ? here : null;

    protected override void OnDataContextChanged(EventArgs e) { base.OnDataContextChanged(e); Listen(false); _studio = DataContext as Studio; if (IsLoaded) Listen(true); }
    protected override void OnLoaded(RoutedEventArgs e) { base.OnLoaded(e); Listen(false); Listen(true); }
    protected override void OnUnloaded(RoutedEventArgs e) { base.OnUnloaded(e); Listen(false); }
    private void Listen(bool on)
    {
        if (_studio is null) return;
        _studio.PropertyChanged -= OnStudioChanged;
        _studio.ProjectChanged -= OnProjectChanged;
        if (!on) return;
        AutomationProperties.SetName(_filter, $"Filter {Title.ToLowerInvariant()}");
        _studio.PropertyChanged += OnStudioChanged;
        _studio.ProjectChanged += OnProjectChanged;
        Show();
    }
    private void OnStudioChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(Studio.Section)) Show(); }
    private void OnProjectChanged(Project? before) => Show();

    private static string FoldKey(string kind, string folder) => $"folder-{kind}-{folder}";

    private void Show()
    {
        if (_studio is not { } studio) return;
        if (!studio.IsOpen) { _filter.Text = ""; (_shape, _shown) = (null, null); return; }
        if (studio.Section != Section) return;
        var all = studio.Places.In(Section).Where(p => p.Place.Kind == Kind).Select(p => (p.Place, p.Name, Folder: studio.Places.FolderOf(p.Place))).ToList();
        string filter = (_filter.Text ?? "").Trim();
        var folders = all.Select(a => a.Folder).Where(f => f.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        // What was just opened from somewhere else is not left out of sight.
        var here = Here;
        if (here != _shown && here is not null && all.FirstOrDefault(a => a.Place == here).Folder is { Length: > 0 } inside) studio.Settings.KeepFold(FoldKey(Kind, inside), false, false);
        _shown = here;
        bool Folded(string folder) => studio.Settings.IsFolded(FoldKey(Kind, folder), false);

        string shape = filter + "\n" + string.Join('\n', all) + "\n" + string.Join('\n', folders.Where(Folded));
        if (!shape.Equals(_shape))
        {
            _shape = shape;
            _top.IsVisible = all.Count > Long || folders.Count > 0 || filter.Length > 0;
            _groups.Children.Clear();
            _lists.Clear();
            if (filter.Length > 0) Add([.. all.Where(a => a.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) || a.Folder.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).Select(a => (a.Place, a.Name))], "");
            else
            {
                foreach (string folder in folders)
                {
                    var held = all.Where(a => a.Folder == folder).Select(a => (a.Place, a.Name)).ToList();
                    _groups.Children.Add(Head(studio, folder, held.Count, Folded(folder)));
                    if (!Folded(folder)) Add(held, folder);
                }
                Add([.. all.Where(a => a.Folder.Length == 0).Select(a => (a.Place, a.Name))], "");
            }
            _nothing.IsVisible = filter.Length > 0 && _lists.Count == 0;
            _nothing.Text = $"Nothing here has \"{filter}\" in its name.";
        }
        _updating = true;
        foreach (var (list, places) in _lists) list.SelectedIndex = here is null ? -1 : Array.IndexOf(places, here);
        _updating = false;
        _folder.IsEnabled = here is not null;
    }

    private void Add(List<(Place Place, string Name)> held, string folder)
    {
        if (held.Count == 0) return;
        var studio = _studio!;
        Place[] places = [.. held.Select(h => h.Place)];
        var list = new ListBox { ItemsSource = held.Select(h => h.Name).ToList(), Margin = new(folder.Length > 0 ? 12 : 0, 0, 0, 0) };
        if (Kind == "Sprite") list.ItemTemplate = new FuncDataTemplate<string>((name, _) => name is null ? null : SpritePicture.Line(studio, name));
        AutomationProperties.SetName(list, folder.Length > 0 ? $"{Title}, {folder}" : Title);
        list.SelectionChanged += (_, _) =>
        {
            if (_updating || list.SelectedIndex < 0) return;
            studio.Places.Open(places[list.SelectedIndex]);
            if (Kind == "Sound") studio.Music.PlayAll();
        };
        list.ContextRequested += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } item || list.IndexFromContainer(item) is not (>= 0 and var i)) return;
            Folders(places[i]).ShowAt(item, showAtPointer: e.TryGetPosition(item, out Point _));
            e.Handled = true;
        };
        _lists.Add((list, places));
        _groups.Children.Add(list);
    }

    private Button Head(Studio studio, string folder, int count, bool folded)
    {
        var number = new TextBlock { Text = $"{count}", Classes = { "muted", "number" } };
        DockPanel.SetDock(number, Avalonia.Controls.Dock.Right);
        var head = new Button
        {
            Classes = { "quiet", "row" }, Padding = new(4, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new DockPanel { Children = { number, new StackPanel { Orientation = Dir.Horizontal, Spacing = 6, Children = { new Icon { Kind = folded ? "ChevronRight" : "ChevronDown" }, new TextBlock { Text = folder, Classes = { "title" } } } } } },
        };
        AutomationProperties.SetName(head, $"Folder {folder}, {count}, {(folded ? "folded away" : "open")}");
        ToolTip.SetTip(head, "Right-click to rename it or take it away");
        head.Click += (_, _) => { studio.Settings.KeepFold(FoldKey(Kind, folder), !folded, false); Show(); };
        var rename = new MenuItem { Header = "Rename the folder", Icon = new Icon { Kind = "Pencil" } };
        rename.Click += (_, _) => Ask(folder, "Rename", to => studio.Places.RenameFolder(Kind, folder, to));
        var empty = new MenuItem { Header = "Take the folder away, and keep what is in it", Icon = new Icon { Kind = "Close" } };
        empty.Click += (_, _) => studio.Places.RenameFolder(Kind, folder, "");
        head.ContextFlyout = new MenuFlyout { Items = { rename, empty } };
        return head;
    }

    /// <summary>Where a thing can go.</summary>
    internal MenuFlyout Folders(Place place)
    {
        var studio = _studio!;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        string now = studio.Places.FolderOf(place);
        void Offer(string words, string icon, Action run)
        {
            var item = new MenuItem { Header = new TextBlock { Text = words }, Icon = new Icon { Kind = icon } };
            AutomationProperties.SetName(item, words);
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        foreach (string folder in studio.Places.FoldersOf(Kind)) Offer(folder, folder == now ? "Check" : "Folder", () => studio.Places.PutIn(place, folder));
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        Offer("New folder", "Plus", () => Ask("", "Make the folder", to => studio.Places.PutIn(place, to)));
        if (now.Length > 0) Offer($"Take it out of {now}", "Close", () => studio.Places.PutIn(place, ""));
        return menu;
    }

    /// <summary>Where the name of a folder is typed.</summary>
    internal TextBox? Asking { get; private set; }
    private void Ask(string now, string words, Action<string> then)
    {
        var name = new TextBox { Name = "FolderName", Text = now, MaxLength = Places.LongestFolder, Width = 180, PlaceholderText = "Name of the folder" };
        AutomationProperties.SetName(name, "Name of the folder");
        var done = new Button { Name = "FolderDone", Content = words, Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Right };
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft, Content = new StackPanel { Spacing = 8, Children = { name, done } } };
        Asking = name;
        void Done() { string to = (name.Text ?? "").Trim(); if (to.Length == 0) return; flyout.Hide(); then(to); }
        done.Click += (_, _) => Done();
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Done(); e.Handled = true; } };
        flyout.Opened += (_, _) => { name.Focus(); name.SelectAll(); };
        // The menu that asked for this closes first.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => flyout.ShowAt(this.IsAttachedToVisualTree() ? this : _folder));
    }
}
