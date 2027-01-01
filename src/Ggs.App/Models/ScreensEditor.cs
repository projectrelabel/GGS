using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>The Screens section: the title, game over and ending, the counts that are on screen during play, and the chapter screens.</summary>
public sealed class ScreensEditor(Studio studio) : ObservableObject
{
    /// <summary>The fourth entry of the list. The chapter screens come after it.</summary>
    public const int Play = 3;

    public Studio Studio => studio;
    /// <summary>The preview redraws when this is raised.</summary>
    public event Action? Redraw;

    private Kept _names, _rooms, _music, _variables, _palettes, _goes, _done, _needs;
    private int _index;
    private string? _card;
    private string[] CardIds => studio.IsOpen ? [.. studio.Project.Cards.Keys] : [];
    public int Index
    {
        get => _card is null ? _index : Array.IndexOf(CardIds, _card) is >= 0 and var i ? Play + 1 + i : 0;
        set
        {
            if (value < 0 || value > Play + CardIds.Length || value == Index && (_card is null || CardIds.Contains(_card))) return;
            _index = Math.Min(value, Play);
            _card = value > Play ? CardIds[value - Play - 1] : null;
            _chosen = -1;
            Refresh();
            studio.Touch();
        }
    }
    public IReadOnlyList<string> Names => _names.Of(Enum.GetValues<ScreenKind>().Select(k => studio.IsOpen && studio.Project.Screens.ContainsKey(k) ? Screen.Name(k) : $"{Screen.Name(k)} (not used)").Append("During play").Concat(studio.IsOpen ? studio.Project.Cards.Values.Select(c => c.Title) : []));

    public void Refresh()
    {
        if (_card is not null && !CardIds.Contains(_card)) { _card = null; _index = 0; }
        if (_chosen >= Ornaments.Length) _chosen = -1;
        studio.Tell(() => OnPropertyChanged(string.Empty));
        Redraw?.Invoke();
    }
    /// <summary>Only the picture, while a value is being dragged.</summary>
    public void Draw() => Redraw?.Invoke();
    /// <summary>Names a screen for as long as it exists. The places of chapter screens in the list change.</summary>
    public string PlaceIdOf(int index) => index > Play ? CardIds[index - Play - 1] : $"#{index}";
    public string PlaceId => PlaceIdOf(Index);
    public int IndexOfPlace(string id) => id.StartsWith('#') ? id[1] - '0' : Play + 1 + Array.IndexOf(CardIds, id);
    public void Open(int index) { studio.Section = Section.Screens; Index = index; Refresh(); }

    // ---- The title, game over and ending

    public ScreenKind Kind => (ScreenKind)Math.Min(_index, 2);
    public bool IsCard => _card is not null;
    public bool IsPlay => _index == Play && !IsCard;
    public string Title => IsPlay ? "During play" : IsCard ? Current?.Title ?? "" : Screen.Name(Kind);
    public Screen? Current => !studio.IsOpen || IsPlay ? null : _card is { } id ? studio.Project.Cards.GetValueOrDefault(id) : studio.Project.Screens.GetValueOrDefault(Kind);
    /// <summary>What the parts that draw screens know this one by.</summary>
    public string Key => _card is { } id ? $"~2-{id}" : $"~1-{Kind.ToString().ToLowerInvariant()}";
    public bool HasScreen => Current is not null;
    public bool HasNoScreen => !IsPlay && !HasScreen;
    public bool HasPreview => IsPlay || HasScreen;
    public bool HasChoices => HasScreen && !IsCard && Kind != ScreenKind.Ending;

    public string Without => Kind switch
    {
        ScreenKind.Title => "The game starts straight away. A title screen shows its name first, and lets players continue a saved game.",
        ScreenKind.GameOver => "When the player loses, the room starts again straight away. A game over screen lets them choose to try again or give up.",
        _ => "Nothing ends the game yet. An ending thanks the player, and then goes back to the start.",
    };
    public string AddText => Kind switch { ScreenKind.Title => "Add a title screen", ScreenKind.GameOver => "Add a game over screen", _ => "Add an ending" };
    private bool Uses(string part) => studio.Project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(p => p.Is == part);
    public string Note => !studio.IsOpen ? "" : IsCard ? IsShown ? "Shows when an event does \"Show a chapter screen\". The game then goes on where it was." : "No event shows it yet." : Kind switch
    {
        ScreenKind.Title when !studio.Project.Saves => $"\"{Current?.Second}\" only shows once there is a saved game, and nothing in this game saves yet. Add \"Save the game\" to an event.",
        ScreenKind.Title => $"\"{Current?.Second}\" only shows once there is a saved game.",
        ScreenKind.GameOver => studio.Project.Health is null ? "Shows when an event does \"End the game\". Give the player health, under During play, and it also shows when that runs out."
            : "Shows when the player's health runs out, or an event does \"End the game\". Trying again starts the room afresh with full health.",
        _ => Uses("ending") ? "Shows when an event does \"Show the ending\"." : "No event shows it yet. Add \"Show the ending\" to an event, for example when the player reaches a certain place.",
    };

    public void Add()
    {
        if (HasNoScreen) studio.Edit(AddText, p => p with { Screens = p.Screens.SetItem(Kind, Screen.Ready(Kind, p.Settings.Name)) });
    }
    public void Remove()
    {
        if (!HasScreen) return;
        if (_card is { } id) studio.Edit("Delete the chapter screen", p => p with { Cards = p.Cards.Remove(id) });
        else studio.Edit($"Remove the {(Kind == ScreenKind.Ending ? "ending" : Screen.Name(Kind).ToLowerInvariant())}", p => p with { Screens = p.Screens.Remove(Kind) });
    }

    private void Edit(string label, Func<Screen, Screen> edit, string? mergeKey = null)
    {
        if (Current is not { } now || edit(now) is var next && next == now) return;
        var (kind, card) = (Kind, _card);
        studio.Edit(label, p => card is null ? p with { Screens = p.Screens.SetItem(kind, next) } : p with { Cards = p.Cards.SetItem(card, next) }, mergeKey is null ? null : $"screen-{Key}-{mergeKey}");
    }
    private static string Clean(string? text) => (text ?? "").Replace("\r", "");
    public string Heading { get => Current?.Heading ?? ""; set => Edit("Change the heading", s => s with { Heading = Clean(value) }, "heading"); }
    public string Words { get => Current?.Words ?? ""; set => Edit("Change the words", s => s with { Words = Clean(value) }, "words"); }
    public string First { get => Current?.First ?? ""; set => Edit("Change the first choice", s => s with { First = Clean(value) }, "first"); }
    public string Second { get => Current?.Second ?? ""; set => Edit("Change the second choice", s => s with { Second = Clean(value) }, "second"); }
    public string FirstLabel => Kind == ScreenKind.Title ? "Starts a new game" : "Starts the room again";
    public string SecondLabel => Kind == ScreenKind.Title ? "Goes on with the saved game" : "Gives up";

    public string WordsTip => Current is { } s ? $"{s.MostWords(IsCard ? null : Kind)} lines of {Screen.WordsWidth} letters" : "";
    public int WordsLength => IsCard || Kind == ScreenKind.Ending ? 280 : 60;

    // ---- Chapter screens

    private void AddCard(Func<Project, Screen> make)
    {
        string id = "";
        studio.Edit("Add a chapter screen", p =>
        {
            var card = make(p);
            card = card with { Title = ProjectEdit.NewName(card.Title, p.Cards.Values.Select(c => c.Title)) };
            id = ProjectEdit.NewId(card.Title, p.Cards.ContainsKey, "chapter");
            return p with { Cards = p.Cards.Add(id, card) };
        });
        Open(Play + 1 + Array.IndexOf(CardIds, id));
    }
    /// <summary>A page of words, with the next free number.</summary>
    public void AddStory() => AddCard(p => WithUsualLook(p, Screen.Story(Enumerable.Range(1, 999).First(n => !p.Cards.Values.Any(c => c.Title == $"Chapter {n}")))));
    /// <summary>A list that starts with the first room and a way back to the title.</summary>
    public void AddList() => AddCard(p => WithUsualLook(p, Screen.List([new("Chapter 1", EntryGoes.Room, p.Settings.Player.Room, p.Settings.Player.X, p.Settings.Player.Y), new("Quit", EntryGoes.Title)])));
    /// <summary>A new one looks like the others.</summary>
    private static Screen WithUsualLook(Project p, Screen card) => p.Cards.IsEmpty ? card : card with { Look = p.Cards.Values.First().Look, Room = p.Cards.Values.First().Room };

    public string CardName
    {
        get => IsCard ? Current?.Title ?? "" : "";
        set
        {
            if (!IsCard || string.IsNullOrWhiteSpace(value) || value == CardName) return;
            string name = ProjectEdit.NewName(value.Trim(), studio.Project.Cards.Where(c => c.Key != _card).Select(c => c.Value.Title));
            Edit("Rename the chapter screen", s => s with { Title = name }, "title");
        }
    }
    private bool IsShown => studio.Project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(p => p.Is == "show-screen" && p["screen"] == _card);
    public bool IsNotShown => IsCard && HasScreen && !IsShown;
    /// <summary>Makes the event that shows it, and opens it so that the room can be changed.</summary>
    public void ShowIt()
    {
        if (!IsNotShown) return;
        string made = "", id = _card!;
        studio.Edit("Show the chapter screen", p =>
        {
            (p, made) = ProjectEdit.ShowCard(p, id, p.Settings.Player.Room);
            return p;
        });
        studio.Events.Open(made);
    }

    public ImmutableArray<ScreenEntry> Entries => IsCard ? Current?.Entries ?? [] : [];
    public bool CanAddEntry => IsCard && Entries.Length < ScreenEntry.Most;
    public void AddEntry()
    {
        if (!CanAddEntry) return;
        int last = Entries.Length - 1;
        // The way out stays at the bottom.
        int at = last >= 0 && Entries[last].Goes == EntryGoes.Title ? last : last + 1;
        Edit("Add an entry", s => s with { Entries = s.Entries.Insert(at, new($"Chapter {at + 1}")) });
    }
    public void RemoveEntry(int index) => Edit("Remove the entry", s => s with { Entries = s.Entries.RemoveAt(index) });
    public void MoveEntry(int index, int by)
    {
        if (index + by >= 0 && index + by < Entries.Length) Edit("Reorder", s => s with { Entries = s.Entries.RemoveAt(index).Insert(index + by, s.Entries[index]) });
    }
    public void SetEntryText(int index, string? text) => EditEntry(index, "Change the entry", e => e with { Text = Clean(text) }, $"entry-{index}");
    private void EditEntry(int index, string label, Func<ScreenEntry, ScreenEntry> edit, string? mergeKey = null)
    {
        if (index < Entries.Length) Edit(label, s => s with { Entries = s.Entries.SetItem(index, edit(s.Entries[index])) } is var next && next.Entries[index] == s.Entries[index] ? s : next, mergeKey);
    }
    public IReadOnlyList<string> GoesNames => _goes.Of(["Goes on with the game", "Goes to the title screen", .. RoomIds.Select(id => $"Goes to {studio.Project.Rooms[id].Name}")]);
    public int GoesIndex(int index) => Entries[index] is var e && e.Goes == EntryGoes.On ? 0 : e.Goes == EntryGoes.Title ? 1 : Array.IndexOf(RoomIds, e.Room) is >= 0 and var i ? i + 2 : -1;
    public void SetGoes(int index, int choice)
    {
        if (choice < 0 || choice == GoesIndex(index)) return;
        if (choice < 2) { EditEntry(index, "Change where the entry goes", e => new(e.Text, choice == 0 ? EntryGoes.On : EntryGoes.Title, Done: e.Done, Needs: e.Needs)); return; }
        // The player arrives where they would through a door.
        var there = ProjectEdit.StartIn(studio.Project, RoomIds[choice - 2]).Settings.Player;
        EditEntry(index, "Change where the entry goes", e => e with { Goes = EntryGoes.Room, Room = there.Room, X = there.X, Y = there.Y });
    }
    /// <summary>The variables, after a line for none, and one that makes a new variable.</summary>
    public IReadOnlyList<string> DoneNames => _done.Of(["No star", .. VariableNames, "A new variable"]);
    public IReadOnlyList<string> NeedsNames => _needs.Of(["Always open", .. VariableNames, "A new variable"]);
    public int DoneIndex(int index) => FlagIndex(Entries[index].Done);
    public int NeedsIndex(int index) => FlagIndex(Entries[index].Needs);
    private int FlagIndex(string? variable) => variable is null ? 0 : VariableNames.ToList().IndexOf(variable) is >= 0 and var i ? i + 1 : -1;
    public void SetDone(int index, int choice) => SetFlag(index, choice, "done", DoneIndex(index), (e, v) => e with { Done = v });
    public void SetNeeds(int index, int choice) => SetFlag(index, choice, "open", NeedsIndex(index), (e, v) => e with { Needs = v });
    private void SetFlag(int index, int choice, string suffix, int now, Func<ScreenEntry, string?, ScreenEntry> set)
    {
        if (choice < 0 || choice == now || _card is not { } card) return;
        string? variable = choice == 0 ? null : choice <= VariableNames.Count ? VariableNames[choice - 1] : ProjectEdit.NewId($"{Entries[index].Text}-{suffix}", id => VariableNames.Contains(id), "chapter");
        studio.Edit("Change the entry", p => p with
        {
            Variables = variable is null || p.Variables.Any(v => v.Name == variable) ? p.Variables : p.Variables.Add(new(variable)),
            Cards = p.Cards.SetItem(card, p.Cards[card] with { Entries = p.Cards[card].Entries.SetItem(index, set(p.Cards[card].Entries[index], variable)) }),
        });
    }

    // ---- Decoration

    private int _chosen = -1;
    private int _drags;
    public ScreenLook Look => Current?.Look ?? ScreenLook.None;
    private void EditLook(string label, Func<ScreenLook, ScreenLook> edit, string? mergeKey = null) => Edit(label, s => edit(s.Look) is var next && next == s.Look ? s : s with { Look = next }, mergeKey);

    public static IReadOnlyList<string> FrameNames { get; } = ["None", "Thin line", "Double line", "Dotted edge", "Corners", "Rope", "Vine", "Bricks", "Waves", "Cogs"];
    public int FrameIndex { get => (int)Look.Frame; set { if (value >= 0) EditLook("Change the frame", l => l with { Frame = (FrameKind)value }); } }
    public bool HasFrame => Look.Frame != FrameKind.None;
    public bool HasRoom => Current?.Room is not null;
    public bool HasOwnPalette => HasScreen && !HasRoom;
    public bool HasBox { get => Look.Box; set => EditLook("Change the box behind the words", l => l with { Box = value }); }
    private string[] PaletteIds => studio.IsOpen ? [.. studio.Project.Palettes.Keys] : [];
    public IReadOnlyList<string> PaletteNames => _palettes.Of(["As in the first room", .. PaletteIds]);
    public int PaletteIndex
    {
        get => Look.Palette is null ? 0 : Array.IndexOf(PaletteIds, Look.Palette) is >= 0 and var i ? i + 1 : -1;
        set { if (value >= 0 && value <= PaletteIds.Length) EditLook("Change the screen's colours", l => l with { Palette = value == 0 ? null : PaletteIds[value - 1] }); }
    }
    public void SetPaper(int? colour) => EditLook("Change the colour behind the words", l => l with { Paper = colour });
    public void SetInk(int? colour) => EditLook("Change the colour of the words", l => l with { Ink = colour });
    public void SetLine(int? colour) => EditLook("Change the colour of the frame", l => l with { Line = colour });
    /// <summary>The colours that the screen can use, and those that it has now.</summary>
    public (ImmutableArray<Rgb> Palette, int Paper, int Ink, int Line)? Colours
    {
        get
        {
            if (Current is not { } screen || screen.Room is { } room && !studio.Project.Rooms.ContainsKey(room) || screen.Look.Palette is { } palette && !studio.Project.Palettes.ContainsKey(palette)) return null;
            var c = Compiler.ScreenStage.Colours(studio.Project, screen);
            return (studio.Project.Palettes[c.Palette].For(studio.Target), c.Paper, c.Ink, c.Line);
        }
    }

    public ImmutableArray<Ornament> Ornaments => Current?.Look.Ornaments ?? [];
    public bool CanAddOrnament => HasScreen && Ornaments.Length < ScreenLook.MostOrnaments;
    public int Chosen { get => _chosen; set { if (value < Ornaments.Length && value != _chosen) { _chosen = value; Refresh(); } } }
    public bool HasChosen => _chosen >= 0 && _chosen < Ornaments.Length;
    /// <summary>Where the next one goes: beside the words, on alternate sides, and then in the corners.</summary>
    private static readonly (int X, int Y)[] Places = [(1, 1), (17, 1), (1, 15), (17, 15), (1, 8), (17, 8), (5, 14), (13, 14), (9, 15), (9, 1), (3, 12), (15, 12)];
    public void AddOrnament(OrnamentPicture picture, string? sprite = null)
    {
        if (!CanAddOrnament) return;
        var (x, y) = Places.FirstOrDefault(p => !Ornaments.Any(o => Math.Abs(o.X - p.X) < 2 && Math.Abs(o.Y - p.Y) < 2), Places[0]);
        int at = Ornaments.Length;
        EditLook("Add an ornament", l => l with { Ornaments = l.Ornaments.Add(new(picture, x, y, x > 9, sprite)) });
        Chosen = at;
    }
    /// <summary>Everything from here to the next call is one step to undo.</summary>
    public void StartDrag() => _drags++;
    public void PutChosen(int x, int y)
    {
        if (HasChosen) EditLook("Move the ornament", l => l.Ornaments[_chosen] is var o && (o.X, o.Y) == (x, y) ? l : l with { Ornaments = l.Ornaments.SetItem(_chosen, o with { X = x, Y = y }) }, $"drag-{_drags}");
    }
    public bool IsFlipped { get => HasChosen && Ornaments[_chosen].Flip; set { if (HasChosen && value != IsFlipped) EditLook("Turn the ornament round", l => l with { Ornaments = l.Ornaments.SetItem(_chosen, l.Ornaments[_chosen] with { Flip = value }) }); } }
    public void RemoveChosen()
    {
        if (!HasChosen) return;
        int at = _chosen;
        _chosen = -1;
        EditLook("Remove the ornament", l => l with { Ornaments = l.Ornaments.RemoveAt(at) });
    }
    public bool HasOthers => HasScreen && Screen.All(studio.Project).Count() > 1;
    /// <summary>Gives every other screen this one's frame, colours and ornaments.</summary>
    public void CopyLook()
    {
        if (Current is { } from) studio.Edit("Decorate every screen like this", p => Screen.Change(p, s => s with { Look = from.Look }));
    }

    /// <summary>How much of the console's tile memory the screen takes, or nothing if that cannot be told yet.</summary>
    public int? Tiles => _tiles.Of((studio.IsOpen ? studio.Project : null, Key, studio.Target, IsPlay || !HasScreen), CountTiles);
    private Last<(Project?, string, Target, bool), int?> _tiles;
    private Last<(Project, int), string> _problem;
    private int? CountTiles()
    {
        {
            if (!HasScreen) return null;
            try { return Compiler.ScreenStage.Tiles(studio.Project, Key, studio.Target); }
            catch (Exception e) when (e is KeyNotFoundException or IndexOutOfRangeException or ArgumentException) { return null; } // the problem is written beside it
        }
    }
    public string TilesNote => Tiles is { } n and <= HardwareProfile.BackgroundTiles ? $"Takes up {n} of {HardwareProfile.BackgroundTiles} background tiles." : "";
    private string TooMany => Tiles is { } n and > HardwareProfile.BackgroundTiles ? $"This screen needs {n} background tiles, and only {HardwareProfile.BackgroundTiles} fit. Use a plain colour or a simpler room behind it, turn on the box behind the words, or take out some ornaments." : "";

    private string[] RoomIds => studio.IsOpen ? [.. studio.Project.Rooms.Keys] : [];
    public IReadOnlyList<string> RoomNames => _rooms.Of(["A plain colour", .. RoomIds.Select(id => studio.Project.Rooms[id].Name)]);
    public int RoomIndex
    {
        get => Current is not { } s ? -1 : s.Room is null ? 0 : Array.IndexOf(RoomIds, s.Room) is >= 0 and var i ? i + 1 : -1;
        set { if (value >= 0 && value <= RoomIds.Length) Edit("Change what is behind the words", s => s with { Room = value == 0 ? null : RoomIds[value - 1] }); }
    }
    private string[] SongIds => studio.IsOpen ? [.. studio.Project.Songs.Keys] : [];
    public IReadOnlyList<string> MusicNames => _music.Of(["Keep what is playing", "Silence", .. SongIds.Select(id => studio.Project.Songs[id].Name)]);
    public int MusicIndex
    {
        get => Current is not { } s ? -1 : s.Music switch { null => 0, Room.Silence => 1, var id => Array.IndexOf(SongIds, id) is >= 0 and var i ? i + 2 : -1 };
        set { if (value >= 0 && value < SongIds.Length + 2) Edit("Change the screen's music", s => s with { Music = value switch { 0 => null, 1 => Room.Silence, _ => SongIds[value - 2] } }); }
    }

    // ---- During play

    public bool HasHealth
    {
        get => studio.IsOpen && studio.Project.Health is not null;
        set { if (studio.IsOpen && value != HasHealth) studio.Edit(value ? "Give the player health" : "Take the player's health away", value ? ProjectEdit.TurnOnHealth : ProjectEdit.TurnOffHealth); }
    }
    public int? FullHealth
    {
        get => HasHealth ? studio.Project.Variables.FirstOrDefault(v => v.Name == studio.Project.Health)?.Start : null;
        set { if (HasHealth && value is { } v && v != FullHealth) studio.Events.SetStart(studio.Project.Health!, (byte)Math.Clamp(v, 1, 99)); }
    }

    // Jumping, in rooms seen from the side
    public static IReadOnlyList<string> JumpNames { get; } = ["2 tiles", "4 tiles", "6 tiles"];
    public bool CanJump => studio.IsOpen && studio.Project.Rooms.Values.Any(r => r.Side);
    private void EditJump(string label, Func<PlayerJump, PlayerJump> edit)
    {
        if (!studio.IsTelling && studio.IsOpen && edit(studio.Project.Jump) is var next && next != studio.Project.Jump) studio.Edit(label, p => p with { Jump = next });
    }
    public int JumpButton { get => studio.IsOpen ? studio.Project.Jump.Button - 1 : -1; set { if (value is 0 or 1) EditJump("Change the jump button", j => j with { Button = value + 1 }); } }
    public int JumpHeight { get => studio.IsOpen ? (int)studio.Project.Jump.Height : -1; set { if (value is >= 0 and <= 2) EditJump("Change how high the player jumps", j => j with { Height = (Core.JumpHeight)value }); } }
    public int JumpSound
    {
        get => !studio.IsOpen ? -1 : studio.Project.Jump.Sound is not { } s ? 0 : Array.IndexOf(SoundIds, s) is >= 0 and var i ? i + 1 : -1;
        set { if (value >= 0 && value <= SoundIds.Length) EditJump("Change the sound of a jump", j => j with { Sound = value == 0 ? null : SoundIds[value - 1] }); }
    }
    public string JumpNote => !CanJump ? "The player jumps in rooms seen from the side. Choose that in Rooms, under Room."
        : Attack is { } a && a.Button == studio.Project.Jump.Button ? "The attack is on the same button. Choose another one for it, or for jumping."
        : "A short press makes a lower jump. Landing on something that hurts and can be beaten counts as a hit.";

    // The player's attack
    public static IReadOnlyList<string> AttackNames { get; } = ["No attack", "Swings something", "Throws something"];
    public static IReadOnlyList<string> ButtonNames { get; } = ["With button 1", "With button 2"];
    private PlayerAttack? Attack => studio.IsOpen ? studio.Project.Attack : null;
    public int AttackIndex
    {
        get => !studio.IsOpen ? -1 : Attack is { } a ? (int)a.Way + 1 : 0;
        set
        {
            if (studio.IsTelling || !studio.IsOpen || value < 0 || value == AttackIndex) return;
            if (value == 0) { studio.Edit("Take the player's attack away", p => p with { Attack = null }); return; }
            int harmless = studio.Project.Objects.Values.Count(k => k is { Touch: TouchAction.Hurt, Strength: 0 });
            bool first = Attack is null;
            studio.Edit(first ? "Give the player an attack" : "Change the player's attack", p => ReadyKind.TurnOnAttack(p, (AttackWay)(value - 1)));
            if (first && harmless > 0) studio.Shell.Notify("What hurts the player can now be beaten with one hit. Change that in Rooms, under Fighting.");
        }
    }
    public bool HasAttack => Attack is not null;
    private void EditAttack(string label, Func<PlayerAttack, PlayerAttack> edit, string? mergeKey = null)
    {
        if (!studio.IsTelling && Attack is { } a && edit(a) is var next && next != a) studio.Edit(label, p => p with { Attack = next }, mergeKey);
    }
    private Kept _weapons, _attackSounds, _attackNeeds;
    public IReadOnlyList<string> WeaponNames => _weapons.Of(studio.IsOpen ? studio.Project.Sprites.Keys : []);
    public int AttackSprite
    {
        get => Attack is { } a ? WeaponNames.ToList().IndexOf(a.Sprite) : -1;
        set { if (value >= 0 && value < WeaponNames.Count) EditAttack("Change what the attack looks like", a => a with { Sprite = WeaponNames[value] }); }
    }
    public void DrawWeapon() { if (Attack is { } a) { studio.Section = Section.Sprites; studio.Art.Open(a.Sprite, false); } }
    public int AttackButton { get => Attack is { } a ? a.Button - 1 : -1; set { if (value is 0 or 1) EditAttack("Change the attack button", a => a with { Button = value + 1 }); } }
    public int? AttackStrength { get => Attack?.Strength; set { if (value is { } v) EditAttack("Change the attack's strength", a => a with { Strength = Math.Clamp(v, 1, PlayerAttack.MostStrength) }, "attack-strength"); } }
    private string[] SoundIds => studio.IsOpen ? [.. studio.Project.Sounds.Keys] : [];
    public IReadOnlyList<string> AttackSounds => _attackSounds.Of(["No sound", .. SoundIds.Select(id => studio.Project.Sounds[id].Name)]);
    public int AttackSound
    {
        get => Attack is not { } a ? -1 : a.Sound is null ? 0 : Array.IndexOf(SoundIds, a.Sound) is >= 0 and var i ? i + 1 : -1;
        set { if (value >= 0 && value <= SoundIds.Length) EditAttack("Change the attack's sound", a => a with { Sound = value == 0 ? null : SoundIds[value - 1] }); }
    }
    public IReadOnlyList<string> AttackNeeds => _attackNeeds.Of(["Nothing: always ready", .. studio.IsOpen ? studio.Project.Variables.Select(v => v.Name) : []]);
    public int AttackNeed
    {
        get => Attack is not { } a ? -1 : a.Needs is null ? 0 : AttackNeeds.ToList().IndexOf(a.Needs);
        set { if (value >= 0 && value < AttackNeeds.Count) EditAttack("Change what the attack needs", a => value == 0 ? a with { Needs = null, UsesUp = false } : a with { Needs = AttackNeeds[value] }); }
    }
    public bool AttackIsLimited => Attack?.Needs is not null;
    public bool AttackUsesUp { get => Attack?.UsesUp == true; set => EditAttack("Change whether the attack uses it up", a => a with { UsesUp = value && a.Needs is not null }); }
    public string AttackNote => Attack is not { } a ? "The player can fight once there is an attack."
        : a.Needs is not { } needs ? "It beats whatever has a number of hits, which is under Fighting for each kind of object in Rooms."
        : a.UsesUp ? $"Each attack takes 1 from {needs}. At 0 the player cannot attack." : $"The player can attack once {needs} is 1 or more, for example after picking it up.";

    public static IReadOnlyList<string> PaceNames { get; } = ["Quickly", "Steadily", "Slowly"];
    private static readonly WordPace[] Paces = [WordPace.Quick, WordPace.Steady, WordPace.Slow];
    public int PaceIndex
    {
        get => studio.IsOpen ? Array.IndexOf(Paces, studio.Project.WordPace) : -1;
        set { if (studio.IsOpen && value >= 0 && value != PaceIndex) studio.Edit("Change how fast words appear", p => p with { WordPace = Paces[value] }); }
    }
    public bool Fades
    {
        get => studio.IsOpen && studio.Project.Fades;
        set { if (studio.IsOpen && value != Fades) studio.Edit(value ? "Fade between rooms" : "Cut between rooms", p => p with { Fades = value }); }
    }
    public ImmutableArray<HudItem> Counts => studio.IsOpen ? studio.Project.Hud : [];
    public bool CanAddCount => studio.IsOpen && Counts.Length < HudItem.Most;
    public static IReadOnlyList<string> IconNames { get; } = ["Heart", "Key", "Coin", "Gem", "Star", "No picture"];
    public IReadOnlyList<string> VariableNames => _variables.Of(studio.IsOpen ? studio.Project.Variables.Select(v => v.Name) : []);

    /// <summary>Shows the first variable that is not on screen yet, or a new one for coins.</summary>
    public void AddCount()
    {
        if (!CanAddCount) return;
        studio.Edit("Show a count on screen", p =>
        {
            var free = p.Variables.FirstOrDefault(v => !p.Hud.Any(h => h.Variable == v.Name));
            if (free is null) return ProjectEdit.Count(p, ProjectEdit.UsualCounts.Select(c => c.Variable).FirstOrDefault(c => !p.Variables.Any(v => v.Name == c)) ?? ProjectEdit.NewId("count", id => p.Variables.Any(v => v.Name == id)));
            var icon = free.Name == p.Health ? HudIcon.Heart : ProjectEdit.UsualCounts.Where(c => c.Variable == free.Name).Select(c => c.Icon).FirstOrDefault(HudIcon.Star);
            return p with { Hud = p.Hud.Add(new(free.Name, icon)) };
        });
    }
    public void SetCount(int index, HudItem item) { if (index < Counts.Length && Counts[index] != item) studio.Edit("Change a count on screen", p => p with { Hud = p.Hud.SetItem(index, item) }); }
    public void RemoveCount(int index) { if (index < Counts.Length) studio.Edit("Take a count off the screen", p => p with { Hud = p.Hud.RemoveAt(index) }); }

    /// <summary>What is wrong with the one that is open.</summary>
    public string Problem => !studio.IsOpen ? "" : _problem.Of((studio.Project, Index), () => string.Join("\n", Validator.Check(studio.Project).Where(d => IndexOf(d) == Index).Select(d => d.Fix is null ? d.Message : $"{d.Message} {d.Fix}").Append(TooMany).Where(t => t.Length > 0)));
    /// <summary>The entry of the list that a problem is about, or -1 if it is about something else.</summary>
    /// <summary>The place in the list of a screen, by its key from <see cref="Screen.All"/>, or -1.</summary>
    public int IndexOf(string key)
    {
        foreach (var kind in Enum.GetValues<ScreenKind>()) if (key == $"~1-{kind.ToString().ToLowerInvariant()}") return (int)kind;
        foreach (var (i, id) in studio.Project.Cards.Keys.Index()) if (key == $"~2-{id}") return Play + 1 + i;
        return -1;
    }

    public int IndexOf(Diagnostic problem)
    {
        if (problem.File != ProjectStore.ProjectFile || !studio.IsOpen) return -1;
        foreach (var kind in Enum.GetValues<ScreenKind>()) if (problem.Message.StartsWith(Screen.Name(kind) + ":", StringComparison.Ordinal)) return (int)kind;
        foreach (var (i, card) in studio.Project.Cards.Values.Index()) if (problem.Message.StartsWith(Screen.CardName(card) + ":", StringComparison.Ordinal)) return Play + 1 + i;
        return problem.Code is "GGS185" or "GGS186" or "GGS187" or "GGS188" ? Play : -1;
    }
}
