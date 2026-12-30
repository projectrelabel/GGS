using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

public enum Tool { Select, Paint, Fill, Rectangle, Erase }
public enum Layer { Objects, Tiles, Collision, Reference }

/// <summary>What is chosen on the Objects layer: an exit by its place in the list, or the player's start.</summary>
public readonly record struct ObjectChoice(int Index)
{
    public static readonly ObjectChoice None = new(-1), Player = new(-2);
    public bool IsExit => Index >= 0;
}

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
    [ObservableProperty] public partial bool ShowGrid { get; set; } = true;

    public bool IsSelect { get => Tool == Tool.Select; set { if (value) Tool = Tool.Select; } }
    public bool IsPaint { get => Tool == Tool.Paint; set { if (value) Tool = Tool.Paint; } }
    public bool IsFill { get => Tool == Tool.Fill; set { if (value) Tool = Tool.Fill; } }
    public bool IsRectangle { get => Tool == Tool.Rectangle; set { if (value) Tool = Tool.Rectangle; } }
    public bool IsErase { get => Tool == Tool.Erase; set { if (value) Tool = Tool.Erase; } }
    public bool IsCollision { get => Layer == Layer.Collision; set => Layer = value ? Layer.Collision : Layer.Tiles; }
    public bool IsTiles => Layer == Layer.Tiles;
    public bool ShowObjects => Layer == Layer.Objects;
    public int LayerIndex { get => (int)Layer; set { if (value >= 0) Layer = (Layer)value; } }

    public string Hint => Layer switch
    {
        Layer.Objects => "Drag to move the player or an exit. Drag on empty floor to draw a new exit.",
        Layer.Collision => "Paint where the player cannot walk. Erase to open a way through.",
        Layer.Reference => "Drag the picture to line it up. It never goes into your game.",
        _ => "",
    };

    partial void OnToolChanged(Tool value) { if (value is Tool.Erase or Tool.Select) Stamp = null; Redraw?.Invoke(); }
    partial void OnLayerChanged(Layer value) { Stamp = null; Selection = null; if (value != Layer.Objects) Chosen = ObjectChoice.None; Redraw?.Invoke(); }
    partial void OnSelectionChanged(Area? value) { studio.RefreshCommands(); Redraw?.Invoke(); }
    partial void OnStampChanged(Stamp? value) => Redraw?.Invoke();
    partial void OnBrushChanged(Cell value) { Stamp = null; Redraw?.Invoke(); }
    partial void OnShowGridChanged(bool value) => Redraw?.Invoke();
    partial void OnChosenChanged(ObjectChoice value) { OnPropertyChanged(string.Empty); Redraw?.Invoke(); }

    // ---- Rooms

    public ImmutableArray<string> RoomIds => studio.IsOpen ? [.. studio.Project.Rooms.Keys] : [];

    public void Open(string id)
    {
        bool same = id == RoomId;
        RoomId = id;
        if (!same) (Selection, Chosen) = (null, ObjectChoice.None);
        ShowMap = false;
        studio.Section = Section.Rooms;
        RefreshAll();
        studio.Touch();
    }

    public void RefreshAll()
    {
        if (studio.IsOpen && !studio.Project.Rooms.ContainsKey(RoomId)) RoomId = studio.Project.Settings.Player.Room;
        if (HasRoom && Chosen.IsExit && Chosen.Index >= Room.Exits.Length) Chosen = ObjectChoice.None;
        if (HasRoom && Brush.Index >= Tileset.Tiles.Length) Brush = default;
        OnPropertyChanged(string.Empty);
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
            var tile = Tileset.Tiles[Brush.Index];
            string name = tile.Name is { } n ? char.ToUpperInvariant(n[0]) + n[1..].Replace('-', ' ') : $"Tile {Brush.Index}";
            string flip = (Brush.FlipX, Brush.FlipY) switch { (true, true) => ", flipped both ways", (true, _) => ", flipped across", (_, true) => ", flipped down", _ => "" };
            return $"{name}, {(tile.Solid ? "solid" : "open")}{flip}";
        }
    }

    public void FlipBrush(bool across)
    {
        if (Stamp is { } stamp) Stamp = RoomEdit.Flip(stamp, across);
        else Brush = across ? Brush with { FlipX = !Brush.FlipX } : Brush with { FlipY = !Brush.FlipY };
    }

    public void CopySelection()
    {
        if (Selection is { } area) Stamp = null;
        else return;
        _copied = RoomEdit.Copy(Room, area);
        studio.Shell.Notify("Copied. Paste it here or in another room.");
    }
    private Stamp? _copied;

    /// <summary>A copied block of tiles becomes the brush; otherwise a picture becomes the reference image.</summary>
    public async Task PasteAsync()
    {
        if (await studio.Shell.ReadClipboardPictureAsync() is { } picture) await SetReferenceAsync("pasted", picture);
        else if (_copied is { } copied) (Layer, Tool, Stamp) = (Layer.Tiles, Tool.Paint, copied);
        else studio.Shell.Notify("There is nothing to paste. Copy a selection or a picture first.");
    }

    public void DeleteChosen()
    {
        if (Layer == Layer.Objects && Chosen.IsExit)
        {
            int index = Chosen.Index;
            Chosen = ObjectChoice.None;
            EditRoom("Delete the exit", r => r with { Exits = r.Exits.RemoveAt(index) });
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
                tool == Tool.Erase ? RoomEdit.Paint(r, cells, default)
                : Stamp is { } stamp ? RoomEdit.PaintPattern(r, cells, stamp, originX, originY)
                : RoomEdit.Paint(r, cells, Brush));
    }

    public void PlaceStamp(int x, int y)
    {
        if (Stamp is { } stamp) EditRoom("Place a stamp", r => RoomEdit.Paste(r, stamp, x, y));
    }

    // ---- Exits and the player's start

    public RoomExit? Exit => HasRoom && Chosen.IsExit && Chosen.Index < Room.Exits.Length ? Room.Exits[Chosen.Index] : null;
    public bool HasExit => Exit is not null;
    public bool HasNoExit => !HasExit;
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
        Chosen = new(Room.Exits.Length - 1);
    }

    public void OpenExitRoom() { if (Exit is { } e) Open(e.To); }

    // ---- Reference image

    public Reference? Reference => HasRoom ? Room.Reference : null;
    public bool HasReference => Reference is not null;
    public bool HasNoReference => !HasReference;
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
