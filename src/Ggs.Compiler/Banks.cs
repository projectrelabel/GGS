using Ggs.Core;

namespace Ggs.Compiler;

public sealed record DataBlock(string Name, string Comment, byte[] Bytes, IReadOnlyList<(string Symbol, string Type, int Offset)> Symbols);
public sealed record BankPlan(IReadOnlyList<(int Number, IReadOnlyList<DataBlock> Blocks)> Banks, IReadOnlyDictionary<string, int> BankOf);

public static class BankAllocator
{
    /// <summary>Puts code into what the data has left of its banks, largest first, or else into banks of its own.</summary>
    /// <returns>The bank of each, and how far into it the code begins.</returns>
    public static IReadOnlyDictionary<string, (int Bank, int Offset)> Place(BankPlan plan, IEnumerable<CodeSegment> code)
    {
        var used = plan.Banks.Select(b => b.Blocks.Sum(x => x.Bytes.Length)).ToList();
        var places = new Dictionary<string, (int, int)>();
        foreach (var part in code.Where(c => c.Size > 0).OrderByDescending(c => c.Size).ThenBy(c => c.Name, StringComparer.Ordinal))
        {
            if (part.Size > HardwareProfile.BankSize)
                throw new ProjectException(new(Severity.Error, "GGS214", $"{(part.Name == CodePlan.Screens ? "The code for the screens" : "One sheet of events")} takes {part.Size:N0} bytes; one piece of code can be at most 16 KB.", Fix: "Split the longest sheet of events into two."));
            int i = used.FindIndex(u => u + part.Size <= HardwareProfile.BankSize);
            if (i < 0) { i = used.Count; used.Add(0); }
            places[part.Name] = (i + HardwareProfile.FirstDataBank, used[i]);
            used[i] += part.Size;
        }
        if (used.Count > MostBanks) throw TooMany(used.Count);
        return places;
    }
    private const int MostBanks = HardwareProfile.MaxRom / HardwareProfile.BankSize - HardwareProfile.FirstDataBank;
    private static ProjectException TooMany(int banks) => new(new(Severity.Error, "GGS211", $"The game needs {banks} data banks; at most {MostBanks} fit in a 512 KB cartridge."));

    /// <summary>
    /// Largest blocks first, each into the first bank with room. The order depends only on
    /// size and name, so the same project always gives the same ROM.
    /// </summary>
    public static BankPlan Plan(IEnumerable<DataBlock> blocks)
    {
        var banks = new List<(int Used, List<DataBlock> Blocks)>();
        foreach (var block in blocks.OrderByDescending(b => b.Bytes.Length).ThenBy(b => b.Name, StringComparer.Ordinal))
        {
            if (block.Bytes.Length > HardwareProfile.BankSize)
                throw new ProjectException(new(Severity.Error, "GGS210", $"{block.Comment} takes {block.Bytes.Length:N0} bytes; one piece of data can be at most 16 KB."));
            int i = banks.FindIndex(b => b.Used + block.Bytes.Length <= HardwareProfile.BankSize);
            if (i < 0) { i = banks.Count; banks.Add((0, [])); }
            banks[i].Blocks.Add(block);
            banks[i] = (banks[i].Used + block.Bytes.Length, banks[i].Blocks);
        }
        if (banks.Count > MostBanks) throw TooMany(banks.Count);
        var numbered = banks.Select((b, i) => (i + HardwareProfile.FirstDataBank, (IReadOnlyList<DataBlock>)b.Blocks)).ToList();
        return new(numbered, numbered.SelectMany(b => b.Item2.Select(x => (x.Name, Bank: b.Item1))).ToDictionary(p => p.Name, p => p.Bank));
    }
}
