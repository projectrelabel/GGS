using System.Collections.Immutable;

namespace Ggs.Core;

public enum ScreenKind { Title, GameOver, Ending }

/// <summary>A whole screen of words, over a room of the game or a plain colour.</summary>
/// <param name="Heading">In large letters, on one or two lines.</param>
/// <param name="Words">In ordinary letters, on up to three lines.</param>
/// <param name="First">New game on the title, or Try again.</param>
/// <param name="Second">Continue on the title, which only shows if there is a saved game, or Give up.</param>
public sealed record Screen(string Heading, string Words = "", string First = "", string Second = "")
{
    /// <summary>The room behind the words, or null for a plain colour.</summary>
    public string? Room { get; init; }
    /// <summary>As for a room.</summary>
    public string? Music { get; init; }
    /// <summary>What a chapter screen is called in the editor. The other screens have names of their own.</summary>
    public string Title { get; init; } = "";
    public ScreenLook Look { get; init; } = ScreenLook.None;
    /// <summary>Things to choose from on a chapter screen, such as a list of chapters.</summary>
    public ImmutableArray<ScreenEntry> Entries { get; init; } = [];
    /// <summary>Set while a game is built, once the decorations are part of the room behind the words. It is never saved.</summary>
    public ScreenStaging Staging { get; init; }
    /// <summary>Set with <see cref="Staging"/>: the row of the first entry, once the words above it are part of the picture.</summary>
    public int? ChoiceAt { get; init; }

    public const int HeadingWidth = 10, HeadingLines = 2, WordsWidth = 18, WordsLines = 3, EndingLines = 8, ChoiceWidth = 14;
    /// <summary>Rows that a chapter screen can fill, from the second to the one before the last but one.</summary>
    public const int CardRow = 2, CardRows = 14;

    // Rows of the Game Gear's picture, which is 20 tiles wide and 18 high. The taller Master System picture starts lower.
    public const int HeadingRow = 2, WordsRow = 8, ChoiceRow = 13;

    public ImmutableArray<string> HeadingText => Wrap(Heading, HeadingWidth);
    public ImmutableArray<string> WordsText => Wrap(Words, WordsWidth);
    public ImmutableArray<string> Choices => [.. new[] { First, Second }.Where(c => c.Length > 0)];
    public IEnumerable<char> Letters => (Words + First + Second).Where(c => c > ' ').Append('>')
        .Concat(Entries.SelectMany(e => e.Text + (e.Done is null ? "" : "*") + (e.Needs is null ? "" : ScreenEntry.Locked)).Where(c => c > ' '));
    public IEnumerable<char> LargeLetters => Heading.Where(c => c > ' ').Distinct();

    /// <summary>What each screen starts as. The words can all be changed.</summary>
    public static Screen Ready(ScreenKind kind, string game) => kind switch
    {
        ScreenKind.Title => new(Wrap(game, HeadingWidth).Length <= HeadingLines && Wrap(game, HeadingWidth).All(l => l.Length <= HeadingWidth) ? Plain(game) : "My game", "", "New game", "Continue"),
        ScreenKind.GameOver => new("Game over", "", "Try again", "Give up"),
        _ => new("The end", "Thank you for playing."),
    };

    /// <summary>What a new chapter screen starts as.</summary>
    public static Screen Story(int chapter) => new($"Chapter {chapter}", "Write what the player should know here.") { Title = $"Chapter {chapter}", Look = ScreenLook.None with { Frame = FrameKind.Stipple } };
    public static Screen List(ImmutableArray<ScreenEntry> entries) => new("", "") { Title = "Chapters", Look = ScreenLook.None with { Frame = FrameKind.Stipple }, Entries = entries };

    /// <summary>Where everything goes, in rows of the Game Gear's picture.</summary>
    public ScreenLayout Layout(ScreenKind? kind)
    {
        int heading = Math.Min(HeadingText.Length, HeadingLines), words = Math.Min(WordsText.Length, MostWords(kind));
        if (kind is not null)
        {
            int first = heading > 1 ? 0 : 1;
            return new(HeadingRow + first, WordsRow, ChoiceRow, heading + words == 0 ? 0 : 1 + first, words > 0 ? WordsRow + words + 1 : heading > 1 ? 7 : 6);
        }
        int body = CardLines, all = Math.Min(CardRows, heading * 2 + (heading > 0 && body > 0 ? 1 : 0) + body), top = CardRow + (CardRows - all) / 2;
        int at = top + heading * 2 + (heading > 0 ? 1 : 0);
        return new(top, at, ChoiceAt ?? at + words + (words > 0 ? 1 : 0), all == 0 ? 0 : top - 1, top + all + 1);
    }
    private int CardLines => WordsText.Length + (WordsText.Length > 0 && Entries.Length > 0 ? 1 : 0) + Entries.Length;
    public int MostWords(ScreenKind? kind) => kind switch
    {
        null => Math.Max(0, CardRows - (HeadingText.Length is > 0 and var h ? Math.Min(h, HeadingLines) * 2 + 1 : 0) - (Entries.Length > 0 ? Entries.Length + 1 : 0)),
        ScreenKind.Ending => EndingLines,
        _ => WordsLines,
    };
    /// <summary>Letters of the longest entry, with "Locked" beside its name if there is space.</summary>
    public int EntryWidth => Entries.IsEmpty ? 0 : Math.Min(ScreenEntry.Width, Entries.Max(e => e.Needs is null ? e.Text.Length : e.Text.Length + 1 + ScreenEntry.Locked.Length is <= ScreenEntry.Width and var w ? w : Math.Max(e.Text.Length, ScreenEntry.Locked.Length)));
    /// <summary>An entry as it is written on the screen, as wide as all the others.</summary>
    public string EntryText(ScreenEntry entry, bool locked)
    {
        int width = EntryWidth;
        string text = entry.Text.Length > ScreenEntry.Width ? entry.Text[..ScreenEntry.Width] : entry.Text;
        if (!locked) return text.PadRight(width);
        return (text.Length + 1 + ScreenEntry.Locked.Length <= width ? text.PadRight(width - ScreenEntry.Locked.Length) : "") is var name ? (name + ScreenEntry.Locked).PadRight(width) : "";
    }

    /// <summary>Every screen of the game, with a key that no two share: a name for the title, game over and ending, and the id of a chapter screen.</summary>
    public static IEnumerable<(string Key, ScreenKind? Kind, Screen Screen)> All(Project project) =>
        project.Screens.Select(s => ($"~1-{s.Key.ToString().ToLowerInvariant()}", (ScreenKind?)s.Key, s.Value)).Concat(project.Cards.Select(c => ($"~2-{c.Key}", (ScreenKind?)null, c.Value)));
    /// <summary>The project with every screen changed in the same way.</summary>
    public static Project Change(Project project, Func<Screen, Screen> edit) => project with
    {
        Screens = project.Screens.SetItems(project.Screens.Select(s => KeyValuePair.Create(s.Key, edit(s.Value)))),
        Cards = project.Cards.SetItems(project.Cards.Select(s => KeyValuePair.Create(s.Key, edit(s.Value)))),
    };

    private static string Plain(string text) => string.Concat(text.Where(c => c is >= ' ' and <= '~')) is { Length: > 0 } t ? t : "My game";

    /// <summary>Whole words on lines of this many letters. A word that is too long gets a line to itself.</summary>
    public static ImmutableArray<string> Wrap(string text, int width)
    {
        var lines = ImmutableArray.CreateBuilder<string>();
        foreach (string part in text.Split('\n'))
        {
            string line = "";
            foreach (string word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (line.Length == 0) line = word;
                else if (line.Length + 1 + word.Length <= width) line += " " + word;
                else { lines.Add(line); line = word; }
            if (line.Length > 0 || part.Length == 0 && lines.Count > 0) lines.Add(line);
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines.ToImmutable();
    }

    internal static void Check(Project project, List<Diagnostic> found)
    {
        const string file = ProjectStore.ProjectFile;
        void Error(string code, string message, string? fix = null) => found.Add(new(Severity.Error, code, message, file, Fix: fix));
        foreach (var (_, kind, screen) in All(project))
        {
            string name = kind is { } known ? Name(known) : CardName(screen);
            foreach (string text in new[] { screen.Heading, screen.Words, screen.First, screen.Second }.Concat(screen.Entries.Select(e => e.Text)))
                if (text.FirstOrDefault(c => c is (< ' ' or > '~') and not '\n') is var odd and not '\0') Error("GGS180", $"{name}: the game's letters do not include \"{odd}\".", "Use plain English letters, digits and punctuation.");
            void Fits(string what, ImmutableArray<string> lines, int width, int most)
            {
                if (lines.Length > most || lines.Any(l => l.Length > width)) Error("GGS181", $"{name}: the {what} does not fit in {most} {(most == 1 ? "line" : "lines")} of {width} letters.", "Use fewer or shorter words.");
            }
            Fits("heading", screen.HeadingText, HeadingWidth, HeadingLines);
            if (kind is null && screen.MostWords(null) == 0 && (screen.WordsText.Length > 0 || screen.CardLines > CardRows)) Error("GGS181", $"{name}: there is too much on it.", "Take out the words, the heading or an entry.");
            else Fits("text", screen.WordsText, WordsWidth, screen.MostWords(kind));
            foreach (string choice in screen.Choices) Fits("choice \"" + choice + "\"", [choice], ChoiceWidth, 1);
            if (kind is ScreenKind.Title or ScreenKind.GameOver && (screen.First.Length == 0 || screen.Second.Length == 0)) Error("GGS182", $"{name}: both choices need a name.");
            if (screen.Room is { } room && !project.Rooms.ContainsKey(room)) Error("GGS183", $"{name}: the room \"{room}\" behind it does not exist.");
            if (screen.Music is { } music && music != Core.Room.Silence && !project.Songs.ContainsKey(music)) Error("GGS184", $"{name}: the music \"{music}\" does not exist.");
            CheckLook(project, screen, name, found);
            CheckEntries(project, screen, name, found);
        }
        if (project.Rooms.Count + All(project).Count() > 254) Error("GGS123", "A project can have at most 254 rooms and screens.");
        if (project.Hud.Length > HudItem.Most) Error("GGS185", $"The game shows {project.Hud.Length} counts on screen; at most {HudItem.Most} fit.");
        foreach (var item in project.Hud)
            if (!project.Variables.Any(v => v.Name == item.Variable)) Error("GGS186", $"A count on screen shows the variable \"{item.Variable}\", which does not exist.");
        if (project.Health is { } health)
        {
            if (project.Variables.FirstOrDefault(v => v.Name == health) is not { } variable) Error("GGS187", $"The player's health is the variable \"{health}\", which does not exist.");
            else if (variable.Start == 0) Error("GGS188", "The player's health starts at 0, so the game would be over at once.", "Give it a start of 1 or more.");
        }
    }

    private static void CheckLook(Project project, Screen screen, string name, List<Diagnostic> found)
    {
        void Say(Severity severity, string code, string message, string? fix = null) => found.Add(new(severity, code, $"{name}: {message}", ProjectStore.ProjectFile, Fix: fix));
        var look = screen.Look;
        if (look.Palette is { } palette && !project.Palettes.ContainsKey(palette)) Say(Severity.Error, "GGS190", $"the palette \"{palette}\" does not exist.");
        if (new[] { look.Paper, look.Ink, look.Line }.Any(c => c is < 1 or > 15)) Say(Severity.Error, "GGS191", "its colours must be from 1 to 15.");
        else if (look.Paper is not null && look.Paper == look.Ink) Say(Severity.Error, "GGS191", "the words have the same colour as what is behind them.", "Choose another colour for one of them.");
        if (look.Ornaments.Length > ScreenLook.MostOrnaments) Say(Severity.Error, "GGS192", $"it has {look.Ornaments.Length} ornaments; at most {ScreenLook.MostOrnaments} fit.");
        foreach (var o in look.Ornaments)
        {
            if (o.Sprite is { } sprite && !project.Sprites.ContainsKey(sprite)) Say(Severity.Error, "GGS193", $"an ornament uses the sprite \"{sprite}\", which does not exist.", "Remove the ornament.");
            else if (o.X is < 0 or > Ornament.Right || o.Y is < 0 or > Ornament.Bottom) Say(Severity.Error, "GGS194", $"an ornament is outside the picture, at {o.X}, {o.Y}.");
        }
        if (look.Frame != FrameKind.None && screen.HeadingText.Any(l => l.Length == HeadingWidth)) Say(Severity.Warning, "GGS195", "a line of 10 large letters covers part of the frame.", "Use at most 9 letters on a line.");
    }

    private static void CheckEntries(Project project, Screen screen, string name, List<Diagnostic> found)
    {
        void Error(string code, string message, string? fix = null) => found.Add(new(Severity.Error, code, $"{name}: {message}", ProjectStore.ProjectFile, Fix: fix));
        if (screen.Entries.Length > ScreenEntry.Most) Error("GGS196", $"it has {screen.Entries.Length} entries; at most {ScreenEntry.Most} fit.");
        foreach (var e in screen.Entries)
        {
            if (string.IsNullOrWhiteSpace(e.Text)) Error("GGS197", "an entry of its list has no name.");
            else if (e.Text.Length > ScreenEntry.Width) Error("GGS197", $"\"{e.Text}\" is longer than {ScreenEntry.Width} letters.");
            foreach (string? v in new[] { e.Done, e.Needs })
                if (v is not null && !project.Variables.Any(x => x.Name == v)) Error("GGS198", $"\"{e.Text}\" uses the variable \"{v}\", which does not exist.");
            if (e.Goes != EntryGoes.Room) continue;
            if (e.Room is null || !project.Rooms.TryGetValue(e.Room, out var to)) Error("GGS198", $"\"{e.Text}\" goes to the room \"{e.Room}\", which does not exist.");
            else Validator.CheckArrival(project, found, ProjectStore.ProjectFile, $"{name}: \"{e.Text}\" puts the player", to, e.X, e.Y);
        }
        if (!screen.Entries.IsEmpty && screen.Entries.All(e => e.Needs is not null)) Error("GGS199", "every entry can be locked, so the player could be stuck.", "Leave one entry that is always open.");
    }

    /// <summary>What problems call a chapter screen.</summary>
    public static string CardName(Screen card) => $"Chapter screen \"{card.Title}\"";
    public static string Name(ScreenKind kind) => kind switch { ScreenKind.Title => "Title screen", ScreenKind.GameOver => "Game over", _ => "The end" };
}

/// <param name="Heading">The first row of each part.</param>
/// <param name="PanelTop">The rows of the plain block behind the words. It has no height if there are no words.</param>
public readonly record struct ScreenLayout(int Heading, int Words, int Choices, int PanelTop, int PanelEnd);

public enum ScreenStaging { None, Plain, Room }

/// <summary>What choosing an entry does: goes to a room, goes on with the game where it was, or shows the title.</summary>
public enum EntryGoes { Room, On, Title }

/// <param name="Done">A variable that puts a star beside the entry once it is 1 or more.</param>
/// <param name="Needs">A variable that keeps the entry locked until it is 1 or more.</param>
public sealed record ScreenEntry(string Text, EntryGoes Goes = EntryGoes.On, string? Room = null, int X = 0, int Y = 0, string? Done = null, string? Needs = null)
{
    public const int Most = 8, Width = 16;
    public const string Locked = "Locked";
}

public enum FrameKind { None, Line, Double, Stipple, Corners, Rope, Leaves, Stones, Waves, Gears }

public enum OrnamentPicture { Star, Heart, Moon, Sun, Crown, Skull, Candle, Book, Eye, Flower, Key, Sword, Gem, Bell }

/// <summary>A picture beside the words, 2 by 2 tiles or as large as its sprite.</summary>
/// <param name="X">In tiles of the Game Gear's picture. See <see cref="On"/> for the Master System's larger one.</param>
/// <param name="Sprite">One of the project's own sprites, instead of a picture that GGS has.</param>
public sealed record Ornament(OrnamentPicture Picture, int X, int Y, bool Flip = false, string? Sprite = null)
{
    public const int Right = 18, Bottom = 16;

    /// <summary>Ornaments stay beside the words, but one in a corner stays in the corner.</summary>
    public static (int X, int Y) On(Target target, int x, int y)
    {
        if (target == Target.GameGear) return (x, y);
        bool corner = InCorner(x, y, Right, Bottom);
        return corner ? (x < Right / 2 ? x : x + 12, y < Bottom / 2 ? y : y + 6) : (x + 6, y + 3);
    }
    /// <summary>The other way round: the place to remember for something seen here.</summary>
    public static (int X, int Y) From(Target target, int x, int y)
    {
        if (target != Target.GameGear)
        {
            if (InCorner(x, y, Right + 12, Bottom + 6)) (x, y) = (x < 15 ? x : x - 12, y < 11 ? y : y - 6);
            else (x, y) = (x - 6, y - 3);
        }
        return (Math.Clamp(x, 0, Right), Math.Clamp(y, 0, Bottom));
    }
    private static bool InCorner(int x, int y, int right, int bottom) => (x <= 2 || x >= right - 2) && (y <= 2 || y >= bottom - 2);
}

/// <summary>How a screen is decorated. Colours are entries of the palette, or null to let GGS choose.</summary>
public sealed record ScreenLook
{
    public const int MostOrnaments = 12;
    public static readonly ScreenLook None = new();

    public FrameKind Frame { get; init; }
    /// <summary>Whether words over a room have a plain box behind them. Without one they have a dark edge instead.</summary>
    public bool Box { get; init; } = true;
    /// <summary>The palette of a screen with a plain colour. A screen over a room has that room's colours.</summary>
    public string? Palette { get; init; }
    public int? Paper { get; init; }
    public int? Ink { get; init; }
    public int? Line { get; init; }
    public ImmutableArray<Ornament> Ornaments { get; init; } = [];

    /// <summary>Whether it needs a picture of its own. A screen without one looks as it did before there were decorations.</summary>
    public static bool IsDecorated(Screen s) => s.Look is var l && (l.Frame != FrameKind.None || !l.Ornaments.IsEmpty || l.Paper is not null || l.Ink is not null
        || s.Room is null && l.Palette is not null || s.Room is not null && !l.Box && s.Heading.Length + s.Words.Length > 0);
}

public enum HudIcon { Heart, Key, Coin, Gem, Star, None }

/// <summary>A variable that is always on screen, beside a small picture.</summary>
public sealed record HudItem(string Variable, HudIcon Icon)
{
    public const int Most = 4;
}
