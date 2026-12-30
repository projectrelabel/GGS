using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ggs.App.Services;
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

public sealed partial class NewProjectDialog(Studio studio) : DialogModel("New project")
{
    [ObservableProperty] public partial string Name { get; set; } = "My game";
    [ObservableProperty] public partial string Parent { get; set; } = Path.Combine(HomeFolder, "GGS projects");
    private static string HomeFolder => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) is { Length: > 0 } documents ? documents : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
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
        if (await studio.CreateAsync(Name.Trim(), Parent, targets) is { } error) studio.Shell.Notify(error, isError: true);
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
    private AppSettings S => studio.Settings;
    /// <summary>The window applies the look when this is raised.</summary>
    public static event Action? LookChanged;

    public int ThemeIndex { get => (int)S.Theme; set { if (value >= 0) Set(() => S.Theme = (LookChoice)value); } }
    public bool Comfortable { get => S.Comfortable; set => Set(() => S.Comfortable = value); }
    public bool ReduceMotion { get => S.ReduceMotion; set => Set(() => S.ReduceMotion = value); }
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
        OnPropertyChanged(string.Empty);
        LookChanged?.Invoke();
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
