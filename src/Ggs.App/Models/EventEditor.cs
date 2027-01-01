using Ggs.Compiler;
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
        studio.Tell(() => OnPropertyChanged(string.Empty));
        Changed?.Invoke();
        TalkChanged?.Invoke();
    }

    // ---- Events

    private string[] Ids => studio.IsOpen ? [.. studio.Project.Events.Keys] : [];
    public IReadOnlyList<string> SheetNames => _sheetNames.Of(Ids.Select(id => studio.Project.Events[id] is var e && e.Room is { } r && studio.Project.Rooms.TryGetValue(r, out var room) ? $"{e.Name} ({room.Name})" : e.Name));
    public int SheetIndex { get => Array.IndexOf(Ids, SheetId); set { if (value >= 0 && value < Ids.Length && Ids[value] != SheetId) Open(Ids[value]); } }

    /// <param name="rule">A rule to bring into view, or -1.</param>
    public void Open(string id, int rule = -1)
    {
        SheetId = id;
        studio.Section = Section.Events;
        Refresh();
        studio.Touch();
        if (rule >= 0) { Fold(rule, false); Pointed?.Invoke(rule); }
    }
    /// <summary>A rule to show, wherever the page was scrolled to.</summary>
    public event Action<int>? Pointed;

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

    /// <summary>What a ready-made event put into the room, until something else is opened.</summary>
    public string AddedNote { get; private set; } = "";
    private string? _addedTo;

    /// <summary>Adds an event that works at once, to the room that is open in Rooms.</summary>
    public void AddReady(ReadyEvent ready)
    {
        string room = studio.Rooms.RoomId, id = "";
        ImmutableArray<string> added = [];
        if (!ready.Fits(studio.Project, room))
        {
            (AddedNote, _addedTo) = ($"\"{studio.Project.Rooms[room].Name}\" is full: a room holds at most {Validator.ObjectsPerRoom} objects. Take one out, or choose another room in Rooms.", SheetId);
            Refresh();
            return;
        }
        studio.Edit("Add a ready-made event", p => { (p, id, added) = ready.AddTo(p, room); return p; });
        string things = string.Join(" and ", added.Select(a => $"\"{a}\""));
        (AddedNote, _addedTo) = (added.IsEmpty ? "" : $"This added {things} to \"{studio.Project.Rooms[room].Name}\". Drag {(added.Length == 1 ? "it" : "them")} to the right place in Rooms.", id);
        Open(id);
    }
    public bool ShowsAddedNote => AddedNote.Length > 0 && SheetId == _addedTo;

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

    // ---- Copies

    public bool CanPaste => studio.Copied is EventSheet || HasRuleToPaste;
    public bool HasRuleToPaste => studio.Copied is EventRule && HasSheet;
    internal void CopiedChanged() => Changed?.Invoke();

    public Task CopySheetAsync() => Sheet is { } sheet ? studio.CopyAsync(sheet, sheet.Name + "\n\n" + Reading, "Event copied. Paste it here, or while a room is open to put it there.") : Task.CompletedTask;
    public Task CopyRuleAsync(int rule) => Sheet is { } sheet ? studio.CopyAsync(sheet.Rules[rule], EventCatalogue.Describe(sheet.Rules[rule].When), "Rule copied. Paste it into this event or another.") : Task.CompletedTask;

    /// <summary>A copied event becomes a new one, and a copied rule goes to the end of the event on screen.</summary>
    /// <param name="room">Where the event goes, or null for where it was copied from.</param>
    public Task PasteAsync(string? room = null)
    {
        ImmutableArray<string> missing = [];
        if (studio.Copied is EventSheet sheet)
        {
            room ??= sheet.Room is { } from && studio.Project.Rooms.ContainsKey(from) ? from : null;
            string name = ProjectEdit.CopyName(sheet.Name, studio.Project.Events.Values.Select(e => e.Name));
            string id = ProjectEdit.NewId(name, studio.Project.Events.ContainsKey, "event");
            missing = ProjectEdit.Missing(studio.Project, room, sheet.Rules);
            studio.Edit("Paste the event", p => p with { Events = p.Events.Add(id, sheet with { Name = name, Room = room }) });
            Open(id);
        }
        else if (studio.Copied is EventRule rule)
        {
            if (Sheet is null) { studio.Shell.Notify("Open an event to paste the rule into."); return Task.CompletedTask; }
            missing = ProjectEdit.Missing(studio.Project, Sheet.Room, [rule]);
            Edit("Paste the rule", s => s with { Rules = s.Rules.Add(rule) });
        }
        if (!missing.IsEmpty) studio.Shell.Notify($"This room has no {string.Join(" or ", missing.Take(3).Select(m => $"\"{m}\""))}{(missing.Length > 3 ? " and more" : "")}. Choose what the {(studio.Copied is EventRule ? "rule" : "event")} should use instead.");
        return Task.CompletedTask;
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
    public IEnumerable<PartKind> KindsFor(PartRole role) => EventCatalogue.Kinds.Where(k => k.Role == role && (Room is not null || !k.NeedsRoom) && !(k.Id is EventCatalogue.IfAnswer or EventCatalogue.AfterAnswer));

    /// <summary>What can be done at the end of a rule, or after one answer. Another question inside an answer would take over the answers below it, so only the last one can have it.</summary>
    public IEnumerable<PartKind> ActionsFor(int rule, int divider = -1)
    {
        var then = Sheet!.Rules[rule].Then;
        bool inside = divider >= 0 && BranchEnd(then, divider) < then.Length;
        var kinds = KindsFor(PartRole.Then).Where(k => k.Id != "ask" || !inside);
        return divider < 0 && UnusedAnswer(then) > 0 ? kinds.Append(EventCatalogue.Find(EventCatalogue.IfAnswer)!) : kinds;
    }

    private static int LastQuestion(ImmutableArray<EventPart> then) => EventCatalogue.QuestionFor(then, then.Length);
    /// <summary>The first answer to the last question that nothing waits for yet, or 0.</summary>
    private static int UnusedAnswer(ImmutableArray<EventPart> then)
    {
        int ask = LastQuestion(then);
        if (ask < 0) return 0;
        var used = then.Skip(ask).Where(p => p.Is == EventCatalogue.IfAnswer).Select(p => p.Number("answer")).ToHashSet();
        return Enumerable.Range(1, EventCatalogue.Answers(then[ask]).Length).FirstOrDefault(n => !used.Contains(n));
    }
    private static int BranchEnd(ImmutableArray<EventPart> then, int divider)
    {
        int end = divider + 1;
        while (end < then.Length && !EventCatalogue.IsDivider(then[end])) end++;
        return end;
    }
    /// <summary>Whether a line is only done after one answer.</summary>
    public static bool IsInBranch(ImmutableArray<EventPart> then, int index)
    {
        if (EventCatalogue.IsDivider(then[index])) return false;
        while (--index >= 0) if (EventCatalogue.IsDivider(then[index])) return then[index].Is == EventCatalogue.IfAnswer;
        return false;
    }

    private static EventPart IfAnswer(int answer) => EventCatalogue.Find(EventCatalogue.IfAnswer)!.Create().With("answer", answer.ToString(CultureInfo.InvariantCulture));

    /// <summary>Adds an action at the end of what follows an answer, or at the end of the rule, where it is done after any answer.</summary>
    public void AddAction(int rule, PartKind kind, int divider = -1) => Insert("Add an action", kind, (r, part) =>
    {
        var then = r.Then;
        if (kind.Id == EventCatalogue.IfAnswer)
        {
            int after = LastQuestion(then) + 1;
            while (after < then.Length && then[after].Is != EventCatalogue.AfterAnswer) after++;
            return r with { Then = then.Insert(after, IfAnswer(UnusedAnswer(then))) };
        }
        int at = divider < 0 ? then.Length : BranchEnd(then, divider);
        var added = ImmutableArray.Create(part);
        if (kind.Id == "ask") added = [part, IfAnswer(1), IfAnswer(2)];
        if (divider < 0 && then.Length > 0 && (then[^1].Is == EventCatalogue.IfAnswer || IsInBranch(then, then.Length - 1))) added = added.Insert(0, EventCatalogue.Find(EventCatalogue.AfterAnswer)!.Create());
        return r with { Then = then.InsertRange(at, added) };
    }, rule);

    public void ChooseWhen(int rule, PartKind kind)
    {
        if (Sheet!.Rules[rule].When.Is != kind.Id) Insert("Change when it happens", kind, (p, part) => WithParts(p, PartRole.When, [part]), rule);
    }
    public void AddPart(int rule, PartRole role, PartKind kind)
    {
        if (role == PartRole.Then) AddAction(rule, kind);
        else Insert("Add a condition", kind, (r, part) => r with { If = r.If.Add(part) }, rule);
    }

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

    public void RemovePart(int rule, PartRole role, int index)
    {
        if (Sheet is null) return;
        if (role == PartRole.Then && Sheet.Rules[rule].Then[index].Is == "ask")
            // Its answers go with it. What followed them stays, for the user to keep or remove.
            EditRule("Remove the question", rule, r => r with { Then = [.. r.Then.Where((p, i) => i != index && !(EventCatalogue.IsDivider(p) && EventCatalogue.QuestionFor(r.Then, i) == index))] });
        else EditRule(role == PartRole.If ? "Remove the condition" : "Remove the action", rule, r => WithParts(r, role, Parts(r, role).RemoveAt(index)));
    }

    public void MoveRule(int from, int to)
    {
        if (Sheet is null || from == to || to < 0 || to >= Sheet.Rules.Length) return;
        Edit("Move the rule", s => s with { Rules = s.Rules.RemoveAt(from).Insert(to, s.Rules[from]) });
    }

    // ---- Rules that are folded to one line. A rule cannot be edited while it is, so it stays the same object.

    private readonly HashSet<EventRule> _folded = new(ReferenceEqualityComparer.Instance);
    public bool IsFolded(EventRule rule) => _folded.Contains(rule);
    public bool AllFolded => Sheet is { Rules.IsEmpty: false } s && s.Rules.All(IsFolded);
    public void Fold(int rule, bool folded)
    {
        if (Sheet is null || rule < 0 || rule >= Sheet.Rules.Length) return;
        if (folded ? _folded.Add(Sheet.Rules[rule]) : _folded.Remove(Sheet.Rules[rule])) Changed?.Invoke();
    }
    public void FoldAll(bool folded)
    {
        if (Sheet is null) return;
        foreach (var rule in Sheet.Rules) if (folded) _folded.Add(rule); else _folded.Remove(rule);
        Changed?.Invoke();
    }

    // ---- Places, chosen by a click in the room

    public static bool HasPlace(EventPart part) => EventCatalogue.Find(part.Is) is { } kind && kind.Fields.Any(f => f.Name == "x") && kind.Fields.Any(f => f.Name == "y");

    /// <summary>Opens the room that a line is about, and comes back when a place in it was clicked.</summary>
    public void PickPlace(int rule, PartRole role, int index)
    {
        if (Sheet is not { } sheet || SheetId is not { } id) return;
        var part = Parts(sheet.Rules[rule], role)[index];
        string room = part.Is == "go-to" ? part["room"] : sheet.Room ?? studio.Rooms.RoomId;
        if (!studio.Project.Rooms.TryGetValue(room, out var there)) { studio.Shell.Notify("Choose the room first."); return; }
        int size = part.Is is "set-tile" or "look-at" ? 1 : 2; // everything that walks is two tiles wide
        string what = part.Is switch { "set-tile" => "the tile to change", "look-at" => "where to look", "go-to" => "where the player arrives", "walk-player" => "where the player walks to", _ => $"where \"{part["object"]}\" goes" };
        studio.Rooms.Open(room);
        studio.Rooms.Pick = new($"Click {what} in \"{there.Name}\". Esc goes back without a change.", size, size, (part.Number("x"), part.Number("y")),
            (x, y) => part.Is != "go-to" || ProjectEdit.CanStand(studio.Project, room, x, y),
            (x, y) =>
            {
                Open(id, rule);
                if (Sheet is not { } now || rule >= now.Rules.Length || Parts(now.Rules[rule], role) is var parts && (index >= parts.Length || parts[index].Is != part.Is)) return;
                EditRule("Choose a place", rule, r => WithParts(r, role, Parts(r, role).SetItem(index, Parts(r, role)[index].With("x", x.ToString(CultureInfo.InvariantCulture)).With("y", y.ToString(CultureInfo.InvariantCulture)))));
            },
            () => Open(id, rule));
    }

    public void MovePart(int rule, PartRole role, int index, int by) => EditRule("Reorder", rule, r =>
    {
        var parts = Parts(r, role);
        return index + by < 0 || index + by >= parts.Length ? r : WithParts(r, role, parts.RemoveAt(index).Insert(index + by, parts[index]));
    });

    public void SetField(int rule, PartRole role, int index, string field, string value)
    {
        if (Sheet is null || Parts(Sheet.Rules[rule], role)[index][field] == value) return;
        if (value == SomeoneNew)
        {
            string id = SheetId!;
            studio.Edit("Add a person", p =>
            {
                (p, string who) = WithSomeone(p);
                var sheet = p.Events[id];
                return p with { Events = p.Events.SetItem(id, sheet with { Rules = sheet.Rules.SetItem(rule, WithParts(sheet.Rules[rule], role, Parts(sheet.Rules[rule], role).SetItem(index, Parts(sheet.Rules[rule], role)[index].With(field, who)))) }) };
            });
            return;
        }
        EditRule("Change the event", rule, r => WithParts(r, role, Parts(r, role).SetItem(index, Parts(r, role)[index].With(field, value))), $"{rule}-{role}-{index}-{field}");
    }

    // ---- The words that are being written, as they look in the game

    private (int Rule, int Index)? _look;
    private int _page;
    /// <summary>Raised when the picture of the words may have changed.</summary>
    public event Action? TalkChanged;

    /// <summary>Shows the words of this line. Until one is chosen, it is the first of the event.</summary>
    public void Look(int rule, int index)
    {
        if (_look == (rule, index)) return;
        (_look, _page) = ((rule, index), 0);
        TalkChanged?.Invoke();
    }
    public void TurnPage() { _page++; TalkChanged?.Invoke(); }

    public (uint[] Pixels, int Width, int Height, int Page, int Pages)? Talk
    {
        get
        {
            if (Sheet is not { } sheet) return null;
            static bool Speaks(EventPart p) => p.Is is "say" or "ask";
            var part = _look is var (r, i) && r < sheet.Rules.Length && i < sheet.Rules[r].Then.Length && Speaks(sheet.Rules[r].Then[i]) ? sheet.Rules[r].Then[i] : sheet.Rules.SelectMany(x => x.Then).FirstOrDefault(Speaks);
            var p = studio.Project;
            string room = sheet.Room ?? p.Settings.Player.Room;
            if (part is null || !p.Rooms.TryGetValue(room, out var at) || !p.Tilesets.TryGetValue(at.Tileset, out var tiles) || !p.Palettes.ContainsKey(tiles.Palette)) return null;
            string who = part["who"];
            if (p.Speakers.GetValueOrDefault(who)?.Sprite is { } look && !p.Sprites.ContainsKey(look)) who = "";
            int pages = Dialogue.Pages(part["text"], p.Speakers.GetValueOrDefault(who)?.Sprite is not null).Length;
            _page %= pages;
            var (w, h) = ScreenPicture.Size(studio.Target);
            return (ScreenPicture.DrawWords(p, room, studio.Target, who, part["text"], _page, part.Is == "ask" ? EventCatalogue.Answers(part) : []), w, h, _page, pages);
        }
    }

    // ---- What fields can hold

    private const string SomeoneNew = "+";
    /// <summary>What a field of one line can hold. Answers have the words of the question above it.</summary>
    public ImmutableArray<(string Value, string Label)> ChoicesAt(FieldType type, int rule, int index)
    {
        if (type != FieldType.Answer) return Choices(type);
        var then = Sheet!.Rules[rule].Then;
        int ask = EventCatalogue.QuestionFor(then, index);
        return ask < 0 ? [] : [.. EventCatalogue.Answers(then[ask]).Select((a, i) => ((i + 1).ToString(CultureInfo.InvariantCulture), a))];
    }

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
            FieldType.Way => [.. EventCatalogue.Ways.Select(Same)],
            FieldType.Speaker => [("", "nobody"), .. p.Speakers.Select(s => (s.Key, s.Value.Name)), (SomeoneNew, "someone new")],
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
            return Sheet is { } sheet ? string.Join("\n\n", sheet.Rules.Select(Read)) : "";
        }
    }

    /// <summary>One rule as a sentence.</summary>
    public string Read(EventRule r)
    {
        string Say(EventPart p) => EventCatalogue.Describe(studio.Project, p);
        return $"When {Say(r.When)}{(r.If.IsEmpty ? "" : $", if {string.Join(" and ", r.If.Select(Say))}")}, " + (r.Then.IsEmpty ? "nothing happens yet." : Steps(r.Then));

        // Each answer begins a sentence of its own.
        string Steps(ImmutableArray<EventPart> then)
        {
            var text = new System.Text.StringBuilder();
            bool first = true;
            for (int i = 0; i < then.Length; i++)
            {
                var p = then[i];
                if (EventCatalogue.IsDivider(p))
                {
                    int ask = EventCatalogue.QuestionFor(then, i);
                    var answers = ask < 0 ? [] : EventCatalogue.Answers(then[ask]);
                    text.Append(p.Is == EventCatalogue.AfterAnswer ? "\nWhatever the answer, " : $"\nIf the answer is \"{(p.Number("answer") is > 0 and var n && n <= answers.Length ? answers[n - 1] : "?")}\", ");
                    if (i + 1 == then.Length || EventCatalogue.IsDivider(then[i + 1])) text.Append("nothing more happens.");
                    first = true;
                    continue;
                }
                text.Append(first ? "" : ", then ").Append(Say(p));
                first = false;
                if (i + 1 == then.Length || EventCatalogue.IsDivider(then[i + 1])) text.Append(p.Is == "say" && p["who"].Length == 0 ? "" : ".");
            }
            return text.ToString();
        }
    }

    // ---- People who speak

    public IEnumerable<KeyValuePair<string, Speaker>> People => studio.IsOpen ? studio.Project.Speakers : [];
    public bool CanAddPerson => studio.IsOpen && studio.Project.Speakers.Count < Speaker.Most;
    /// <summary>Sprites that fit beside the words.</summary>
    public IReadOnlyList<string> Portraits => studio.IsOpen ? [.. studio.Project.Sprites.Where(s => s.Value is { FrameWidth: 16, FrameHeight: 16 }).Select(s => s.Key)] : [];

    private static (Project Project, string Id) WithSomeone(Project p)
    {
        string id = ProjectEdit.NewId("someone", p.Speakers.ContainsKey);
        return (p with { Speakers = p.Speakers.Add(id, new(ProjectEdit.NewName("Someone", p.Speakers.Values.Select(s => s.Name)))) }, id);
    }
    public void AddPerson() { if (CanAddPerson) studio.Edit("Add a person", p => WithSomeone(p).Project); }
    public void ChangePerson(string id, Func<Speaker, Speaker> change)
    {
        if (studio.Project.Speakers.TryGetValue(id, out var now) && change(now) != now) studio.Edit("Change a person", p => p with { Speakers = p.Speakers.SetItem(id, change(p.Speakers[id])) });
    }
    public void RenamePerson(string id, string typed)
    {
        typed = typed.Trim();
        if (typed.Length > 0 && studio.Project.Speakers.TryGetValue(id, out var now) && now.Name != typed) studio.Edit("Rename the person", p => ProjectEdit.RenameSpeaker(p, id, typed));
    }
    public void DeletePerson(string id) => studio.Edit("Delete the person", p => ProjectEdit.DeleteSpeaker(p, id));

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
        if (uses > 0)
        {
            var answer = await studio.Shell.AskAsync($"Delete {name}?", $"The game uses it in {uses.ToString(CultureInfo.CurrentCulture)} {(uses == 1 ? "place" : "places")}. The game will not build until those are changed. You can undo this.", "Delete", "See where", danger: true);
            if (answer == Services.Answer.No) await studio.ShowUsesAsync(Sought.Variable, name);
            if (answer != Services.Answer.Yes) return;
        }
        studio.Edit("Delete the variable", p => p with { Variables = p.Variables.RemoveAll(v => v.Name == name), Hud = p.Hud.RemoveAll(h => h.Variable == name) });
    }
}
