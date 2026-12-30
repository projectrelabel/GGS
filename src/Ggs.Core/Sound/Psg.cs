using System.Collections.Immutable;

namespace Ggs.Core.Sound;

/// <summary>What the sound chip is told for one sixtieth of a second. Loudness runs from 0, silent, to 15.</summary>
public readonly record struct PsgFrame
{
    public ushort Tone0 { get; init; }
    public ushort Tone1 { get; init; }
    public ushort Tone2 { get; init; }
    /// <summary>Bit 2 is hiss instead of buzz. Bits 0 and 1 are the speed; 3 follows the third tone channel.</summary>
    public byte Noise { get; init; }
    /// <summary>The noise starts afresh, which gives a drum its attack.</summary>
    public bool Strike { get; init; }
    public byte Loud0 { get; init; }
    public byte Loud1 { get; init; }
    public byte Loud2 { get; init; }
    public byte Loud3 { get; init; }

    public int Tone(int channel) => channel switch { 0 => Tone0, 1 => Tone1, _ => Tone2 };
    public int Loud(int channel) => channel switch { 0 => Loud0, 1 => Loud1, 2 => Loud2, _ => Loud3 };
    public PsgFrame WithTone(int channel, int value) => channel switch { 0 => this with { Tone0 = (ushort)value }, 1 => this with { Tone1 = (ushort)value }, _ => this with { Tone2 = (ushort)value } };
    public PsgFrame WithLoud(int channel, int value) => channel switch { 0 => this with { Loud0 = (byte)value }, 1 => this with { Loud1 = (byte)value }, 2 => this with { Loud2 = (byte)value }, _ => this with { Loud3 = (byte)value } };
    /// <summary>A silent channel's tone does not matter, except that noise can borrow the third one's.</summary>
    public bool Hears(int channel) => Loud(channel) > 0 || channel == 2 && Loud3 > 0 && (Noise & 3) == 3;
}

/// <param name="LoopFrom">The frame to go back to at the end, or null to stop there.</param>
public sealed record PsgStream(ImmutableArray<PsgFrame> Frames, int? LoopFrom)
{
    public const int FramesPerSecond = 60;
    public double Seconds => (double)Frames.Length / FramesPerSecond;
    /// <summary>One bit for each channel that is ever heard, or whose tone is borrowed.</summary>
    public int Channels => Enumerable.Range(0, 4).Where(c => Frames.Any(f => f.Hears(c))).Sum(c => 1 << c);

    /// <summary>Without the silence at either end.</summary>
    public PsgStream Trimmed()
    {
        int first = 0, last = Frames.Length;
        static bool Silent(PsgFrame f) => (f.Loud0 | f.Loud1 | f.Loud2 | f.Loud3) == 0;
        while (last > 1 && Silent(Frames[last - 1])) last--;
        while (first < last - 1 && Silent(Frames[first])) first++;
        return this with { Frames = Frames[first..last] };
    }
}

/// <summary>The byte format that PSGlib plays on the console.</summary>
public static class PsgCode
{
    private const byte End = 0x00, Loop = 0x01, Wait = 0x38;
    private const int ShortestCopy = 4, LongestCopy = 51, FirstCopy = 0x08;
    private const int LongestTune = 20 * 60 * PsgStream.FramesPerSecond;

    /// <param name="channels">Only these are written, so that a sound effect leaves the music's channels alone.</param>
    public static byte[] Encode(PsgStream stream, int channels = 15)
    {
        // Runs of ordinary bytes, split where a marker has to stand by itself.
        var bytes = new List<byte>();
        int loopAt = -1;
        int[] tone = [-1, -1, -1], loud = [-1, -1, -1, -1];
        int noise = -1, still = 0;
        void Flush() { for (; still > 0; still -= Math.Min(still, 8)) bytes.Add((byte)(Wait + Math.Min(still, 8) - 1)); }

        for (int i = 0; i < stream.Frames.Length; i++)
        {
            var f = stream.Frames[i];
            if (i == stream.LoopFrom)
            {
                Flush();
                loopAt = bytes.Count;
                // The end of the tune comes back here with other things still set, so say everything again.
                (tone, loud, noise) = ([-1, -1, -1], [-1, -1, -1, -1], -1);
            }
            var now = new List<byte>();
            for (int c = 0; c < 3; c++)
            {
                if ((channels & 1 << c) == 0) continue;
                int t = f.Tone(c), a = 15 - f.Loud(c);
                if (f.Hears(c) && t != tone[c])
                {
                    now.Add((byte)(0x80 | c << 5 | t & 15));
                    if (tone[c] < 0 || t >> 4 != tone[c] >> 4) now.Add((byte)(0x40 | t >> 4));
                    tone[c] = t;
                }
                if (a != loud[c]) now.Add((byte)(0x90 | c << 5 | (loud[c] = a)));
            }
            if ((channels & 8) != 0)
            {
                if (f.Loud3 > 0 && (f.Noise != noise || f.Strike)) now.Add((byte)(0xE0 | (noise = f.Noise)));
                if (15 - f.Loud3 != loud[3]) now.Add((byte)(0xF0 | (loud[3] = 15 - f.Loud3)));
            }
            if (now.Count > 0) { Flush(); bytes.AddRange(now); }
            still++;
        }
        Flush();

        var packed = new List<byte>();
        var plain = new List<bool>(); // false where a copy or marker stands, which must not be copied itself
        Pack(bytes, 0, loopAt < 0 ? bytes.Count : loopAt);
        if (loopAt >= 0) { packed.Add(Loop); plain.Add(false); Pack(bytes, loopAt, bytes.Count); }
        packed.Add(End);
        return [.. packed];

        void Pack(List<byte> from, int at, int end)
        {
            var places = new Dictionary<int, List<int>>();
            int indexed = 0;
            int Key(int i) => packed[i] | packed[i + 1] << 8 | packed[i + 2] << 16 | packed[i + 3] << 24;
            while (at < end)
            {
                for (; indexed + ShortestCopy <= packed.Count; indexed++)
                    if (plain[indexed] && plain[indexed + 1] && plain[indexed + 2] && plain[indexed + 3])
                        (places.TryGetValue(Key(indexed), out var list) ? list : places[Key(indexed)] = []).Add(indexed);
                int best = 0, where = 0;
                if (at + ShortestCopy <= end && places.TryGetValue(from[at] | from[at + 1] << 8 | from[at + 2] << 16 | from[at + 3] << 24, out var found))
                    foreach (int p in found)
                    {
                        int n = 0;
                        while (n < LongestCopy && at + n < end && p + n < packed.Count && plain[p + n] && packed[p + n] == from[at + n]) n++;
                        if (n > best && p <= 0xFFFF) (best, where) = (n, p);
                    }
                if (best >= ShortestCopy)
                {
                    packed.AddRange([(byte)(FirstCopy + best - ShortestCopy), (byte)where, (byte)(where >> 8)]);
                    plain.AddRange([false, false, false]);
                    at += best;
                }
                else { packed.Add(from[at++]); plain.Add(true); }
            }
        }
    }

    /// <summary>Follows the same steps as PSGlib's player.</summary>
    /// <exception cref="InvalidDataException">The bytes are not a tune.</exception>
    public static PsgStream Decode(ReadOnlySpan<byte> bytes)
    {
        var frames = ImmutableArray.CreateBuilder<PsgFrame>();
        var chip = new PsgRegisters();
        int at = 0, copy = 0, back = 0;
        int? loop = null;
        while (true)
        {
            if (at >= bytes.Length) throw new InvalidDataException("The sound data ends in the middle.");
            byte b = bytes[at++];
            if (copy > 0 && --copy == 0) at = back;
            switch (b)
            {
                case >= 0x40: chip.Write(b); break;
                case >= Wait:
                    for (int i = 0; i <= b - Wait; i++) frames.Add(i == 0 ? chip.Take() : chip.Now);
                    if (frames.Count > LongestTune) throw new InvalidDataException("The sound is longer than 20 minutes.");
                    break;
                case End: return new(frames.ToImmutable(), loop < frames.Count ? loop : null);
                case Loop: loop = frames.Count; break;
                case >= FirstCopy:
                    if (copy > 0 || at + 2 > bytes.Length) throw new InvalidDataException("The sound data is damaged.");
                    int to = bytes[at] | bytes[at + 1] << 8;
                    (copy, back, at) = (b - FirstCopy + ShortestCopy, at + 2, to);
                    break;
                default: throw new InvalidDataException("The sound data uses something GGS does not know.");
            }
        }
    }
}

/// <summary>Follows writes to the chip's port, as a tune or recording makes them.</summary>
public sealed class PsgRegisters
{
    private int _latch = 0x90;
    private bool _strike;
    public PsgFrame Now { get; private set; }

    public void Write(byte b)
    {
        if ((b & 0x80) != 0) _latch = b;
        int channel = _latch >> 5 & 3, low = b & 15;
        if ((_latch & 0x10) != 0) Now = Now.WithLoud(channel, 15 - low);
        else if (channel == 3) { Now = Now with { Noise = (byte)(b & 7) }; _strike = true; }
        else Now = Now.WithTone(channel, (b & 0x80) != 0 ? Now.Tone(channel) & 0x3F0 | low : Now.Tone(channel) & 15 | (b & 0x3F) << 4);
    }

    /// <summary>The state for one frame. A restart of the noise is only reported once.</summary>
    public PsgFrame Take()
    {
        var f = Now with { Strike = _strike };
        _strike = false;
        return f;
    }
}

/// <summary>Plays the chip on the computer, closely enough to judge a sound by. The ROM is always played by the emulator instead.</summary>
public sealed class PsgSynth
{
    public const int SampleRate = 44100;
    public const int SamplesPerFrame = SampleRate / PsgStream.FramesPerSecond;
    private const double StepsPerSample = HardwareProfile.CpuClockNtsc / 16.0 / SampleRate;
    // Each step is 2 decibels quieter than the one before.
    private static readonly double[] Levels = [0, .. Enumerable.Range(1, 15).Select(v => 13000 * Math.Pow(10, -(15 - v) / 10.0))];

    private readonly int[] _count = new int[4];
    private readonly bool[] _high = new bool[4];
    private int _shift = 0x8000;
    private double _due, _smooth;

    public short[] Render(PsgFrame f)
    {
        if (f.Strike) _shift = 0x8000;
        Span<double> level = [Levels[f.Loud0], Levels[f.Loud1], Levels[f.Loud2], Levels[f.Loud3]];
        int noisePeriod = (f.Noise & 3) == 3 ? Math.Max(1, (int)f.Tone2) : 16 << (f.Noise & 3);
        var samples = new short[SamplesPerFrame];
        for (int s = 0; s < samples.Length; s++)
        {
            _due += StepsPerSample;
            int steps = (int)_due;
            _due -= steps;
            double sum = 0;
            for (int i = 0; i < steps; i++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int period = f.Tone(c);
                    if (period < 2) _high[c] = true; // the real chip holds steady, which players use for samples
                    else if (--_count[c] <= 0) { _count[c] = period; _high[c] = !_high[c]; }
                    if (_high[c]) sum += level[c];
                }
                if (--_count[3] <= 0)
                {
                    _count[3] = noisePeriod;
                    if (_high[3] = !_high[3])
                    {
                        int bit = (f.Noise & 4) != 0 ? (_shift ^ _shift >> 3) & 1 : _shift & 1;
                        _shift = _shift >> 1 | bit << 15;
                    }
                }
                if ((_shift & 1) != 0) sum += level[3];
            }
            double value = sum / Math.Max(1, steps);
            _smooth += (value - _smooth) * 0.002; // takes out the constant part, as the console's output does
            samples[s] = (short)Math.Clamp(value - _smooth, short.MinValue, short.MaxValue);
        }
        return samples;
    }
}
