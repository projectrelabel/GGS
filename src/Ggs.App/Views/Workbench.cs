using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using Dock.Serializer.SystemTextJson;
using Ggs.App.Controls;
using Ggs.App.Models;
using Tool = Dock.Model.Mvvm.Controls.Tool;

namespace Ggs.App.Views;

/// <summary>
/// The dockable panels. Panels are found by their id, so a saved arrangement holds only
/// positions, and what a panel shows can change with the section without moving it.
/// </summary>
internal sealed class Workbench : Factory
{
    private const string Left = "left", Centre = "centre", Bottom = "bottom", Right = "right";
    private readonly Studio _studio;
    public Studio Studio => _studio;
    private readonly DockControl _host;
    private readonly DockSerializer _serializer = new();
    private IRootDock _root = null!;

    public Workbench(Studio studio, DockControl host)
    {
        (_studio, _host) = (studio, host);
        host.DataTemplates.Add(new FuncDataTemplate<IDockable>(d => d is Tool or Document, (d, _) => View(d!)));
        host.Factory = this;
        Show(Load(studio.Settings.Layout) ?? CreateLayout());
        studio.Rooms.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(RoomEditor.ShowObjects)) Rename(); };
        studio.PropertyChanged += (_, e) => { if (e.PropertyName is null or "" or nameof(Studio.Section)) { Rename(); FoldMap(); } if (e.PropertyName == nameof(Studio.PanelsHidden)) Arrange(); };
        studio.Rooms.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(RoomEditor.Chosen)) Rename(); };
    }

    private Control View(IDockable dockable) => dockable.Id switch
    {
        Left => new LeftPanel { DataContext = _studio },
        Centre => new CentreView { DataContext = _studio },
        Bottom => new RoomStripView { DataContext = _studio },
        Right => new Inspector { DataContext = _studio },
        _ => new Panel(),
    };

    public override IRootDock CreateLayout()
    {
        ToolDock Holder(string id, string title, Alignment side, double size, double least = 0)
        {
            var tool = new Tool { Id = id, Title = title, CanClose = false, CanFloat = true, CanPin = true };
            return new() { Id = id + "-dock", Alignment = side, Proportion = size, ActiveDockable = tool, VisibleDockables = CreateList<IDockable>(tool), GripMode = GripMode.Visible, MinWidth = side == Alignment.Bottom ? 0 : least, MinHeight = side == Alignment.Bottom ? least : 0 };
        }
        var document = new Document { Id = Centre, Title = "Editor", CanClose = false, CanFloat = false, CanDrag = false };
        var documents = new DocumentDock { Id = "documents", IsCollapsable = false, ActiveDockable = document, VisibleDockables = CreateList<IDockable>(document), CanCreateDocument = false };
        var middle = new ProportionalDock
        {
            Id = "middle", Orientation = Dock.Model.Core.Orientation.Vertical, IsCollapsable = false,
            VisibleDockables = CreateList<IDockable>(documents, new ProportionalDockSplitter(), Holder(Bottom, "Room map", Alignment.Bottom, 0.235, 184)),
        };
        var main = new ProportionalDock
        {
            Id = "main", Orientation = Dock.Model.Core.Orientation.Horizontal, IsCollapsable = false,
            VisibleDockables = CreateList<IDockable>(Holder(Left, "Tiles", Alignment.Left, 0.166, 212), new ProportionalDockSplitter(), middle, new ProportionalDockSplitter(), Holder(Right, "Inspector", Alignment.Right, 0.204, 256)),
        };
        var root = CreateRootDock();
        (root.Id, root.IsCollapsable, root.ActiveDockable, root.DefaultDockable) = ("root", false, main, main);
        root.VisibleDockables = CreateList<IDockable>(main);
        return root;
    }

    public override void InitLayout(IDockable layout)
    {
        HostWindowLocator = new Dictionary<string, Func<IHostWindow?>> { [nameof(IDockWindow)] = () => new HostWindow { DataTemplates = { _host.DataTemplates[0] } } };
        base.InitLayout(layout);
    }

    private void Show(IRootDock layout)
    {
        InitLayout(layout);
        _root = layout;
        _host.Layout = layout;
        _mapShare = MapShare;
        Rename();
        FoldMap();
    }

    public event Action? Renamed;
    public string LeftTitle => _studio.Section switch { Section.Rooms => _studio.Rooms.ShowObjects ? "Things" : "Tiles", Section.Sprites => "Art", Section.Music => "Library", var other => other.ToString() };
    public string RightTitle => _studio.Section switch { Section.Sprites => "Colours", Section.Events => "In plain words", Section.Code => "Help", Section.Music => "Sound", Section.Rooms => _studio.Rooms.ChosenName, _ => "Inspector" };

    private void Rename()
    {
        if (Find(d => d.Id == Left).FirstOrDefault() is { } left) left.Title = LeftTitle;
        if (Find(d => d.Id == Right).FirstOrDefault() is { } right) right.Title = RightTitle;
        Renamed?.Invoke();
    }

    // ---- The room map, which folds to one line where it is seldom needed

    private const double MapLeast = 184, MapFolded = 38, MapShare = 0.235;
    private double _mapShare = MapShare;
    private string MapKey => $"map-{(Low ? "low-" : "")}{_studio.Section}";
    private bool MapStarts => Low || _studio.Section != Section.Rooms;
    /// <summary>The window is too low for the map and the editor, so the map starts folded.</summary>
    public bool Low { get; set { if (field == value) return; field = value; FoldMap(); } }
    /// <summary>The map's panel, if it lies above or below something else. Anywhere else it takes no height from the editor.</summary>
    private ToolDock? MapDock => Find(d => d.Id == Bottom).FirstOrDefault()?.Owner is ToolDock { VisibleDockables.Count: 1, Owner: ProportionalDock { Orientation: Dock.Model.Core.Orientation.Vertical } } dock ? dock : null;
    public bool CanFold(IDockable dock) => dock == MapDock;

    public void FoldMap(bool? folded = null)
    {
        if (folded is { } chosen) _studio.Settings.KeepFold(MapKey, chosen, MapStarts);
        var dock = MapDock;
        _studio.MapFolded = dock is not null && _studio.Settings.IsFolded(MapKey, MapStarts);
        if (dock is not null) Size(dock, _studio.MapFolded);
    }

    private void Size(ToolDock dock, bool folded)
    {
        bool was = dock.MaxHeight <= MapFolded;
        if (was == folded) return;
        if (folded) _mapShare = dock.Proportion is > 0.05 and < 0.95 and var p ? p : MapShare;
        // A panel can only be larger than its greatest height, or smaller than its least, for a moment.
        (dock.MinHeight, dock.MaxHeight) = folded ? (0, MapFolded) : (0, double.PositiveInfinity);
        dock.MinHeight = folded ? MapFolded : MapLeast;
        if (folded) return;
        var others = ((ProportionalDock)dock.Owner!).VisibleDockables!.Where(d => d != dock && d is not IProportionalDockSplitter).ToList();
        double sum = others.Sum(d => d.Proportion is > 0 and var q ? q : 0);
        foreach (var other in others) other.Proportion = (1 - _mapShare) * (sum > 0 && other.Proportion > 0 ? other.Proportion / sum : 1.0 / others.Count);
        dock.Proportion = _mapShare;
    }

    public void Reset()
    {
        _hidden.Clear(); // these belong to the old arrangement
        Show(CreateLayout());
        _studio.PanelsHidden = false;
        Arrange();
    }

    // ---- Taking panels out, all of them to leave the editor alone, or those that a narrow window has no space for

    /// <summary>What was beside the editor in each dock that holds it, and its share of the space.</summary>
    private readonly List<(ProportionalDock Dock, List<(IDockable Part, double Share)> Parts)> _hidden = [];
    private (bool Left, bool Right) _narrow;
    /// <summary>Panels that stand beside the editor as a tab, because they had to make way.</summary>
    public (bool Left, bool Right) Aside { get; private set; }
    public event Action? AsideChanged;

    /// <summary>Says which side panels there is no space for.</summary>
    public void Squeeze(bool left, bool right)
    {
        if (_narrow == (left, right)) return;
        _narrow = (left, right);
        Arrange();
    }

    private void Arrange()
    {
        Restore();
        var aside = (Left: false, Right: false);
        if (_studio.PanelsHidden)
        {
            FoldMap(); // remembers the map's height
            IDockable part = Find(d => d.Id == Centre).First();
            while (part.Owner is IDockable owner)
            {
                if (owner is ProportionalDock { VisibleDockables: { Count: > 1 } parts } dock)
                {
                    Keep(dock);
                    foreach (var other in parts.Where(p => p != part).ToList()) parts.Remove(other);
                }
                part = owner;
            }
        }
        else aside = (_narrow.Left && Take(Left), _narrow.Right && Take(Right));
        bool changed = aside != Aside;
        Aside = aside;
        if (changed) AsideChanged?.Invoke();
    }

    private void Keep(ProportionalDock dock) { if (_hidden.All(h => h.Dock != dock)) _hidden.Add((dock, [.. dock.VisibleDockables!.Select(p => (p, p.Proportion))])); }

    /// <summary>A panel that the user has put together with another one, or in a window of its own, stays where it is.</summary>
    private bool Take(string id)
    {
        if (Find(d => d.Id == id).FirstOrDefault()?.Owner is not ToolDock { VisibleDockables.Count: 1, Owner: ProportionalDock { VisibleDockables: { Count: > 1 } parts } dock } panel || !parts.Contains(panel)) return false;
        Keep(dock);
        int at = parts.IndexOf(panel);
        var splitter = at > 0 ? parts[at - 1] : parts[at + 1];
        parts.Remove(panel);
        if (splitter is IProportionalDockSplitter) parts.Remove(splitter);
        return true;
    }

    private void Restore()
    {
        if (_hidden.Count == 0) return;
        foreach (var (dock, parts) in _hidden)
        {
            var now = dock.VisibleDockables!;
            // The editor itself stays where it is, so that it is not made again.
            foreach (var (i, (part, _)) in parts.Index()) if (!now.Contains(part)) now.Insert(Math.Min(i, now.Count), part);
            foreach (var (part, share) in parts) part.Proportion = share;
        }
        _hidden.Clear();
        Rename();
        FoldMap();
    }

    public string? Save()
    {
        _studio.PanelsHidden = false;
        Restore();
        // Folding belongs to the section, and not to the arrangement.
        if (MapDock is { } map) Size(map, false);
        try { return _serializer.Serialize(_root); }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { return null; }
        finally { FoldMap(); Arrange(); }
    }

    private IRootDock? Load(string? saved)
    {
        if (saved is null) return null;
        try
        {
            // An arrangement from another version may lack a panel. The standard one is better than a hole.
            var layout = _serializer.Deserialize<RootDock>(saved);
            return layout is not null && new[] { Left, Centre, Bottom, Right }.All(id => saved.Contains($"\"{id}\"", StringComparison.Ordinal)) ? layout : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { return null; }
    }
}

/// <summary>Folds the room map, or opens it. It lies in the title of the map's panel, and nowhere else.</summary>
internal sealed class MapButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    private readonly TextBlock _note = new() { Classes = { "muted" }, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis }, _word = new();
    private readonly Icon _down = new() { Kind = "ChevronDown" }, _up = new() { Kind = "ChevronRight", RenderTransform = new RotateTransform(-90) };
    private Studio? _studio;

    public MapButton()
    {
        Classes.Add("quiet");
        Name = "MapButton";
        Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { _note, _word, _down, _up } };
        IsVisible = false;
    }

    private Workbench? Bench => (DataContext as IToolDock)?.Factory as Workbench;

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Listen(); }
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_studio is not null) _studio.PropertyChanged -= OnStudioChanged;
        _studio = null;
    }
    protected override void OnDataContextChanged(EventArgs e) { base.OnDataContextChanged(e); if (this.IsAttachedToVisualTree()) Listen(); }

    private void Listen()
    {
        if (_studio is not null) _studio.PropertyChanged -= OnStudioChanged;
        _studio = Bench is { } bench && bench.CanFold((IDockable)DataContext!) ? bench.Studio : null;
        IsVisible = _studio is not null;
        if (_studio is null) return;
        _studio.PropertyChanged += OnStudioChanged;
        Tell();
    }

    private void OnStudioChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(Studio.MapFolded) or nameof(Studio.Section)) Tell();
    }

    private void Tell()
    {
        bool folded = _studio!.MapFolded;
        (_note.Text, _note.IsVisible, _word.Text, _down.IsVisible, _up.IsVisible) = (_studio.MapNote, folded, folded ? "Show" : "Hide", !folded, folded);
        Avalonia.Automation.AutomationProperties.SetName(this, folded ? "Show the room map" : "Hide the room map");
    }

    protected override void OnClick() { base.OnClick(); if (_studio is { } s) Bench?.FoldMap(!s.MapFolded); }
}
