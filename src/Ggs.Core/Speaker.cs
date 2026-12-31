using System.Collections.Immutable;

namespace Ggs.Core;

/// <summary>Someone who speaks: a name over the words box, and if wanted a portrait beside the words and a voice.</summary>
/// <param name="Sprite">The sprite whose picture is shown beside the words, or null for none.</param>
/// <param name="Voice">A sound that plays while the words appear, or null for none.</param>
public sealed record Speaker(string Name, string? Sprite = null, string? Voice = null)
{
    public const int LongestName = 12, Most = 64;

    internal static void Check(Project project, List<Diagnostic> found)
    {
        void Error(string code, string message, string? fix = null) => found.Add(new(Severity.Error, code, message, ProjectStore.ProjectFile, Fix: fix));
        if (project.Speakers.Count > Most) Error("GGS163", $"There are {project.Speakers.Count} people who speak; at most {Most} fit.");
        foreach (var (id, s) in project.Speakers)
        {
            if (string.IsNullOrWhiteSpace(s.Name)) Error("GGS163", $"The person \"{id}\" has no name.", "Type one under People, in Events.");
            else if (s.Name.Length > LongestName) Error("GGS163", $"\"{s.Name}\" is longer than {LongestName} letters, so it does not fit over the words.");
            if (s.Name.FirstOrDefault(c => c is < ' ' or > '~') is var odd and not '\0') Error("GGS156", $"The game's letters do not include \"{odd}\".", "Use plain English letters, digits and punctuation.");
            if (s.Sprite is { } look && !project.Sprites.ContainsKey(look)) Error("GGS164", $"The portrait of \"{s.Name}\" is the sprite \"{look}\", which does not exist.", "Choose another portrait.");
            else if (s.Sprite is { } at && project.Sprites[at] is not { FrameWidth: 16, FrameHeight: 16 }) Error("GGS164", $"The portrait of \"{s.Name}\" needs a 16x16 sprite.");
            if (s.Voice is { } voice && !project.Sounds.ContainsKey(voice)) Error("GGS164", $"The voice of \"{s.Name}\" is the sound \"{voice}\", which does not exist.", "Choose another voice.");
        }
    }
}

/// <summary>How fast words appear, in frames for each letter.</summary>
public enum WordPace { Quick = 1, Steady = 2, Slow = 4 }

/// <summary>How words are laid out in the box. The engine does the same, letter for letter.</summary>
public static class Dialogue
{
    public const int Width = 20, Height = 4, Lines = 2, LongestAnswer = 12, MostAnswers = 4;
    /// <summary>Letters on a line, which are fewer beside a portrait.</summary>
    public static int LineLength(bool portrait) => portrait ? 15 : 18;

    /// <summary>The pages of two lines that the player reads one after the other.</summary>
    public static ImmutableArray<ImmutableArray<string>> Pages(string words, bool portrait)
    {
        int most = LineLength(portrait), column = 0, line = 0;
        var pages = ImmutableArray.CreateBuilder<ImmutableArray<string>>();
        char[][] page = Blank();
        char[][] Blank() => [.. Enumerable.Range(0, Lines).Select(_ => Enumerable.Repeat(' ', most).ToArray())];
        void Finish() { pages.Add([.. page.Select(l => new string(l).TrimEnd())]); page = Blank(); }
        for (int at = 0; at < words.Length;)
        {
            int length = 0;
            while (at + length < words.Length && words[at + length] is not (' ' or '\n')) length++;
            if (words[at] == '\n' || column > 0 && length <= most && column + length > most || column == most)
            {
                column = 0;
                line++;
                if (words[at] is '\n' or ' ') at++;
                if (line == Lines) { Finish(); line = 0; }
                continue;
            }
            if (words[at] == ' ') { if (column > 0) column++; at++; continue; }
            for (; length > 0 && column < most; length--) page[line][column++] = words[at++];
        }
        Finish();
        return pages.ToImmutable();
    }
}
