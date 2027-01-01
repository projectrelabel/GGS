using System.Collections.Immutable;
using System.Globalization;

namespace Ggs.Core.Sound;

/// <summary>How a note sounds. Each list is read one entry every sixtieth of a second.</summary>
public sealed record Instrument(string Name, ImmutableArray<int> Volume)
{
    /// <summary>Semitones added to the note, over and over. 0, 4, 7 makes a chord out of one channel.</summary>
    public ImmutableArray<int> Arpeggio { get; init; } = [];
    /// <summary>How far the pitch wavers, in tenths of a semitone.</summary>
    public int Vibrato { get; init; }
    /// <summary>Tenths of a semitone each frame, up or down.</summary>
    public int Slide { get; init; }
}

/// <summary>One square of a pattern. Anything not given carries on as it was.</summary>
/// <param name="Note">Nothing, a stop, a tone from 45 (A-2) to 96 (C-7), or on the noise channel one of eight noises.</param>
public readonly record struct NoteCell(byte Note = 0, sbyte Instrument = -1, sbyte Volume = -1)
{
    public const byte Stop = 1, FirstNoise = 2, Lowest = 45, Highest = 96;
    public const int NoiseChannel = 3;
    private static readonly string[] Names = ["C-", "C#", "D-", "D#", "E-", "F-", "F#", "G-", "G#", "A-", "A#", "B-"];
    /// <summary>W is hiss and P is buzz. H, M and L are high to low, and 3 follows the pitch of tone channel 3.</summary>
    private static readonly string[] Noises = ["P-H", "P-M", "P-L", "P-3", "W-H", "W-M", "W-L", "W-3"];

    public bool IsEmpty => this == default || this is { Note: 0, Instrument: < 0, Volume: < 0 };
    public bool HasPitch => Note >= Lowest;
    public static NoteCell Empty => new(0);

    public static string NoteText(byte note) => note switch
    {
        0 => "...", Stop => "===", >= Lowest => $"{Names[note % 12]}{note / 12 - 1}", _ => Noises[note - FirstNoise],
    };
    public override string ToString() => $"{NoteText(Note)} {(Instrument < 0 ? "." : $"{Instrument:X}")} {(Volume < 0 ? "." : $"{Volume:X}")}";

    public static NoteCell? Parse(string text, int channel)
    {
        if (text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var note, var instrument, var volume]) return null;
        byte n;
        if (note == "...") n = 0;
        else if (note == "===") n = Stop;
        else if (channel == NoiseChannel) { int i = Array.IndexOf(Noises, note); if (i < 0) return null; n = (byte)(FirstNoise + i); }
        else
        {
            if (note.Length != 3 || !char.IsAsciiDigit(note[2])) return null;
            int name = Array.IndexOf(Names, note[..2]), midi = name + (note[2] - '0' + 1) * 12;
            if (name < 0 || midi is < Lowest or > Highest) return null;
            n = (byte)midi;
        }
        sbyte? Digit(string s) => s == "." ? (sbyte)-1 : s.Length == 1 && int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) ? (sbyte)v : null;
        return Digit(instrument) is { } a && Digit(volume) is { } b ? new(n, a, b) : null;
    }
}

/// <summary>A stretch of music: four squares for each row.</summary>
public sealed record Pattern(ImmutableArray<NoteCell> Cells)
{
    public const int Channels = 4;
    public int Rows => Cells.Length / Channels;
    public NoteCell this[int row, int channel] => Cells[row * Channels + channel];
    public Pattern With(int row, int channel, NoteCell cell) => new(Cells.SetItem(row * Channels + channel, cell));
    public static Pattern Blank(int rows) => new([.. Enumerable.Repeat(NoteCell.Empty, rows * Channels)]);
}

public sealed record Song(string Name)
{
    /// <summary>The folder it is kept in, in the lists of the editor. Empty for none. The game does not use it.</summary>
    public string Folder { get; init; } = "";
    /// <summary>Sixtieths of a second for each row.</summary>
    public int Speed { get; init; } = 8;
    public ImmutableArray<Instrument> Instruments { get; init; } = [];
    public ImmutableArray<Pattern> Patterns { get; init; } = [];
    /// <summary>The patterns to play, in this order.</summary>
    public ImmutableArray<int> Order { get; init; } = [];
    /// <summary>The place in the order to go back to at the end, or null to play once. For a recording any number means it repeats.</summary>
    public int? LoopTo { get; init; } = 0;
    /// <summary>An imported tune in PSGlib's format. The parts above are not used then.</summary>
    public ImmutableArray<byte> Recording { get; init; } = [];
    public bool IsRecording => !Recording.IsDefaultOrEmpty;

    public PsgStream Play()
    {
        if (IsRecording)
        {
            var tune = PsgCode.Decode(Recording.AsSpan());
            return tune with { LoopFrom = LoopTo is null ? null : tune.LoopFrom ?? 0 };
        }
        var frames = ImmutableArray.CreateBuilder<PsgFrame>();
        int? loop = null;
        var voices = new Voice[Pattern.Channels];
        for (int c = 0; c < voices.Length; c++) voices[c] = new();
        for (int o = 0; o < Order.Length; o++)
        {
            if (o == LoopTo) loop = frames.Count;
            var pattern = Patterns[Order[o]];
            for (int row = 0; row < pattern.Rows; row++)
            {
                for (int c = 0; c < voices.Length; c++) voices[c].Start(pattern[row, c]);
                for (int t = 0; t < Speed; t++)
                {
                    var f = new PsgFrame();
                    for (int c = 0; c < voices.Length; c++) f = voices[c].Next(f, c, Instruments);
                    frames.Add(f);
                }
            }
        }
        return new(frames.ToImmutable(), loop);
    }

    /// <summary>One channel while it plays.</summary>
    public sealed class Voice
    {
        private int _note, _instrument, _volume = 15, _age;

        public void Start(NoteCell cell)
        {
            if (cell.Instrument >= 0) _instrument = cell.Instrument;
            if (cell.Volume >= 0) _volume = cell.Volume;
            else if (cell.Note > NoteCell.Stop) _volume = 15;
            if (cell.Note == NoteCell.Stop) _note = 0;
            else if (cell.Note != 0) (_note, _age) = (cell.Note, 0);
        }

        public PsgFrame Next(PsgFrame f, int channel, ImmutableArray<Instrument> instruments)
        {
            if (_note == 0 || _instrument >= instruments.Length) return f;
            var how = instruments[_instrument];
            int loud = how.Volume.IsEmpty ? 15 : how.Volume[Math.Min(_age, how.Volume.Length - 1)];
            f = f.WithLoud(channel, (loud * _volume + 7) / 15);
            if (channel == NoteCell.NoiseChannel) f = f with { Noise = (byte)(_note - NoteCell.FirstNoise), Strike = _age == 0 };
            else
            {
                double pitch = _note + (how.Arpeggio.IsEmpty ? 0 : how.Arpeggio[_age % how.Arpeggio.Length]) + how.Slide * _age / 10.0;
                f = f.WithTone(channel, Pitch.ToPeriod(pitch + Pitch.Waver(how.Vibrato, _age)));
            }
            _age++;
            return f;
        }
    }
}

public static class Pitch
{
    /// <summary>The chip's divider for a note. It cannot go lower than about A-2.</summary>
    public static int ToPeriod(double midi) => (int)Math.Clamp(Math.Round(HardwareProfile.CpuClockNtsc / 32.0 / (440 * Math.Pow(2, (midi - 69) / 12))), 1, 1023);
    internal static double Waver(int tenths, int age) => tenths == 0 ? 0 : tenths / 10.0 * Math.Sin(age * Math.Tau / 10);
}

public enum SoundKind { Tone, Hiss, Buzz }

/// <summary>A sound effect made from a few settings. Lengths are in sixtieths of a second.</summary>
public sealed record SoundEffect(string Name)
{
    public const int Longest = 180;
    /// <summary>The folder it is kept in, in the lists of the editor. Empty for none. The game does not use it.</summary>
    public string Folder { get; init; } = "";

    public SoundKind Kind { get; init; } = SoundKind.Tone;
    public int Length { get; init; } = 12;
    public int Volume { get; init; } = 13;
    /// <summary>Where the pitch starts and ends, as notes.</summary>
    public int From { get; init; } = 72;
    public int To { get; init; } = 72;
    /// <summary>Frames to reach full volume, and to fade away at the end.</summary>
    public int Rise { get; init; }
    public int Fade { get; init; } = 6;
    /// <summary>Tenths of a semitone.</summary>
    public int Vibrato { get; init; }
    /// <summary>Semitones to jump by, half way through.</summary>
    public int Jump { get; init; }
    public int Times { get; init; } = 1;
    /// <summary>An imported sound in PSGlib's format. The settings above are not used then.</summary>
    public ImmutableArray<byte> Recording { get; init; } = [];
    public bool IsRecording => !Recording.IsDefaultOrEmpty;

    public PsgStream Play()
    {
        if (IsRecording) return PsgCode.Decode(Recording.AsSpan()) with { LoopFrom = null };
        var frames = ImmutableArray.CreateBuilder<PsgFrame>(Length * Times);
        for (int n = 0; n < Times; n++)
            for (int t = 0; t < Length; t++)
            {
                double loud = Volume;
                if (t < Rise) loud *= (t + 1.0) / (Rise + 1);
                if (Length - t <= Fade) loud *= (Length - t) / (Fade + 1.0);
                double pitch = From + (To - From) * (Length < 2 ? 0 : t / (Length - 1.0)) + (t * 2 >= Length ? Jump : 0) + Pitch.Waver(Vibrato, t);
                // Every effect uses the third tone channel. Noise borrows its pitch and leaves it silent.
                var f = new PsgFrame { Tone2 = (ushort)Pitch.ToPeriod(pitch) };
                int level = (int)Math.Round(loud);
                frames.Add(Kind == SoundKind.Tone ? f with { Loud2 = (byte)level }
                    : f with { Loud3 = (byte)level, Noise = (byte)(Kind == SoundKind.Hiss ? 7 : 3), Strike = t == 0 });
            }
        return new(frames.ToImmutable(), null);
    }

    /// <summary>Good places to start from.</summary>
    public static readonly ImmutableArray<SoundEffect> Starters =
    [
        new("Blip") { Length = 5, From = 84, To = 84, Fade = 4, Volume = 11 },
        new("Step") { Kind = SoundKind.Hiss, Length = 5, From = 96, To = 88, Fade = 3, Volume = 8 },
        new("Push") { Kind = SoundKind.Hiss, Length = 16, From = 80, To = 72, Rise = 3, Fade = 6, Volume = 10 },
        new("Pick up") { Length = 14, From = 79, To = 79, Jump = 5, Fade = 8, Volume = 12 },
        new("Door") { Kind = SoundKind.Buzz, Length = 24, From = 52, To = 64, Rise = 2, Fade = 10, Volume = 12 },
        new("Click") { Length = 3, From = 60, To = 72, Fade = 2, Volume = 13 },
        new("Splash") { Kind = SoundKind.Hiss, Length = 34, From = 92, To = 62, Rise = 1, Fade = 28, Volume = 11 },
        new("Alarm") { Length = 14, From = 74, To = 81, Fade = 2, Times = 3, Volume = 11 },
        new("Swish") { Kind = SoundKind.Hiss, Length = 8, From = 80, To = 94, Rise = 2, Fade = 5, Volume = 9 },
        new("Crash") { Kind = SoundKind.Hiss, Length = 20, From = 88, To = 58, Fade = 16, Volume = 12 },
    ];
}
