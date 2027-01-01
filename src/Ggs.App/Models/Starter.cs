using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.App.Models;

/// <summary>A small finished game that a new project can begin as.</summary>
public sealed record Starter(string Id, string Name, string About)
{
    public static readonly ImmutableArray<Starter> All =
    [
        new("two-rooms", "Two rooms", "Two plain rooms with a door between them, to build anything in."),
        new("empty", "Empty room", "One empty meadow, with tiles for grass, water, trees, houses and caves."),
        new("adventure", "Adventure", "A village, a forest and a cave. Has people to talk to, a shop, a locked door, a secret and a place to save."),
        new("puzzle", "Puzzle", "Four rooms of stones to push onto plates, and gates that open. Button 2 starts a room again."),
        new("action", "Action", "A sword, blobs that leave coins, something that shoots, gates that open after a fight, and a king to beat."),
        new("platform", "Platform", "Hills, a cave and a tower seen from the side. Has ledges, a crate, lifts, coins, blobs to land on and a flag to reach."),
    ];
    public const string Plain = "two-rooms", Empty = "empty";

    public string Folder => Id == Plain ? Path.Combine(AppContext.BaseDirectory, "starter") : Path.Combine(AppContext.BaseDirectory, "starters", Id);
    public Project Load() => ProjectStore.Load(Folder).Project ?? throw new InvalidOperationException("The starter project is missing. Reinstall GGS.");

    /// <summary>The starter as a new game with a name of its own, which is also on its title screen.</summary>
    public Project Named(string name, ImmutableArray<Target> targets)
    {
        var p = Load();
        p = p with { WordPace = WordPace.Steady, Settings = p.Settings with { Name = name, Author = "", Version = "0.1", Date = DateOnly.FromDateTime(DateTime.Today), Targets = targets } };
        return p.Screens.TryGetValue(ScreenKind.Title, out var title) ? p with { Screens = p.Screens.SetItem(ScreenKind.Title, title with { Heading = Screen.Ready(ScreenKind.Title, name).Heading }) } : p;
    }
}
