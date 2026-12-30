using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ggs.App.Services;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>The window that turns screenshots of a game into a title screen, rooms, tiles and sprites. It stays open while you work through them.</summary>
public sealed partial class PortTool : ObservableObject
{
    private const int Title = 0, RoomUse = 1, TilesUse = 2, SpriteUse = 3;
    /// <summary>Tiles left free for letters of words that are written later.</summary>
    private const int Spare = 10;
    private readonly Studio _studio;
    private CancellationTokenSource? _work;
    private PortedPicture? _ported;
    private ReducedPicture? _cut;
    private ImmutableArray<Tile>? _madeFor;
    private bool _setting, _ownLimit;

    public PortTool(Studio studio)
    {
        _studio = studio;
        Console = studio.Target == Target.GameGear ? 0 : 1;
        Size = Console == 0 ? 0 : 2;
        Refresh();
    }

    public event Action? Redraw;

    // ---- The picture

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPicture))] public partial SourcePicture? Source { get; private set; }
    [ObservableProperty] public partial string Name { get; set; } = "";
    /// <summary>The part of the picture that is used.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PartText))] public partial Area Part { get; set; }
    public bool HasPicture => Source is not null;
    public string PartText => HasPicture ? $"{Part.Width} x {Part.Height} marked" : "";

    [RelayCommand]
    private async Task OpenAsync() { if (await _studio.Shell.PickPictureAsync("Choose a screenshot") is var (name, bytes)) Load(name, bytes); }

    [RelayCommand]
    public async Task PasteAsync()
    {
        if (await _studio.Shell.ReadClipboardPictureAsync() is { } bytes) Load("Screenshot", bytes);
        else Say("There is no picture to paste. Copy a screenshot first.", isError: true);
    }

    public void Load(string name, byte[] bytes)
    {
        if (Pictures.Read(bytes) is not { } picture) { Say($"\"{name}\" is not a picture GGS can read. Try a PNG or JPEG.", isError: true); return; }
        _setting = true;
        (Source, Name, Part, FindPixels) = (picture, Path.GetFileNameWithoutExtension(name), Porting.Trim(picture), true);
        _setting = false;
        Say("");
        _ = WorkAsync();
    }

    [RelayCommand] private void WholePicture() { if (Source is { } s) Part = new(0, 0, s.Width, s.Height); }

    // ---- The choices

    public string[] Uses { get; } = ["The title screen", "A room", "Tiles only", "A sprite"];
    public string[] Sizes { get; } = ["One Game Gear screen, all of it", "One Game Gear screen, filled", "One Master System screen, all of it", "Its own size, in a room that scrolls"];
    public string[] Lights { get; } = ["Even it out if needed", "Even it out", "Leave it"];
    public string[] ColourCounts { get; } = ["Find how many", .. Enumerable.Range(2, 15).Select(n => $"{n} colours")];
    public string[] Consoles { get; } = ["Game Gear", "Master System"];
    /// <summary>Null stands for a new set.</summary>
    private List<string?> _sets = [null];
    [ObservableProperty] public partial IReadOnlyList<string> Sets { get; private set; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSprite), nameof(IsBackground))] public partial int Use { get; set; }
    [ObservableProperty] public partial int Size { get; set; }
    [ObservableProperty] public partial int Set { get; set; }
    [ObservableProperty] public partial bool FindPixels { get; set; } = true;
    [ObservableProperty] public partial double? PixelSize { get; set; } = 1;
    [ObservableProperty] public partial int Light { get; set; }
    [ObservableProperty] public partial int Colours { get; set; }
    [ObservableProperty] public partial int? MostTiles { get; set; }
    [ObservableProperty] public partial bool OneFrame { get; set; } = true;
    /// <summary>Which console the result is shown on.</summary>
    [ObservableProperty] public partial int Console { get; set; }
    public bool IsSprite => Use == SpriteUse;
    public bool IsBackground => !IsSprite;
    private string? SetId => Set >= 0 && Set < _sets.Count ? _sets[Set] : null;

    partial void OnPartChanged(Area value) => Again();
    partial void OnUseChanged(int value) { Limit(); Again(); }
    partial void OnSetChanged(int value) { Limit(); Again(); }
    partial void OnSizeChanged(int value) { if (value is 0 or 1) Console = 0; else if (value == 2) Console = 1; Again(); }
    partial void OnFindPixelsChanged(bool value) => Again();
    partial void OnPixelSizeChanged(double? value) { if (!FindPixels) Again(); }
    partial void OnLightChanged(int value) => Again();
    partial void OnColoursChanged(int value) => Again();
    partial void OnMostTilesChanged(int? value) { if (_setting) return; _ownLimit = value is not null; Again(); }
    partial void OnOneFrameChanged(bool value) => Again();
    partial void OnConsoleChanged(int value) => Draw();
    private void Again() { if (_setting || !HasPicture) return; Say(""); _ = WorkAsync(); }

    /// <summary>Follows the project, which may have changed while this window was in the background.</summary>
    public void Refresh()
    {
        if (!_studio.IsOpen) return;
        var p = _studio.Project;
        string?[] ids = [null, .. p.Tilesets.Keys.Order(StringComparer.Ordinal)];
        if (!ids.SequenceEqual(_sets) || Sets.Count == 0)
        {
            string? chosen = SetId;
            _setting = true;
            _sets = [.. ids];
            Sets = [.. ids.Select(i => i ?? "A new set")];
            Set = Math.Max(0, _sets.IndexOf(chosen));
            _setting = false;
        }
        Limit();
    }

    /// <summary>As many tiles as fit beside the letters, until the user chooses a number.</summary>
    private void Limit()
    {
        if (_ownLimit || !_studio.IsOpen) return;
        var p = _studio.Project;
        // The title screen loses its words, so their letters are free.
        if (Use == Title) p = Porting.UseAsTitle(p, p.Settings.Player.Room);
        int free = HardwareProfile.BackgroundTiles - 1 - GameData.LettersFor(p).Length - (SetId is { } set ? GameData.LargeTiles(p, set) : 0);
        bool before = _setting;
        _setting = true;
        MostTiles = Math.Max(16, free - Spare);
        _setting = before;
    }

    // ---- The result

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AddCommand))] public partial bool CanAdd { get; private set; }
    [ObservableProperty] public partial bool IsWorking { get; private set; }
    [ObservableProperty] public partial string Found { get; private set; } = "";
    [ObservableProperty] public partial string Fit { get; private set; } = "";
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial string Message { get; private set; } = "";
    [ObservableProperty] public partial bool IsError { get; private set; }
    public (uint[] Pixels, int Width, int Height)? Result { get; private set; }

    private void Say(string message, bool isError = false) => (Message, IsError) = (message, isError);

    private async Task WorkAsync()
    {
        if (Source is not { } source || !_studio.IsOpen) return;
        _work?.Cancel();
        var work = _work = new();
        (CanAdd, IsWorking) = (false, true);
        var p = _studio.Project;
        var existing = SetId is { } set && p.Tilesets.TryGetValue(set, out var tiles) ? tiles : null;
        bool sprite = IsSprite, one = OneFrame;
        var settings = new PortSettings(Part)
        {
            Size = (PortSize)Math.Max(0, Size), PixelSize = FindPixels ? null : PixelSize ?? 1, EvenLight = Light switch { 1 => true, 2 => false, _ => null },
            Colours = Colours > 0 ? Colours + 1 : null, MostTiles = MostTiles ?? 200, Existing = existing?.Tiles, Palette = existing is null ? null : p.Palettes[existing.Palette],
        };
        var colours = p.Palettes[p.Sprites[p.Settings.Player.Sprite].Palette];
        try
        {
            await Task.Delay(60, work.Token); // several changes at once are worked out together
            var (ported, cut, own) = await Task.Run(() =>
            {
                if (!sprite) { var r = Porting.Port(source, settings, work.Token); return (r, (ReducedPicture?)null, r.Original); }
                var found = Porting.Recover(source, settings, work.Token);
                return ((PortedPicture?)null, Porting.CutOut(found, colours, one), found);
            }, work.Token);
            if (work.IsCancellationRequested) return;
            (_ported, _cut, _madeFor) = (ported, cut, existing?.Tiles);
            if (FindPixels) { _setting = true; PixelSize = Math.Round(own.Grid.StepX, 3); _setting = false; }
            Tell(own);
            IsWorking = false;
            Draw();
        }
        catch (OperationCanceledException) { }
    }

    private void Tell(PixelPicture own)
    {
        string size = $"The game's picture is {own.Width} x {own.Height}.";
        Found = (!FindPixels ? $"{size}" : own.Grid.IsFound ? own.Grid.StepX < 1.01 ? $"It is already at its real size. {size}" : $"Each of the game's pixels is {own.Grid.StepX:0.##} wide here. {size}"
            : "No pixel grid was found, so the picture is used as it is. If it is from an old game, set the pixel size yourself.")
            + $" It has {own.Colours.Length} {(own.Colours.Length == 1 ? "colour" : "colours")}{(own.IsClean ? "" : " after cleaning up")}.{(own.EvenedLight ? " The light was evened out." : "")}";
        Warning = "";
        if (_cut is { } cut)
        {
            int frames = PictureImport.Frames(cut).Length;
            bool fits = frames is > 0 and <= HardwareProfile.SpriteTiles / 4;
            Fit = $"{frames} {(frames == 1 ? "frame" : "frames")} of 16 x 16, in the colours that sprites have.";
            if (frames == 0) Warning = "There is nothing here but background. Mark a part with a character in it.";
            else if (!fits) Warning = $"At most {HardwareProfile.SpriteTiles / 4} frames fit. Mark a smaller part, or shrink it to one frame.";
            CanAdd = fits;
        }
        else if (_ported is { } r)
        {
            int places = r.Cells.Length;
            Fit = r.Changed == 0 ? $"{r.Tiles.Length} tiles. Every one is exact."
                : $"It needs {r.Different} tiles, and {MostTiles} may be used. So {r.Changed} of {places} places show a similar tile instead.";
            if (r.Changed > places / 4) Warning = "That is a lot, so look closely at the result. A smaller size or a smaller part loses less.";
            else if (Use == Title && (r.Width > (Console == 0 ? 20 : 32) || r.Height > (Console == 0 ? 18 : 24))) Warning = "A title screen does not scroll, so only the top left shows. Choose one screen as the size.";
            CanAdd = true;
        }
    }

    private void Draw()
    {
        var target = Console == 1 ? Target.MasterSystem : Target.GameGear;
        if (_cut is { } cut) Result = ([.. cut.Draw(target).Select((c, i) => cut.Indexes[i] == 0 ? 0 : c)], cut.Width, cut.Height);
        else if (_ported is { } r)
        {
            Result = (r.Draw(target), r.Width * 8, r.Height * 8);
            if (Use == Title && _studio.IsOpen)
            {
                // Exactly what the console will show, with the choices over it.
                var (p, room) = Porting.AddRoom(_studio.Project, "Title", r, null);
                var (w, h) = ScreenPicture.Size(target);
                Result = (ScreenPicture.Draw(Porting.UseAsTitle(p, room), ScreenKind.Title, target, false), w, h);
            }
        }
        Redraw?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    public async Task AddAsync()
    {
        if (!_studio.IsOpen) return;
        // The set may have been drawn in since this was worked out.
        if (IsBackground && SetId is { } s && (!_studio.Project.Tilesets.TryGetValue(s, out var now) || _madeFor != now.Tiles)) { Refresh(); await WorkAsync(); if (!CanAdd) return; }
        string name = string.IsNullOrWhiteSpace(Name) ? "Screenshot" : Name.Trim(), id = "";
        if (_cut is { } cut)
        {
            _studio.Edit("Port a sprite", p => { (p, id) = ArtEdit.AddSprite(p, name, PictureImport.Frames(cut)); return p; });
            _studio.Section = Section.Sprites;
            _studio.Art.Open(id, false);
            Say($"Added the sprite \"{id}\". Mark another part to go on.");
            return;
        }
        if (_ported is not { } r) return;
        string? set = SetId;
        if (Use == TilesUse)
        {
            int first = set is null ? 0 : _studio.Project.Tilesets[set].Tiles.Length;
            _studio.Edit("Port tiles", p =>
            {
                if (set is not null) return p.EditTileset(id = set, t => t with { Tiles = r.Tiles });
                (p, id) = ArtEdit.AddTileset(p, name, r.Palette, r.Tiles);
                return p;
            });
            _studio.Section = Section.Sprites;
            _studio.Art.Open(id, true, Math.Min(first, r.Tiles.Length - 1));
            Say(first == r.Tiles.Length ? $"\"{id}\" had all of these tiles already." : $"Added {r.Tiles.Length - first} tiles to \"{id}\".");
        }
        else
        {
            bool title = Use == Title;
            _studio.Edit(title ? "Port a title screen" : "Port a room", p => { (p, id) = Porting.AddRoom(p, name, r, set); return title ? Porting.UseAsTitle(p, id) : p; });
            string room = _studio.Project.Rooms[id].Name;
            if (title) _studio.Screens.Open(0); else { _studio.Section = Section.Rooms; _studio.Rooms.Open(id); }
            Say(title ? $"This is the title screen now. Its picture is the room \"{room}\"." : $"Added the room \"{room}\".");
        }
        Refresh();
    }
}
