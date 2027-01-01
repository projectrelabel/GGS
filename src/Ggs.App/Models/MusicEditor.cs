using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Core.Sound;

namespace Ggs.App.Models;

/// <summary>A place in a pattern. Field 0 is the note, 1 the instrument and 2 the volume.</summary>
public readonly record struct TrackPlace(int Row, int Channel, int Field = 0);

/// <summary>The Music section: tunes in a tracker, and sound effects made from a few settings.</summary>
public sealed class MusicEditor : ObservableObject, IDisposable
{
    public static readonly ImmutableArray<string> ChannelNames = ["Tone 1", "Tone 2", "Tone 3", "Noise"];
    private static readonly ImmutableArray<(string Name, ImmutableArray<int> Steps)> Chords = [("One note", []), ("Major chord", [0, 4, 7]), ("Minor chord", [0, 3, 7]), ("Octaves", [0, 12]), ("Fifths", [0, 7])];
    private readonly Studio _studio;
    private readonly SoundPlayer _player;
    private Kept _songs, _sounds, _instruments, _chords;
    private string? _song, _sound;
    private int _step, _instrument;
    private TrackPlace _place;
    private ImmutableArray<ImmutableArray<NoteCell>> _copied = [];
    private int _copiedChannel;
    private (Song Song, PsgStream Stream)? _rendered;

    public MusicEditor(Studio studio, Func<ISoundStream?> open) => (_studio, _player) = (studio, new(open));

    public Studio Studio => _studio;
    public SoundPlayer Player => _player;
    /// <summary>Raised when what is on screen should be drawn again.</summary>
    public event Action? Changed;

    public bool IsSound { get; private set; }
    public Song? Song => !IsSound && _studio.IsOpen && _song is not null ? _studio.Project.Songs.GetValueOrDefault(_song) : null;
    public SoundEffect? Sound => IsSound && _studio.IsOpen && _sound is not null ? _studio.Project.Sounds.GetValueOrDefault(_sound) : null;
    public bool HasTracks => Song is { IsRecording: false };
    public bool HasSettings => Sound is { IsRecording: false };
    public bool HasRecording => Song is { IsRecording: true } || Sound is { IsRecording: true };
    public bool HasNothing => Song is null && Sound is null;
    public bool HasAnything => !HasNothing;
    public string Id => (IsSound ? _sound : _song) ?? "";

    public void Refresh()
    {
        if (_studio.IsOpen)
        {
            var p = _studio.Project;
            if (_song is null || !p.Songs.ContainsKey(_song)) (_song, _step, _place) = (p.Songs.Keys.FirstOrDefault(), 0, default);
            if (_sound is null || !p.Sounds.ContainsKey(_sound)) _sound = p.Sounds.Keys.FirstOrDefault();
            if (IsSound ? _sound is null && _song is not null : _song is null && _sound is not null) IsSound = !IsSound;
            if (HasTracks)
            {
                _step = Math.Clamp(_step, 0, Song!.Order.Length - 1);
                _instrument = Math.Clamp(_instrument, 0, Song.Instruments.Length - 1);
                _place = _place with { Row = Math.Min(_place.Row, Pattern!.Rows - 1) };
                if (Mark is { } m && m.Row >= Pattern.Rows) Mark = null;
            }
        }
        _studio.Tell(() => OnPropertyChanged(string.Empty));
        Changed?.Invoke();
    }

    /// <summary>Only the pictures, for use while something is being drawn.</summary>
    public void Draw() => Changed?.Invoke();

    // ---- What is open

    private string[] SongIds => _studio.IsOpen ? [.. _studio.Project.Songs.Keys] : [];
    private string[] SoundIds => _studio.IsOpen ? [.. _studio.Project.Sounds.Keys] : [];
    public IReadOnlyList<string> SongNames => _songs.Of(SongIds.Select(id => _studio.Project.Songs[id].Name));
    public IReadOnlyList<string> SoundNames => _sounds.Of(SoundIds.Select(id => _studio.Project.Sounds[id].Name));
    public int SongIndex { get => IsSound ? -1 : Array.IndexOf(SongIds, _song); set { if (value >= 0 && value < SongIds.Length && value != SongIndex) Open(SongIds[value], false); } }
    public int SoundIndex { get => IsSound ? Array.IndexOf(SoundIds, _sound) : -1; set { if (value >= 0 && value < SoundIds.Length && value != SoundIndex) { Open(SoundIds[value], true); PlayAll(); } } }

    public void Open(string id, bool sound)
    {
        Stop();
        IsSound = sound;
        if (sound) _sound = id; else (_song, _step, _place, Mark) = (id, 0, default, null);
        _studio.Section = Section.Music;
        Refresh();
        _studio.Touch();
    }

    public string Name
    {
        get => Song?.Name ?? Sound?.Name ?? "Music";
        set
        {
            if (HasNothing || string.IsNullOrWhiteSpace(value) || value == Name) return;
            if (IsSound) EditSound("Rename the sound", s => s with { Name = value }, "name"); else EditSong("Rename the music", s => s with { Name = value }, "name");
        }
    }

    public void NewSong() => Add(SongEdit.New("New music"));
    public void NewSound(SoundEffect? like = null)
    {
        Add(like ?? SoundEffect.Starters[0]);
        PlayAll();
    }

    private void Add(Song song)
    {
        string id = ProjectEdit.NewId(song.Name, i => i == Room.Silence || _studio.Project.Songs.ContainsKey(i), "music");
        song = song with { Name = ProjectEdit.NewName(song.Name, _studio.Project.Songs.Values.Select(s => s.Name)) };
        _studio.Edit("Add music", p => p with { Songs = p.Songs.Add(id, song) });
        Open(id, false);
    }

    private void Add(SoundEffect sound)
    {
        string id = ProjectEdit.NewId(sound.Name, _studio.Project.Sounds.ContainsKey, "sound");
        sound = sound with { Name = ProjectEdit.NewName(sound.Name, _studio.Project.Sounds.Values.Select(s => s.Name)) };
        _studio.Edit("Add a sound", p => p with { Sounds = p.Sounds.Add(id, sound) });
        Open(id, true);
    }

    public async Task ImportAsync()
    {
        if (await _studio.Shell.PickFileAsync("Choose music or a sound", "Music for the PSG chip", ["*.vgm", "*.vgz", "*.psg"]) is not var (name, bytes)) return;
        ImportedTune tune;
        try { tune = await Task.Run(() => VgmImport.Read(name, bytes)); }
        catch (InvalidDataException e) { _studio.Shell.Notify(e.Message, isError: true); return; }
        string title = Path.GetFileNameWithoutExtension(name);
        ImmutableArray<byte> recording = [.. PsgCode.Encode(tune.Stream)];
        // Something short that does not repeat is a sound. Three seconds is as long as GGS makes them.
        if (tune.Stream.LoopFrom is null && tune.Stream.Frames.Length <= SoundEffect.Longest) Add(new SoundEffect(title) { Recording = recording });
        else Add(new Song(title) { Recording = recording, LoopTo = tune.Stream.LoopFrom is null ? null : 0 });
        foreach (string note in tune.Notes) _studio.Shell.Notify(note);
    }

    public Task ShowUsesAsync() => HasNothing ? Task.CompletedTask : _studio.ShowUsesAsync(IsSound ? Sought.Sound : Sought.Song, Id);
    public string DeleteText => IsSound ? "Delete this sound" : "Delete this music";
    public async Task DeleteAsync()
    {
        if (HasNothing) return;
        var (id, sound, name) = (Id, IsSound, Name);
        int uses = SongEdit.CountUses(_studio.Project, id, !sound);
        string note = uses == 0 ? "You can undo this." : $"The game plays it in {uses} {(uses == 1 ? "place" : "places")}. The game will not build until those are changed. You can undo this.";
        var answer = await _studio.Shell.AskAsync($"Delete {name}?", note, "Delete", uses == 0 ? null : "See where", danger: true);
        if (answer == Answer.No) await ShowUsesAsync();
        if (answer != Answer.Yes) return;
        Stop();
        _studio.Edit(sound ? "Delete the sound" : "Delete the music", p => sound ? p with { Sounds = p.Sounds.Remove(id) } : p with { Songs = p.Songs.Remove(id) });
    }

    private void EditSong(string label, Func<Song, Song> edit, string? mergeKey = null)
    {
        if (Song is null) return;
        string id = _song!;
        _studio.Edit(label, p => p with { Songs = p.Songs.SetItem(id, edit(p.Songs[id])) }, mergeKey is null ? null : $"song-{id}-{mergeKey}");
    }

    private void EditSound(string label, Func<SoundEffect, SoundEffect> edit, string? mergeKey = null)
    {
        if (Sound is not { } sound || edit(sound) is var next && next == sound) return;
        string id = _sound!;
        _studio.Edit(label, p => p with { Sounds = p.Sounds.SetItem(id, next) }, mergeKey is null ? null : $"sound-{id}-{mergeKey}");
    }

    // ---- Listening

    private PsgStream Rendered(Song song)
    {
        if (_rendered is { } r && ReferenceEquals(r.Song, song)) return r.Stream;
        _rendered = (song, song.Play());
        return _rendered.Value.Stream;
    }

    private bool _wholeSong;
    /// <summary>True while the music itself plays, rather than a single note.</summary>
    public bool IsPlayingSong => _wholeSong && _player.IsPlaying;

    public void PlayAll() => Start(Song is { } song ? Rendered(song) : Sound?.Play(), 0, Song is not null);
    /// <summary>From the row the cursor is on.</summary>
    public void PlayHere() { if (HasTracks) Start(Rendered(Song!), SongEdit.FrameOf(Song!, _step, _place.Row), true); }
    public void Toggle() { if (IsPlayingSong) Stop(); else PlayAll(); }

    private bool _told;
    private void Start(PsgStream? stream, int from, bool song)
    {
        if (stream is null) return;
        _wholeSong = song;
        if (!_player.Play(stream, from) && !_told)
        {
            _told = true;
            _studio.Shell.Notify("GGS found no sound output on this computer, so nothing can be heard. Everything else still works.", isError: true);
        }
        PlayingChanged();
    }

    public void Stop()
    {
        _player.Stop();
        _wholeSong = false;
        PlayingChanged();
    }

    /// <summary>Told by the view when the music reaches its end by itself.</summary>
    public void PlayingChanged()
    {
        OnPropertyChanged(nameof(IsPlayingSong));
        OnPropertyChanged(nameof(PlayText));
    }
    public string PlayText => IsPlayingSong ? "Stop" : "Listen";

    /// <summary>Where the music has got to, or null when it is not playing.</summary>
    public (int Step, int Row)? Heard => HasTracks && IsPlayingSong && _player.Position is >= 0 and var at ? SongEdit.PlaceOf(Song!, at) : null;

    private void Hear(NoteCell cell, int channel)
    {
        if (IsPlayingSong || cell.Note <= NoteCell.Stop) return;
        var voice = new Song.Voice();
        voice.Start(cell with { Instrument = cell.Instrument < 0 ? (sbyte)_instrument : cell.Instrument });
        var frames = ImmutableArray.CreateBuilder<PsgFrame>(24);
        for (int i = 0; i < 24; i++) frames.Add(voice.Next(new(), channel, Song!.Instruments));
        Start(new(frames.ToImmutable(), null), 0, false);
    }

    // ---- Tracks

    public Pattern? Pattern => HasTracks ? Song!.Patterns[Song.Order[_step]] : null;
    public int PatternNumber => HasTracks ? Song!.Order[_step] : 0;
    /// <summary>The place in the order that is on screen.</summary>
    public int Step { get => _step; set { if (!HasTracks || value < 0 || value >= Song!.Order.Length || value == _step) return; _step = value; Mark = null; Refresh(); } }
    public TrackPlace Place { get => _place; private set { _place = value; Changed?.Invoke(); } }
    /// <summary>The other corner of the selection, if there is one.</summary>
    public TrackPlace? Mark { get; private set; }
    public int Octave { get; set { field = Math.Clamp(value, 2, 6); OnPropertyChanged(); Changed?.Invoke(); } } = 4;

    public bool Selected(int row, int channel) => Mark is { } m && row >= Math.Min(m.Row, _place.Row) && row <= Math.Max(m.Row, _place.Row) && channel >= Math.Min(m.Channel, _place.Channel) && channel <= Math.Max(m.Channel, _place.Channel);

    public void GoTo(TrackPlace place, bool select = false)
    {
        if (Pattern is not { } pattern) return;
        Mark = select ? Mark ?? _place : null;
        Place = new(Math.Clamp(place.Row, 0, pattern.Rows - 1), Math.Clamp(place.Channel, 0, Pattern.Channels - 1), Math.Clamp(place.Field, 0, 2));
    }

    /// <summary>Up and down go on into the pattern before or after.</summary>
    public void Move(int rows, int fields, bool select = false)
    {
        if (Pattern is not { } pattern) return;
        if (rows != 0 && !select)
        {
            int to = _place.Row + rows;
            if (to < 0 && _step > 0) { Step--; to += Pattern!.Rows; }
            else if (to >= pattern.Rows && _step + 1 < Song!.Order.Length) { Step++; to -= pattern.Rows; }
            GoTo(_place with { Row = to });
            return;
        }
        if (select) { GoTo(new(_place.Row + rows, _place.Channel + Math.Sign(fields)), true); return; }
        int column = Math.Clamp(_place.Channel * 3 + _place.Field + fields, 0, Pattern.Channels * 3 - 1);
        GoTo(new(_place.Row, column / 3, column % 3));
    }

    /// <summary>Writes a note at the cursor with the chosen instrument, plays it and goes to the next row.</summary>
    public void Write(byte note)
    {
        if (Pattern is null) return;
        bool noise = _place.Channel == NoteCell.NoiseChannel;
        if (note > NoteCell.Stop && noise == note >= NoteCell.Lowest || note is > NoteCell.Highest) return;
        var at = _place;
        var cell = note <= NoteCell.Stop ? new NoteCell(note) : Pattern[at.Row, at.Channel] with { Note = note, Instrument = (sbyte)_instrument };
        SetCells("Write a note", (row, channel, c) => (row, channel) == (at.Row, at.Channel) ? cell : c);
        Hear(cell, at.Channel);
        Advance();
    }

    /// <summary>Types a digit into the instrument or volume.</summary>
    public void WriteDigit(int digit)
    {
        if (Pattern is null || _place.Field == 0 || digit is < 0 or > 15 || _place.Field == 1 && digit >= Song!.Instruments.Length) return;
        var at = _place;
        SetCells(at.Field == 1 ? "Change the instrument" : "Change the volume", (row, channel, c) => (row, channel) != (at.Row, at.Channel) ? c : at.Field == 1 ? c with { Instrument = (sbyte)digit } : c with { Volume = (sbyte)digit });
        Advance();
    }

    private void Advance() { if (_place.Row + 1 < Pattern!.Rows) GoTo(_place with { Row = _place.Row + 1 }); else { Mark = null; Changed?.Invoke(); } }

    private void SetCells(string label, Func<int, int, NoteCell, NoteCell> edit)
    {
        if (Pattern is not { } pattern) return;
        ImmutableArray<NoteCell> cells = [.. pattern.Cells.Select((c, i) => edit(i / Pattern.Channels, i % Pattern.Channels, c))];
        if (cells.SequenceEqual(pattern.Cells)) return;
        int number = PatternNumber;
        EditSong(label, s => s.EditPattern(number, _ => new(cells)));
    }

    private bool Touched(int row, int channel) => Mark is null ? (row, channel) == (_place.Row, _place.Channel) : Selected(row, channel);

    /// <summary>Empties the selection, or just the part of the square that the cursor is on.</summary>
    public void Clear()
    {
        int field = Mark is null ? _place.Field : 0;
        SetCells("Clear notes", (r, c, cell) => !Touched(r, c) ? cell : field switch { 1 => cell with { Instrument = -1 }, 2 => cell with { Volume = -1 }, _ => NoteCell.Empty });
    }

    public void Transpose(int semitones) => SetCells("Change the pitch", (r, c, cell) => Touched(r, c) ? SongEdit.Transpose(cell, semitones) : cell);

    public void Copy()
    {
        if (Pattern is not { } pattern) return;
        var corner = Mark ?? _place;
        int left = Math.Min(corner.Channel, _place.Channel), right = Math.Max(corner.Channel, _place.Channel);
        _copiedChannel = left;
        _copied = [.. Enumerable.Range(Math.Min(corner.Row, _place.Row), Math.Abs(corner.Row - _place.Row) + 1).Select(r => (ImmutableArray<NoteCell>)[.. Enumerable.Range(left, right - left + 1).Select(c => pattern[r, c])])];
    }

    public void SelectAll()
    {
        if (Pattern is not { } pattern) return;
        Mark = new(0, 0);
        Place = new(pattern.Rows - 1, Pattern.Channels - 1);
    }

    public void Paste()
    {
        if (_copied.IsEmpty || Pattern is null) return;
        int width = _copied[0].Length, top = Mark is { } m ? Math.Min(m.Row, _place.Row) : _place.Row, left = Mark is { } n ? Math.Min(n.Channel, _place.Channel) : _place.Channel;
        // Noises and tones cannot change places, so a block that holds noise goes back to its own channels.
        if (_copiedChannel + width > NoteCell.NoiseChannel) left = _copiedChannel;
        SetCells("Paste notes", (r, c, cell) => r - top is >= 0 and var y && y < _copied.Length && c - left is >= 0 and var x && x < width && (c == NoteCell.NoiseChannel) == (_copiedChannel + x == NoteCell.NoiseChannel) ? _copied[y][x] : cell);
    }

    public int Speed { get => HasTracks ? Song!.Speed : 8; set { if (HasTracks && value != Speed && value is >= 1 and <= 60) EditSong("Change the speed", s => s with { Speed = value }, "speed"); } }
    public int Rows { get => Pattern?.Rows ?? 32; set { if (HasTracks && value != Rows && value is >= 1 and <= SongEdit.MostRows) { int n = PatternNumber; EditSong("Change the pattern's length", s => SongEdit.Resize(s, n, value), $"rows-{n}"); } } }
    public bool Repeats
    {
        get => Song?.LoopTo is not null;
        set { if (Song is not null && value != Repeats) EditSong(value ? "Repeat the music" : "Play the music once", s => s with { LoopTo = value ? 0 : null }); }
    }
    public bool CanAddStep => HasTracks && Song!.Order.Length < SongEdit.MostSteps;
    public bool CanRemoveStep => HasTracks && Song!.Order.Length > 1;
    public bool CanMoveBack => _step > 0;
    public bool CanMoveOn => HasTracks && _step + 1 < Song!.Order.Length;
    public void AddPattern() => AddStep("Add a pattern", Pattern.Blank(Pattern!.Rows));
    public void CopyPattern() => AddStep("Copy the pattern", Pattern);
    public void RepeatPattern() => AddStep("Play the pattern again", null);
    private void AddStep(string label, Pattern? pattern)
    {
        if (!CanAddStep) return;
        int at = _step;
        EditSong(label, s => SongEdit.AddStep(s, at, pattern));
        Step = at + 1;
    }
    public void RemoveStep() { int at = _step; if (CanRemoveStep) EditSong("Remove the pattern", s => SongEdit.RemoveStep(s, at)); }
    public void MoveStep(int by) { int at = _step; if (by < 0 ? CanMoveBack : CanMoveOn) { EditSong("Move the pattern", s => SongEdit.MoveStep(s, at, by)); Step = at + by; } }
    public void RepeatFromHere() { int at = _step; if (Song?.LoopTo != at) EditSong("Repeat from here", s => s with { LoopTo = at }); }
    public string LengthText => Song is { } s && Rendered(s) is var t ? Lasts(t.Seconds) + (t.LoopFrom is { } f ? f == 0 ? ", then repeats" : $", then repeats from {Lasts((double)f / PsgStream.FramesPerSecond)}" : "") : Sound is { } e ? Lasts(e.Play().Seconds) : "";
    private static string Lasts(double seconds) => seconds >= 60 ? $"{(int)seconds / 60} min {(int)seconds % 60} s" : $"{seconds:0.0} s";

    // ---- Instruments

    public Instrument? Instrument => HasTracks && _instrument < Song!.Instruments.Length ? Song.Instruments[_instrument] : null;
    public IReadOnlyList<string> InstrumentNames => _instruments.Of(HasTracks ? Song!.Instruments.Select((x, n) => $"{n:X}  {x.Name}") : []);
    public int InstrumentIndex { get => HasTracks ? _instrument : -1; set { if (!HasTracks || value < 0 || value >= Song!.Instruments.Length || value == _instrument) return; _instrument = value; Refresh(); } }
    public string InstrumentName { get => Instrument?.Name ?? ""; set { if (!string.IsNullOrWhiteSpace(value) && value != InstrumentName) EditInstrument("Rename the instrument", i => i with { Name = value }, "name"); } }
    public int Vibrato { get => Instrument?.Vibrato ?? 0; set { if (value != Vibrato) EditInstrument("Change the vibrato", i => i with { Vibrato = Math.Clamp(value, 0, 50) }, "vibrato"); } }
    public int Slide { get => Instrument?.Slide ?? 0; set { if (value != Slide) EditInstrument("Change the slide", i => i with { Slide = Math.Clamp(value, -100, 100) }, "slide"); } }
    private int ChordAt => Instrument is { } i ? Chords.ToList().FindIndex(c => c.Steps.SequenceEqual(i.Arpeggio)) : 0;
    /// <summary>An arpeggio written by hand in the project's files gets a line of its own, so that it is not lost.</summary>
    public IReadOnlyList<string> ChordNames => _chords.Of(Chords.Select(c => c.Name).Concat(ChordAt < 0 ? [string.Join(" ", Instrument!.Arpeggio)] : []));
    public int ChordIndex { get => ChordAt < 0 ? Chords.Length : ChordAt; set { if (value >= 0 && value < Chords.Length && value != ChordIndex) { EditInstrument("Change the chord", i => i with { Arpeggio = Chords[value].Steps }); HearInstrument(); } } }
    public int VolumeLength
    {
        get => Instrument?.Volume.Length ?? 0;
        set { if (value is >= 1 and <= 64 && value != VolumeLength) EditInstrument("Change the instrument's length", i => i with { Volume = [.. Enumerable.Range(0, value).Select(n => i.Volume.IsEmpty ? 15 : i.Volume[Math.Min(n, i.Volume.Length - 1)])] }, "length"); }
    }

    private void EditInstrument(string label, Func<Instrument, Instrument> edit, string? mergeKey = null)
    {
        if (Instrument is null) return;
        int n = _instrument;
        EditSong(label, s => s with { Instruments = s.Instruments.SetItem(n, edit(s.Instruments[n])) }, mergeKey is null ? null : $"instrument-{n}-{mergeKey}");
    }

    public void SetVolume(int at, int volume)
    {
        if (Instrument is not { } i || at < 0 || at >= i.Volume.Length || i.Volume[at] == Math.Clamp(volume, 0, 15)) return;
        EditInstrument("Shape the instrument", x => x with { Volume = x.Volume.SetItem(at, Math.Clamp(volume, 0, 15)) }, "volume");
    }

    public void HearInstrument() { if (HasTracks) Hear(new(_place.Channel == NoteCell.NoiseChannel ? (byte)6 : (byte)(Octave * 12 + 12), (sbyte)_instrument), _place.Channel); }

    public bool CanAddInstrument => HasTracks && Song!.Instruments.Length < SongEdit.MostInstruments;
    public bool CanRemoveInstrument => HasTracks && Song!.Instruments.Length > 1;
    public void AddInstrument()
    {
        if (!CanAddInstrument) return;
        var like = Instrument!;
        EditSong("Add an instrument", s => s with { Instruments = s.Instruments.Add(like with { Name = ProjectEdit.NewName(like.Name, s.Instruments.Select(i => i.Name)) }) });
        InstrumentIndex = Song!.Instruments.Length - 1;
    }
    public void RemoveInstrument() { int n = _instrument; if (CanRemoveInstrument) EditSong("Delete the instrument", s => SongEdit.RemoveInstrument(s, n)); }

    // ---- Sound effects. Each change is heard at once.

    private void Tune(string what, Func<SoundEffect, SoundEffect> edit)
    {
        var before = Sound;
        EditSound($"Change the sound's {what}", edit, what);
        if (!Equals(before, Sound)) PlayAll();
    }
    public int KindIndex { get => (int)(Sound?.Kind ?? 0); set { if (HasSettings && value is >= 0 and <= 2) Tune("kind", s => s with { Kind = (SoundKind)value }); } }
    /// <summary>Longer sounds repeat fewer times, so that together they stay within what GGS allows.</summary>
    public int Length { get => Sound?.Length ?? 1; set { if (HasSettings) Tune("length", s => { int n = Math.Clamp(value, 1, SoundEffect.Longest); return s with { Length = n, Times = Math.Min(s.Times, SoundEffect.Longest / n), Rise = Math.Min(s.Rise, n), Fade = Math.Min(s.Fade, n) }; }); } }
    public int Times { get => Sound?.Times ?? 1; set { if (HasSettings) Tune("repeats", s => s with { Times = Math.Clamp(value, 1, SoundEffect.Longest / s.Length) }); } }
    public int Volume { get => Sound?.Volume ?? 0; set { if (HasSettings) Tune("volume", s => s with { Volume = Math.Clamp(value, 0, 15) }); } }
    public int From { get => Sound?.From ?? 60; set { if (HasSettings) Tune("start", s => s with { From = Math.Clamp(value, NoteCell.Lowest, NoteCell.Highest) }); } }
    public int To { get => Sound?.To ?? 60; set { if (HasSettings) Tune("end", s => s with { To = Math.Clamp(value, NoteCell.Lowest, NoteCell.Highest) }); } }
    public int Rise { get => Sound?.Rise ?? 0; set { if (HasSettings) Tune("rise", s => s with { Rise = Math.Clamp(value, 0, s.Length) }); } }
    public int Fade { get => Sound?.Fade ?? 0; set { if (HasSettings) Tune("fade", s => s with { Fade = Math.Clamp(value, 0, s.Length) }); } }
    public int Waver { get => Sound?.Vibrato ?? 0; set { if (HasSettings) Tune("waver", s => s with { Vibrato = Math.Clamp(value, 0, 50) }); } }
    public int Jump { get => Sound?.Jump ?? 0; set { if (HasSettings) Tune("jump", s => s with { Jump = Math.Clamp(value, -24, 24) }); } }
    public string FromText => NoteCell.NoteText((byte)From);
    public string ToText => NoteCell.NoteText((byte)To);
    public string LengthOfOne => $"{Length / 60.0:0.00} s";
    public string RecordingText => $"Imported from another program. GGS plays it exactly as it is, so its notes cannot be changed here. {LengthText}.";

    /// <summary>Makes this sound like one of the starters, keeping its name.</summary>
    public void Use(SoundEffect starter)
    {
        EditSound($"Start from \"{starter.Name}\"", s => starter with { Name = s.Name });
        PlayAll();
    }

    public void Dispose() => _player.Dispose();
}
