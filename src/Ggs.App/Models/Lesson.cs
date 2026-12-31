using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>One thing to do in the first game.</summary>
/// <param name="IsDone">Looks at the project itself, so it does not matter how the user got there.</param>
/// <param name="Go">Opens the right section.</param>
/// <param name="Control">The name of what to use there, for the window to point at.</param>
public sealed record LessonStep(string Title, string Text, Func<Lesson, Project, bool> IsDone, Action<Studio> Go, Func<Project, string> Control);

/// <summary>
/// The first game, step by step: from an empty meadow to a game with an ending. It notices what has been done by
/// looking at the project, never does anything for the user, and is remembered with the project it belongs to.
/// </summary>
public sealed partial class Lesson : ObservableObject
{
    public const string GameName = "My first game";
    /// <summary>How many tiles have to be different before a room counts as painted.</summary>
    private const int Painted = 12, Collected = 3;
    private readonly Studio _studio;
    private readonly Lazy<Project> _start = new(() => Starter.All.First(s => s.Id == Starter.Empty).Load());
    private readonly Lazy<ImmutableHashSet<string>> _readyWords;
    private bool _played, _wasDone;

    public static readonly ImmutableArray<LessonStep> Steps =
    [
        new("Play your game", "It is only an empty meadow, but it runs. Press Play and walk about with the arrow keys. Close the game's window when you have seen it.",
            (l, _) => l._played, s => s.Section = Section.Rooms, _ => "PlayButton"),
        new("Paint the meadow", "Choose a tile on the left, such as path, flowers or water, and paint with it in the room. Rectangle and Fill are quicker for large parts. Leave some grass to walk on.",
            (l, p) => l.Repainted(p) >= Painted, s => { s.Rooms.Open(s.Project.Settings.Player.Room); s.Rooms.Layer = Layer.Tiles; }, _ => "Tiles"),
        new("Add coins to collect", "Under New kind of object, choose Coin. Then click in the room to put down three of them, not all side by side. GGS shows how many the player has in a corner of the screen.",
            (_, p) => Placed(p, TouchAction.Collect) >= Collected, s => { s.Section = Section.Rooms; s.Rooms.Layer = Layer.Objects; }, _ => "NewKind"),
        new("Add someone to talk to", "Under Ready-made event, choose \"Someone to talk to\". Robin now stands in the room, and speaks when the player presses button 1 beside them.",
            (_, p) => Rules(p).Any(r => r.When.Is == "player-uses" && r.Then.Any(t => t.Is is "say" or "ask")), s => s.Section = Section.Events, _ => "ReadyMade"),
        new("Write your own words", "Change what Robin says. Click the words in the event and type your own. Then play, and go and talk to Robin.",
            (l, p) => Rules(p).Any(r => r.When.Is == "player-uses" && r.Then.Any(t => t.Is is "say" or "ask" && t["text"] is { Length: > 0 } words && !l._readyWords.Value.Contains(words))),
            s => { if (s.Project.Events.FirstOrDefault(e => e.Value.Rules.Any(r => r.When.Is == "player-uses")).Key is { } id) s.Events.Open(id); s.Section = Section.Events; }, _ => "Text"),
        new("Add a second room", "Choose \"Add a room\" at the bottom. Then open the full map, and drag from the dot of one room to the other. That makes a way between them.",
            (_, p) => p.Rooms.Count > 1 && p.Rooms.Values.Any(r => r.Exits.Length > 0), s => s.Section = Section.Rooms, p => p.Rooms.Count > 1 ? "Open full map" : "Add a room"),
        new("Add some danger", "Open the second room at the bottom. Under New kind of object, choose Enemy, and click to put one down. The player now has health, and it hurts to touch the enemy.",
            (_, p) => Placed(p, TouchAction.Hurt) > 0, s => { s.Rooms.ShowMap = false; s.Section = Section.Rooms; s.Rooms.Layer = Layer.Objects; }, _ => "NewKind"),
        new("Let the player win", "Stay in the second room. In Events, choose \"The end of the game\" under Ready-made event. Its area is in the room: drag it to where the game should end.",
            (_, p) => Rules(p).Any(r => r.Then.Any(t => t.Is == "ending")), s => s.Section = Section.Events, _ => "ReadyMade"),
        new("Make the player yours", "This is the player. Choose a colour on the right and draw a hat, a beard or a new coat. The small pictures below are the steps of the walk, so change those too.",
            (l, p) => l.Redrawn(p), s => { s.Section = Section.Sprites; s.Art.Open(s.Project.Settings.Player.Sprite, false); }, _ => "Canvas"),
        new("Give your game a title", "Add a title screen, then type the name of your game under Heading, on the right.",
            (_, p) => p.Screens.TryGetValue(ScreenKind.Title, out var t) && Name(t.Heading) is { Length: > 0 } name && name != Name(Screen.Ready(ScreenKind.Title, p.Settings.Name).Heading), s => s.Screens.Open((int)ScreenKind.Title),
            p => p.Screens.ContainsKey(ScreenKind.Title) ? "HeadingBox" : "AddScreenButton"),
        new("Play it to the end", "Play your game from the title to the ending, and change whatever you like. When it is ready, Export the game under Build makes the files for a console or an emulator.",
            (l, _) => l._played, _ => { }, _ => "PlayButton"),
    ];

    public Lesson(Studio studio)
    {
        _studio = studio;
        _readyWords = new(() => [.. ReadyEvent.All.SelectMany(r => { var (p, id, _) = r.AddTo(_start.Value, _start.Value.Settings.Player.Room); return p.Events[id].Rules; })
            .SelectMany(r => r.Then).Where(t => t.Is is "say" or "ask").Select(t => t["text"] ?? "")]);
        studio.ProjectChanged += _ => Look();
        studio.Played += () => { _played = true; Look(); };
    }

    // ---- What the steps look at

    private static string Name(string heading) => string.Join(' ', heading.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static IEnumerable<EventRule> Rules(Project p) => p.Events.Values.SelectMany(e => e.Rules);
    private static int Placed(Project p, TouchAction touch) => p.Rooms.Values.SelectMany(r => r.Objects).Count(o => p.Objects.GetValueOrDefault(o.Kind)?.Touch == touch);
    private int Repainted(Project p)
    {
        // Names, because tiles may have been added or taken out since.
        static List<string?> Names(Project p, Room r) => [.. r.Tiles.Select(c => p.Tilesets[r.Tileset].Tiles[c.Index].Name)];
        string id = _start.Value.Settings.Player.Room;
        if (!p.Rooms.TryGetValue(id, out var room)) return Painted; // it was replaced by something of the user's own
        var before = _start.Value.Rooms[id];
        return (room.Width, room.Height) != (before.Width, before.Height) ? Painted : Names(p, room).Zip(Names(_start.Value, before)).Count(t => t.First != t.Second);
    }
    private bool Redrawn(Project p)
    {
        var before = _start.Value;
        if (!p.Sprites.TryGetValue(p.Settings.Player.Sprite, out var now) || p.Settings.Player.Sprite != before.Settings.Player.Sprite) return true;
        var then = before.Sprites[before.Settings.Player.Sprite];
        return now.Frames.Length != then.Frames.Length || now.Frames.Zip(then.Frames).Any(f => !f.First.SequenceEqual(f.Second));
    }

    // ---- Where the user is

    /// <summary>The step, or the number of steps once all are behind. Less than 0 while there is no lesson.</summary>
    public int Index { get; private set; } = -1;
    public bool IsOn => Index >= 0 && _studio.IsOpen;
    public bool IsOver => Index >= Steps.Length;
    public bool HasStep => IsOn && !IsOver;
    private LessonStep? Step => HasStep ? Steps[Index] : null;
    public string Count => HasStep ? $"Step {Index + 1} of {Steps.Length}" : "Finished";
    public double Progress => Math.Max(0, Index) * 100.0 / Steps.Length;
    public string Title => Step?.Title ?? "You made a game";
    public string Text => Step?.Text ?? "It has two rooms, someone to talk to, danger, and an ending. Keep going with it, or open Clockwork Fair to see how larger things are made. The user guide (F1) explains every part.";
    public bool IsDone => Step?.IsDone(this, _studio.Project) == true;
    public bool IsNotDone => HasStep && !IsDone;
    public string NextText => Index == Steps.Length - 1 ? "Finish" : "Next step";
    public bool CanBack => Index > 0;

    /// <summary>Asks the window to point at a control, by its name or the words on it. Null stops pointing.</summary>
    public event Action<string?>? Point;

    /// <summary>Called when a project is opened: goes on where its lesson was left.</summary>
    internal void Attach(string folder)
    {
        (_played, _wasDone) = (false, false);
        Index = _studio.Settings.Lessons.TryGetValue(folder, out int step) ? Math.Clamp(step, 0, Steps.Length) : -1;
        Tell();
    }

    public void Begin() => GoTo(0);

    private void GoTo(int index)
    {
        Index = Math.Clamp(index, 0, Steps.Length);
        (_played, _wasDone) = (false, false);
        _studio.Settings.Lessons[_studio.Folder!] = Index;
        _studio.Settings.Save();
        Point?.Invoke(null);
        Tell();
    }

    private void Look()
    {
        if (!HasStep || IsDone == _wasDone) return;
        _wasDone = IsDone;
        Tell();
    }

    private void Tell() => OnPropertyChanged(string.Empty);

    [RelayCommand]
    private void Next() { if (HasStep) { GoTo(Index + 1); Step?.Go(_studio); } }
    [RelayCommand]
    private void Back() { if (CanBack) { GoTo(Index - 1); Step?.Go(_studio); } }
    [RelayCommand]
    private void Show()
    {
        if (Step is not { } step) return;
        step.Go(_studio);
        Point?.Invoke(step.Control(_studio.Project));
    }
    [RelayCommand]
    private void Leave()
    {
        _studio.Settings.Lessons.Remove(_studio.Folder!);
        _studio.Settings.Save();
        Index = -1;
        Point?.Invoke(null);
        Tell();
    }
}
