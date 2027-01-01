using System.Collections.Immutable;
using Ggs.Core.Sound;

namespace Ggs.Core.Editing;

/// <summary>Changes to music. Each returns a song that the validator accepts if it accepted the one given.</summary>
public static class SongEdit
{
    public const int MostRows = 64, MostSteps = 128, MostInstruments = 16;

    public static readonly ImmutableArray<Instrument> Starters =
    [
        new("Lead", [15, 14, 13, 12, 11, 10, 10, 9]) { Vibrato = 1 },
        new("Soft", [4, 7, 9, 10, 10, 9, 8, 8, 7]),
        new("Pluck", [15, 13, 11, 9, 7, 6, 5, 4, 3, 2, 1, 0]),
        new("Chord", [11, 10, 9, 8, 8, 7]) { Arpeggio = [0, 4, 7] },
        new("Drum", [15, 11, 7, 4, 2, 0]),
    ];

    /// <summary>An empty song that is ready to be written in.</summary>
    public static Song New(string name) => new(name) { Instruments = Starters, Patterns = [Pattern.Blank(32)], Order = [0] };

    public static Song EditPattern(this Song song, int pattern, Func<Pattern, Pattern> edit) => song with { Patterns = song.Patterns.SetItem(pattern, edit(song.Patterns[pattern])) };

    /// <summary>Longer patterns gain empty rows; shorter ones lose their last.</summary>
    public static Song Resize(Song song, int pattern, int rows) => song.EditPattern(pattern, p =>
        new([.. p.Cells.Take(rows * Pattern.Channels), .. Enumerable.Repeat(NoteCell.Empty, Math.Max(0, rows - p.Rows) * Pattern.Channels)]));

    /// <summary>Puts a pattern after a place in the order: an empty one, a copy, or the same one again.</summary>
    public static Song AddStep(Song song, int after, Pattern? pattern)
    {
        int number = song.Order[after];
        if (pattern is not null) (song, number) = (song with { Patterns = song.Patterns.Add(pattern) }, song.Patterns.Length);
        return song with { Order = song.Order.Insert(after + 1, number), LoopTo = song.LoopTo > after ? song.LoopTo + 1 : song.LoopTo };
    }

    public static Song RemoveStep(Song song, int step)
    {
        if (song.Order.Length == 1) return song;
        int? loop = song.LoopTo > step || song.LoopTo == song.Order.Length - 1 ? song.LoopTo - 1 : song.LoopTo;
        return Tidy(song with { Order = song.Order.RemoveAt(step), LoopTo = loop });
    }

    public static Song MoveStep(Song song, int step, int by)
    {
        int to = step + by;
        if (to < 0 || to >= song.Order.Length) return song;
        return song with { Order = song.Order.SetItem(step, song.Order[to]).SetItem(to, song.Order[step]) };
    }

    /// <summary>Drops patterns that nothing plays any more.</summary>
    private static Song Tidy(Song song)
    {
        int[] used = [.. song.Order.Distinct().Order()];
        if (used.Length == song.Patterns.Length) return song;
        return song with { Patterns = [.. used.Select(u => song.Patterns[u])], Order = [.. song.Order.Select(o => Array.IndexOf(used, o))] };
    }

    /// <summary>Notes that used the instrument use the first one instead.</summary>
    public static Song RemoveInstrument(Song song, int index) => song.Instruments.Length == 1 ? song : song with
    {
        Instruments = song.Instruments.RemoveAt(index),
        Patterns = [.. song.Patterns.Select(p => new Pattern([.. p.Cells.Select(c => c.Instrument < index ? c : c with { Instrument = (sbyte)(c.Instrument == index ? 0 : c.Instrument - 1) })]))],
    };

    /// <summary>Moves tones up or down. Notes stop at the ends of what the chip can play; noises stay as they are.</summary>
    public static NoteCell Transpose(NoteCell cell, int semitones) => !cell.HasPitch ? cell : cell with { Note = (byte)Math.Clamp(cell.Note + semitones, NoteCell.Lowest, NoteCell.Highest) };

    /// <summary>The frame at which a place in the order starts to play.</summary>
    public static int FrameOf(Song song, int step, int row = 0) => (song.Order.Take(step).Sum(o => song.Patterns[o].Rows) + row) * song.Speed;

    public static (int Step, int Row) PlaceOf(Song song, int frame)
    {
        int rows = frame / song.Speed;
        for (int step = 0; step < song.Order.Length; step++)
        {
            int length = song.Patterns[song.Order[step]].Rows;
            if (rows < length) return (step, rows);
            rows -= length;
        }
        return (0, 0);
    }

    /// <summary>How many rooms and events play this.</summary>
    public static int CountUses(Project project, string id, bool song) =>
        (song ? project.Rooms.Values.Count(r => r.Music == id) + Screen.All(project).Count(s => s.Screen.Music == id) : project.Objects.Values.Count(o => o.Touch != TouchAction.None && o.Sound == id || o.BeatenSound == id || o.Shot is not null && o.ShotSound == id) + (project.Attack?.Sound == id ? 1 : 0) + (project.Jump.Sound == id ? 1 : 0) + project.Speakers.Values.Count(x => x.Voice == id))
        + project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Count(p => p.Is == (song ? "play-music" : "play-sound") && p[song ? "song" : "sound"] == id);
}
