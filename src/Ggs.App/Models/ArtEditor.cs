using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

public enum ArtTool { Pencil, Line, Rectangle, Fill, Pick, Erase }

/// <summary>The Sprites section: draws one tile or sprite frame at a time, with its palette beside it.</summary>
public sealed class ArtEditor(Studio studio) : ObservableObject
{
    public static readonly ImmutableArray<string> UsualAnimations = ["idle", "down", "up", "left", "right"];
    private Kept _sprites, _sets, _animations;
    private string? _sprite, _set;
    private int _index, _step;
    private string _animation = "idle";

    public Studio Studio => studio;
    /// <summary>Raised when the picture, its palette or its neighbours should be drawn again.</summary>
    public event Action? Changed;

    public bool IsTiles { get; private set; }
    public bool IsSprite => !IsTiles;
    public Sprite? Sprite => !IsTiles && studio.IsOpen && _sprite is not null ? studio.Project.Sprites.GetValueOrDefault(_sprite) : null;
    public Tileset? Set => IsTiles && studio.IsOpen && _set is not null ? studio.Project.Tilesets.GetValueOrDefault(_set) : null;
    public string Id => (IsTiles ? _set : _sprite) ?? "";
    public bool HasArt => Sprite is not null || Set is not null;

    public void Refresh()
    {
        if (studio.IsOpen)
        {
            if (_sprite is null || !studio.Project.Sprites.ContainsKey(_sprite)) (_sprite, _index) = (studio.Project.Settings.Player.Sprite, IsTiles ? _index : 0);
            if (_set is null || !studio.Project.Tilesets.ContainsKey(_set)) (_set, _index) = (studio.Project.Tilesets.Keys.First(), IsTiles ? 0 : _index);
            _index = Math.Clamp(_index, 0, Math.Max(0, Count - 1));
            _step = Math.Clamp(_step, 0, Math.Max(0, Steps.Length - 1));
        }
        studio.Tell(() => OnPropertyChanged(string.Empty));
        Changed?.Invoke();
    }

    /// <summary>Only the pictures, for use while something is being drawn.</summary>
    public void Draw() => Changed?.Invoke();

    // ---- What is open

    private string[] SpriteIds => studio.IsOpen ? [.. studio.Project.Sprites.Keys] : [];
    private string[] SetIds => studio.IsOpen ? [.. studio.Project.Tilesets.Keys] : [];
    public IReadOnlyList<string> SpriteNames => _sprites.Of(SpriteIds);
    public IReadOnlyList<string> SetNames => _sets.Of(SetIds);
    public int SpriteIndex { get => IsTiles ? -1 : Array.IndexOf(SpriteIds, _sprite); set { if (value >= 0 && value < SpriteIds.Length && value != SpriteIndex) Open(SpriteIds[value], false); } }
    public int SetIndex { get => IsTiles ? Array.IndexOf(SetIds, _set) : -1; set { if (value >= 0 && value < SetIds.Length && value != SetIndex) Open(SetIds[value], true); } }

    public void Open(string id, bool tiles, int index = 0)
    {
        if (IsTiles == tiles && Id == id && index == _index) return;
        IsTiles = tiles;
        if (tiles) _set = id; else { _sprite = id; _animation = Sprite!.Animations.Keys.OrderBy(k => UsualAnimations.IndexOf(k) is var i and >= 0 ? i : 99).FirstOrDefault("idle"); }
        (_index, _step) = (index, 0);
        Refresh();
        studio.Touch();
    }

    /// <summary>The frame or tile on the canvas.</summary>
    public int Index { get => _index; set { if (value < 0 || value >= Count || value == _index) return; studio.Session!.EndGroup(); _index = value; Refresh(); } }
    public int Count => Sprite?.Frames.Length ?? Set?.Tiles.Length ?? 0;
    public int Width => IsTiles ? 8 : Sprite?.FrameWidth ?? 16;
    public int Height => IsTiles ? 8 : Sprite?.FrameHeight ?? 16;
    public ImmutableArray<byte> Pixels => PixelsOf(_index);
    public ImmutableArray<byte> PixelsOf(int index) => Sprite is { } s ? s.Frames[index] : Set is { } t ? t.Tiles[index].Pixels : [.. new byte[Width * Height]];
    public string CountText => (IsTiles ? $"Tile {_index} of {Count}" : $"Frame {_index + 1} of {Count}") + PreviousText;

    // ---- The picture before this one

    /// <summary>Whether the picture that comes before this one shows through, to draw the next step of a movement.</summary>
    public bool SeesPrevious
    {
        get => studio.Settings.SeePrevious;
        set { if (value == SeesPrevious) return; studio.Settings.SeePrevious = value; studio.Settings.Save(); Refresh(); }
    }

    /// <summary>
    /// What the player sees just before this picture: the step before it in the animation, the last one before the first.
    /// A frame that is in no step of the chosen animation follows the frame before it. Null when nothing comes before.
    /// </summary>
    public Cell? Previous
    {
        get
        {
            if (Set is { } set)
            {
                int first = Enumerable.Range(0, set.Tiles.Length).FirstOrDefault(i => set.Tiles[i].Frames > 1 && _index >= i && _index < i + set.Tiles[i].Frames, -1);
                return first < 0 ? null : new(_index > first ? _index - 1 : first + set.Tiles[first].Frames - 1);
            }
            if (Sprite is null) return null;
            var steps = Steps;
            int at = _step < steps.Length && steps[_step].Index == _index ? _step : steps.IndexOf(steps.FirstOrDefault(c => c.Index == _index, new(-1)));
            for (int back = 1; at >= 0 && back < steps.Length; back++)
            {
                // The canvas shows a mirrored step as it was drawn, so the one before it is turned the same way.
                var (now, before) = (steps[at], steps[(at - back + steps.Length) % steps.Length]);
                if (before.Index != _index) return new(before.Index, now.FlipX != before.FlipX, now.FlipY != before.FlipY);
            }
            return at < 0 && _index > 0 ? new(_index - 1) : null;
        }
    }
    public ImmutableArray<byte> PreviousPixels => Previous is { } c ? c is { FlipX: false, FlipY: false } ? PixelsOf(c.Index) : TileConverter.Flip(PixelsOf(c.Index), Width, c.FlipX, c.FlipY) : [];
    private string PreviousText => !SeesPrevious ? "" : Previous is { } c ? $", with {(IsTiles ? $"tile {c.Index}" : $"frame {c.Index + 1}")} behind it" : ", with nothing before it";

    // ---- Drawing

    public ArtTool Tool { get; set { field = value; Refresh(); } }
    public byte Colour { get; set { field = (byte)Math.Clamp((int)value, 0, 15); if (Tool is ArtTool.Erase or ArtTool.Pick) Tool = ArtTool.Pencil; Refresh(); } } = 1;

    public bool IsPencil { get => Tool == ArtTool.Pencil; set { if (value) Tool = ArtTool.Pencil; } }
    public bool IsLine { get => Tool == ArtTool.Line; set { if (value) Tool = ArtTool.Line; } }
    public bool IsRectangle { get => Tool == ArtTool.Rectangle; set { if (value) Tool = ArtTool.Rectangle; } }
    public bool IsFill { get => Tool == ArtTool.Fill; set { if (value) Tool = ArtTool.Fill; } }
    public bool IsPick { get => Tool == ArtTool.Pick; set { if (value) Tool = ArtTool.Pick; } }
    public bool IsErase { get => Tool == ArtTool.Erase; set { if (value) Tool = ArtTool.Erase; } }

    public void Edit(string label, Func<ImmutableArray<byte>, int, ImmutableArray<byte>> edit, string? mergeKey = null)
    {
        if (!HasArt) return;
        var now = Pixels;
        var next = edit(now, Width);
        if (next == now) return;
        int i = _index;
        studio.Edit(label, p => IsTiles ? p.EditTile(_set!, i, t => t with { Pixels = next }) : p.EditSprite(_sprite!, s => s with { Frames = s.Frames.SetItem(i, next) }), mergeKey);
    }

    public void Flip(bool across) => Edit("Flip the picture", (p, w) => TileConverter.Flip(p, w, across, !across));
    public void Shift(int dx, int dy) => Edit("Move the picture", (p, w) => ArtEdit.Shift(p, w, dx, dy), "shift");
    public void Clear() => Edit("Clear the picture", (p, _) => p.All(v => v == 0) ? p : [.. new byte[p.Length]]);

    // ---- Frames and tiles

    /// <param name="copy">Starts from the one on the canvas instead of a blank one.</param>
    public void Add(bool copy)
    {
        if (!HasArt) return;
        ImmutableArray<byte> pixels = copy ? Pixels : [.. new byte[Width * Height]];
        if (IsTiles)
        {
            bool solid = copy && Set!.Tiles[_index].Solid;
            studio.Edit(copy ? "Copy the tile" : "Draw a new tile", p => p.EditTileset(_set!, t => t with { Tiles = t.Tiles.Add(new(null, solid, pixels)) }));
        }
        else studio.Edit(copy ? "Copy the frame" : "Add a frame", p => p.EditSprite(_sprite!, s => s with { Frames = s.Frames.Add(pixels) }));
        Index = Count - 1;
    }

    public bool CanRemove => Count > 1;
    public async Task RemoveAsync()
    {
        if (!CanRemove) return;
        int i = _index;
        if (!IsTiles) { studio.Edit("Delete the frame", p => ArtEdit.RemoveFrame(p, _sprite!, i)); return; }
        int uses = ArtEdit.CountUses(studio.Project, _set!, i);
        if (uses > 0)
        {
            var answer = await studio.Shell.AskAsync("Delete this tile?", $"Rooms and events use it in {uses:N0} {(uses == 1 ? "place" : "places")}. Those will show the first tile instead. You can undo this.", "Delete", "See where", danger: true);
            if (answer == Answer.No) await ShowTileUsesAsync();
            if (answer != Answer.Yes) return;
        }
        studio.Edit("Delete the tile", p => ArtEdit.RemoveTile(p, _set!, i));
    }

    public string TileName => Set?.Tiles[_index].Name ?? "";
    public void RenameTile(string typed)
    {
        if (Set is not { } set || typed.Trim() == TileName) return;
        int i = _index;
        string? name = string.IsNullOrWhiteSpace(typed) ? null : ProjectEdit.NewId(typed, id => set.Tiles.Where((_, j) => j != i).Any(t => t.Name == id), "tile");
        studio.Edit("Rename the tile", p => ArtEdit.RenameTile(p, _set!, i, name));
    }
    public bool TileSolid { get => Set?.Tiles[_index].Solid == true; set { int i = _index; if (Set is not null && value != TileSolid) studio.Edit("Change what blocks the player", p => p.EditTile(_set!, i, t => t with { Solid = value })); } }

    /// <summary>Ledges mean something only where a room is seen from the side.</summary>
    public bool CanBeLedge => Set is not null && !TileSolid && (TileLedge || studio.Project.Rooms.Values.Any(r => r.Side));
    public bool TileLedge { get => Set?.Tiles[_index].Ledge == true; set { int i = _index; if (Set is not null && value != TileLedge) studio.Edit("Change whether it is a ledge", p => p.EditTile(_set!, i, t => t with { Ledge = value })); } }

    // ---- Tiles that move

    /// <summary>How many pictures the tile moves through, and where the one on the canvas comes from when it is one of them.</summary>
    public int PictureCount => Set?.Tiles[_index].Frames ?? 1;
    public bool IsMoving => PictureCount > 1;
    public bool CanAddPicture => Set is { } set && PictureCount < Tile.MostFrames && (IsMoving || set.Tiles.Count(t => t.Frames > 1) < Tile.MostMoving);
    public string MovingText => !IsMoving ? "Add a picture to make this tile move, as water or a lamp does."
        : $"Moves through {PictureCount} pictures: tiles {_index} to {_index + PictureCount - 1}. Choose each one to draw it. Rooms use tile {_index}, and it moves everywhere at once.";
    public static IReadOnlyList<string> PaceNames { get; } = ["Slow", "Normal", "Fast"];
    public int TilePace { get => (int)(Set?.Tiles[_index].Pace ?? Pace.Normal); set { int i = _index; if (Set is not null && value is >= 0 and <= 2 && value != TilePace) studio.Edit("Change how fast the tile moves", p => p.EditTile(_set!, i, t => t with { Pace = (Pace)value })); } }
    public void AddPicture()
    {
        if (!CanAddPicture) return;
        int i = _index;
        studio.Edit("Add a picture to the tile", p => ArtEdit.AddPicture(p, _set!, i));
    }
    public void RemovePicture()
    {
        if (!IsMoving) return;
        int i = _index, last = _index + PictureCount - 1;
        // Rooms may also use that picture as a tile of its own, and then it stays.
        studio.Edit("Remove a picture from the tile", p => ArtEdit.CountUses(p, _set!, last) == 0 && p.Tilesets[_set!].Tiles[last].Name is null ? ArtEdit.RemoveTile(p, _set!, last) : p.EditTile(_set!, i, t => t with { Frames = t.Frames - 1 }));
    }

    // ---- Animations

    private string[] AnimationIds => Sprite is { } s ? [.. UsualAnimations.Union(s.Animations.Keys)] : [];
    public IReadOnlyList<string> AnimationNames => _animations.Of(AnimationIds.Select(a => Sprite!.Animations.TryGetValue(a, out var cells) ? $"{a} ({cells.Length})" : $"{a} (not used)"));
    public int AnimationIndex { get => Array.IndexOf(AnimationIds, _animation); set { if (value < 0 || value >= AnimationIds.Length || AnimationIds[value] == _animation) return; (_animation, _step) = (AnimationIds[value], 0); Refresh(); } }
    public ImmutableArray<Cell> Steps => Sprite?.Animations.GetValueOrDefault(_animation) is { IsDefault: false } cells ? cells : [];
    public int Step { get => _step; set { if (value < 0 || value >= Steps.Length) return; _step = value; if (Steps[value].Index != _index) Index = Steps[value].Index; else Refresh(); } }
    public bool HasSteps => !Steps.IsEmpty;
    public string AnimationNote => IsPlayer ? "The player walks with the first two steps of down, up, left and right." : "Rooms play \"idle\" for objects. Without it, the first animation is used.";
    private bool IsPlayer => studio.IsOpen && studio.Project.Settings.Player.Sprite == _sprite;

    private void EditSteps(string label, Func<ImmutableArray<Cell>, ImmutableArray<Cell>> edit)
    {
        if (Sprite is null) return;
        var next = edit(Steps);
        studio.Edit(label, p => p.EditSprite(_sprite!, s => s with { Animations = next.IsEmpty ? s.Animations.Remove(_animation) : s.Animations.SetItem(_animation, next) }));
    }
    public void AddStep() { int i = _index; EditSteps("Add a step", s => s.Add(new(i))); _step = Steps.Length - 1; Refresh(); }
    public void RemoveStep() { if (HasSteps) EditSteps("Remove the step", s => s.RemoveAt(_step)); }
    public void MirrorStep() { if (HasSteps) EditSteps("Mirror the step", s => s.SetItem(_step, s[_step] with { FlipX = !s[_step].FlipX })); }

    // ---- Colours

    public string PaletteId => Sprite?.Palette ?? Set?.Palette ?? "";
    public Palette? Palette => studio.IsOpen ? studio.Project.Palettes.GetValueOrDefault(PaletteId) : null;
    public string PaletteNote
    {
        get
        {
            if (Palette is null) return "";
            var p = studio.Project;
            string[] users = [.. p.Sprites.Where(s => s.Value.Palette == PaletteId).Select(s => s.Key), .. p.Tilesets.Where(t => t.Value.Palette == PaletteId).Select(t => t.Key)];
            string shared = users.Length > 1 ? $"Shared by {string.Join(", ", users.Take(4))}{(users.Length > 4 ? $" and {users.Length - 4} more" : "")}." : "";
            return Colour == 0 && !IsTiles ? $"Entry 0 is see-through in sprites. {shared}" : shared;
        }
    }
    private Rgb this[Target t] => Palette is { } p ? p.For(t)[Colour] : default;
    public int GearRed { get => this[Target.GameGear].R / 17; set => SetColour(Target.GameGear, c => c with { R = (byte)(value * 17) }); }
    public int GearGreen { get => this[Target.GameGear].G / 17; set => SetColour(Target.GameGear, c => c with { G = (byte)(value * 17) }); }
    public int GearBlue { get => this[Target.GameGear].B / 17; set => SetColour(Target.GameGear, c => c with { B = (byte)(value * 17) }); }
    public int MasterRed { get => this[Target.MasterSystem].R / 85; set => SetColour(Target.MasterSystem, c => c with { R = (byte)(value * 85) }); }
    public int MasterGreen { get => this[Target.MasterSystem].G / 85; set => SetColour(Target.MasterSystem, c => c with { G = (byte)(value * 85) }); }
    public int MasterBlue { get => this[Target.MasterSystem].B / 85; set => SetColour(Target.MasterSystem, c => c with { B = (byte)(value * 85) }); }

    public string GearText => $"Red {GearRed}, green {GearGreen}, blue {GearBlue}";
    public string MasterText => $"Red {MasterRed}, green {MasterGreen}, blue {MasterBlue}";
    public Rgb ColourOn(Target target) => this[target];
    public void SetColour(Target target, Rgb to) => SetColour(target, _ => to);
    /// <summary>Every colour of the console as a grid, or a slider for each part of a colour.</summary>
    public bool ColourSliders
    {
        get => studio.Settings.ColourSliders;
        set { if (value == ColourSliders) return; studio.Settings.ColourSliders = value; studio.Settings.Save(); Refresh(); }
    }
    public bool ColourGrids { get => !ColourSliders; set { if (value) ColourSliders = false; } }

    private void SetColour(Target target, Func<Rgb, Rgb> edit)
    {
        if (Palette is not { } palette) return;
        var next = edit(palette.For(target)[Colour]);
        if (next == palette.For(target)[Colour]) return;
        string id = PaletteId;
        int i = Colour;
        studio.Edit("Change a colour", p => p with { Palettes = p.Palettes.SetItem(id, target == Target.GameGear ? palette with { GameGear = palette.GameGear.SetItem(i, next) } : palette with { MasterSystem = palette.MasterSystem.SetItem(i, next) }) }, $"colour-{id}-{i}-{target}");
    }
    /// <summary>Gives the Master System the closest colour it has to the Game Gear's.</summary>
    public void MatchMasterSystem() => SetColour(Target.MasterSystem, _ => HardwareProfile.MasterSystem.Nearest(this[Target.GameGear]));

    // ---- Sets and sprites

    public void NewSprite()
    {
        string id = "";
        studio.Edit("Add a sprite", p => { (p, id) = ArtEdit.AddSprite(p, "sprite"); return p; });
        Open(id, false);
    }

    public void NewTileset()
    {
        string id = "";
        studio.Edit("Add a set of tiles", p => { (p, id) = ArtEdit.AddTileset(p, "tiles", p.Palettes[p.Tilesets[_set!].Palette]); return p; });
        Open(id, true);
    }

    /// <summary>What the set or sprite is called everywhere: in lists, in scripts and as a file. Scripts are the user's own, so they are only pointed at.</summary>
    public void Rename(string typed)
    {
        typed = typed.Trim();
        if (!studio.IsOpen || typed.Length == 0 || typed == Id) return;
        var (id, tiles) = (Id, IsTiles);
        (Project Project, string Id) Renamed(Project p) => tiles ? ArtEdit.RenameTileset(p, id, typed) : ArtEdit.RenameSprite(p, id, typed);
        string now = Renamed(studio.Project).Id;
        if (now == id) return;
        var scripts = tiles ? ArtEdit.ScriptsNaming(studio.Project, id) : [];
        // It is known by its new name before anything is drawn again.
        if (tiles) _set = now; else _sprite = now;
        studio.Edit(tiles ? "Rename the set of tiles" : "Rename the sprite", p => Renamed(p).Project);
        if (!scripts.IsEmpty) studio.Shell.Notify($"The code in {string.Join(", ", scripts.Select(s => s + ".c"))} uses names that begin with {Shout(id)}. Change them to {Shout(now)}, or the game will not build.");
        static string Shout(string name) => $"TILE_{name.ToUpperInvariant().Replace('-', '_')}_";
    }

    public Task ShowUsesAsync() => HasArt ? studio.ShowUsesAsync(IsTiles ? Sought.Tileset : Sought.Sprite, Id) : Task.CompletedTask;
    public Task ShowTileUsesAsync() => Set is null ? Task.CompletedTask : studio.ShowUsesAsync(Sought.Tile, _set!, _index);
    public string DeleteText => IsTiles ? "Delete this set" : "Delete this sprite";
    public async Task DeleteArtAsync()
    {
        var p = studio.Project;
        string id = Id;
        string? user = IsTiles ? p.Rooms.Values.FirstOrDefault(r => r.Tileset == id)?.Name : ArtEdit.UserOf(p, id);
        if (user is not null) { studio.Shell.Notify($"\"{id}\" is used by {user}, so it cannot be deleted yet.", offer: new("See where", () => _ = ShowUsesAsync())); return; }
        if (await studio.Shell.AskAsync($"Delete {id}?", "You can undo this.", "Delete", danger: true) != Answer.Yes) return;
        string palette = PaletteId;
        studio.Edit(IsTiles ? "Delete the set of tiles" : "Delete the sprite", q =>
        {
            q = IsTiles ? q with { Tilesets = q.Tilesets.Remove(id) } : q with { Sprites = q.Sprites.Remove(id) };
            bool used = q.Sprites.Values.Any(s => s.Palette == palette) || q.Tilesets.Values.Any(t => t.Palette == palette);
            return used ? q : q with { Palettes = q.Palettes.Remove(palette) };
        });
    }

    public async Task ImportAsync()
    {
        if (await studio.Shell.PickPictureAsync("Choose a picture") is not var (name, bytes)) return;
        if (Pictures.Read(bytes) is not { } picture) { studio.Shell.Notify($"\"{name}\" is not a picture GGS can read.", isError: true); return; }
        await studio.Shell.ShowDialogAsync(new ImportDialog(studio, Path.GetFileNameWithoutExtension(name), picture, IsTiles));
    }
}

/// <summary>Shows what a picture becomes before anything is added to the project.</summary>
public sealed partial class ImportDialog : DialogModel
{
    private readonly Studio _studio;
    private readonly string _name;
    private readonly SourcePicture _picture;
    private int _request;

    public ImportDialog(Studio studio, string name, SourcePicture picture, bool tiles) : base("Import a picture")
    {
        (_studio, _name, _picture) = (studio, name, picture);
        Width = Math.Min(picture.Width, 256);
        Use = tiles ? 0 : 2;
        _ = ReduceAsync();
    }

    public string[] Uses { get; } = ["Tiles for the set that is open, in its colours", "A new set of tiles, in the picture's colours", "A sprite, in the sprite colours"];
    [ObservableProperty] public partial int Use { get; set; }
    [ObservableProperty] public partial int? Width { get; set; }
    [ObservableProperty] public partial bool Mix { get; set; }
    [ObservableProperty] public partial ReducedPicture? Result { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "Working out the colours";
    [ObservableProperty] public partial bool CanAdd { get; private set; }
    public SourcePicture Source => _picture;
    public Target Target => _studio.Target;
    private string SetId => _studio.Art.Set is not null ? _studio.Art.Id : _studio.Rooms.Room.Tileset;

    partial void OnUseChanged(int value) => _ = ReduceAsync();
    partial void OnWidthChanged(int? value) => _ = ReduceAsync();
    partial void OnMixChanged(bool value) => _ = ReduceAsync();

    private async Task ReduceAsync()
    {
        if (Width is not { } width) return;
        int mine = ++_request;
        CanAdd = false;
        var p = _studio.Project;
        var (use, mix, set) = (Use, Mix, SetId);
        var palette = use switch { 0 => p.Palettes[p.Tilesets[set].Palette], 1 => null, _ => p.Palettes[p.Sprites[p.Settings.Player.Sprite].Palette] };
        var (result, count, all) = await Task.Run(() =>
        {
            var r = PictureImport.Reduce(_picture, width, palette, use == 2, mix, use == 2 ? 16 : 8);
            var (added, total) = use == 2 ? ([], 0) : PictureImport.NewTiles(r, use == 0 ? p.Tilesets[set].Tiles : []);
            return (r, use == 2 ? PictureImport.Frames(r).Length : added.Length, total);
        });
        if (mine != _request) return; // a newer choice is on its way
        Result = result;
        int have = use == 0 ? p.Tilesets[set].Tiles.Length : 0;
        string colours = $"{result.ColoursBefore:N0} colours become {result.ColoursAfter}.";
        bool fits = use == 2 ? count is > 0 and <= HardwareProfile.SpriteTiles / 4 : have + count <= HardwareProfile.BackgroundTiles;
        Summary = use == 2
            ? $"{colours} {count} {(count == 1 ? "frame" : "frames")} of 16x16.{(count == 0 ? " There is nothing to add." : fits ? "" : $" At most {HardwareProfile.SpriteTiles / 4} fit.")}"
            : $"{colours} {all:N0} tiles, of which {count:N0} are new. Repeated and mirrored ones are only kept once.{(fits ? "" : $" At most {HardwareProfile.BackgroundTiles} fit in a set, so make the picture smaller.")}";
        CanAdd = fits && count > 0;
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void Add()
    {
        if (!CanAdd || Result is not { } r) return;
        var (use, set) = (Use, SetId);
        string id = set;
        int first = 0;
        _studio.Edit("Import a picture", p =>
        {
            switch (use)
            {
                case 0:
                    first = p.Tilesets[set].Tiles.Length;
                    return p.EditTileset(set, t => t with { Tiles = t.Tiles.AddRange(PictureImport.NewTiles(r, t.Tiles).Added) });
                case 1: (p, id) = ArtEdit.AddTileset(p, _name, r.Palette, PictureImport.NewTiles(r, []).Added); return p;
                default: (p, id) = ArtEdit.AddSprite(p, _name, PictureImport.Frames(r)); return p;
            }
        });
        Finish(null);
        _studio.Section = Section.Sprites;
        _studio.Art.Open(id, use != 2, first);
    }
}
