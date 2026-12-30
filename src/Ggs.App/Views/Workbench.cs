using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using Dock.Serializer.SystemTextJson;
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
        studio.PropertyChanged += (_, e) => { if (e.PropertyName is null or "" or nameof(Studio.Section)) Rename(); };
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
        Rename();
    }

    private void Rename()
    {
        if (Find(d => d.Id == Left).FirstOrDefault() is { } left) left.Title = _studio.Section switch { Section.Rooms => _studio.Rooms.ShowObjects ? "Things" : "Tiles", Section.Sprites => "Art", Section.Music => "Music and sounds", var other => other.ToString() };
        if (Find(d => d.Id == Right).FirstOrDefault() is { } right) right.Title = _studio.Section switch { Section.Sprites => "Colours", Section.Events => "In plain words", Section.Code => "Help", Section.Music => "Sound", _ => "Inspector" };
    }

    public void Reset() => Show(CreateLayout());

    public string? Save()
    {
        try { return _serializer.Serialize(_root); }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { return null; }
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
