using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>A part of the game's code that is kept in a bank. It is there while it runs, and only then.</summary>
public sealed record CodeSegment(string Name, int Size);

/// <summary>
/// Which code goes into banks. The first 32 KB are always there, and the engine fills most of them. Events, scripts
/// and screens are kept with the pictures and music instead, so that a long game does not run out of room.
/// </summary>
/// <param name="ScriptsInBank">All scripts share one bank, because they may call each other.</param>
/// <param name="Sheets">The sheets of events, in parts that fit in a bank.</param>
public sealed partial record CodePlan(bool ScriptsInBank, ImmutableArray<ImmutableArray<string>> Sheets)
{
    public const string Scripts = "SCRIPTS", Screens = "SCREENS";
    /// <summary>Conditions and actions in one part. Each takes a dozen bytes or so, and a long way less than 40.</summary>
    private const int MostParts = 400;

    // These look at banks themselves, or are called while another bank may be there.
    [GeneratedRegex(@"ROMBank|SRAM|slot[012]|InterruptHandler|__interrupt|__asm|__naked|PSG|ggs_far|__at\b", RegexOptions.CultureInvariant)]
    private static partial Regex NeedsToStay();

    public static CodePlan For(Project project, bool scriptsFit = true)
    {
        var sheets = new List<List<string>>();
        int parts = 0;
        foreach (var (id, sheet) in project.Events.Where(e => !e.Value.Rules.IsEmpty))
        {
            int more = sheet.Rules.Sum(r => 1 + r.If.Length + r.Then.Length);
            if (sheets.Count == 0 || parts + more > MostParts) { sheets.Add([]); parts = 0; }
            sheets[^1].Add(id);
            parts += more;
        }
        return new(scriptsFit && !project.Scripts.IsEmpty && !project.Scripts.Values.Any(s => NeedsToStay().IsMatch(s)), [.. sheets.Select(s => s.ToImmutableArray())]);
    }

    public static string EventsName(int part) => $"EVENTS_{part + 1}";
    /// <summary>The symbol whose value is the number of a part's bank. The linker fills it in, because the sizes are only known once everything is compiled.</summary>
    public static string BankSymbol(string segment) => $"ggs_bank_of_{segment.ToLowerInvariant()}";

    /// <summary>The part of the cartridge that a file's code belongs to, or null if it is always there.</summary>
    public string? SegmentOf(string unit) => unit == "ggs_screens.c" ? Screens
        : unit.StartsWith("ggs_events_", StringComparison.Ordinal) ? $"EVENTS_{unit["ggs_events_".Length..^2]}"
        : ScriptsInBank && unit.StartsWith("script_", StringComparison.Ordinal) ? Scripts : null;
}
