using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

public enum Tool { Select, Paint, Fill, Rectangle, Erase }
public enum Layer { Objects, Tiles, Collision, Reference }

public enum Thing { None, Player, Exit, Object, Area }

/// <summary>A question that a click on the room answers.</summary>
/// <param name="Now">The answer until now.</param>
public sealed record PlacePick(string Words, int Wide, int High, (int X, int Y) Now, Func<int, int, bool> Fits, Action<int, int> Chosen, Action Cancelled);

/// <summary>What is chosen on the Objects layer, by its place in the room's list.</summary>
public readonly record struct ObjectChoice(Thing Thing, int Index)
{
    public static readonly ObjectChoice None = new(Thing.None, -1), Player = new(Thing.Player, -1);
}

/// <summary>One thing that can be added to a room.</summary>
public sealed record Addable(string Name, string? Kind, bool IsArea = false);

/// <summary>The room on screen, the tool in hand, and what each stroke does.</summary>
public sealed partial class RoomEditor(Studio studio) : ObservableObject
{
    public Studio Studio => studio;
    public string RoomId { get; private set; } = "";
    public bool HasRoom => studio.IsOpen && studio.Project.Rooms.ContainsKey(RoomId);
    public Room Room => studio.Project.Rooms[RoomId];
    public Tileset Tileset => studio.Project.Tilesets[Room.Tileset];

    /// <summary>The canvas redraws when this is raised.</summary>
    public event Action? Redraw;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSelect), nameof(IsPaint), nameof(IsFill), nameof(IsRectangle), nameof(IsErase))]
    public partial Tool Tool { get; set; } = Tool.Paint;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LayerIndex), nameof(IsCollision), nameof(IsTiles), nameof(Hint), nameof(ShowObjects))]
    public partial Layer Layer { get; set; } = Layer.Tiles;
    [ObservableProperty] public partial Area? Selection { get; set; }
    [ObservableProperty] public partial Stamp? Stamp { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BrushText))] public partial Cell Brush { get; set; } = new(1);
    [ObservableProperty] public partial ObjectChoice Chosen { get; set; } = ObjectChoice.None;
    [ObservableProperty] public partial bool ShowMap { get; set; }
    /// <summary>The next click on the room starts the game there.</summary>
    [ObservableProperty] public partial bool PickingSpot { get; set; }
    [ObservableProperty] public partial bool ShowGrid { get; set; } = true;
    /// <summary>In a room seen from the side: how far the player can jump from where the pointer is.</summary>
    [ObservableProperty] public partial bool ShowJumps { get; set; }
    /// <summary>The next click on the room answers this.</summary>
    [ObservableProperty] public partial PlacePick? Pick { get; set; }
    public bool IsPicking => PickingSpot || Pick is not null;
    public string PickWords => Pick?.Words ?? "Click where the game should start. Esc stops this.";
    public bool ShowsJumps => ShowJumps && IsSideRoom && !IsPicking;
    public bool IsSideRoom => HasRoom && Room.Side;
    public bool IsLongRoom => HasRoom && Room.IsLong;
    public int WidestRoom => Room.MostColumns(IsSideRoom);

    public bool IsSelect { get => Tool == Tool.Select; set { if (value) Tool = Tool.Select; } }
    public bool IsPaint { get => Tool == Tool.Paint; set { if (value) Tool = Tool.Paint; } }
    public bool IsFill { get => Tool == Tool.Fill; set { if (value) Tool = Tool.Fill; } }
    public bool IsRectangle { get => Tool == Tool.Rectangle; set { if (value) Tool = Tool.Rectangle; } }
    public bool IsErase { get => Tool == Tool.Erase; set { if (value) Tool = Tool.Erase; } }
    public bool IsCollision { get => Layer == Layer.Collision; set => Layer = value ? Layer.Collision : Layer.Tiles; }
    public bool IsTiles => Layer == Layer.Tiles;
    public bool ShowObjects => Layer == Layer.Objects;
    public int LayerIndex { get => (int)Layer; set { if (value >= 0) Layer = (Layer)value; } }

    public string Hint => IsPicking ? "" : Layer switch
    {
        Layer.Objects when HasPath => "Drag the numbered places it walks to. It goes across first, then up or down, and then back to where it stands."
            + (Kind is { Moves: Movement.Guard } ? " When it sees the player it follows, and goes back when it has lost them." : ""),
        Layer.Objects => "Drag things to move them. " + (Adding is { Kind: not null } a ? $"Click empty floor to add {A(a.Name)}." : Adding.IsArea ? "Drag on empty floor to draw an area for events." : "Drag on empty floor to draw a new exit."),
        Layer.Collision => "Paint where the player cannot walk. Erase to open a way through.",
        Layer.Reference => "Drag the picture to line it up. It never goes into your game.",
        _ => "",
    };

    private static string A(string name) => name.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(name[0])) ? $"an {name.ToLowerInvariant()}" : $"a {name.ToLowerInvariant()}";

    partial void OnToolChanged(Tool value) { if (value is Tool.Erase or Tool.Select) Stamp = null; Redraw?.Invoke(); }
    partial void OnLayerChanged(Layer value) { Stamp = null; Selection = null; if (value != Layer.Objects) Chosen = ObjectChoice.None; Redraw?.Invoke(); }
    partial void OnSelectionChanged(Area? value) { studio.RefreshCommands(); Redraw?.Invoke(); }
    partial void OnStampChanged(Stamp? value) { if (!_keepsGroup) _group = -1; OnPropertyChanged(nameof(BrushText)); OnPropertyChanged(nameof(Group)); Redraw?.Invoke(); }
    partial void OnBrushChanged(Cell value) { Stamp = null; Redraw?.Invoke(); }
    partial void OnShowGridChanged(bool value) => Redraw?.Invoke();
    partial void OnShowJumpsChanged(bool value) => Redraw?.Invoke();
    partial void OnChosenChanged(ObjectChoice value) { ChosenStop = -1; Tell(); studio.RefreshCommands(); Redraw?.Invoke(); }
    partial void OnPickingSpotChanged(bool value) { if (value) Pick = null; PickChanged(); }
    partial void OnPickChanged(PlacePick? value) { if (value is not null) PickingSpot = false; PickChanged(); }
    private void PickChanged()
    {
        foreach (string name in (string[])[nameof(Hint), nameof(IsPicking), nameof(PickWords)]) OnPropertyChanged(name);
        Redraw?.Invoke();
    }

    /// <summary>The place under the cursor is the one.</summary>
    public void PickAt(int x, int y)
    {
        if (Pick is not { } pick) { PlayFrom(x, y); return; }
        (x, y) = (Math.Clamp(x, 0, Room.Width - pick.Wide), Math.Clamp(y, 0, Room.Height - pick.High));
        if (!pick.Fits(x, y)) { studio.Shell.Notify("The player does not fit there. Click a place that is clear of walls and exits."); return; }
        Pick = null;
        pick.Chosen(x, y);
    }
    public void StopPicking()
    {
        var pick = Pick;
        (PickingSpot, Pick) = (false, null);
        pick?.Cancelled();
    }

    private void Tell() => studio.Tell(() => OnPropertyChanged(string.Empty));

    // ---- Rooms

    public ImmutableArray<string> RoomIds => studio.IsOpen ? [.. studio.Project.Rooms.Keys] : [];

    public void Open(string id)
    {
        bool same = id == RoomId;
        RoomId = id;
        if (!same) (Selection, Chosen, Pointer, Pick) = (null, ObjectChoice.None, null, null);
        ShowMap = false;
        studio.Section = Section.Rooms;
        RefreshAll();
        studio.Touch();
    }

    /// <summary>Only the picture, for use while something is being drawn.</summary>
    public void Draw() => Redraw?.Invoke();

    public void RefreshAll()
    {
        if (studio.IsOpen && !studio.Project.Rooms.ContainsKey(RoomId)) RoomId = studio.Project.Settings.Player.Room;
        if (HasRoom && Chosen.Index >= CountOf(Chosen.Thing)) Chosen = ObjectChoice.None;
        if (HasRoom && Brush.Index >= Tileset.Tiles.Length) Brush = default;
        FollowGroup();
        Tell();
        Redraw?.Invoke();
    }

    public string RoomName
    {
        get => HasRoom ? Room.Name : "";
        set { if (value is { Length: > 0 } && HasRoom) EditRoom("Rename the room", r => r.Name == value ? r : r with { Name = value }, "room-name"); }
    }
    public int? RoomWidth { get => HasRoom ? Room.Width : null; set { if (HasRoom && value is { } v) EditRoom("Resize the room", r => RoomEdit.Resize(r, v, r.Height), "room-size"); } }
    public int? RoomHeight { get => HasRoom ? Room.Height : null; set { if (HasRoom && value is { } v) EditRoom("Resize the room", r => RoomEdit.Resize(r, r.Width, v), "room-size"); } }
    public bool CanDeleteRoom => HasRoom && studio.Project.Rooms.Count > 1 && studio.Project.Settings.Player.Room != RoomId;

    public void EditRoom(string label, Func<Room, Room> edit, string? mergeKey = null) => studio.Edit(label, p => p.EditRoom(RoomId, edit), mergeKey);

    public void AddRoom()
    {
        string id = "";
        int number = studio.Project.Rooms.Count + 1;
        studio.Edit("Add a room", p => { (p, id) = ProjectEdit.AddRoom(p, $"Room {number}", RoomId); return p; });
        Open(id);
    }

    public void DuplicateRoom()
    {
        string id = "";
        studio.Edit("Copy the room", p => { (p, id) = ProjectEdit.DuplicateRoom(p, RoomId); return p; });
        Open(id);
    }

    public async Task DeleteRoomAsync(string? id = null)
    {
        id ??= RoomId;
        int doors = studio.Project.Rooms.Where(r => r.Key != id).Sum(r => r.Value.Exits.Count(e => e.To == id));
        string message = doors == 0 ? "You can undo this." : $"{(doors == 1 ? "One exit that leads" : $"{doors} exits that lead")} here will go too. You can undo this.";
        if (await studio.Shell.AskAsync($"Delete {studio.Project.Rooms[id].Name}?", message, "Delete", danger: true) == Answer.Yes)
            studio.Edit("Delete the room", p => ProjectEdit.DeleteRoom(p, id));
    }

    // ---- Tiles and brush

    public string BrushText
    {
        get
        {
            if (!HasRoom || Brush.Index >= Tileset.Tiles.Length) return "";
            if (IsJoining) return $"{GroupInHand!.Name}, joins itself";
            if (Stamp is { } stamp) return $"{GroupInHand?.Name ?? "Copied tiles"}, {stamp.Width} by {stamp.Height} tiles";
            var tile = Tileset.Tiles[Brush.Index];
            string name = tile.Name is { } n ? char.ToUpperInvariant(n[0]) + n[1..].Replace('-', ' ') : $"Tile {Brush.Index}";
            string flip = (Brush.FlipX, Brush.FlipY) switch { (true, true) => ", flipped both ways", (true, _) => ", flipped across", (_, true) => ", flipped down", _ => "" };
            return $"{name}, {(tile.Solid ? "solid" : "open")}{flip}";
        }
    }

    public void FlipBrush(bool across)
    {
        if (IsJoining) return;
        if (Stamp is { } stamp) { _keepsGroup = true; Stamp = RoomEdit.Flip(stamp, across); _keepsGroup = false; }
        else Brush = across ? Brush with { FlipX = !Brush.FlipX } : Brush with { FlipY = !Brush.FlipY };
    }

    // ---- Groups of tiles, such as a tree, that are placed in one go

    private int _group = -1;
    private string _groupSet = "";
    private TileGroup? _groupIs;
    private bool _keepsGroup;
    public ImmutableArray<TileGroup> Groups => HasRoom ? Tileset.Groups : [];
    /// <summary>Which of <see cref="Groups"/> is in hand, or -1.</summary>
    public int Group
    {
        get => _group;
        set
        {
            if (value == _group || value >= Groups.Length) return;
            if (value < 0) { Stamp = null; return; }
            (Layer, Tool, Selection) = (Layer.Tiles, Tool.Paint, null);
            Take(value);
            Tell();
        }
    }
    public TileGroup? GroupInHand => _group >= 0 && _group < Groups.Length ? Groups[_group] : null;
    private Joining? _joining;
    /// <summary>What is in hand picks its own edges and corners.</summary>
    public bool IsJoining => Stamp is not null && GroupInHand is { Joins: true };
    public bool CanJoin => GroupInHand is { } g && Joining.CanShow(g.Width, g.Height);
    public bool GroupJoins
    {
        get => GroupInHand?.Joins == true;
        set { if (!studio.IsTelling && GroupInHand is { } g && g.Joins != value) { int i = _group; string set = Room.Tileset; studio.Edit(value ? "Make the group join itself" : "Place the group whole", p => ArtEdit.SetJoins(p, set, i, value)); } }
    }
    public string StampLabel => GroupInHand is { } g ? $"Place {g.Name}" : "Place a stamp";

    private void Take(int index)
    {
        (_group, _groupSet, _groupIs) = (index, Room.Tileset, Groups[index]);
        _joining = _groupIs.Joins ? new(_groupIs, Tileset) : null;
        _keepsGroup = true;
        Stamp = _joining is { IsEmpty: false } ? new(1, 1, [_joining.Alone], [null]) : new(_groupIs.Width, _groupIs.Height, _groupIs.Tiles, _groupIs.Solid);
        _keepsGroup = false;
    }

    /// <summary>What is in hand must still be there after any change, and belong to the tiles of this room.</summary>
    private void FollowGroup()
    {
        if (!HasRoom || Stamp is not { } stamp) return;
        if (_group >= 0)
        {
            if (Room.Tileset != _groupSet || _group >= Groups.Length) Stamp = null;
            else if (Groups[_group] != _groupIs) Take(_group);
        }
        else if (stamp.Tiles.Any(t => t.Index >= Tileset.Tiles.Length)) Stamp = null;
    }

    public bool CanKeepGroup => HasRoom && Layer == Layer.Tiles && Selection is { } a && a.Width * a.Height > 1;
    public bool CanKeepWall => CanKeepGroup && Selection is { } a && Joining.CanShow(a.Width, a.Height);
    /// <summary>Keeps the selected tiles as a group of the set, and takes it in hand.</summary>
    /// <param name="joins">It is an example of a wall, which is painted and not placed.</param>
    public void KeepGroup(bool joins = false)
    {
        if (!CanKeepGroup || Selection is not { } area) return;
        var tiles = RoomEdit.Copy(Room, area);
        string set = Room.Tileset;
        studio.Edit("Keep a group of tiles", p => ArtEdit.AddGroup(p, set, joins ? "Wall" : "Group", tiles, joins));
        Group = Groups.Length - 1;
        studio.Shell.Notify($"Kept as \"{Groups[^1].Name}\". Give it a name at the left, then {(joins ? "paint with it" : "click in the room to place it")}.");
    }
    public void RenameGroup(string name) { if (GroupInHand is not null) { int i = _group; string set = Room.Tileset; studio.Edit("Rename the group", p => ArtEdit.RenameGroup(p, set, i, name)); } }
    public void DeleteGroup() { if (GroupInHand is not null) { int i = _group; string set = Room.Tileset; Stamp = null; studio.Edit("Delete the group of tiles", p => ArtEdit.RemoveGroup(p, set, i)); } }

    /// <summary>The tile under the mouse, or null while it is elsewhere. Things are pasted there.</summary>
    public MapPosition? Pointer { get; set; }

    public bool CanCopy => HasRoom && (Selection is not null || Placed is not null || AreaChosen is not null);
    /// <summary>Copies the selected tiles, or the chosen object or area.</summary>
    public async Task CopyAsync()
    {
        string note = $"{(Selection is null ? Placed?.Name ?? AreaChosen?.Name ?? "" : "Tiles")} copied. Paste here or in another room.";
        var paste = new Offer("Paste", () => _ = PasteAsync());
        if (!CanCopy) return;
        if (Selection is { } area)
        {
            Stamp = null;
            await studio.CopyAsync(RoomEdit.Copy(Room, area), $"{area.Width} by {area.Height} tiles of {Room.Name}", note, paste);
        }
        else if (Placed is { } o) await studio.CopyAsync(o, o.Name, note, paste);
        else if (AreaChosen is { } t) await studio.CopyAsync(t, t.Name, note, paste);
    }

    /// <summary>Tiles become the brush. An object or area is put under the mouse, or beside the one it was copied from. A picture from another program becomes the reference image.</summary>
    public async Task PasteAsync()
    {
        // Copying here clears the clipboard, so a picture on it was copied later.
        if (await studio.Shell.ReadClipboardPictureAsync() is { } picture) { await SetReferenceAsync("pasted", picture); return; }
        switch (studio.Copied)
        {
            case Stamp tiles: (Layer, Tool, Stamp) = (Layer.Tiles, Tool.Paint, tiles); break;
            case PlacedObject o: PasteObject(o); break;
            case Trigger t: PasteArea(t); break;
            case EventSheet or EventRule: await studio.Events.PasteAsync(RoomId); break;
            default: studio.Shell.Notify("There is nothing to paste. Copy tiles, an object, an area or a picture first."); break;
        }
    }

    private void PasteObject(PlacedObject o)
    {
        if (!studio.Project.Objects.ContainsKey(o.Kind)) { studio.Shell.Notify("That kind of object is no longer in the game."); return; }
        if (Room.Objects.Length >= Room.MostObjects(Room.IsLong)) { studio.Shell.Notify($"{(Room.IsLong ? "A long level" : "A room")} can hold {Room.MostObjects(Room.IsLong)} objects, and this one is full."); return; }
        Layer = Layer.Objects;
        var (x, y) = PlaceToPaste(o.X, o.Y, (x, y) => Room.Objects.Any(r => r.X == x && r.Y == y), 2);
        EditRoom("Paste the object", r => ProjectEdit.PasteObject(r, o, x, y));
        Chosen = new(Thing.Object, Room.Objects.Length - 1);
    }

    private void PasteArea(Trigger t)
    {
        Layer = Layer.Objects;
        var (x, y) = PlaceToPaste(t.X, t.Y, (x, y) => Room.Triggers.Any(r => r.X == x && r.Y == y), 1);
        EditRoom("Paste the area", r => ProjectEdit.PasteTrigger(r, t, x, y));
        Chosen = new(Thing.Area, Room.Triggers.Length - 1);
    }

    private (int X, int Y) PlaceToPaste(int x, int y, Func<int, int, bool> taken, int step)
    {
        if (Pointer is { } p) return (p.X, p.Y);
        while (taken(x, y) && (x + step < Room.Width || y + step < Room.Height)) (x, y) = (x + step, y + step);
        return (x, y);
    }

    /// <summary>Starts the game with the player here, unless they could not stand there.</summary>
    public void PlayFrom(int x, int y)
    {
        x = Math.Clamp(x, 0, Room.Width - 2);
        y = Math.Clamp(y, 0, Room.Height - 2);
        if (!ProjectEdit.CanStand(studio.Project, RoomId, x, y)) { studio.Shell.Notify("The player does not fit there. Click a place that is clear of walls and exits."); return; }
        PickingSpot = false;
        _ = studio.PlayAsync(RoomId, spot: new(x, y));
    }

    public static IReadOnlyList<string> WalkNames { get; } = ["Slow", "Normal", "Quick", "Fast"];
    /// <summary>How fast the player walks, in the whole game.</summary>
    public int PlayerSpeed
    {
        get => studio.IsOpen ? (int)studio.Project.Settings.Player.Speed : -1;
        set
        {
            if (studio.IsTelling || value < 0 || value == PlayerSpeed || !studio.IsOpen) return;
            studio.Edit("Change how fast the player walks", p => p with { Settings = p.Settings with { Player = p.Settings.Player with { Speed = (WalkSpeed)value } } });
        }
    }

    public void DeleteChosen()
    {
        if (HasStop) { RemoveStop(); return; }
        if (Layer == Layer.Objects && Chosen.Index >= 0)
        {
            var (thing, index) = Chosen;
            Chosen = ObjectChoice.None;
            EditRoom($"Delete the {Word(thing)}", r => thing switch
            {
                Thing.Exit => r with { Exits = r.Exits.RemoveAt(index) },
                Thing.Object => r with { Objects = r.Objects.RemoveAt(index) },
                _ => r with { Triggers = r.Triggers.RemoveAt(index) },
            });
        }
        else if (Selection is { } area) Apply(Tool.Erase, RoomEdit.Cells(area), area.X, area.Y);
    }

    /// <summary>What the current tool does to some cells. Called for each part of a stroke.</summary>
    public void Apply(Tool tool, IEnumerable<(int X, int Y)> cells, int originX, int originY)
    {
        if (!HasRoom) return;
        if (Layer == Layer.Collision) EditRoom(tool == Tool.Erase ? "Open tiles" : "Block tiles", r => RoomEdit.SetBlocked(r, Tileset, cells, tool != Tool.Erase));
        else if (Layer == Layer.Tiles)
            EditRoom(tool switch { Tool.Erase => "Erase", Tool.Fill => "Fill", Tool.Rectangle => "Draw a rectangle", _ => "Paint" }, r =>
                IsJoining && tool != Tool.Erase ? Mended(r, _joining!.Paint(r, cells))
                : Mended(r, tool == Tool.Erase ? RoomEdit.Paint(r, cells, default)
                : Stamp is { } stamp ? RoomEdit.PaintPattern(r, cells, stamp, originX, originY)
                : RoomEdit.Paint(r, cells, Brush)));
    }
    /// <summary>Walls that join themselves close up where something else was put over them.</summary>
    private Room Mended(Room before, Room after) =>
        Groups.Where(g => g.Joins).Aggregate(after, (r, g) => new Joining(g, Tileset).Mend(before, r));

    public void PlaceStamp(int x, int y)
    {
        if (Stamp is { } stamp) EditRoom(StampLabel, r => Mended(r, RoomEdit.Paste(r, stamp, x, y)));
    }

    // ---- Objects and areas

    /// <summary>What a click or drag on empty floor adds.</summary>
    public Addable Adding => Addables[Math.Clamp(_adding, 0, Addables.Length - 1)];
    private int _adding;
    public int AddingIndex { get => _adding; set { if (value < 0 || value == _adding) return; _adding = value; Chosen = ObjectChoice.None; Tell(); Redraw?.Invoke(); } }
    public ImmutableArray<Addable> Addables => [new("Exit", null), new("Area", null, true), .. studio.IsOpen ? studio.Project.Objects.Select(o => new Addable(o.Value.Name, o.Key)) : []];
    private Kept _addableNames;
    public IReadOnlyList<string> AddableNames => _addableNames.Of(Addables.Select(a => a.Name));

    private static string Word(Thing thing) => thing switch { Thing.Exit => "exit", Thing.Object => "object", Thing.Area => "area", _ => "player" };
    private int CountOf(Thing thing) => thing switch { Thing.Exit => Room.Exits.Length, Thing.Object => Room.Objects.Length, Thing.Area => Room.Triggers.Length, _ => 0 };

    /// <summary>Where a thing is, in tiles.</summary>
    public Area? PlaceOf(ObjectChoice c)
    {
        if (!HasRoom) return null;
        var player = studio.Project.Settings.Player;
        return c.Thing switch
        {
            Thing.Player when player.Room == RoomId => new(player.X, player.Y, 2, 2),
            Thing.Exit when c.Index < Room.Exits.Length && Room.Exits[c.Index] is var e => new(e.X, e.Y, e.Width, e.Height),
            Thing.Object when c.Index < Room.Objects.Length && Room.Objects[c.Index] is var o => new(o.X, o.Y, 2, 2),
            Thing.Area when c.Index < Room.Triggers.Length && Room.Triggers[c.Index] is var t => new(t.X, t.Y, t.Width, t.Height),
            _ => null,
        };
    }

    /// <summary>The topmost thing at a tile. Areas are tested last, because things often stand on them.</summary>
    public ObjectChoice ThingAt(int x, int y)
    {
        var all = new List<ObjectChoice> { ObjectChoice.Player };
        foreach (var thing in new[] { Thing.Object, Thing.Exit, Thing.Area })
            for (int i = CountOf(thing) - 1; i >= 0; i--) all.Add(new(thing, i));
        return all.FirstOrDefault(c => PlaceOf(c) is { } place && place.Contains(x, y), ObjectChoice.None);
    }

    /// <summary>Where the arrow keys and the mouse move things from: a stop on a path if one is chosen, or the thing itself.</summary>
    public Area? ChosenPlace => HasStop ? new(Placed!.Path[ChosenStop].X, Placed.Path[ChosenStop].Y, 2, 2) : PlaceOf(Chosen);
    public string MoveLabel => HasStop ? "Move the stop" : $"Move the {Word(Chosen.Thing)}";
    public void MoveChosenTo(int x, int y, string? mergeKey = null)
    {
        if (HasStop)
        {
            var to = new MapPosition(Math.Clamp(x, 0, Room.Width - 2), Math.Clamp(y, 0, Room.Height - 2));
            int stop = ChosenStop;
            if (to != Placed!.Path[stop]) EditPlaced("Move the stop", o => o with { Path = o.Path.SetItem(stop, to) }, mergeKey is null ? null : $"{mergeKey}-{Chosen}-{stop}");
            return;
        }
        if (PlaceOf(Chosen) is not { } place) return;
        if (Chosen.Thing == Thing.Player) { studio.Edit("Move the player's start", p => ProjectEdit.SetPlayerStart(p, RoomId, x, y), mergeKey); return; }
        x = Math.Clamp(x, 0, Room.Width - place.Width);
        y = Math.Clamp(y, 0, Room.Height - place.Height);
        if ((x, y) == (place.X, place.Y)) return;
        int i = Chosen.Index;
        EditRoom(MoveLabel, r => Chosen.Thing switch
        {
            Thing.Exit => r with { Exits = r.Exits.SetItem(i, r.Exits[i] with { X = x, Y = y }) },
            Thing.Object => r with { Objects = r.Objects.SetItem(i, r.Objects[i] with { X = x, Y = y }) },
            _ => r with { Triggers = r.Triggers.SetItem(i, r.Triggers[i] with { X = x, Y = y }) },
        }, mergeKey is null ? null : $"{mergeKey}-{Chosen}");
    }

    /// <summary>Chooses a thing in the room, wherever the user was working.</summary>
    public void Choose(ObjectChoice thing)
    {
        if (thing != ObjectChoice.None) Layer = Layer.Objects;
        Chosen = thing;
    }

    /// <summary>Puts one of a kind in the room, which then is also what a click adds.</summary>
    public void AddObject(string kind, int x, int y)
    {
        Layer = Layer.Objects;
        AddingIndex = Addables.ToList().FindIndex(a => a.Kind == kind);
        AddObject(x, y);
    }

    public void AddObject(int x, int y)
    {
        if (Adding.Kind is not { } kind) return;
        if (Room.Objects.Length >= Room.MostObjects(Room.IsLong)) { studio.Shell.Notify($"{(Room.IsLong ? "A long level" : "A room")} can hold {Room.MostObjects(Room.IsLong)} objects, and this one is full."); return; }
        string name = ProjectEdit.NewName(Adding.Name, Room.Objects.Select(o => o.Name));
        var placed = new PlacedObject(name, kind, Math.Clamp(x, 0, Room.Width - 2), Math.Clamp(y, 0, Room.Height - 2));
        if (studio.Project.Objects[kind].Moves is Movement.Path or Movement.Guard) placed = ProjectEdit.AddStop(studio.Project, Room, placed);
        EditRoom($"Add {A(Adding.Name)}", r => r with { Objects = r.Objects.Add(placed) });
        Chosen = new(Thing.Object, Room.Objects.Length - 1);
    }

    public void AddArea(Area area)
    {
        area = area.Within(Room.Width, Room.Height);
        if (area.Width == 0 || area.Height == 0) return;
        string name = ProjectEdit.NewName("Area", Room.Triggers.Select(t => t.Name));
        EditRoom("Add an area", r => r with { Triggers = r.Triggers.Add(new(name, area.X, area.Y, area.Width, area.Height)) });
        Chosen = new(Thing.Area, Room.Triggers.Length - 1);
    }

    private PlacedObject? Placed => HasRoom && Chosen.Thing == Thing.Object && Chosen.Index < Room.Objects.Length ? Room.Objects[Chosen.Index] : null;
    private Trigger? AreaChosen => HasRoom && Chosen.Thing == Thing.Area && Chosen.Index < Room.Triggers.Length ? Room.Triggers[Chosen.Index] : null;
    private string? KindId => Placed?.Kind ?? (ShowObjects && Chosen == ObjectChoice.None ? Adding.Kind : null);
    /// <summary>The kind of the chosen object, or of the one in hand.</summary>
    public string? ChosenKind => HasKind ? KindId : null;
    private ObjectKind? Kind => studio.IsOpen && KindId is { } id ? studio.Project.Objects.GetValueOrDefault(id) : null;
    public bool HasKind => Kind is not null;
    public string KindName { get => Kind?.Name ?? ""; set { if (!string.IsNullOrWhiteSpace(value)) EditKind("Rename the kind of object", k => k with { Name = value }, "kind-name"); } }
    private Kept _kindSprites, _tilesets;
    public IReadOnlyList<string> KindSprites => _kindSprites.Of(studio.IsOpen ? studio.Project.Sprites.Keys : []);
    public int KindSprite { get => Kind is { } k ? KindSprites.ToList().IndexOf(k.Sprite) : -1; set { if (value >= 0 && value < KindSprites.Count) EditKind("Change how it looks", k => k with { Sprite = KindSprites[value] }); } }
    public bool KindUnused => KindId is { } id && Kind is not null && ProjectEdit.IsKindUnused(studio.Project, id);

    /// <param name="ready">What it starts as, or null for something that does nothing yet.</param>
    public void AddKind(ReadyKind? ready = null)
    {
        string id = "";
        bool hadHealth = studio.Project.Health is not null;
        studio.Edit(ready is null ? "Add a kind of object" : $"Add a kind of object: {ready.Name.ToLowerInvariant()}", p =>
        {
            if (ready is not null) { (p, id) = ready.AddTo(p); return p; }
            string name = ProjectEdit.NewName("Object", p.Objects.Values.Select(o => o.Name));
            id = ProjectEdit.NewId(name, p.Objects.ContainsKey, "object");
            string look = p.Sprites.Keys.FirstOrDefault(s => s != p.Settings.Player.Sprite) ?? p.Settings.Player.Sprite;
            return p with { Objects = p.Objects.Add(id, new(name, look)) };
        });
        Layer = Layer.Objects;
        Chosen = ObjectChoice.None;
        AddingIndex = Addables.ToList().FindIndex(a => a.Kind == id);
        if (!hadHealth && studio.Project.Health is not null) studio.Shell.Notify("The player now has health, shown in the corner. Change it in Screens.");
    }
    public void DeleteKind()
    {
        if (!KindUnused) return;
        string id = KindId!;
        studio.Edit("Delete the kind of object", p => p with { Objects = p.Objects.Remove(id) });
    }
    /// <summary>Shows a kind's settings, wherever they were left.</summary>
    public void OpenKind(string id)
    {
        Open(HasRoom ? RoomId : studio.Project.Settings.Player.Room);
        Layer = Layer.Objects;
        Chosen = ObjectChoice.None;
        AddingIndex = Addables.ToList().FindIndex(a => a.Kind == id);
    }
    public void DrawKind() { if (Kind is { } k) { studio.Section = Section.Sprites; studio.Art.Open(k.Sprite, false); } }
    public void DrawTile() { studio.Section = Section.Sprites; studio.Art.Open(Room.Tileset, true); studio.Art.Add(copy: false); }

    public IReadOnlyList<string> TilesetNames => _tilesets.Of(studio.IsOpen ? studio.Project.Tilesets.Keys : []);
    public int TilesetIndex
    {
        get => HasRoom ? TilesetNames.ToList().IndexOf(Room.Tileset) : -1;
        set { if (HasRoom && value >= 0 && value < TilesetNames.Count && value != TilesetIndex) studio.Edit("Use other tiles", p => ArtEdit.ChangeTileset(p, RoomId, TilesetNames[value])); }
    }
    public static IReadOnlyList<string> ViewNames { get; } = ["Above", "The side"];
    public bool IsSide => HasRoom && Room.Side;
    public int ViewIndex
    {
        get => !HasRoom ? -1 : Room.Side ? 1 : 0;
        set
        {
            if (studio.IsTelling || !HasRoom || value is not (0 or 1) || value == ViewIndex) return;
            if (value == 0 && Room.IsLong)
            {
                studio.Shell.Notify($"Seen from above, a room can be {Room.MostColumns(false)} tiles wide at most. Make this one narrower first.");
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(ViewIndex))); // the list goes back to what is true
                return;
            }
            studio.Edit(value == 1 ? "See the room from the side" : "See the room from above", p => p.EditRoom(RoomId, r => r with { Side = value == 1 }));
        }
    }
    private Kept _music;
    private string[] SongIds => studio.IsOpen ? [.. studio.Project.Songs.Keys] : [];
    public IReadOnlyList<string> MusicNames => _music.Of(["Keep what is playing", "Silence", .. SongIds.Select(id => studio.Project.Songs[id].Name)]);
    public int MusicIndex
    {
        get => !HasRoom ? -1 : Room.Music switch { null => 0, Core.Room.Silence => 1, var id => Array.IndexOf(SongIds, id) is >= 0 and var i ? i + 2 : -1 };
        set
        {
            if (!HasRoom || value < 0 || value >= MusicNames.Count || value == MusicIndex) return;
            string? music = value switch { 0 => null, 1 => Core.Room.Silence, _ => SongIds[value - 2] };
            studio.Edit("Change the room's music", p => p.EditRoom(RoomId, r => r with { Music = music }));
        }
    }
    public bool HasObject => Placed is not null;
    public bool HasArea => AreaChosen is not null;

    /// <summary>What the side panel is called: the name of whatever is chosen.</summary>
    public string ChosenName => Placed?.Name ?? AreaChosen?.Name ?? (IsPlayerChosen ? "Player" : HasExit ? "Exit" : "Inspector");
    /// <summary>The sprite of whatever is chosen, or of the kind in hand.</summary>
    public string? ChosenSprite => IsPlayerChosen ? studio.Project.Settings.Player.Sprite : Kind?.Sprite;

    private string[] KindIds => studio.IsOpen ? [.. studio.Project.Objects.Keys] : [];
    private Kept _kindNames;
    public IReadOnlyList<string> KindNames => _kindNames.Of(KindIds.Select(k => studio.Project.Objects[k].Name));
    /// <summary>Which kind of object the chosen one is.</summary>
    public int PlacedKind
    {
        get => Placed is { } o ? Array.IndexOf(KindIds, o.Kind) : -1;
        set
        {
            if (studio.IsTelling || Placed is null || value < 0 || value >= KindIds.Length || value == PlacedKind) return;
            string kind = KindIds[value];
            EditPlaced("Change the kind of object", o =>
            {
                o = o with { Kind = kind };
                return o.Path.IsEmpty && studio.Project.Objects[kind].Moves is Movement.Path or Movement.Guard ? ProjectEdit.AddStop(studio.Project, Room, o) : o;
            });
        }
    }

    /// <summary>The rules in this room that mention the chosen object or area, in words, and the event each is in.</summary>
    public IReadOnlyList<(string Event, string Words)> EventsAbout
    {
        get
        {
            var (type, name) = Placed is { } o ? (FieldType.Object, o.Name) : AreaChosen is { } t ? (FieldType.Trigger, t.Name) : (FieldType.Number, "");
            if (name.Length == 0) return [];
            bool About(EventPart p) => (EventCatalogue.Find(p.Is)?.Fields ?? []).Any(f => f.Type == type && p[f.Name] == name);
            return [.. studio.Project.Events.Where(e => e.Value.Room == RoomId).SelectMany(e => e.Value.Rules.Where(r => About(r.When) || r.If.Any(About) || r.Then.Any(About))
                .Select(r => (e.Key, EventCatalogue.Describe(r.When))).Distinct())];
        }
    }
    public string ObjectName { get => Placed?.Name ?? ""; set { if (Placed is not null && value is not null) studio.Edit("Rename the object", p => ProjectEdit.RenameObject(p, RoomId, Chosen.Index, value.Trim()), $"object-name-{Chosen}"); } }
    public string AreaName { get => AreaChosen?.Name ?? ""; set { if (AreaChosen is not null && value is not null) studio.Edit("Rename the area", p => ProjectEdit.RenameTrigger(p, RoomId, Chosen.Index, value.Trim()), $"area-name-{Chosen}"); } }
    public string KindNote => Kind is { } k ? $"These apply to every {k.Name.ToLowerInvariant()} in the game." : "";
    public bool KindSolid { get => Kind?.Solid == true; set => EditKind("Change what blocks the player", k => k with { Solid = value, Pushable = value && k.Pushable }); }
    public bool KindPushable { get => Kind?.Pushable == true; set => EditKind("Change what can be pushed", k => k with { Pushable = value, Solid = value || k.Solid, Moves = value ? Movement.None : k.Moves }); }

    // How it moves
    public static IReadOnlyList<string> MovementNames { get; } = ["Stays put", "Wanders about", "Walks a path", "Follows the player", "Guards a path"];
    public static IReadOnlyList<string> PaceNames { get; } = ["Slow", "Normal", "Fast, as the player"];
    public int KindMoves
    {
        get => Kind is { } k ? (int)k.Moves : -1;
        set { if (KindId is { } id && Kind is { } k && value >= 0 && value != (int)k.Moves) studio.Edit("Change how it moves", p => ProjectEdit.SetMovement(p, id, (Movement)value)); }
    }
    public bool KindWalks => Kind is { Moves: not Movement.None };
    public bool KindSees => Kind is { Follows: true } or { Shot: not null };
    public int KindPace { get => Kind is { } k ? (int)k.Pace : -1; set { if (value >= 0) EditKind("Change its speed", k => k with { Pace = (Pace)value }); } }
    public int? KindSight { get => Kind?.Sight; set { if (value is { } v) EditKind("Change how far it sees", k => k with { Sight = Math.Clamp(v, 1, 32) }, "kind-sight"); } }

    // What happens when the player touches it
    public static IReadOnlyList<string> TouchNames { get; } = ["Nothing by itself", "It is picked up", "It hurts the player", "It opens, for a key", "The player comes back here"];
    public int KindTouch
    {
        get => Kind is { } k ? (int)k.Touch : -1;
        set
        {
            if (KindId is not { } id || Kind is not { } now || value < 0 || value == (int)now.Touch) return;
            var touch = (TouchAction)value;
            bool hadHealth = studio.Project.Health is not null;
            studio.Edit("Change what touching it does", p =>
            {
                string counter = now.Counter;
                if (touch == TouchAction.Hurt) p = ProjectEdit.TurnOnHealth(p);
                else if (touch is TouchAction.Collect or TouchAction.Unlock && (counter.Length == 0 || touch != now.Touch && now.Touch != TouchAction.None))
                    p = ProjectEdit.Count(p, counter = touch == TouchAction.Unlock ? "keys" : "coins");
                return p with { Objects = p.Objects.SetItem(id, now with { Touch = touch, Counter = counter, Solid = touch == TouchAction.Unlock || now.Solid && touch is not (TouchAction.Collect or TouchAction.Checkpoint), Pushable = now.Pushable && touch is not (TouchAction.Collect or TouchAction.Checkpoint) }) };
            });
            if (!hadHealth && studio.Project.Health is not null) studio.Shell.Notify("The player now has health, shown in the corner. Change it in Screens.");
        }
    }
    public bool KindTouches => Kind is { Touch: not TouchAction.None };
    public bool KindIsCheckpoint => Kind is { Touch: TouchAction.Checkpoint };
    public bool KindCounts => Kind is { Touch: TouchAction.Collect or TouchAction.Unlock };
    public string KindCounterLabel => Kind?.Touch == TouchAction.Unlock ? "It needs" : "It adds to";
    public string KindAmountLabel => Kind?.Touch switch { TouchAction.Hurt => "Health it takes", TouchAction.Unlock => "How many", _ => "How much" };
    private Kept _counters, _kindSounds;
    private string[] CounterIds => studio.IsOpen ? [.. studio.Project.Variables.Select(v => v.Name), .. ProjectEdit.UsualCounts.Select(c => c.Variable).Where(c => !studio.Project.Variables.Any(v => v.Name == c))] : [];
    public IReadOnlyList<string> CounterNames => _counters.Of(CounterIds.Select(c => studio.Project.Variables.Any(v => v.Name == c) ? c : $"{c} (new)"));
    public int KindCounter
    {
        get => KindCounts ? Array.IndexOf(CounterIds, Kind!.Counter) : -1;
        set
        {
            if (studio.IsTelling || !KindCounts || value < 0 || CounterIds.ElementAtOrDefault(value) is not { } counter || counter == Kind!.Counter || KindId is not { } id) return;
            studio.Edit("Change what it counts", p => ProjectEdit.Count(p, counter) is var q ? q with { Objects = q.Objects.SetItem(id, q.Objects[id] with { Counter = counter }) } : p);
        }
    }
    public int? KindAmount { get => Kind?.Amount; set { if (value is { } v) EditKind("Change the amount", k => k with { Amount = Math.Clamp(v, 1, 99) }, "kind-amount"); } }
    private string[] SoundIds => studio.IsOpen ? [.. studio.Project.Sounds.Keys] : [];
    public IReadOnlyList<string> KindSoundNames => _kindSounds.Of(["No sound", .. SoundIds.Select(id => studio.Project.Sounds[id].Name)]);
    public int KindSound
    {
        get => Kind is not { } k ? -1 : k.Sound is null ? 0 : Array.IndexOf(SoundIds, k.Sound) is >= 0 and var i ? i + 1 : -1;
        set { if (!studio.IsTelling && value >= 0 && value <= SoundIds.Length) EditKind("Change its sound", k => k with { Sound = value == 0 ? null : SoundIds[value - 1] }); }
    }
    public bool KindReturns { get => Kind?.Returns == true; set => EditKind("Change whether it comes back", k => k with { Returns = value }); }

    // Fighting
    public int? KindStrength
    {
        get => Kind?.Strength;
        set { if (value is { } v) EditKind("Change how many hits beat it", k => k with { Strength = Math.Clamp(v, 0, ObjectKind.MostStrength) }, "kind-strength"); }
    }
    public bool KindBeatable => Kind is { Strength: > 0 };
    public bool NoAttack => KindBeatable && studio.Project.Attack is null && !(Kind!.CanBeJumpedOn && studio.Project.Rooms.Values.Any(r => r.Side));
    public void AddAttack() { if (NoAttack) studio.Edit("Give the player an attack", p => ReadyKind.TurnOnAttack(p, AttackWay.Swing)); }
    private Kept _leaves, _shots;
    private string[] LeavesIds => studio.IsOpen ? [.. studio.Project.Objects.Keys.Where(k => k != KindId)] : [];
    public IReadOnlyList<string> LeavesNames => _leaves.Of(["Nothing", .. LeavesIds.Select(id => studio.Project.Objects[id].Name)]);
    public int KindLeaves
    {
        get => Kind is not { } k ? -1 : k.Leaves is null ? 0 : Array.IndexOf(LeavesIds, k.Leaves) is >= 0 and var i ? i + 1 : -1;
        set { if (!studio.IsTelling && value >= 0 && value <= LeavesIds.Length) EditKind("Change what it leaves", k => k with { Leaves = value == 0 ? null : LeavesIds[value - 1] }); }
    }
    public int KindBeatenSound
    {
        get => Kind is not { } k ? -1 : k.BeatenSound is null ? 0 : Array.IndexOf(SoundIds, k.BeatenSound) is >= 0 and var i ? i + 1 : -1;
        set { if (!studio.IsTelling && value >= 0 && value <= SoundIds.Length) EditKind("Change its sound when beaten", k => k with { BeatenSound = value == 0 ? null : SoundIds[value - 1] }); }
    }
    public bool KindStaysBeaten { get => Kind?.StaysBeaten == true; set => EditKind("Change whether it comes back", k => k with { StaysBeaten = value }); }
    private string[] ShotIds => studio.IsOpen ? [.. studio.Project.Sprites.Keys] : [];
    public IReadOnlyList<string> ShotNames => _shots.Of(["Nothing", .. ShotIds]);
    public int KindShot
    {
        get => Kind is not { } k ? -1 : k.Shot is null ? 0 : Array.IndexOf(ShotIds, k.Shot) is >= 0 and var i ? i + 1 : -1;
        set
        {
            if (studio.IsTelling || value < 0 || value > ShotIds.Length || value == KindShot || KindId is not { } id) return;
            string? shot = value == 0 ? null : ShotIds[value - 1];
            bool hadHealth = studio.Project.Health is not null;
            studio.Edit("Change what it shoots", p => (shot is null ? p : ProjectEdit.TurnOnHealth(p)) is var q
                ? q with { Objects = q.Objects.SetItem(id, q.Objects[id] with { Shot = shot, Pushable = q.Objects[id].Pushable && shot is null }) } : p);
            if (!hadHealth && studio.Project.Health is not null) studio.Shell.Notify("The player now has health, shown in the corner. Change it in Screens.");
        }
    }
    public bool KindShoots => Kind is { Shot: not null };
    public int KindShotSound
    {
        get => Kind is not { } k ? -1 : k.ShotSound is null ? 0 : Array.IndexOf(SoundIds, k.ShotSound) is >= 0 and var i ? i + 1 : -1;
        set { if (!studio.IsTelling && value >= 0 && value <= SoundIds.Length) EditKind("Change its sound when it shoots", k => k with { ShotSound = value == 0 ? null : SoundIds[value - 1] }); }
    }

    // The path of the one that is chosen
    [ObservableProperty] public partial int ChosenStop { get; set; } = -1;
    public int StopIndex { get => ChosenStop; set { if (!studio.IsTelling) ChosenStop = value; } }
    partial void OnChosenStopChanged(int value) { OnPropertyChanged(nameof(HasStop)); OnPropertyChanged(nameof(StopIndex)); Redraw?.Invoke(); }
    public bool HasPath => Placed is { } o && studio.Project.Objects.GetValueOrDefault(o.Kind)?.Moves is Movement.Path or Movement.Guard;
    public ImmutableArray<MapPosition> Stops => HasPath ? Placed!.Path : [];
    public bool HasStop => ChosenStop >= 0 && ChosenStop < Stops.Length;
    public bool CanAddStop => HasPath && Stops.Length < PlacedObject.MostStops;
    private Kept _stops;
    public IReadOnlyList<string> StopNames => _stops.Of(Stops.Select((s, i) => $"{i + 1}: column {s.X + 1}, row {s.Y + 1}"));
    /// <summary>The stop at a tile, if the chosen thing walks a path.</summary>
    public int StopAt(int x, int y)
    {
        for (int i = Stops.Length - 1; i >= 0; i--) if (x >= Stops[i].X && y >= Stops[i].Y && x < Stops[i].X + 2 && y < Stops[i].Y + 2) return i;
        return -1;
    }
    public void AddStop()
    {
        if (!CanAddStop) return;
        EditPlaced("Add a stop", o => ProjectEdit.AddStop(studio.Project, Room, o));
        ChosenStop = Stops.Length - 1;
    }
    public void RemoveStop()
    {
        if (Stops.IsEmpty) return;
        int stop = HasStop ? ChosenStop : Stops.Length - 1;
        ChosenStop = -1;
        EditPlaced("Remove the stop", o => o with { Path = o.Path.RemoveAt(stop) });
    }
    private void EditPlaced(string label, Func<PlacedObject, PlacedObject> edit, string? mergeKey = null)
    {
        int i = Chosen.Index;
        if (Placed is not null) EditRoom(label, r => r with { Objects = r.Objects.SetItem(i, edit(r.Objects[i])) }, mergeKey);
    }

    private void EditKind(string label, Func<ObjectKind, ObjectKind> edit, string? mergeKey = null)
    {
        if (Kind is { } k && edit(k) is var next && next != k && KindId is { } id) studio.Edit(label, p => p with { Objects = p.Objects.SetItem(id, next) }, mergeKey is null ? null : $"{mergeKey}-{id}");
    }
    public int? AreaWidth { get => AreaChosen?.Width; set => SizeArea(value, null); }
    public int? AreaHeight { get => AreaChosen?.Height; set => SizeArea(null, value); }
    private void SizeArea(int? wide, int? high)
    {
        if (AreaChosen is not { } t || wide is null && high is null) return;
        var next = t with { Width = Math.Clamp(wide ?? t.Width, 1, Room.Width - t.X), Height = Math.Clamp(high ?? t.Height, 1, Room.Height - t.Y) };
        if (next != t) EditRoom("Resize the area", r => r with { Triggers = r.Triggers.SetItem(Chosen.Index, next) }, $"area-size-{Chosen}");
    }

    /// <summary>Starts an event about whatever is chosen, which is how most puzzles begin.</summary>
    public void MakeEvent() => studio.Events.AddFor(RoomId, Placed?.Name, AreaChosen?.Name);

    // ---- Exits and the player's start

    public RoomExit? Exit => HasRoom && Chosen.Thing == Thing.Exit && Chosen.Index < Room.Exits.Length ? Room.Exits[Chosen.Index] : null;
    public bool HasExit => Exit is not null;
    public bool ShowsRoom => Chosen.Index < 0;
    public bool IsPlayerChosen => Chosen == ObjectChoice.Player;
    private Kept _otherNames;
    public IReadOnlyList<string> OtherRoomNames => _otherNames.Of(studio.IsOpen ? OtherRooms.Select(id => studio.Project.Rooms[id].Name) : []);
    private ImmutableArray<string> OtherRooms => [.. studio.Project.Rooms.Keys.Where(id => id != RoomId)];
    public int ExitRoomIndex
    {
        get => Exit is { } e ? OtherRooms.IndexOf(e.To) : -1;
        set { if (value >= 0 && Exit is { } e && OtherRooms[value] != e.To) EditExit("Change where the exit leads", x => Arrive(x with { To = OtherRooms[value] })); }
    }
    public int? ExitToX { get => Exit?.ToX; set { if (Exit is { } e && value is { } v) EditExit("Move the arrival place", x => x with { ToX = Math.Clamp(v, 0, studio.Project.Rooms[e.To].Width - 2) }, "to"); } }
    public int? ExitToY { get => Exit?.ToY; set { if (Exit is { } e && value is { } v) EditExit("Move the arrival place", x => x with { ToY = Math.Clamp(v, 0, studio.Project.Rooms[e.To].Height - 2) }, "to"); } }

    public void EditExit(string label, Func<RoomExit, RoomExit> edit, string? mergeKey = null)
    {
        int index = Chosen.Index;
        EditRoom(label, r => edit(r.Exits[index]) is var changed && changed == r.Exits[index] ? r : r with { Exits = r.Exits.SetItem(index, changed) }, mergeKey is null ? null : $"{mergeKey}{index}");
    }

    /// <summary>Picks a sensible place to stand in the new room: beside the way back, or the middle.</summary>
    private RoomExit Arrive(RoomExit exit)
    {
        var there = studio.Project.Rooms[exit.To];
        var start = ProjectEdit.StartIn(studio.Project with { Rooms = studio.Project.Rooms.SetItem(RoomId, Room with { Exits = [.. Room.Exits.Where(e => e != Exit && e.To != exit.To)] }) }, exit.To).Settings.Player;
        if (there.Exits.FirstOrDefault(e => e.To == RoomId) is { } back)
        {
            int x = back.X == 0 ? 1 : back.X + back.Width >= there.Width ? there.Width - 3 : back.X, y = back.Y == 0 ? 1 : back.Y + back.Height >= there.Height ? there.Height - 3 : back.Y;
            return exit with { ToX = x, ToY = Math.Min(y, there.Height - 2) };
        }
        return exit with { ToX = start.X, ToY = start.Y };
    }

    public void AddExit(Area area)
    {
        if (OtherRooms.IsEmpty)
        {
            studio.Shell.Notify("Add another room first, so the exit has somewhere to go.");
            return;
        }
        area = area.Within(Room.Width, Room.Height);
        if (area.Width == 0 || area.Height == 0) return;
        EditRoom("Add an exit", r => ProjectEdit.OpenWall(studio.Project, r, RoomEdit.Cells(area)) with { Exits = r.Exits.Add(Arrive(new(area.X, area.Y, area.Width, area.Height, OtherRooms[0], 1, 1))) });
        Chosen = new(Thing.Exit, Room.Exits.Length - 1);
    }

    public void OpenExitRoom() { if (Exit is { } e) Open(e.To); }

    // ---- Reference image

    public Reference? Reference => HasRoom ? Room.Reference : null;
    public bool HasReference => Reference is not null;
    public bool HasNoReference => !HasReference;
    /// <summary>Whether the reference image matters less than what is above it in the side panel.</summary>
    public bool ReferenceIsAside => !HasReference || !ShowsRoom;
    public bool ReferenceVisible { get => Reference?.Visible == true; set => EditReference("Show or hide the reference", r => r with { Visible = value }); }
    public string ReferenceButton => ReferenceVisible ? "Hide reference" : "Show reference";
    public double ReferenceOpacity { get => Reference?.Opacity ?? 0; set => EditReference("Change the reference opacity", r => r with { Opacity = Math.Clamp(Math.Round(value), 0, 100) }, "opacity"); }
    public string OpacityText => $"{ReferenceOpacity:0}%";
    /// <summary>The slider moves in equal ratios, because pictures from a camera need a very small scale and pixel art a large one.</summary>
    public double ReferenceScaleStep
    {
        get => Reference is { } r ? Math.Log2(r.Scale) : 0;
        set { if (Reference is { } now && Math.Abs(Math.Log2(now.Scale) - value) > 0.005) EditReference("Scale the reference", r => r with { Scale = Math.Clamp(Math.Round(Math.Pow(2, value), 1), 1, 1000) }, "scale"); }
    }
    public string ScaleText => Reference is { } r ? $"{r.Scale:0.#}%" : "";
    public bool ReferenceLocked { get => Reference?.Locked == true; set => EditReference("Lock the reference", r => r with { Locked = value }); }
    public bool ReferenceSnap { get => Reference?.Snap == true; set => EditReference("Snap the reference", r => r with { Snap = value }); }
    public bool ReferenceUnder { get => Reference?.Under == true; set => EditReference("Move the reference under or over", r => r with { Under = value }); }
    public double? CropLeft { get => Percent(Reference?.CropLeft); set => SetCrop(value, (r, v) => r with { CropLeft = v }); }
    public double? CropTop { get => Percent(Reference?.CropTop); set => SetCrop(value, (r, v) => r with { CropTop = v }); }
    public double? CropRight { get => Percent(Reference?.CropRight); set => SetCrop(value, (r, v) => r with { CropRight = v }); }
    public double? CropBottom { get => Percent(Reference?.CropBottom); set => SetCrop(value, (r, v) => r with { CropBottom = v }); }
    private static double? Percent(double? fraction) => fraction is { } f ? Math.Round(f * 100) : null;
    private void SetCrop(double? value, Func<Reference, double, Reference> set)
    {
        if (value is { } v) EditReference("Crop the reference", r =>
        {
            var next = set(r, Math.Clamp(v / 100, 0, 0.95));
            return next.CropLeft + next.CropRight > 0.95 || next.CropTop + next.CropBottom > 0.95 ? r : next;
        }, "crop");
    }

    public void EditReference(string label, Func<Reference, Reference> edit, string? mergeKey = null) =>
        EditRoom(label, r => r.Reference is { } now && edit(now) is var next && next != now ? r with { Reference = next } : r, mergeKey is null ? null : "reference-" + mergeKey);

    public async Task ImportReferenceAsync()
    {
        if (await studio.Shell.PickPictureAsync("Choose a reference image") is var (name, bytes)) await SetReferenceAsync(name, bytes);
    }

    public async Task SetReferenceAsync(string name, byte[] bytes)
    {
        if (!studio.Settings.ReferenceNoteSeen)
        {
            var answer = await studio.Shell.AskAsync("Before you trace", "References should be your own work, or something you have permission to adapt. The image stays in the editor and never goes into your game.", "Use this image");
            if (answer != Answer.Yes) return;
            studio.Settings.ReferenceNoteSeen = true;
            studio.Settings.Save();
        }
        if (Pictures.Normalise(bytes) is not var (data, extension, width, height))
        {
            studio.Shell.Notify("That file is not a picture GGS can read. Try a PNG or JPEG.", isError: true);
            return;
        }
        // The same picture used twice is stored once.
        string file = studio.Project.References.FirstOrDefault(r => r.Value.AsSpan().SequenceEqual(data)).Key
            ?? ProjectEdit.NewId(Path.GetFileNameWithoutExtension(name), id => studio.Project.References.ContainsKey(id + extension), "reference") + extension;
        double fit = Math.Clamp(Math.Round(100 * Math.Min(Room.Width * 8.0 / width, Room.Height * 8.0 / height), 1), 1, 1000);
        studio.Edit("Add a reference image", p => (p with { References = p.References.SetItem(file, [.. data]) }).EditRoom(RoomId, r => r with { Reference = new(file) { Scale = fit } }));
        Layer = Layer.Reference;
    }

    public void AlignReference() => EditReference("Align the reference to the grid", r => r with { X = Math.Round(r.X / 8) * 8, Y = Math.Round(r.Y / 8) * 8 });
    public void RemoveReference()
    {
        EditRoom("Remove the reference image", r => r with { Reference = null });
        if (Layer == Layer.Reference) Layer = Layer.Tiles;
    }
}
