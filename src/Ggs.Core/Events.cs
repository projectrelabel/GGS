using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ggs.Core;

/// <summary>A number from 0 to 255 that events can read and change.</summary>
public sealed record Variable(string Name, byte Start = 0);

/// <summary>A named area of a room, in tiles.</summary>
public sealed record Trigger(string Name, int X, int Y, int Width, int Height);

/// <summary>One line of an event: what it is, and a value for each of its fields.</summary>
public sealed record EventPart(string Is, ImmutableSortedDictionary<string, string> Values)
{
    public static EventPart Of(string kind, params (string Field, string Value)[] values) =>
        new(kind, values.ToImmutableSortedDictionary(v => v.Field, v => v.Value, StringComparer.Ordinal));
    public string this[string field] => Values.GetValueOrDefault(field, "");
    public int Number(string field) => int.TryParse(this[field], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
    public EventPart With(string field, string value) => this with { Values = Values.SetItem(field, value) };
}

/// <summary>When something happens, if all of these are true, then do these in order.</summary>
public sealed record EventRule(EventPart When, ImmutableArray<EventPart> If, ImmutableArray<EventPart> Then);

/// <param name="Room">The room these rules belong to, or null for every room.</param>
public sealed record EventSheet(string Name, string? Room, ImmutableArray<EventRule> Rules)
{
    /// <summary>The folder it is kept in, in the lists of the editor. Empty for none. The game does not use it.</summary>
    public string Folder { get; init; } = "";
}

public enum PartRole { When, If, Then }
public enum FieldType { Number, Text, Variable, Trigger, Object, Room, Tile, Compare, Button, Script, Sound, Song, Kind, Screen, Speaker, Answer, Way }

public sealed record EventField(string Name, FieldType Type, string Default = "", int Least = 0, int Most = 255)
{
    /// <summary>It may be left empty, and then the part of the sentence in square brackets is left out.</summary>
    public bool Optional { get; init; }
}

/// <param name="Sentence">Plain words, with each field's name in braces where its value goes. Square brackets hold what goes away with an empty field.</param>
public sealed record PartKind(string Id, PartRole Role, string Label, string Sentence, params EventField[] Fields)
{
    /// <summary>Triggers, objects and tiles belong to one room, so these parts cannot be used for every room.</summary>
    public bool NeedsRoom => Fields.Any(f => f.Type is FieldType.Trigger or FieldType.Object or FieldType.Tile) || Id is "walk-player" or "look-at";
    public EventPart Create() => EventPart.Of(Id, [.. Fields.Select(f => (f.Name, f.Default))]);
}

/// <summary>Everything an event can say. The checker, the C generator and the editor all work from this list.</summary>
public static partial class EventCatalogue
{
    /// <summary>These two split the steps after a question: what follows is only done after that answer, or after any.</summary>
    public const string IfAnswer = "if-answer", AfterAnswer = "after-answer";
    private static EventField Answer(string name, string start = "") => new(name, FieldType.Text, start, 1, Dialogue.LongestAnswer);
    private static EventField Number(string name, int start, int least = 0, int most = 255) => new(name, FieldType.Number, start.ToString(CultureInfo.InvariantCulture), least, most);

    public static readonly ImmutableArray<PartKind> Kinds =
    [
        new("room-starts", PartRole.When, "The room starts", "the room starts"),
        new("player-enters", PartRole.When, "The player walks into an area", "the player walks into {trigger}", new EventField("trigger", FieldType.Trigger)),
        new("player-leaves", PartRole.When, "The player leaves an area", "the player leaves {trigger}", new EventField("trigger", FieldType.Trigger)),
        new("object-enters", PartRole.When, "An object moves onto an area", "{object} moves onto {trigger}", new EventField("object", FieldType.Object), new EventField("trigger", FieldType.Trigger)),
        new("object-leaves", PartRole.When, "An object leaves an area", "{object} leaves {trigger}", new EventField("object", FieldType.Object), new EventField("trigger", FieldType.Trigger)),
        new("object-stops", PartRole.When, "An object stops moving", "{object} stops moving", new EventField("object", FieldType.Object)),
        new("player-touches", PartRole.When, "The player touches an object", "the player touches {object}", new EventField("object", FieldType.Object)),
        new("player-touches-any", PartRole.When, "The player touches any of a kind", "the player touches any {kind}", new EventField("kind", FieldType.Kind)),
        new("object-beaten", PartRole.When, "An object is beaten", "{object} is beaten", new EventField("object", FieldType.Object)),
        new("any-beaten", PartRole.When, "Any of a kind is beaten", "any {kind} is beaten", new EventField("kind", FieldType.Kind)),
        new("player-uses", PartRole.When, "The player uses an object", "the player presses button 1 facing {object}", new EventField("object", FieldType.Object)),
        new("player-searches", PartRole.When, "The player uses an area", "the player presses button 1 in {trigger}", new EventField("trigger", FieldType.Trigger)),
        new("button", PartRole.When, "A button is pressed", "button {button} is pressed", new EventField("button", FieldType.Button, "2")),
        new("variable-becomes", PartRole.When, "A variable reaches a value", "{variable} becomes {compare} {value}",
            new EventField("variable", FieldType.Variable), new EventField("compare", FieldType.Compare, "at least"), Number("value", 1)),
        new("timer", PartRole.When, "Every few seconds", "every {seconds} seconds", Number("seconds", 2, 1, 250)),

        new("variable-is", PartRole.If, "A variable has a value", "{variable} is {compare} {value}",
            new EventField("variable", FieldType.Variable), new EventField("compare", FieldType.Compare, "equal to"), Number("value", 1)),
        new("player-in", PartRole.If, "The player is in an area", "the player is in {trigger}", new EventField("trigger", FieldType.Trigger)),
        new("object-in", PartRole.If, "An object is on an area", "{object} is on {trigger}", new EventField("object", FieldType.Object), new EventField("trigger", FieldType.Trigger)),
        new("none-left", PartRole.If, "None of a kind are left", "no {kind} is left in the room", new EventField("kind", FieldType.Kind)),
        new("has-save", PartRole.If, "There is a saved game", "there is a saved game"),
        new("chance", PartRole.If, "By chance", "by chance, {percent}% of the time", Number("percent", 50, 1, 99)),

        new("set", PartRole.Then, "Set a variable", "set {variable} to {value}", new EventField("variable", FieldType.Variable), Number("value", 1)),
        new("add", PartRole.Then, "Add to a variable", "add {value} to {variable}", new EventField("variable", FieldType.Variable), Number("value", 1)),
        new("subtract", PartRole.Then, "Subtract from a variable", "subtract {value} from {variable}", new EventField("variable", FieldType.Variable), Number("value", 1)),
        new("say", PartRole.Then, "Show words", "say \"{text}\"[ spoken by {who}]", new EventField("text", FieldType.Text, "Hello.", 1, 400), new EventField("who", FieldType.Speaker) { Optional = true }),
        new("ask", PartRole.Then, "Ask a question", "ask \"{text}\"[ spoken by {who}] with the answers \"{first}\" and \"{second}\"[ and \"{third}\"][ and \"{fourth}\"]",
            new EventField("text", FieldType.Text, "Are you sure?", 1, 400), new EventField("who", FieldType.Speaker) { Optional = true },
            Answer("first", "Yes"), Answer("second", "No"), Answer("third") with { Optional = true }, Answer("fourth") with { Optional = true }),
        new(IfAnswer, PartRole.Then, "If the answer is", "if the answer is {answer}", new EventField("answer", FieldType.Answer, "1")),
        new(AfterAnswer, PartRole.Then, "After any answer", "whatever the answer"),
        new("wait", PartRole.Then, "Wait", "wait {tenths} tenths of a second", Number("tenths", 10, 1, 250)),
        new("set-tile", PartRole.Then, "Change a tile", "change the tile at {x}, {y} to {tile}", Number("x", 0, 0, HardwareProfile.LongestLevel - 1), Number("y", 0, 0, 27), new EventField("tile", FieldType.Tile)),
        new("move-object", PartRole.Then, "Put an object somewhere", "put {object} at {x}, {y}", new EventField("object", FieldType.Object), Number("x", 0, 0, HardwareProfile.LongestLevel - 1), Number("y", 0, 0, 26)),
        new("hide-object", PartRole.Then, "Hide an object", "hide {object}", new EventField("object", FieldType.Object)),
        new("show-object", PartRole.Then, "Show an object", "show {object}", new EventField("object", FieldType.Object)),
        new("stop-object", PartRole.Then, "Stop an object moving", "make {object} stand still", new EventField("object", FieldType.Object)),
        new("start-object", PartRole.Then, "Let an object move again", "let {object} move again", new EventField("object", FieldType.Object)),
        new("walk-object", PartRole.Then, "Walk an object somewhere", "walk {object} to {x}, {y}", new EventField("object", FieldType.Object), Number("x", 5, 0, HardwareProfile.LongestLevel - 1), Number("y", 5, 0, 26)),
        new("turn-object", PartRole.Then, "Turn an object", "turn {object} {way}", new EventField("object", FieldType.Object), new EventField("way", FieldType.Way, "down")),
        new("walk-player", PartRole.Then, "Walk the player somewhere", "walk the player to {x}, {y}", Number("x", 5, 0, HardwareProfile.LongestLevel - 1), Number("y", 5, 0, 26)),
        new("turn-player", PartRole.Then, "Turn the player", "turn the player {way}", new EventField("way", FieldType.Way, "down")),
        new("look-at", PartRole.Then, "Look at a place", "look at {x}, {y}", Number("x", 5, 0, HardwareProfile.LongestLevel - 1), Number("y", 5, 0, 27)),
        new("look-back", PartRole.Then, "Look back at the player", "look back at the player"),
        new("go-to", PartRole.Then, "Go to a room", "go to {room} at {x}, {y}", new EventField("room", FieldType.Room), Number("x", 2, 0, HardwareProfile.LongestLevel - 1), Number("y", 2, 0, 26)),
        new("show-screen", PartRole.Then, "Show a chapter screen", "show the screen {screen}", new EventField("screen", FieldType.Screen)),
        new("play-sound", PartRole.Then, "Play a sound", "play the sound {sound}", new EventField("sound", FieldType.Sound)),
        new("play-music", PartRole.Then, "Play music", "play the music {song}", new EventField("song", FieldType.Song)),
        new("stop-music", PartRole.Then, "Stop the music", "stop the music"),
        new("save", PartRole.Then, "Save the game", "save the game"),
        new("load", PartRole.Then, "Go back to the saved game", "go back to the saved game"),
        new("erase-save", PartRole.Then, "Erase the saved game", "erase the saved game"),
        new("restart-room", PartRole.Then, "Restart the room", "restart the room"),
        new("game-over", PartRole.Then, "End the game", "end the game"),
        new("ending", PartRole.Then, "Show the ending", "show the ending"),
        new("title", PartRole.Then, "Go to the title screen", "go to the title screen"),
        new("script", PartRole.Then, "Run a C script", "run {function}", new EventField("function", FieldType.Script)),
    ];

    /// <summary>In the order of the engine's numbers for them.</summary>
    public static readonly ImmutableArray<string> Ways = ["down", "up", "left", "right"];

    private static readonly Dictionary<string, PartKind> ById = Kinds.ToDictionary(k => k.Id);
    public static PartKind? Find(string id) => ById.GetValueOrDefault(id);

    public static readonly ImmutableArray<(string Words, string C)> Comparisons =
        [("equal to", "=="), ("not equal to", "!="), ("less than", "<"), ("more than", ">"), ("at least", ">="), ("at most", "<=")];

    /// <summary>The part in plain words.</summary>
    public static string Describe(EventPart part) => Find(part.Is) is not { } kind ? part.Is
        : FieldName().Replace(Bracketed().Replace(kind.Sentence, m => part[FieldName().Match(m.Value).Groups[1].Value].Length > 0 ? m.Groups[1].Value : ""), m => part[m.Groups[1].Value] is { Length: > 0 } v ? v : "...");

    /// <summary>The part in plain words, with things by the names that the user gave them.</summary>
    public static string Describe(Project p, EventPart part)
    {
        foreach (var field in Find(part.Is)?.Fields ?? [])
        {
            string id = part[field.Name];
            string? name = id.Length == 0 ? null : field.Type switch
            {
                FieldType.Speaker => p.Speakers.GetValueOrDefault(id)?.Name,
                FieldType.Room => p.Rooms.GetValueOrDefault(id)?.Name,
                FieldType.Kind => p.Objects.GetValueOrDefault(id)?.Name,
                FieldType.Song => p.Songs.GetValueOrDefault(id)?.Name,
                FieldType.Screen => p.Cards.GetValueOrDefault(id)?.Title,
                FieldType.Sound => p.Sounds.GetValueOrDefault(id)?.Name,
                _ => null,
            };
            if (name is not null) part = part.With(field.Name, name);
        }
        return Describe(part);
    }

    /// <summary>Whether what comes after this line is only done for some answers, or no longer.</summary>
    public static bool IsDivider(EventPart part) => part.Is is IfAnswer or AfterAnswer;

    /// <summary>The nearest question above a line, or -1.</summary>
    public static int QuestionFor(ImmutableArray<EventPart> then, int index)
    {
        while (--index >= 0 && then[index].Is != "ask") { }
        return index;
    }

    /// <summary>What the player can choose from.</summary>
    public static ImmutableArray<string> Answers(EventPart ask) => [.. new[] { "first", "second", "third", "fourth" }.Select(f => ask[f]).TakeWhile(a => a.Length > 0)];

    [GeneratedRegex(@"\[([^\]]*)\]")]
    private static partial Regex Bracketed();
    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex FieldName();
    /// <summary>A function that takes nothing and returns nothing, at the start of a line.</summary>
    [GeneratedRegex(@"^void[ \t]+([A-Za-z_]\w*)[ \t]*\([ \t]*(?:void)?[ \t]*\)\s*\{", RegexOptions.Multiline)]
    private static partial Regex ScriptFunction();
    public static ImmutableArray<string> FunctionsIn(Project project) =>
        [.. project.Scripts.Values.SelectMany(s => ScriptFunction().Matches(s).Select(m => m.Groups[1].Value)).Distinct().Order(StringComparer.Ordinal)];

    internal static void Check(Project project, List<Diagnostic> found)
    {
        var functions = FunctionsIn(project);
        foreach (var (id, sheet) in project.Events)
        {
            string file = $"events/{id}.json";
            Room? room = null;
            if (sheet.Room is not null && !project.Rooms.TryGetValue(sheet.Room, out room))
            {
                found.Add(new(Severity.Error, "GGS150", $"\"{sheet.Name}\" belongs to the room \"{sheet.Room}\", which does not exist.", file));
                continue;
            }
            for (int r = 0; r < sheet.Rules.Length; r++)
            {
                var rule = sheet.Rules[r];
                CheckPart(rule.When, PartRole.When);
                foreach (var p in rule.If) CheckPart(p, PartRole.If);
                foreach (var p in rule.Then) CheckPart(p, PartRole.Then);
                for (int i = 0; i < rule.Then.Length; i++)
                {
                    void Wrong(string message, string? fix = null) => found.Add(new(Severity.Error, "GGS165", $"\"{sheet.Name}\", rule {r + 1}: {message}", file, Fix: fix));
                    var p = rule.Then[i];
                    if (p.Is == "ask" && p["third"].Length == 0 && p["fourth"].Length > 0) Wrong("the question has a fourth answer but no third.", "Move it to the third box.");
                    if (!IsDivider(p)) continue;
                    int question = QuestionFor(rule.Then, i);
                    if (question < 0) Wrong($"\"{Find(p.Is)!.Label}\" has no question above it.", "Put it below \"Ask a question\", or remove it.");
                    else if (p.Is == IfAnswer && (p.Number("answer") < 1 || p.Number("answer") > Answers(rule.Then[question]).Length)) Wrong("a step waits for an answer that the question no longer has.", "Choose another answer for it, or remove it.");
                }

                void CheckPart(EventPart part, PartRole role)
                {
                    void Error(string code, string message, string? fix = null) =>
                        found.Add(new(Severity.Error, code, $"\"{sheet.Name}\", rule {r + 1}: {message}", file, Fix: fix));
                    if (Find(part.Is) is not { } kind || kind.Role != role) { Error("GGS151", $"\"{part.Is}\" is not something an event can use there."); return; }
                    if (room is null && kind.NeedsRoom) { Error("GGS152", $"\"{kind.Label}\" only works in an event that belongs to one room.", "Choose a room for this event."); return; }
                    foreach (var f in kind.Fields)
                    {
                        string v = part[f.Name];
                        if (v.Length == 0 && f.Optional) continue;
                        if (v.Length == 0) { Error("GGS153", $"\"{kind.Label}\" still needs its {f.Name}."); continue; }
                        switch (f.Type)
                        {
                            case FieldType.Number:
                                if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < f.Least || n > f.Most) Error("GGS154", $"{f.Name} is {v}; it must be a whole number from {f.Least} to {f.Most}.");
                                break;
                            case FieldType.Text:
                                if (v.Length > f.Most) Error("GGS155", $"The words are {v.Length} characters long; at most {f.Most} fit.");
                                if (v.FirstOrDefault(c => c is (< ' ' or > '~') and not '\n' || c == '\n' && f.Most == Dialogue.LongestAnswer) is var odd and not '\0') Error("GGS156", $"The game's letters do not include \"{odd}\".", "Use plain English letters, digits and punctuation.");
                                break;
                            case FieldType.Speaker: Exists(project.Speakers.ContainsKey(v), "person"); break;
                            case FieldType.Variable: Exists(project.Variables.Any(x => x.Name == v), "variable"); break;
                            case FieldType.Trigger: Exists(room!.Triggers.Any(t => t.Name == v), $"area in \"{room.Name}\""); break;
                            case FieldType.Object: Exists(room!.Objects.Any(o => o.Name == v), $"object in \"{room.Name}\""); break;
                            case FieldType.Room: Exists(project.Rooms.ContainsKey(v), "room"); break;
                            case FieldType.Kind: Exists(project.Objects.ContainsKey(v), "kind of object"); break;
                            case FieldType.Sound: Exists(project.Sounds.ContainsKey(v), "sound"); break;
                            case FieldType.Song: Exists(project.Songs.ContainsKey(v), "music"); break;
                            case FieldType.Screen: Exists(project.Cards.ContainsKey(v), "chapter screen"); break;
                            case FieldType.Tile: Exists(project.Tilesets.TryGetValue(room!.Tileset, out var set) && ProjectStore.FindTile(set, v) is not null, $"tile in \"{room.Name}\""); break;
                            case FieldType.Compare: if (!Comparisons.Any(c => c.Words == v)) Error("GGS158", $"\"{v}\" is not a way to compare."); break;
                            case FieldType.Way: if (!Ways.Contains(v)) Error("GGS158", $"\"{v}\" is not a way to turn, only down, up, left and right."); break;
                            case FieldType.Button: if (v is not ("1" or "2")) Error("GGS158", $"There is no button \"{v}\", only 1 and 2."); break;
                            case FieldType.Script: Exists(functions.Contains(v), "script function", $"Add \"void {v}(void) {{ }}\" to a file in the scripts folder."); break;
                        }
                        void Exists(bool yes, string what, string? fix = null) { if (!yes) Error("GGS157", $"There is no {what} called \"{v}\".", fix); }
                    }
                    // A warning only, because a script can beat things too, and the attack may come later.
                    string? foe = part.Is == "any-beaten" ? part["kind"] : part.Is == "object-beaten" ? room?.Objects.FirstOrDefault(o => o.Name == part["object"])?.Kind : null;
                    if (foe is not null && project.Objects.TryGetValue(foe, out var beaten) && beaten.Strength == 0)
                        found.Add(new(Severity.Warning, "GGS169", $"\"{sheet.Name}\", rule {r + 1} waits for \"{beaten.Name}\" to be beaten, but nothing can beat it.", file, Fix: "Give it a number of hits in Rooms."));
                    if (part.Is is "set-tile" or "look-at" && room is not null && (part.Number("x") >= room.Width || part.Number("y") >= room.Height))
                        Error("GGS159", $"The place {part["x"]}, {part["y"]} is outside \"{room.Name}\".");
                    if (part.Is is "move-object" or "walk-object" or "walk-player" && room is not null && (part.Number("x") + 2 > room.Width || part.Number("y") + 2 > room.Height))
                        Error("GGS159", $"{part["x"]}, {part["y"]} is outside \"{room.Name}\".");
                    if (part.Is == "go-to" && project.Rooms.TryGetValue(part["room"], out var to)) Validator.CheckArrival(project, found, file, $"\"{sheet.Name}\", rule {r + 1} puts the player", to, part.Number("x"), part.Number("y"));
                }
            }
        }
    }
}
