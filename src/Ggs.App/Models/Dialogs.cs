using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using Ggs.App.Services;
using Ggs.App.Theme;
using Ggs.Core;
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
    private AppSettings S => studio.Settings;
    /// <summary>The window applies the look when this is raised.</summary>
    public static event Action? LookChanged;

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

    public bool Comfortable { get => S.Comfortable; set => Set(() => S.Comfortable = value); }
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
            _all.AddRange(p.Rooms.Select(r => new SearchResult(r.Value.Name, "Room", "Rooms", "", () => { studio.Rooms.Open(r.Key); return Task.CompletedTask; })));
            _all.AddRange(p.Songs.Select(s => new SearchResult(s.Value.Name, "Music", "Music", "", () => { studio.Music.Open(s.Key, false); return Task.CompletedTask; })));
            _all.AddRange(p.Sounds.Select(s => new SearchResult(s.Value.Name, "Sound", "Music", "", () => { studio.Music.Open(s.Key, true); return Task.CompletedTask; })));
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
