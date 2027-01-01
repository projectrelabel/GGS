using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>A line of the undo history.</summary>
/// <param name="Steps">How many changes are in the project at this point.</param>
/// <param name="Where">What was changed, by its name, or nothing.</param>
/// <param name="Undone">It was taken back, and can be done again.</param>
public sealed record PastLine(int Steps, string Words, string Where, bool Undone, bool IsNow, bool IsSaved)
{
    public string Mark => string.Join(", ", new[] { IsNow ? "now" : Undone ? "undone" : "", IsSaved ? "saved" : "" }.Where(s => s.Length > 0)) is { Length: > 0 } s ? char.ToUpperInvariant(s[0]) + s[1..] : "";
    /// <summary>For screen readers, which read a line as a whole.</summary>
    public override string ToString() => string.Join(", ", new[] { Words, Where, Mark.ToLowerInvariant() }.Where(s => s.Length > 0));
}

public sealed partial class Studio
{
    // ---- Problems, by the section that they are in

    /// <summary>What is wrong with the project as it is now, whether or not it was built.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProblemsHere), nameof(HasProblemsHere), nameof(ProblemsHereText), nameof(AllProblems))] public partial ImmutableArray<Diagnostic> Findings { get; private set; } = [];

    /// <summary>The problems to solve in a section. Those of the last build are only known to the build.</summary>
    public ImmutableArray<Diagnostic> ProblemsIn(Section section) => [.. AllProblems.Where(d => SectionOf(d) == section)];
    /// <summary>The same in every section, those that stop the game from building first.</summary>
    public ImmutableArray<Diagnostic> AllProblems => !IsOpen ? []
        : [.. Findings.Concat(BuildWorked == false ? Problems.Except(Findings) : []).Where(d => d.Severity != Severity.Info).OrderBy(d => d.Severity == Severity.Error ? 0 : 1)];
    public ImmutableArray<Diagnostic> ProblemsHere => ProblemsIn(Section);
    public bool HasProblemsHere => Section != Section.Build && !ProblemsHere.IsEmpty; // that page lists them anyway
    public string ProblemsHereText => ProblemsHere.Length is var n && n == 1 ? "1 problem here" : $"{n} problems here";

    /// <summary>Where a problem is solved.</summary>
    public Section SectionOf(Diagnostic problem) => problem.File switch
    {
        null => Section.Build,
        var f when f.StartsWith("rooms/", StringComparison.Ordinal) || f.StartsWith("objects/", StringComparison.Ordinal) => Section.Rooms,
        var f when f.StartsWith("sprites/", StringComparison.Ordinal) || f.StartsWith("tiles/", StringComparison.Ordinal) || f.StartsWith("palettes/", StringComparison.Ordinal) => Section.Sprites,
        var f when f.StartsWith("events/", StringComparison.Ordinal) => Section.Events,
        var f when f.StartsWith("music/", StringComparison.Ordinal) || f.StartsWith("sounds/", StringComparison.Ordinal) => Section.Music,
        var f when f.StartsWith("scripts/", StringComparison.Ordinal) => Section.Code,
        ProjectStore.ProjectFile when problem.Code is "GGS163" or "GGS164" or "GGS160" or "GGS161" or "GGS162" => Section.Events, // people and variables
        ProjectStore.ProjectFile => Screens.IndexOf(problem) >= 0 ? Section.Screens : Section.Rooms,
        _ => Section.Build,
    };

    // ---- The history of changes

    /// <summary>Every change, the latest first, and at the end the project as it was before them.</summary>
    public ImmutableArray<PastLine> Past
    {
        get
        {
            if (Session is not { } session) return [];
            var history = session.History;
            int done = session.Done;
            bool Saved(Project p) => ReferenceEquals(p, session.LastSaved);
            var lines = ImmutableArray.CreateBuilder<PastLine>(history.Length + 1);
            for (int i = history.Length; i > 0; i--)
                lines.Add(new(i, history[i - 1].Label, Uses.Changed(history[i - 1].Before, history[i - 1].After) ?? "", i > done, i == done, Saved(history[i - 1].After)));
            lines.Add(new(0, "Before these changes", "", false, done == 0, Saved(history.IsEmpty ? session.Project : history[0].Before)));
            return lines.MoveToImmutable();
        }
    }
    public void GoToPast(int steps) => Session?.GoTo(steps);
    /// <summary>The window shows the history when this is raised.</summary>
    public event Action? PastAsked;

    // ---- Where something is used

    /// <summary>Lists every place that uses something, each a click away.</summary>
    public Task ShowUsesAsync(Sought what, string id, int tile = -1) => !IsOpen ? Task.CompletedTask
        : Shell.ShowDialogAsync(new UsesDialog(this, NameOf(what, id, tile), Uses.Of(Project, what, id, tile)));

    private string NameOf(Sought what, string id, int tile) => what switch
    {
        Sought.Kind => Project.Objects[id].Name,
        Sought.Room => Project.Rooms[id].Name,
        Sought.Sound => Project.Sounds[id].Name,
        Sought.Song => Project.Songs[id].Name,
        Sought.Tile => Project.Tilesets[id].Tiles[tile].Name ?? $"tile {tile} of {id}",
        _ => id,
    };

    /// <summary>What "find where this is used" means for what is on screen, or null.</summary>
    private (Sought What, string Id)? InHand => !IsOpen ? null : Section switch
    {
        Section.Rooms => Rooms.ChosenKind is { } kind ? (Sought.Kind, kind) : (Sought.Room, Rooms.RoomId),
        Section.Sprites when Art.HasArt => (Art.IsTiles ? Sought.Tileset : Sought.Sprite, Art.Id),
        Section.Music when Music.HasAnything => (Music.IsSound ? Sought.Sound : Sought.Song, Music.Id),
        _ => null,
    };

    /// <summary>Opens the place, with the thing that uses it chosen.</summary>
    public void GoTo(Use use)
    {
        if (!IsOpen) return;
        switch (use.Place)
        {
            case UsePlace.Room when Project.Rooms.TryGetValue(use.Id, out var room):
                Rooms.Open(use.Id);
                if (use.Index >= 0 && use.Index < room.Objects.Length) Rooms.Choose(new(Thing.Object, use.Index));
                break;
            case UsePlace.Event when Project.Events.ContainsKey(use.Id): Events.Open(use.Id, use.Index); break;
            case UsePlace.Kind when Project.Objects.ContainsKey(use.Id): Rooms.OpenKind(use.Id); break;
            case UsePlace.Player: Rooms.Open(Project.Settings.Player.Room); Rooms.Choose(ObjectChoice.Player); break;
            case UsePlace.Screen: if (Screens.IndexOf(use.Id) is >= 0 and var screen) Screens.Open(screen); break;
            case UsePlace.OnScreen: Screens.Open(ScreensEditor.Play); break;
            case UsePlace.Person: Section = Section.Events; break;
            case UsePlace.Code: Code.Open(use.Id); break;
        }
    }
}

public sealed partial class UsesDialog(Studio studio, string name, ImmutableArray<Use> uses) : DialogModel($"Where \"{name}\" is used")
{
    public ImmutableArray<Use> Uses { get; } = uses;
    public string Summary => Uses.Length switch { 0 => "Nothing uses it, so nothing else changes if you delete it.", 1 => "One place uses it. Click to go there.", var n => $"{n} places use it. Click one to go there." };
    /// <summary>One dialog at a time, so this one makes way for the place.</summary>
    [RelayCommand] private void Open(Use use) { Finish(null); studio.GoTo(use); }
}
