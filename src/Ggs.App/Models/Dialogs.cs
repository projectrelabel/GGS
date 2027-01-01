using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using Ggs.App.Services;
using Ggs.App.Theme;
using Ggs.Core;
using Ggs.Emulation;
using Irihi.Avalonia.Shared.Contracts;

namespace Ggs.App.Models;

public abstract partial class DialogModel(string title) : ObservableObject, IDialogContext
{
    public string Title => title;
    public event EventHandler<object?>? RequestClose;
    protected void Finish(object? result) => RequestClose?.Invoke(this, result);
    [RelayCommand] public void Close() => Finish(null);
}

public sealed partial class QuestionDialog(string title, string message, string yes, string? no, bool danger) : DialogModel(title)
{
    public string Message => message;
    public string Yes => yes;
    public string? No => no;
    public bool HasNo => no is not null;
    public bool IsDanger => danger;
    public bool IsSafe => !danger;
    [RelayCommand] private void Accept() => Finish(Answer.Yes);
    [RelayCommand] private void Refuse() => Finish(Answer.No);
}

/// <summary>One change. The first of each version carries its number, if there is more than one version to tell of.</summary>
public sealed record NewsLine(string? Version, string Title, string Text);

public sealed partial class NewsDialog(Studio studio, ImmutableArray<News> news) : DialogModel(news.Length == 1 ? $"What's new in GGS {news[0].Version}" : "What's new in GGS")
{
    public ImmutableArray<NewsLine> Lines { get; } = [.. news.SelectMany(n => n.Changes.Select((c, i) => new NewsLine(i == 0 && news.Length > 1 ? $"Version {n.Version}" : null, c.Title, c.Text)))];
    [RelayCommand] private void Guide() { Finish(null); studio.Shell.ShowGuide(); }
    [RelayCommand] private void History() { Finish(null); studio.VersionHistory.Execute(); }
}

/// <summary>What every version brought, the newest first.</summary>
public sealed partial class HistoryDialog(Studio studio) : DialogModel("Version history")
{
    public ImmutableArray<string> Versions { get; } = [.. News.All.Select(n => n.Version == Updates.Version ? $"{n.Version}, this one" : n.Version)];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Heading)), NotifyPropertyChangedFor(nameof(Lines))] public partial int Index { get; set; }
    private News Chosen => News.All[Math.Clamp(Index, 0, News.All.Length - 1)];
    public string Heading => $"Version {Chosen.Version}";
    public ImmutableArray<NewsLine> Lines => [.. Chosen.Changes.Select(c => new NewsLine(null, c.Title, c.Text))];
    [RelayCommand] private void Guide() { Finish(null); studio.Shell.ShowGuide(); }
}

public sealed partial class NewProjectDialog(Studio studio) : DialogModel("New project")
{
    [ObservableProperty] public partial string Name { get; set; } = "My game";
    /// <summary>A place in <see cref="Starter.All"/>.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StartAbout))] public partial int StartIndex { get; set; }
    private Starter Start => Starter.All[Math.Clamp(StartIndex, 0, Starter.All.Length - 1)];
    public string StartAbout => Start.About;
    [ObservableProperty] public partial string Parent { get; set; } = Studio.ProjectsFolder;
    [ObservableProperty] public partial bool ForGameGear { get; set; } = true;
    [ObservableProperty] public partial bool ForMasterSystem { get; set; } = true;
    [ObservableProperty] public partial string? Error { get; set; }

    [RelayCommand]
    private async Task Browse()
    {
        if (await studio.Shell.PickFolderAsync("Where to keep the project") is { } folder) Parent = folder;
    }

    [RelayCommand]
    private async Task Create()
    {
        ImmutableArray<Target> targets = [.. ForGameGear ? [Target.GameGear] : Array.Empty<Target>(), .. ForMasterSystem ? [Target.MasterSystem] : Array.Empty<Target>()];
        Error = Name.Trim().Length == 0 ? "Give the game a name." : targets.IsEmpty ? "Choose at least one console." : null;
        if (Error is not null) return;
        // Closing first lets a question about unsaved work appear on its own.
        Finish(null);
        if (await studio.CreateAsync(Name.Trim(), Parent, targets, Start) is { } error) studio.Shell.Notify(error, isError: true);
    }
}

public sealed partial class ProjectDialog : DialogModel
{
    private readonly Studio _studio;
    public ProjectDialog(Studio studio) : base("Project details")
    {
        _studio = studio;
        var s = studio.Project.Settings;
        (Name, Author, Version) = (s.Name, s.Author, s.Version);
        (ForGameGear, ForMasterSystem) = (s.Targets.Contains(Target.GameGear), s.Targets.Contains(Target.MasterSystem));
    }

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial string Author { get; set; }
    [ObservableProperty] public partial string Version { get; set; }
    [ObservableProperty] public partial bool ForGameGear { get; set; }
    [ObservableProperty] public partial bool ForMasterSystem { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    [RelayCommand]
    private void Apply()
    {
        ImmutableArray<Target> targets = [.. ForGameGear ? [Target.GameGear] : Array.Empty<Target>(), .. ForMasterSystem ? [Target.MasterSystem] : Array.Empty<Target>()];
        Error = Name.Trim().Length == 0 ? "Give the game a name." : targets.IsEmpty ? "Choose at least one console." : null;
        if (Error is not null) return;
        _studio.Edit("Change project details", p =>
        {
            var next = p.Settings with { Name = Name.Trim(), Author = Author.Trim(), Version = Version.Trim(), Targets = targets.SequenceEqual(p.Settings.Targets) ? p.Settings.Targets : targets };
            return Validator.Check(p with { Settings = next }).FirstOrDefault(d => d.File == ProjectStore.ProjectFile && d.Severity == Severity.Error) is { } problem
                ? Refuse(problem) : next == p.Settings ? p : p with { Settings = next };
            Project Refuse(Diagnostic d) { Error = d.Message; return p; }
        });
        if (Error is null) Finish(null);
    }
}

public sealed partial class PreferencesDialog(Studio studio) : DialogModel("Preferences")
{
    /// <summary>One dialog at a time, so this one makes way.</summary>
    [RelayCommand] private void News() { Finish(null); studio.WhatsNew.Execute(); }
    [RelayCommand] private void ChooseButtons() { Finish(null); studio.PlayButtons.Execute(); }
    private AppSettings S => studio.Settings;
    /// <summary>The window applies the look when this is raised.</summary>
    public static event Action? LookChanged;
    /// <summary>Applies a preference that was changed somewhere else.</summary>
    public static void ApplyLook() => LookChanged?.Invoke();
    public bool SmallBar { get => S.SmallBar; set => Set(() => S.SmallBar = value); }

    /// <summary>A place in <see cref="Looks.Choices"/>.</summary>
    public int ThemeIndex
    {
        get => Looks.Choices.ToList().FindIndex(c => c.Choice == S.Theme);
        set { if (value >= 0 && value != ThemeIndex) Set(() => S.Theme = Looks.Choices[value].Choice); }
    }
    public bool IsOwn => S.Theme == LookChoice.Own;
    public Color Background { get => Read(S.Own.Background); set => SetOwn(S.Own with { Background = Write(value) }); }
    public Color Panels { get => Read(S.Own.Panels); set => SetOwn(S.Own with { Panels = Write(value) }); }
    public Color Text { get => Read(S.Own.Text); set => SetOwn(S.Own with { Text = Write(value) }); }
    public Color Accent { get => Read(S.Own.Accent); set => SetOwn(S.Own with { Accent = Write(value) }); }
    public bool SeeThrough { get => S.Own.SeeThrough; set => SetOwn(S.Own with { SeeThrough = value }); }

    public static IReadOnlyList<string> StartNames { get; } = ["Copy a theme", "GGS colours", .. Looks.Choices.Where(c => Looks.Fixed(c.Choice) is not null).Select(c => c.Name)];
    /// <summary>Copies another theme's colours, then goes back to its first line.</summary>
    public int StartIndex
    {
        get => 0;
        set
        {
            if (value <= 0) return;
            if (value == 1) { SetOwn(new()); return; }
            var p = Look.Palette(Looks.Fixed(Looks.Choices.First(c => c.Name == StartNames[value]).Choice)!);
            SetOwn(new() { Background = Write(p["Window"]), Panels = Write(p["Panel"]), Text = Write(p["Text"]), Accent = Write(p["Accent"]), SeeThrough = p.IsSeeThrough });
        }
    }
    /// <summary>Says which colours are shown differently from the choice, and why.</summary>
    public string? OwnNote => Look.Moved.IsEmpty ? null
        : $"{Look.Moved[0]}{string.Concat(Look.Moved.Skip(1).Select((m, i) => (i == Look.Moved.Length - 2 ? " and " : ", ") + m.ToLowerInvariant()))} {(Look.Moved is ["Panels"] or { Length: > 1 } ? "are" : "is")} shown a little differently, so that words stay readable.";
    private static ThemeBridge Look => ((App)Avalonia.Application.Current!).Look;
    private static Color Read(string text) => Color.TryParse(text, out var c) ? c : Colors.Gray;
    private static string Write(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private void SetOwn(OwnColours own)
    {
        if (own == S.Own) { OnPropertyChanged(nameof(StartIndex)); return; }
        S.Own = own; // saved when the dialog closes, because dragging a slider changes it many times a second
        LookChanged?.Invoke();
        OnPropertyChanged(string.Empty);
    }

    public static IReadOnlyList<string> BarNames { get; } = ["In the theme's colours", "Windows title bar"];
    public static bool CanChooseBar => Controls.WindowBar.IsPossible;
    public int BarIndex { get => S.WindowsTitleBar ? 1 : 0; set { if (value >= 0) Set(() => S.WindowsTitleBar = value == 1); } }

    public bool Comfortable { get => S.Comfortable; set => Set(() => S.Comfortable = value); }
    /// <summary>Work that waits to be saved is saved as soon as this is turned on.</summary>
    public bool AutoSave { get => S.AutoSave; set { Set(() => S.AutoSave = value); if (value && studio.Save.CanExecute()) studio.Save.Execute(); } }
    public bool ReduceMotion { get => S.ReduceMotion; set => Set(() => S.ReduceMotion = value); }
    public UpdateModel Updates => studio.Updates;
    public bool AutoUpdate { get => S.AutoUpdate; set => Set(() => S.AutoUpdate = value); }
    public static ImmutableArray<int> Scales => [100, 125, 150, 175, 200];
    public static IReadOnlyList<string> ScaleNames { get; } = [.. Scales.Select(s => $"{s}%")];
    public int ScaleIndex { get => Math.Max(0, Scales.IndexOf(S.Scale)); set { if (value >= 0) Set(() => S.Scale = Scales[value]); } }

    [RelayCommand]
    private void ResetLayout()
    {
        S.Layout = null;
        LayoutReset?.Invoke();
        Finish(null);
    }
    public static event Action? LayoutReset;

    private void Set(Action change)
    {
        change();
        S.Save();
        LookChanged?.Invoke();
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>One of the console's buttons, and what stands for it on the keyboard and on a controller.</summary>
public sealed record ButtonRow(Keys Button, string Name, string Key, string? Pad, bool HasPad)
{
    public string KeyLabel => $"Key for {Name}";
    public string PadLabel => $"Controller button for {Name}";
}

/// <summary>Chooses the keys and the controller's buttons for the play window.</summary>
public sealed partial class ButtonsDialog : DialogModel
{
    private readonly Studio _studio;
    private readonly IPads? _pads;
    public ButtonsDialog(Studio studio) : base("Keys and controller")
    {
        _studio = studio;
        _pads = studio.OpenPads();
        if (_pads is null) return;
        _pads.Pressed += name => Avalonia.Threading.Dispatcher.UIThread.Post(() => Press(name));
        _pads.Found += about => Avalonia.Threading.Dispatcher.UIThread.Post(() => (HasController, _) = (about is not null, about));
        _pads.Start();
        RequestClose += (_, _) => _pads.Dispose();
    }

    private Buttons B => _studio.Settings.Buttons;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Note))] public partial bool HasController { get; private set; }
    /// <summary>The button that waits for a key or a press, and which of the two.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Note), nameof(Rows))] public partial (Keys Button, bool Pad)? Waiting { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Note))] public partial string? Trouble { get; private set; }

    public IReadOnlyList<ButtonRow> Rows => [.. Buttons.All.Select(b => new ButtonRow(b.Button, b.Name,
        Waiting == (b.Button, false) ? "Press a key" : Buttons.NameOf(B.KeyFor(b.Button)),
        Waiting == (b.Button, true) ? "Press a button" : B.Controller.TryGetValue(b.Button, out string? name) ? Pads.WordsFor(name) : "As usual",
        b.Button is Keys.One or Keys.Two or Keys.Start))];

    public string Note => Trouble ?? (Waiting is { Pad: true } && !HasController ? "Plug in a controller, then press one of its buttons." : "Click a key or a button to change it. A controller's stick and arrows always move the player.");

    public void Wait(Keys button, bool pad) => (Trouble, Waiting) = (null, Waiting == (button, pad) ? null : (button, pad));

    /// <returns>Whether the key was wanted here.</returns>
    public bool Press(Avalonia.Input.Key key)
    {
        if (Waiting is not { } w) return false;
        if (key == Avalonia.Input.Key.Escape) { Waiting = null; return true; }
        if (w.Pad) return false;
        if (!B.Choose(w.Button, key)) { Trouble = $"{Buttons.NameOf(key)} already does something in the play window. Choose another key."; return true; }
        Changed();
        return true;
    }

    private void Press(string name)
    {
        if (Waiting is not { Pad: true } w) return;
        B.Choose(w.Button, name);
        Changed();
    }

    private void Changed()
    {
        _studio.Settings.Save();
        (Trouble, Waiting) = (null, null);
        OnPropertyChanged(nameof(Rows));
    }

    [RelayCommand]
    private void Usual()
    {
        (B.Keyboard, B.Controller) = ([], []);
        Changed();
    }
}

public sealed record SearchResult(string Title, string Kind, string Icon, string Keys, Func<Task> Open);

/// <summary>Finds every action, room, tileset and sprite by any part of its name.</summary>
public sealed partial class SearchDialog : DialogModel
{
    private readonly List<SearchResult> _all;
    public SearchDialog(Studio studio) : base("Search")
    {
        _all = [.. studio.Commands.Where(c => c != studio.Search && c.CanExecute()).Select(c => new SearchResult(c.Title, "Action", c.Icon, c.KeyText, c.RunAsync))];
        if (studio.IsOpen)
        {
            var p = studio.Project;
            var icons = new Dictionary<Section, string> { [Section.Rooms] = "Rooms", [Section.Sprites] = "Sprites", [Section.Events] = "Events", [Section.Music] = "Music", [Section.Screens] = "Image", [Section.Code] = "Code" };
            _all.AddRange(icons.Keys.SelectMany(s => studio.Places.In(s)).Select(at => new SearchResult(at.Name, at.Place.Kind, icons[at.Place.Section], "", () => { studio.Places.Open(at.Place); return Task.CompletedTask; })));
            _all.AddRange(p.Objects.Select(k => new SearchResult(k.Value.Name, "Kind of object", "Box", "", () => { studio.Rooms.OpenKind(k.Key); return Task.CompletedTask; })));
            foreach (var (id, set) in p.Tilesets)
                _all.AddRange(set.Tiles.Select((t, i) => (t, i)).Where(t => t.t.Name is not null).Select(t => new SearchResult(t.t.Name!, $"Tile in {id}", "Grid", "", () =>
                {
                    if (studio.Rooms.Room.Tileset != id && p.Rooms.FirstOrDefault(r => r.Value.Tileset == id) is { Key: { } other }) studio.Rooms.Open(other);
                    (studio.Rooms.Layer, studio.Rooms.Tool, studio.Rooms.Brush) = (Layer.Tiles, Tool.Paint, new(t.i));
                    return Task.CompletedTask;
                })));
        }
        Filter();
    }

    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial ImmutableArray<SearchResult> Results { get; set; } = [];
    [ObservableProperty] public partial int Index { get; set; }
    public bool Nothing => Results.IsEmpty;

    partial void OnQueryChanged(string value) => Filter();
    private void Filter()
    {
        string[] words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Results = [.. _all.Where(r => words.All(w => $"{r.Title} {r.Kind}".Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(r => words.Length > 0 && r.Title.StartsWith(words[0], StringComparison.CurrentCultureIgnoreCase)).Take(60)];
        Index = Results.IsEmpty ? -1 : 0;
        OnPropertyChanged(nameof(Nothing));
    }

    public void Move(int by)
    {
        if (!Results.IsEmpty) Index = (Index + by + Results.Length) % Results.Length;
    }

    public async Task RunAsync(SearchResult? result = null)
    {
        result ??= Index >= 0 && Index < Results.Length ? Results[Index] : null;
        if (result is null) return;
        Finish(null);
        await result.Open();
    }
}

/// <summary>One line of the sheet: what it does and the keys that do it.</summary>
public sealed record Shortcut(string Does, string Keys);
public sealed record ShortcutGroup(string Title, ImmutableArray<Shortcut> Lines);

/// <summary>Every key that does something, on one sheet. The keys of the section that is open come first.</summary>
public sealed partial class ShortcutsDialog : DialogModel
{
    /// <summary>The keys that work everywhere.</summary>
    public ShortcutGroup Everywhere { get; }
    /// <summary>The keys that work once something in a section was clicked.</summary>
    public ImmutableArray<ShortcutGroup> Sections { get; }

    public ShortcutsDialog(Studio studio) : base("Keyboard shortcuts")
    {
        Everywhere = new("Everywhere", [.. studio.Commands.Where(c => c.Key is not null).Select(c => new Shortcut(c.Title, c.KeyText))]);
        var here = studio.IsOpen ? studio.Section : Section.Rooms;
        Sections = [.. InSections.OrderBy(s => s.Section == here ? 0 : 1).Select(s => s.Group), Playing(studio.Settings.Buttons)];
    }

    private static readonly ImmutableArray<(Section? Section, ShortcutGroup Group)> InSections =
    [
        (Section.Rooms, new("In a room",
        [
            new("Paint", "B"), new("Fill", "G"), new("Rectangle", "R"), new("Erase", "E"), new("Select", "S"), new("Pick up a tile", "Alt+click"),
            new("Turn the tile over, across or down", "X, Y"), new("Tile before, or after", "[, ]"),
            new("Move the cursor or the chosen object", "Arrows"), new("Use the tool at the cursor", "Enter"), new("Delete what is chosen", "Delete"),
            new("Zoom in, or out", "+, -"), new("See all of it", "0"), new("Move the view", "Space+drag"),
            new("Show how far the player jumps, from the side", "J"), new("Along a long level", "Page Up, Page Down"), new("Start, or end, of a long level", "Home, End"),
        ])),
        (Section.Sprites, new("In a picture",
        [
            new("Pencil", "B"), new("Line", "L"), new("Rectangle", "R"), new("Fill", "G"), new("Erase", "E"), new("Pick up a colour", "I"),
            new("Turn it over, across or down", "X, Y"), new("Colour before, or after", "[, ]"), new("Picture before, or after", "Comma, Full stop"),
            new("Show the picture before", "O"), new("Draw at the cursor", "Enter"),
        ])),
        (Section.Music, new("In music",
        [
            new("Play from here, or stop", "Space"), new("Play from the start", "Shift+Space"), new("Notes", "Z to M, Q to P"), new("End a note", "1"),
            new("Octave up, or down", "+, -"), new("Choose more", "Shift+arrows"), new("Choose all", "Ctrl+A"), new("Higher, or lower", "Ctrl+Up, Ctrl+Down"), new("An octave higher, or lower", "Ctrl+Shift+Up, Down"),
            new("Cut", "Ctrl+X"), new("Clear", "Delete"),
        ])),
        (Section.Screens, new("On a screen", [new("Move the chosen decoration", "Arrows"), new("Delete it", "Delete"), new("Choose nothing", "Esc")])),
    ];

    private static ShortcutGroup Playing(Services.Buttons buttons) => new("In the play window",
    [
        .. Services.Buttons.All.Select(b => new Shortcut(b.Name, Services.Buttons.NameOf(buttons.KeyFor(b.Button)))),
        new("Keep this moment", "F2"), new("Go back to it", "F3"), new("Fast", "F7"), new("Freeze, or go on", "F8"), new("One frame", "F9"), new("Close", "Esc"),
    ]);
}
