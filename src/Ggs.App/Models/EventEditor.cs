using System.Collections.Immutable;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>The Events section: one event at a time, and the variables all events share.</summary>
public sealed class EventEditor(Studio studio) : ObservableObject
{
    private Kept _sheetNames, _roomNames;

    public Studio Studio => studio;
    /// <summary>Raised when the event on screen, or anything it can name, may have changed.</summary>
    public event Action? Changed;

    public string? SheetId { get; private set; }
    public EventSheet? Sheet => studio.IsOpen && SheetId is not null ? studio.Project.Events.GetValueOrDefault(SheetId) : null;
    public bool HasSheet => Sheet is not null;
    public bool HasNoSheet => !HasSheet;
    private Room? Room => Sheet?.Room is { } id ? studio.Project.Rooms.GetValueOrDefault(id) : null;

    public void Refresh()
    {
        if (studio.IsOpen && Sheet is null) SheetId = studio.Project.Events.Keys.FirstOrDefault();
        OnPropertyChanged(string.Empty);
        Changed?.Invoke();
    }

    // ---- Events

    private string[] Ids => studio.IsOpen ? [.. studio.Project.Events.Keys] : [];
    public IReadOnlyList<string> SheetNames => _sheetNames.Of(Ids.Select(id => studio.Project.Events[id] is var e && e.Room is { } r && studio.Project.Rooms.TryGetValue(r, out var room) ? $"{e.Name} ({room.Name})" : e.Name));
    public int SheetIndex { get => Array.IndexOf(Ids, SheetId); set { if (value >= 0 && value < Ids.Length && Ids[value] != SheetId) Open(Ids[value]); } }

    public void Open(string id)
    {
        SheetId = id;
        studio.Section = Section.Events;
        Refresh();
        studio.Touch();
    }

    public string SheetName
    {
        get => Sheet?.Name ?? "Events";
        set { if (Sheet is not null && !string.IsNullOrWhiteSpace(value) && value != Sheet.Name) Edit("Rename the event", s => s with { Name = value }, "event-name"); }
    }

    public IReadOnlyList<string> RoomNames => _roomNames.Of(studio.IsOpen ? ["Every room", .. studio.Project.Rooms.Values.Select(r => r.Name)] : []);
    public int RoomIndex
    {
        get => Sheet?.Room is { } id ? 1 + studio.Project.Rooms.Keys.ToList().IndexOf(id) : 0;
        set
        {
            if (Sheet is null || value < 0 || value == RoomIndex) return;
            string? room = value == 0 ? null : studio.Project.Rooms.Keys.ElementAt(value - 1);
            Edit("Move the event to another room", s => s with { Room = room });
        }
    }

    public void Add(string? room) => Create("New event", room, new(EventCatalogue.Find("room-starts")!.Create(), [], [EventCatalogue.Find("say")!.Create()]));

    /// <summary>An event that already says when it happens, made from something chosen in a room.</summary>
    public void AddFor(string room, string? thing, string? area)
    {
        var at = studio.Project.Rooms[room];
        string kind = thing is not null ? studio.Project.Objects.GetValueOrDefault(at.Objects.First(o => o.Name == thing).Kind)?.Pushable == true && at.Triggers.Length > 0 ? "object-enters" : studio.Project.Objects.GetValueOrDefault(at.Objects.First(o => o.Name == thing).Kind) is { Solid: false } or { Touch: not TouchAction.None } ? "player-touches" : "player-uses" : "player-enters";
        var when = Fill(EventCatalogue.Find(kind)!, at);
        if (thing is not null) when = when.With("object", thing);
        if (area is not null) when = when.With("trigger", area);
        Create(thing ?? area ?? "New event", room, new(when, [], [EventCatalogue.Find("say")!.Create()]));
    }

    private void Create(string name, string? room, EventRule rule)
    {
        string id = ProjectEdit.NewId(name, studio.Project.Events.ContainsKey, "event");
        name = ProjectEdit.NewName(name, studio.Project.Events.Values.Select(e => e.Name));
        studio.Edit("Add an event", p => p with { Events = p.Events.Add(id, new(name, room, [rule])) });
        Open(id);
    }

    public void Delete()
    {
        if (SheetId is not { } id || Sheet is null) return;
        studio.Edit("Delete the event", p => p with { Events = p.Events.Remove(id) });
    }

    private void Edit(string label, Func<EventSheet, EventSheet> edit, string? mergeKey = null)
    {
        if (Sheet is null) return;
        string id = SheetId!;
        studio.Edit(label, p => p with { Events = p.Events.SetItem(id, edit(p.Events[id])) }, mergeKey is null ? null : $"{mergeKey}-{id}");
    }

    // ---- Rules

    public void AddRule() => Edit("Add a rule", s => s with { Rules = s.Rules.Add(new(EventCatalogue.Find("room-starts")!.Create(), [], [])) });
    public void DeleteRule(int rule) => Edit("Delete the rule", s => s with { Rules = s.Rules.RemoveAt(rule) });
    private void EditRule(string label, int rule, Func<EventRule, EventRule> edit, string? mergeKey = null) =>
        Edit(label, s => s with { Rules = s.Rules.SetItem(rule, edit(s.Rules[rule])) }, mergeKey);

    public static ImmutableArray<EventPart> Parts(EventRule rule, PartRole role) => role switch { PartRole.When => [rule.When], PartRole.If => rule.If, _ => rule.Then };
    private static EventRule WithParts(EventRule rule, PartRole role, ImmutableArray<EventPart> parts) =>
        role switch { PartRole.When => rule with { When = parts[0] }, PartRole.If => rule with { If = parts }, _ => rule with { Then = parts } };

    /// <summary>What can be chosen here. Parts about areas, objects and tiles need an event that belongs to one room.</summary>
    public IEnumerable<PartKind> KindsFor(PartRole role) => EventCatalogue.Kinds.Where(k => k.Role == role && (Room is not null || !k.NeedsRoom));

    public void ChooseWhen(int rule, PartKind kind)
    {
        if (Sheet!.Rules[rule].When.Is != kind.Id) Insert("Change when it happens", kind, (p, part) => WithParts(p, PartRole.When, [part]), rule);
    }
    public void AddPart(int rule, PartRole role, PartKind kind) =>
        Insert(role == PartRole.If ? "Add a condition" : "Add an action", kind, (r, part) => WithParts(r, role, Parts(r, role).Add(part)), rule);

    private void Insert(string label, PartKind kind, Func<EventRule, EventPart, EventRule> place, int rule)
    {
        if (Sheet is null) return;
        var part = Fill(kind, Room);
        string id = SheetId!;
        studio.Edit(label, p =>
        {
            // The first use of a variable makes one, so that nobody has to go and declare it first.
            if (kind.Fields.Any(f => f.Type == FieldType.Variable) && p.Variables.IsEmpty)
            {
                p = p with { Variables = [new("counter")] };
                part = part.With("variable", "counter");
            }
            // In the same way, the first sound or tune an event asks for is made on the spot.
            if (kind.Fields.Any(f => f.Type == FieldType.Sound) && p.Sounds.IsEmpty)
            {
                p = p with { Sounds = p.Sounds.Add("blip", Core.Sound.SoundEffect.Starters[0]) };
                part = part.With("sound", "blip");
            }
            if (kind.Fields.Any(f => f.Type == FieldType.Song) && p.Songs.IsEmpty)
            {
                p = p with { Songs = p.Songs.Add("music", SongEdit.New("New music")) };
                part = part.With("song", "music");
            }
            if (kind.Fields.Any(f => f.Type == FieldType.Screen) && p.Cards.IsEmpty)
            {
                p = p with { Cards = p.Cards.Add("chapter-1", Screen.Story(1)) };
                part = part.With("screen", "chapter-1");
            }
            var sheet = p.Events[id];
            return p with { Events = p.Events.SetItem(id, sheet with { Rules = sheet.Rules.SetItem(rule, place(sheet.Rules[rule], part)) }) };
        });
    }

    /// <summary>A new part with something sensible already chosen in every field.</summary>
    private EventPart Fill(PartKind kind, Room? room)
    {
        var part = kind.Create();
        foreach (var f in kind.Fields)
            if (f.Default.Length == 0 && Choices(f.Type, room) is [var first, ..]) part = part.With(f.Name, first.Value);
        return part;
    }

    public void RemovePart(int rule, PartRole role, int index) => EditRule(role == PartRole.If ? "Remove the condition" : "Remove the action", rule, r => WithParts(r, role, Parts(r, role).RemoveAt(index)));

    public void MovePart(int rule, PartRole role, int index, int by) => EditRule("Reorder", rule, r =>
    {
        var parts = Parts(r, role);
        return index + by < 0 || index + by >= parts.Length ? r : WithParts(r, role, parts.RemoveAt(index).Insert(index + by, parts[index]));
    });

    public void SetField(int rule, PartRole role, int index, string field, string value)
    {
        if (Sheet is null || Parts(Sheet.Rules[rule], role)[index][field] == value) return;
        EditRule("Change the event", rule, r => WithParts(r, role, Parts(r, role).SetItem(index, Parts(r, role)[index].With(field, value))), $"{rule}-{role}-{index}-{field}");
    }

    // ---- What fields can hold

    public ImmutableArray<(string Value, string Label)> Choices(FieldType type) => Choices(type, Room);
    private ImmutableArray<(string Value, string Label)> Choices(FieldType type, Room? room)
    {
        var p = studio.Project;
        static (string, string) Same(string s) => (s, s);
        return type switch
        {
            FieldType.Variable => [.. p.Variables.Select(v => Same(v.Name))],
            FieldType.Trigger => [.. room?.Triggers.Select(t => Same(t.Name)) ?? []],
            FieldType.Object => [.. room?.Objects.Select(o => Same(o.Name)) ?? []],
            FieldType.Kind => [.. p.Objects.Select(o => (o.Key, o.Value.Name))],
            FieldType.Room => [.. p.Rooms.Select(r => (r.Key, r.Value.Name))],
            FieldType.Tile => room is null ? [] : [.. p.Tilesets[room.Tileset].Tiles.Select((t, i) => (t.Name ?? $"#{i}", t.Name ?? $"Tile {i}"))],
            FieldType.Compare => [.. EventCatalogue.Comparisons.Select(c => Same(c.Words))],
            FieldType.Sound => [.. p.Sounds.Select(s => (s.Key, s.Value.Name))],
            FieldType.Screen => [.. p.Cards.Select(c => (c.Key, c.Value.Title))],
            FieldType.Song => [.. p.Songs.Select(s => (s.Key, s.Value.Name))],
            FieldType.Button => [Same("1"), Same("2")],
            FieldType.Script => [.. EventCatalogue.FunctionsIn(p).Select(Same)],
            _ => [],
        };
    }

    public ImmutableArray<Diagnostic> Problems => Sheet is null ? [] : [.. Validator.Check(studio.Project).Where(d => d.File == $"events/{SheetId}.json")];

    /// <summary>The whole event as sentences.</summary>
    public string Reading
    {
        get
        {
            if (Sheet is not { } sheet) return "";
            string Say(EventPart p) => EventCatalogue.Describe(
                p.Is == "go-to" && studio.Project.Rooms.TryGetValue(p["room"], out var to) ? p.With("room", to.Name)
                : p.Is == "player-touches-any" && studio.Project.Objects.TryGetValue(p["kind"], out var kind) ? p.With("kind", kind.Name)
                : p.Is == "play-music" && studio.Project.Songs.TryGetValue(p["song"], out var song) ? p.With("song", song.Name)
                : p.Is == "show-screen" && studio.Project.Cards.TryGetValue(p["screen"], out var card) ? p.With("screen", card.Title)
                : p.Is == "play-sound" && studio.Project.Sounds.TryGetValue(p["sound"], out var sound) ? p.With("sound", sound.Name) : p);
            return string.Join("\n\n", sheet.Rules.Select(r =>
                $"When {Say(r.When)}{(r.If.IsEmpty ? "" : $", if {string.Join(" and ", r.If.Select(Say))}")}, " + (r.Then.IsEmpty ? "nothing happens yet." : string.Join(", then ", r.Then.Select(Say)) + (r.Then[^1].Is == "say" ? "" : "."))));
        }
    }

    // ---- Variables

    public ImmutableArray<Variable> Variables => studio.IsOpen ? studio.Project.Variables : [];
    public bool HasNoVariables => Variables.IsEmpty;
    public void AddVariable() => studio.Edit("Add a variable", p => p with { Variables = p.Variables.Add(new(ProjectEdit.NewId("variable", id => p.Variables.Any(v => v.Name == id)))) });
    public void RenameVariable(string from, string typed)
    {
        if (string.IsNullOrWhiteSpace(typed) || typed == from) return;
        string to = ProjectEdit.NewId(typed, id => id != from && Variables.Any(v => v.Name == id), "variable");
        studio.Edit("Rename the variable", p => ProjectEdit.RenameVariable(p, from, to));
    }
    public void SetStart(string name, byte start) => studio.Edit("Change where the variable starts", p => p with { Variables = [.. p.Variables.Select(v => v.Name == name ? v with { Start = start } : v)] }, $"start-{name}");
    public async Task DeleteVariableAsync(string name)
    {
        int uses = ProjectEdit.CountVariableUses(studio.Project, name);
        if (uses > 0 && await studio.Shell.AskAsync($"Delete {name}?", $"The game uses it in {uses.ToString(CultureInfo.CurrentCulture)} {(uses == 1 ? "place" : "places")}. The game will not build until those are changed. You can undo this.", "Delete", danger: true) != Services.Answer.Yes) return;
        studio.Edit("Delete the variable", p => p with { Variables = p.Variables.RemoveAll(v => v.Name == name), Hud = p.Hud.RemoveAll(h => h.Variable == name) });
    }
}
