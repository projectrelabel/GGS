using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO.Compression;

namespace Ggs.Core.Sound;

/// <param name="Notes">What was left out or changed, in plain words.</param>
public sealed record ImportedTune(PsgStream Stream, ImmutableArray<string> Notes);

/// <summary>Reads VGM recordings, squeezed or not, and tunes already in PSGlib's own format.</summary>
public static class VgmImport
{
    private const int SamplesPerFrame = 735; // VGM time runs at 44100 a second
    private const int MostBytes = 32 * 1024 * 1024;

    /// <exception cref="InvalidDataException">The file cannot be used; the message says why.</exception>
    public static ImportedTune Read(string fileName, byte[] file)
    {
        if (fileName.EndsWith(".psg", StringComparison.OrdinalIgnoreCase)) return new(PsgCode.Decode(file), []);
        if (file is [0x1F, 0x8B, ..])
        {
            using var squeezed = new GZipStream(new MemoryStream(file), CompressionMode.Decompress);
            var all = new MemoryStream();
            var part = new byte[81920];
            for (int n; (n = squeezed.Read(part)) > 0;)
            {
                all.Write(part, 0, n);
                if (all.Length > MostBytes) throw new InvalidDataException("The recording is too large.");
            }
            file = all.ToArray();
        }
        if (file.Length < 0x40 || !file.AsSpan(0, 4).SequenceEqual("Vgm "u8)) throw new InvalidDataException("This is not a VGM recording.");
        int Word(int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
        int version = Word(8), clock = Word(0x0C) & 0x3FFFFFFF;
        if (clock == 0) throw new InvalidDataException("This recording does not use the Master System's sound chip, so there is nothing to play.");
        int start = version >= 0x150 && Word(0x34) != 0 ? 0x34 + Word(0x34) : 0x40;
        int loopAt = Word(0x1C) != 0 ? 0x1C + Word(0x1C) : -1;

        var frames = ImmutableArray.CreateBuilder<PsgFrame>();
        var chip = new PsgRegisters();
        int? loop = null;
        int wait = 0, writes = 0, lost = 0;
        bool stereo = false, others = false, ended = false;
        var touched = new HashSet<int>();
        for (int at = start; at >= 0 && at < file.Length;)
        {
            // Several commands can share one frame; the loop belongs to the frame being built.
            if (at == loopAt) loop = frames.Count;
            byte op = file[at++];
            if (op == 0x66) { ended = true; break; }
            int size = op switch
            {
                0x4F or 0x50 => 1, 0x61 => 2, 0x62 or 0x63 or (>= 0x70 and <= 0x8F) => 0, 0x67 => 6,
                >= 0x30 and <= 0x3F => 1, >= 0x40 and <= 0x4E => version >= 0x160 ? 2 : 1, >= 0x51 and <= 0x5F => 2,
                0x68 => 11, 0x90 or 0x91 or 0x95 => 4, 0x92 => 5, 0x93 => 10, 0x94 => 1,
                >= 0xA0 and <= 0xBF => 2, >= 0xC0 and <= 0xDF => 3, >= 0xE0 => 4,
                _ => throw new InvalidDataException($"The recording uses a command, {op:X2}, that GGS does not know."),
            };
            if (at + size > file.Length) throw new InvalidDataException("The recording ends in the middle.");
            switch (op)
            {
                case 0x50:
                    byte b = file[at];
                    // The same volume or pitch written twice inside one frame: only the last can be kept.
                    if ((b & 0x80) != 0 && !touched.Add(b & 0x70)) lost++;
                    writes++;
                    chip.Write(b);
                    break;
                case 0x4F: stereo |= file[at] != 0xFF; break;
                case 0x61: wait += file[at] | file[at + 1] << 8; break;
                case 0x62: wait += 735; break;
                case 0x63: wait += 882; break;
                case >= 0x70 and <= 0x7F: wait += op - 0x6F; break;
                case >= 0x80 and <= 0x8F: wait += op - 0x80; others = true; break;
                case 0x67:
                    int length = Word(at + 2);
                    if (length < 0 || length > file.Length - at - size) throw new InvalidDataException("The recording ends in the middle.");
                    size += length;
                    others = true;
                    break;
                default: others = true; break;
            }
            at += size;
            for (; wait >= SamplesPerFrame; wait -= SamplesPerFrame) { frames.Add(chip.Take()); touched.Clear(); }
            if (frames.Count > 20 * 60 * PsgStream.FramesPerSecond) throw new InvalidDataException("The recording is longer than 20 minutes.");
        }
        if (!ended) throw new InvalidDataException("The recording ends in the middle.");
        if (wait > SamplesPerFrame / 2) frames.Add(chip.Take());
        if (frames.Count == 0 || writes == 0) throw new InvalidDataException("There is no sound in this recording.");

        var notes = ImmutableArray.CreateBuilder<string>();
        if (Math.Abs(clock - HardwareProfile.CpuClockNtsc) > HardwareProfile.CpuClockNtsc / 100)
        {
            // The recorded machine ran its chip at another speed, so the pitches need changing to sound the same.
            double by = (double)HardwareProfile.CpuClockNtsc / clock;
            int Change(int t) => (int)Math.Clamp(Math.Round(t * by), 0, 1023);
            for (int i = 0; i < frames.Count; i++)
                frames[i] = frames[i] with { Tone0 = (ushort)Change(frames[i].Tone0), Tone1 = (ushort)Change(frames[i].Tone1), Tone2 = (ushort)Change(frames[i].Tone2) };
            notes.Add("It was made for a chip running at another speed. The notes were moved to match.");
        }
        if (lost > frames.Count / 10) notes.Add("Some sounds change more than 60 times a second. The extra changes were left out, so it may sound simpler.");
        if (stereo) notes.Add("It places sounds left and right, as a Game Gear can. GGS plays it in the middle.");
        if (others) notes.Add("It also uses other sound chips. Those parts were left out.");
        return new(new(frames.ToImmutable(), loop < frames.Count ? loop : null), notes.ToImmutable());
    }
}
