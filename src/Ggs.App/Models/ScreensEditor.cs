using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>The Screens section: the title, game over and ending, and the counts that are on screen during play.</summary>
public sealed class ScreensEditor(Studio studio) : ObservableObject
{
    /// <summary>The fourth entry of the list.</summary>
    public const int Play = 3;

    public Studio Studio => studio;
    /// <summary>The preview redraws when this is raised.</summary>
    public event Action? Redraw;

    private Kept _names, _rooms, _music, _variables;
    private int _index;
    public int Index { get => _index; set { if (value is < 0 or > Play || value == _index) return; _index = value; Refresh(); studio.Touch(); } }
    public IReadOnlyList<string> Names => _names.Of(Enum.GetValues<ScreenKind>().Select(k => studio.IsOpen && studio.Project.Screens.ContainsKey(k) ? Screen.Name(k) : $"{Screen.Name(k)} (not used)").Append("During play"));

    public void Refresh() { OnPropertyChanged(string.Empty); Redraw?.Invoke(); }
    /// <summary>Only the picture, while a value is being dragged.</summary>
    public void Draw() => Redraw?.Invoke();
    public void Open(int index) { studio.Section = Section.Screens; Index = index; Refresh(); }

    // ---- The title, game over and ending

    public ScreenKind Kind => (ScreenKind)Math.Min(_index, 2);
    public bool IsPlay => _index == Play;
    public string Title => IsPlay ? "During play" : Screen.Name(Kind);
    public Screen? Current => studio.IsOpen && !IsPlay ? studio.Project.Screens.GetValueOrDefault(Kind) : null;
    public bool HasScreen => Current is not null;
    public bool HasNoScreen => !IsPlay && !HasScreen;
    public bool HasPreview => IsPlay || HasScreen;
    public bool HasChoices => HasScreen && Kind != ScreenKind.Ending;

    public string Without => Kind switch
    {
        ScreenKind.Title => "The game starts straight away. A title screen shows its name first, and lets players continue a saved game.",
        ScreenKind.GameOver => "When the player loses, the room starts again straight away. A game over screen lets them choose to try again or give up.",
        _ => "Nothing ends the game yet. An ending thanks the player, and then goes back to the start.",
    };
    public string AddText => Kind switch { ScreenKind.Title => "Add a title screen", ScreenKind.GameOver => "Add a game over screen", _ => "Add an ending" };
    private bool Uses(string part) => studio.Project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(p => p.Is == part);
    public string Note => !studio.IsOpen ? "" : Kind switch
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
        if (HasScreen) studio.Edit($"Remove the {(Kind == ScreenKind.Ending ? "ending" : Screen.Name(Kind).ToLowerInvariant())}", p => p with { Screens = p.Screens.Remove(Kind) });
    }

    private void Edit(string label, Func<Screen, Screen> edit, string? mergeKey = null)
    {
        if (Current is not { } now || edit(now) is var next && next == now) return;
        var kind = Kind;
        studio.Edit(label, p => p with { Screens = p.Screens.SetItem(kind, next) }, mergeKey is null ? null : $"screen-{kind}-{mergeKey}");
    }
    private static string Clean(string? text) => (text ?? "").Replace("\r", "");
    public string Heading { get => Current?.Heading ?? ""; set => Edit("Change the heading", s => s with { Heading = Clean(value) }, "heading"); }
    public string Words { get => Current?.Words ?? ""; set => Edit("Change the words", s => s with { Words = Clean(value) }, "words"); }
    public string First { get => Current?.First ?? ""; set => Edit("Change the first choice", s => s with { First = Clean(value) }, "first"); }
    public string Second { get => Current?.Second ?? ""; set => Edit("Change the second choice", s => s with { Second = Clean(value) }, "second"); }
    public string FirstLabel => Kind == ScreenKind.Title ? "Starts a new game" : "Starts the room again";
    public string SecondLabel => Kind == ScreenKind.Title ? "Goes on with the saved game" : "Gives up";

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
    public string Problem => !studio.IsOpen ? "" : string.Join("\n", Validator.Check(studio.Project).Where(d => IndexOf(d) == _index).Select(d => d.Fix is null ? d.Message : $"{d.Message} {d.Fix}"));
    /// <summary>The entry of the list that a problem is about, or -1 if it is about something else.</summary>
    public static int IndexOf(Diagnostic problem)
    {
        if (problem.File != ProjectStore.ProjectFile || string.CompareOrdinal(problem.Code, "GGS180") < 0 || string.CompareOrdinal(problem.Code, "GGS188") > 0) return -1;
        foreach (var kind in Enum.GetValues<ScreenKind>()) if (problem.Message.StartsWith(Screen.Name(kind) + ":", StringComparison.Ordinal)) return (int)kind;
        return Play;
    }
}
