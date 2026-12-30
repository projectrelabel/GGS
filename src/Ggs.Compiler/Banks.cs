using Ggs.Core;

namespace Ggs.Compiler;

public sealed record DataBlock(string Name, string Comment, byte[] Bytes, IReadOnlyList<(string Symbol, string Type, int Offset)> Symbols);
public sealed record BankPlan(IReadOnlyList<(int Number, IReadOnlyList<DataBlock> Blocks)> Banks, IReadOnlyDictionary<string, int> BankOf);

public static class BankAllocator
{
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
        int most = HardwareProfile.MaxRom / HardwareProfile.BankSize - HardwareProfile.FirstDataBank;
        if (banks.Count > most)
            throw new ProjectException(new(Severity.Error, "GGS211", $"The game needs {banks.Count} data banks; at most {most} fit in a 512 KB cartridge."));
        var numbered = banks.Select((b, i) => (i + HardwareProfile.FirstDataBank, (IReadOnlyList<DataBlock>)b.Blocks)).ToList();
        return new(numbered, numbered.SelectMany(b => b.Item2.Select(x => (x.Name, Bank: b.Item1))).ToDictionary(p => p.Name, p => p.Bank));
    }
}
