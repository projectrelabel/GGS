using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>
/// The linker's output as banks. Banked data is linked at (bank * 65536 + 0x8000), so the upper
/// address bits, sent as a separate record, say which bank a byte belongs to.
/// </summary>
public sealed class LinkedImage
{
    public byte[] Bytes { get; private init; } = [];
    public bool[] Used { get; private init; } = [];
    public int Banks => Bytes.Length / HardwareProfile.BankSize;
    public int UsedIn(int bank) => Used.AsSpan(bank * HardwareProfile.BankSize, HardwareProfile.BankSize).Count(true);

    public static LinkedImage Parse(string intelHex)
    {
        var data = new SortedDictionary<int, byte>();
        int segment = 0;
        bool ended = false;
        foreach (string raw in intelHex.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (ended || line[0] != ':' || line.Length < 11 || line.Length % 2 == 0) throw new InvalidDataException("The linker output is damaged.");
            var record = Convert.FromHexString(line.AsSpan(1));
            if (record.Length != record[0] + 5 || record.Aggregate(0, (sum, b) => sum + b) % 256 != 0) throw new InvalidDataException("The linker output is damaged.");
            int address = record[1] << 8 | record[2];
            switch (record[3])
            {
                case 0:
                    for (int i = 0; i < record[0]; i++)
                    {
                        int at = address + i;
                        if (at >= 0xC000 || segment != 0 && at < 0x4000) throw Overflow(segment);
                        int target = segment == 0 ? at : segment * HardwareProfile.BankSize + (at & 0x3FFF);
                        if (segment == 0 && at >= 0x8000 || !data.TryAdd(target, record[4 + i])) throw Overflow(segment);
                    }
                    break;
                case 1: ended = true; break;
                case 4: segment = record[4] << 8 | record[5]; break;
                default: throw new InvalidDataException($"The linker output has an unknown record type {record[3]}.");
            }
        }
        if (!ended || data.Count == 0) throw new InvalidDataException("The linker output is incomplete.");
        int size = (data.Keys.Last() / HardwareProfile.BankSize + 1) * HardwareProfile.BankSize;
        var image = new LinkedImage { Bytes = Enumerable.Repeat((byte)0xFF, size).ToArray(), Used = new bool[size] };
        foreach (var (at, value) in data) (image.Bytes[at], image.Used[at]) = (value, true);
        return image;
    }

    private static ProjectException Overflow(int bank) => new(bank == 0
        ? new(Severity.Error, "GGS212", "The game's code no longer fits in the 32 KB that is always available.")
        : new(Severity.Error, "GGS213", $"Bank {bank} holds more than 16 KB."));
}

public static class RomWriter
{
    public const int HeaderAddress = 0x7FF0, HomebrewHeaderAddress = 0x7FE0;

    /// <summary>Adds both headers, pads to a power of two and fills in the checksum.</summary>
    /// <param name="symbols">Addresses from the linker, used to point at the name and author text.</param>
    public static byte[] Write(LinkedImage image, ProjectSettings settings, Target target, IReadOnlyDictionary<string, int> symbols)
    {
        if (image.Bytes.Length > HomebrewHeaderAddress && image.Used.AsSpan(HomebrewHeaderAddress, 32).Contains(true))
            throw new ProjectException(new(Severity.Error, "GGS212", "The game's code no longer fits in the 32 KB that is always available."));
        int size = 32 * 1024;
        while (size < image.Bytes.Length) size *= 2;
        if (size > HardwareProfile.MaxRom) throw new ProjectException(new(Severity.Error, "GGS211", "The game is larger than a 512 KB cartridge."));
        var rom = new byte[size];
        rom.AsSpan().Fill(0xFF);
        image.Bytes.CopyTo(rom, 0);

        // Homebrew header (SDSC): version, date, and pointers to the author, name and description.
        var sdsc = rom.AsSpan(HomebrewHeaderAddress, 16);
        "SDSC"u8.CopyTo(sdsc);
        var version = settings.Version.Split('.').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        (sdsc[4], sdsc[5]) = (Bcd(version[0]), Bcd(version[1]));
        (sdsc[6], sdsc[7], sdsc[8], sdsc[9]) = (Bcd(settings.Date.Day), Bcd(settings.Date.Month), Bcd(settings.Date.Year % 100), Bcd(settings.Date.Year / 100));
        BinaryPrimitives.WriteUInt16LittleEndian(sdsc[10..], (ushort)symbols.GetValueOrDefault("_ggs_meta_author", 0xFFFF));
        BinaryPrimitives.WriteUInt16LittleEndian(sdsc[12..], (ushort)symbols.GetValueOrDefault("_ggs_meta_name", 0xFFFF));
        BinaryPrimitives.WriteUInt16LittleEndian(sdsc[14..], 0xFFFF);

        // Sega header. Export Master Systems refuse to start a game without it.
        var header = rom.AsSpan(HeaderAddress, 16);
        "TMR SEGA"u8.CopyTo(header);
        header[8..].Clear();
        // Size code C tells the console to check the first 32 KB, which is valid for any ROM size
        // and avoids the size codes that some consoles handle wrongly.
        header[15] = (byte)(HardwareProfile.For(target).RegionCode << 4 | 0xC);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], Checksum(rom));
        return rom;
    }

    public static ushort Checksum(ReadOnlySpan<byte> rom)
    {
        int sum = 0;
        foreach (byte b in rom[..HeaderAddress]) sum += b;
        return (ushort)sum;
    }

    public static string Sha256(byte[] rom) => Convert.ToHexStringLower(SHA256.HashData(rom));

    private static byte Bcd(int value) => (byte)(value / 10 << 4 | value % 10);
}

public static class LinkerSymbols
{
    /// <summary>Reads the linker's .noi file: one "DEF name address" per line.</summary>
    public static Dictionary<string, int> Parse(string noi)
    {
        var symbols = new Dictionary<string, int>();
        foreach (string line in noi.Split('\n'))
            if (line.Trim().Split(' ') is ["DEF", var name, var address] && address.StartsWith("0x", StringComparison.Ordinal)
                && int.TryParse(address.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
                symbols[name] = value;
        return symbols;
    }
}
