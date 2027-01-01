using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Views;

/// <summary>The groups of tiles of this room's set: trees, houses and such, each placed in one click.</summary>
public sealed class GroupsView : UserControl
{
    private readonly ListBox _list = new() { Name = "Groups" };
    private readonly TextBlock _hint = new() { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly Button _keep = new() { Name = "KeepGroup", Content = "Keep as a group", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _wall = new() { Name = "KeepWall", Content = "Keep as a joining wall", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _joins = new() { Name = "GroupJoins", Content = "Picks its own corners" };
    private readonly TextBox _name = new() { Name = "GroupName", MaxLength = 30 };
    private readonly Grid _edit;
    private RoomEditor? _rooms;
    private (Tileset?, Palette?, Target) _shown;
    private bool _updating;

    public GroupsView()
    {
        AutomationProperties.SetName(_list, "Groups of tiles");
        AutomationProperties.SetName(_name, "Name of the group");
        Mark.SetIcon(_keep, "Layers");
        _keep.Click += (_, _) => { _rooms?.KeepGroup(); _name.Focus(); _name.SelectAll(); };
        ToolTip.SetTip(_keep, "Keeps the selected tiles as one piece, such as a tree or a house");
        Mark.SetIcon(_wall, "Grid");
        _wall.Click += (_, _) => { _rooms?.KeepGroup(joins: true); _name.Focus(); _name.SelectAll(); };
        ToolTip.SetTip(_wall, "Keeps the selected tiles as an example of a wall, hedge or shore. Paint with it, and the right corners and edges come by themselves.");
        _joins.IsCheckedChanged += (_, _) => { if (!_updating && _rooms is not null) _rooms.GroupJoins = _joins.IsChecked == true; };
        ToolTip.SetTip(_joins, "Paint with it, and the right corners and edges come by themselves. Otherwise it is placed whole.");
        _list.ItemTemplate = new FuncDataTemplate<TileGroup>((group, _) => group is null ? null : Row(group));
        _list.SelectionChanged += (_, _) => { if (!_updating && _rooms is not null && _list.SelectedIndex >= 0) _rooms.Group = _list.SelectedIndex; };
        _name.LostFocus += (_, _) => Rename();
        _name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); e.Handled = true; } };
        var delete = new Button { Name = "DeleteGroup", Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Delete" } };
        ToolTip.SetTip(delete, "Delete this group. The rooms keep their tiles.");
        AutomationProperties.SetName(delete, "Delete this group");
        delete.Click += (_, _) => _rooms?.DeleteGroup();
        Grid.SetColumn(delete, 1);
        _edit = new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4, Children = { _name, delete } };
        Content = new Fold { Header = "Groups", Key = "tile-groups", Help = "A tree or a house can be one piece, placed in one click. Choose Select above the room, drag over its tiles, then keep them as a group. A wall with all its corners can join itself.", Content = new StackPanel { Spacing = 8, Children = { _list, _edit, _joins, _hint, _keep, _wall } } };
    }

    private void Rename()
    {
        if (_rooms is null) return;
        _rooms.RenameGroup(_name.Text ?? "");
        _name.Text = _rooms.GroupInHand?.Name ?? "";
    }

    private StackPanel Row(TileGroup group)
    {
        var picture = new PixelImage { Width = 40, Height = 40 };
        if (_rooms is { HasRoom: true }) picture.Show(Draw(_rooms.Studio, _rooms.Tileset, group));
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 2), Children = { picture, new TextBlock { Text = group.Joins ? $"{group.Name}, joins" : group.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
    }

    private static (uint[], int, int) Draw(Studio studio, Tileset set, TileGroup group)
    {
        var pixels = new uint[group.Width * group.Height * 64];
        var colours = Picture.Colours(studio.Project.Palettes[set.Palette], studio.Target);
        foreach (var (x, y) in RoomEdit.Cells(new(0, 0, group.Width, group.Height)))
        {
            var cell = group.Tiles[y * group.Width + x];
            Picture.DrawTile(set.Tiles[cell.Index].Pixels.AsSpan(), cell, colours, pixels, group.Width * 8, x * 8, y * 8);
        }
        return (pixels, group.Width * 8, group.Height * 8);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_rooms is not null) _rooms.PropertyChanged -= OnChanged;
        _rooms = DataContext as RoomEditor;
        if (_rooms is not null) _rooms.PropertyChanged += OnChanged;
        Show();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(RoomEditor.Group) or nameof(RoomEditor.Selection) or nameof(RoomEditor.Layer)) Show();
    }

    private void Show()
    {
        if (_rooms is not { HasRoom: true } rooms) return;
        var now = (rooms.Tileset, rooms.Studio.Project.Palettes[rooms.Tileset.Palette], rooms.Studio.Target);
        _updating = true;
        if (_shown != now)
        {
            bool another = _shown.Item1?.Groups != now.Tileset.Groups;
            _shown = now;
            // A tile that is drawn on changes the pictures, but only the sets that have groups take the trouble.
            if (another || !now.Tileset.Groups.IsEmpty) { _list.ItemsSource = null; _list.ItemsSource = now.Tileset.Groups; }
        }
        _list.SelectedIndex = rooms.Group;
        (_joins.IsVisible, _joins.IsChecked) = (rooms.CanJoin, rooms.GroupJoins);
        _updating = false;
        _list.IsVisible = !rooms.Groups.IsEmpty;
        _edit.IsVisible = rooms.GroupInHand is not null;
        if (!_name.IsKeyboardFocusWithin || _named != rooms.Group) _name.Text = rooms.GroupInHand?.Name ?? "";
        _named = rooms.Group;
        _keep.IsVisible = rooms.CanKeepGroup;
        _wall.IsVisible = rooms.CanKeepWall;
        _hint.IsVisible = !rooms.CanKeepGroup && rooms.Group < 0;
        _hint.Text = rooms.Groups.IsEmpty ? "Choose Select above the room, and drag over tiles to keep them as one piece." : "Choose one, then click in the room.";
    }
    private int _named = -1;
}
