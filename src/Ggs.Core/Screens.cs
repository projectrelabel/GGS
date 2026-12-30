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

    public const int HeadingWidth = 10, HeadingLines = 2, WordsWidth = 18, WordsLines = 3, ChoiceWidth = 14;

    // Rows of the Game Gear's picture, which is 20 tiles wide and 18 high. The taller Master System picture starts lower.
    public const int HeadingRow = 2, WordsRow = 8, ChoiceRow = 13;

    public ImmutableArray<string> HeadingText => Wrap(Heading, HeadingWidth);
    public ImmutableArray<string> WordsText => Wrap(Words, WordsWidth);
    public ImmutableArray<string> Choices => [.. new[] { First, Second }.Where(c => c.Length > 0)];
    public IEnumerable<char> Letters => (Words + First + Second).Where(c => c > ' ').Append('>');
    public IEnumerable<char> LargeLetters => Heading.Where(c => c > ' ').Distinct();

    /// <summary>What each screen starts as. The words can all be changed.</summary>
    public static Screen Ready(ScreenKind kind, string game) => kind switch
    {
        ScreenKind.Title => new(Wrap(game, HeadingWidth).Length <= HeadingLines && Wrap(game, HeadingWidth).All(l => l.Length <= HeadingWidth) ? Plain(game) : "My game", "", "New game", "Continue"),
        ScreenKind.GameOver => new("Game over", "", "Try again", "Give up"),
        _ => new("The end", "Thank you for playing."),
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
        foreach (var (kind, screen) in project.Screens)
        {
            string name = Name(kind);
            foreach (string text in new[] { screen.Heading, screen.Words, screen.First, screen.Second })
                if (text.FirstOrDefault(c => c is (< ' ' or > '~') and not '\n') is var odd and not '\0') Error("GGS180", $"{name}: the game's letters do not include \"{odd}\".", "Use plain English letters, digits and punctuation.");
            void Fits(string what, ImmutableArray<string> lines, int width, int most)
            {
                if (lines.Length > most || lines.Any(l => l.Length > width)) Error("GGS181", $"{name}: the {what} does not fit in {most} {(most == 1 ? "line" : "lines")} of {width} letters.", "Use fewer or shorter words.");
            }
            Fits("heading", screen.HeadingText, HeadingWidth, HeadingLines);
            Fits("text", screen.WordsText, WordsWidth, WordsLines);
            foreach (string choice in screen.Choices) Fits("choice \"" + choice + "\"", [choice], ChoiceWidth, 1);
            if (kind != ScreenKind.Ending && (screen.First.Length == 0 || screen.Second.Length == 0)) Error("GGS182", $"{name}: both choices need a name.");
            if (screen.Room is { } room && !project.Rooms.ContainsKey(room)) Error("GGS183", $"{name}: the room \"{room}\" behind it does not exist.");
            if (screen.Music is { } music && music != Core.Room.Silence && !project.Songs.ContainsKey(music)) Error("GGS184", $"{name}: the music \"{music}\" does not exist.");
        }
        if (project.Hud.Length > HudItem.Most) Error("GGS185", $"The game shows {project.Hud.Length} counts on screen; at most {HudItem.Most} fit.");
        foreach (var item in project.Hud)
            if (!project.Variables.Any(v => v.Name == item.Variable)) Error("GGS186", $"A count on screen shows the variable \"{item.Variable}\", which does not exist.");
        if (project.Health is { } health)
        {
            if (project.Variables.FirstOrDefault(v => v.Name == health) is not { } variable) Error("GGS187", $"The player's health is the variable \"{health}\", which does not exist.");
            else if (variable.Start == 0) Error("GGS188", "The player's health starts at 0, so the game would be over at once.", "Give it a start of 1 or more.");
        }
    }

    public static string Name(ScreenKind kind) => kind switch { ScreenKind.Title => "Title screen", ScreenKind.GameOver => "Game over", _ => "The end" };
}

public enum HudIcon { Heart, Key, Coin, Gem, Star, None }

/// <summary>A variable that is always on screen, beside a small picture.</summary>
public sealed record HudItem(string Variable, HudIcon Icon)
{
    public const int Most = 4;
}
