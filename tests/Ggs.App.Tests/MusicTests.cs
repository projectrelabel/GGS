using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Sound;
using Ursa.Controls;

namespace Ggs.App.Tests;

public class MusicTests
{
    private static async Task<Desk> OpenMusicAsync(Action<AppSettings>? settings = null)
    {
        var desk = await Desk.OpenAsync(settings);
        desk.Press(Key.D4, RawInputModifiers.Control);
        Assert.True(desk.Studio.IsMusic);
        return desk;
    }

    /// <summary>A short tune that fills the screen, for looking at.</summary>
    private static Song Sample()
    {
        var song = Core.Editing.SongEdit.New("Low tide");
        int[] lead = [69, 0, 72, 0, 76, 0, 74, 72, 67, 0, 71, 0, 74, 0, 72, 71], bass = [45, 52, 45, 52, 48, 55, 48, 55];
        var p = song.Patterns[0];
        for (int i = 0; i < 16; i++) if (lead[i] > 0) p = p.With(i * 2, 0, new((byte)lead[i], 0));
        for (int i = 0; i < 8; i++) p = p.With(i * 4, 1, new((byte)bass[i], 2, 11));
        for (int i = 0; i < 8; i++) p = p.With(i * 4 + 2, 3, new((byte)(i % 2 == 0 ? 6 : 8), 4, 9));
        return song with { Patterns = [p, Pattern.Blank(32)], Order = [0, 0, 1, 0], LoopTo = 1 };
    }

    [AvaloniaFact]
    public async Task A_tune_is_written_with_mouse_and_keys_and_heard()
    {
        await using var desk = await OpenMusicAsync();
        desk.Shot("music-empty");
        desk.Click(desk.Button("New music"));
        var music = desk.Studio.Music;
        Assert.True(music.HasTracks);
        // A piano key writes at the cursor, is heard, and moves on.
        var piano = desk.Get<PianoStrip>();
        desk.Click(piano, piano.CentreOf(64));
        Assert.Equal((64, 0), (music.Pattern![0, 0].Note, music.Pattern[0, 0].Instrument));
        Assert.Equal(1, music.Place.Row);
        await desk.WaitAsync(() => desk.Heard.Any(h => h > 1000), "the note to be heard");
        // Letters do the same, and 1 stops the note.
        desk.Get<TrackCanvas>().Focus();
        desk.Press(Key.Z);
        desk.Press(Key.S);
        desk.Press(Key.Q);
        desk.Press(Key.D1);
        Assert.Equal([64, 60, 61, 72, NoteCell.Stop], Enumerable.Range(0, 5).Select(r => (int)music.Pattern![r, 0].Note));
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Equal(0, music.Pattern![4, 0].Note);
        // The volume column takes a digit, and a letter there is not a note.
        var tracks = desk.Get<TrackCanvas>();
        desk.Click(tracks, tracks.CentreOf(new(0, 0, 2)));
        desk.Press(Key.A);
        Assert.Equal((64, 10), (music.Pattern![0, 0].Note, music.Pattern[0, 0].Volume));
        // The noise channel has noises instead of notes.
        desk.Click(tracks, tracks.CentreOf(new(2, 3)));
        desk.Press(Key.X);
        Assert.Equal("W-M", NoteCell.NoteText(music.Pattern![2, 3].Note));
        // Four rows are copied further down, and moved up an octave.
        desk.Click(tracks, tracks.CentreOf(new(0, 0)));
        for (int i = 0; i < 3; i++) desk.Press(Key.Down, RawInputModifiers.Shift);
        desk.Press(Key.C, RawInputModifiers.Control);
        desk.Click(tracks, tracks.CentreOf(new(8, 1)));
        desk.Press(Key.V, RawInputModifiers.Control);
        Assert.Equal([64, 60, 61, 72], Enumerable.Range(8, 4).Select(r => (int)music.Pattern![r, 1].Note));
        desk.Press(Key.Up, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal([76, 60], new[] { (int)music.Pattern![8, 1].Note, music.Pattern[9, 1].Note });
        desk.Press(Key.Delete);
        Assert.True(music.Pattern[8, 1].IsEmpty);
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
    }

    [AvaloniaFact]
    public async Task The_order_and_instruments_change_and_playing_is_followed()
    {
        await using var desk = await OpenMusicAsync();
        desk.Studio.Edit("sample", p => p with { Songs = p.Songs.Add("low-tide", Sample()) });
        desk.Settle();
        desk.Shot("music");
        var music = desk.Studio.Music;
        music.AddPattern();
        Assert.Equal([0, 2, 0, 1, 0], music.Song!.Order);
        Assert.Equal((1, 2), (music.Step, music.Song.LoopTo));
        music.RemoveStep();
        Assert.Equal((2, 1), (music.Song!.Patterns.Length, music.Song.LoopTo));
        // Volume is drawn across the bars, as one step back.
        var bars = desk.Get<VolumeBars>();
        var before = desk.Studio.Project;
        var (from, to) = (desk.At(bars, new(4, 90)), desk.At(bars, new(100, 90)));
        desk.Window.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 12; i++) desk.Window.MouseMove(from + (to - from) * (i / 12.0));
        desk.Window.MouseUp(to, MouseButton.Left);
        desk.Settle();
        Assert.All(music.Instrument!.Volume.Take(4), v => Assert.InRange(v, 0, 1));
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Same(before, desk.Studio.Project);
        // Taking an instrument out renumbers the notes that used later ones.
        music.InstrumentIndex = 1;
        music.RemoveInstrument();
        Assert.Equal((1, 3), (music.Song!.Patterns[0][0, 1].Instrument, music.Song.Patterns[0][2, 3].Instrument));
        desk.Click(desk.Button("Listen"));
        Assert.True(music.IsPlayingSong);
        await desk.WaitAsync(() => music.Step == 1, "the second pattern");
        desk.Shot("music-playing");
        desk.Click(desk.Button("Stop"));
        Assert.False(music.IsPlayingSong);
    }

    [AvaloniaFact]
    public async Task A_sound_is_made_from_a_starter_and_every_change_is_heard()
    {
        await using var desk = await OpenMusicAsync();
        var music = desk.Studio.Music;
        music.NewSound(SoundEffect.Starters.First(s => s.Name == "Splash"));
        desk.Settle();
        Assert.True(music.HasSettings);
        await desk.WaitAsync(() => desk.Heard.Any(h => h > 500), "the splash");
        desk.Shot("sound");
        desk.Heard.Clear();
        var length = desk.Window.GetVisualDescendants().OfType<Slider>().First(s => s.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(s) == "Length");
        length.Focus();
        desk.Press(Key.Right);
        Assert.Equal(35, music.Sound!.Length);
        await desk.WaitAsync(() => !desk.Heard.IsEmpty, "the change");
        (music.Length, music.Times) = (120, 9);
        Assert.Equal(1, music.Sound.Times);
        desk.Click(desk.Button("Alarm"));
        Assert.Equal(("Splash", 3), (music.Sound.Name, music.Sound.Times));
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
    }

    [AvaloniaFact]
    public async Task A_recording_is_imported_chosen_for_a_room_and_deleted()
    {
        await using var desk = await OpenMusicAsync();
        desk.Studio.Shell = new Picker(desk.Window) { File = ("Harbour.psg", PsgCode.Encode(Sample().Play())), Answer = Answer.Yes };
        await desk.Studio.Music.ImportAsync();
        desk.Settle();
        Assert.True(desk.Studio.Music.HasRecording);
        desk.Shot("music-recording");
        desk.Press(Key.D1, RawInputModifiers.Control);
        Assert.Equal("Harbour", desk.Rooms.MusicNames[2]);
        desk.Rooms.MusicIndex = 2;
        Assert.Equal("harbour", desk.Rooms.Room.Music);
        desk.Rooms.MusicIndex = 1;
        Assert.Equal(Room.Silence, desk.Rooms.Room.Music);
        // Saved, opened again and still the same music.
        Assert.True(await desk.Studio.SaveAsync());
        var again = ProjectStore.Load(desk.Folder);
        Assert.Equal(desk.Studio.Project.Songs["harbour"].Recording.AsEnumerable(), again.Project!.Songs["harbour"].Recording);
        desk.Press(Key.D4, RawInputModifiers.Control);
        await desk.Studio.Music.DeleteAsync();
        Assert.True(desk.Studio.Music.HasNothing);
        var bad = new Picker(desk.Window) { File = ("notes.vgm", "not music"u8.ToArray()) };
        desk.Studio.Shell = bad;
        await desk.Studio.Music.ImportAsync();
        Assert.Single(bad.Told);
        Assert.True(desk.Studio.Music.HasNothing);
    }

    [AvaloniaFact]
    public async Task An_event_that_needs_a_sound_makes_one()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Events.Add(desk.Rooms.RoomId);
        desk.Studio.Events.AddPart(0, PartRole.Then, EventCatalogue.Find("play-sound")!);
        desk.Studio.Events.AddPart(0, PartRole.Then, EventCatalogue.Find("play-music")!);
        desk.Settle();
        Assert.Equal(("blip", "music"), (desk.Studio.Events.Sheet!.Rules[0].Then[1]["sound"], desk.Studio.Events.Sheet.Rules[0].Then[2]["song"]));
        Assert.Empty(desk.Studio.Events.Problems);
        Assert.Contains("Blip", desk.Studio.Events.Reading, StringComparison.Ordinal);
        desk.Shot("events-sound");
    }

    [AvaloniaFact]
    public async Task Music_looks_right_in_the_light_theme_and_enlarged()
    {
        await using var desk = await OpenMusicAsync(s => (s.Theme, s.Scale) = (LookChoice.Light, 150));
        desk.Studio.Edit("sample", p => p with { Songs = p.Songs.Add("low-tide", Sample()) });
        desk.Shot("music-light-150");
        desk.Studio.Music.NewSound();
        desk.Shot("sound-light-150");
    }
}

public class PlayWindowTests
{
    private static async Task<Desk> OpenGameAsync()
    {
        var desk = await Desk.OpenAsync();
        if (await Ggs.Compiler.Toolchain.LocateAsync() is { Found: null })
        {
            Assert.SkipWhen(Environment.GetEnvironmentVariable("GGS_REQUIRE_TOOLS") != "1", "SDCC is not installed.");
            Assert.Fail("SDCC is required here.");
        }
        // Counts presses of button 1 and saves each.
        desk.Studio.Edit("game", p => p with
        {
            Variables = [new("presses", 5), new("spare")],
            Events = p.Events.Add("count", new("Count", null, [new(EventPart.Of("button", ("button", "1")), [], [EventPart.Of("add", ("variable", "presses"), ("value", "1")), EventPart.Of("play-sound", ("sound", "blip")), EventPart.Of("save")])])),
            Sounds = p.Sounds.Add("blip", SoundEffect.Starters[0]),
        });
        return desk;
    }

    [AvaloniaFact]
    public async Task Variables_are_watched_changed_and_a_rule_stops_the_game()
    {
        await using var desk = await OpenGameAsync();
        desk.Press(Key.F5);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 60 }, "the game to run", 120);
        var play = desk.Window.PlayWindow!;
        T[] All<T>() where T : Control => [.. play.GetVisualDescendants().OfType<T>()];
        play.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => b.Content as string == "Look inside").IsChecked = true;
        desk.Settle();
        var value = All<NumericIntUpDown>()[0];
        Assert.Equal(5, value.Value);
        async Task Push()
        {
            play.KeyPress(Key.Z, RawInputModifiers.None, PhysicalKey.None, null);
            int then = play.Frames;
            await desk.WaitAsync(() => play.Frames > then + 5 || play.IsFrozen, "frames");
            play.KeyRelease(Key.Z, RawInputModifiers.None, PhysicalKey.None, null);
        }
        desk.Heard.Clear();
        await Push();
        await desk.WaitAsync(() => value.Value == 6, "the press to count");
        await desk.WaitAsync(() => desk.Heard.Any(h => h > 500), "the game to be heard");
        value.Value = 40;
        await Push();
        await desk.WaitAsync(() => value.Value == 41, "the changed variable to count on");
        // Taps that begin and end between two frames still count, each of them.
        for (int i = 0; i < 3; i++)
        {
            play.KeyPress(Key.Z, RawInputModifiers.None, PhysicalKey.None, null);
            play.KeyRelease(Key.Z, RawInputModifiers.None, PhysicalKey.None, null);
        }
        await desk.WaitAsync(() => value.Value == 44, "three quick taps to count");
        // Stop at the rule, look, and go on.
        All<CheckBox>()[0].IsChecked = true;
        await Push();
        await desk.WaitAsync(() => play.IsFrozen, "the game to stop");
        Assert.Contains("Count, rule 1", play.Hint, StringComparison.Ordinal);
        int stopped = play.Frames;
        Shots.Save(play, "play-inside");
        Assert.Contains(desk.Studio.StopPoints, s => s.StartsWith("_event_count", StringComparison.Ordinal));
        play.KeyPress(Key.F9, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => play.Frames > stopped, "one more frame");
        All<CheckBox>()[0].IsChecked = false;
        play.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => play.Frames > stopped + 40, "the game to go on");
        play.Close();
        // The saved game outlives the window.
        string save = Path.Combine(desk.Folder, ".ggs", "saves", "gg.sav");
        await desk.WaitAsync(() => File.Exists(save), "the save file");
        Assert.Contains(await File.ReadAllBytesAsync(save), b => b == 44);
    }

    [AvaloniaFact]
    public async Task Both_consoles_run_side_by_side_and_the_game_is_exported()
    {
        await using var desk = await OpenGameAsync();
        desk.Press(Key.F5, RawInputModifiers.Shift);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 60 }, "both games to run", 120);
        var play = desk.Window.PlayWindow!;
        play.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        int then = play.Frames;
        await desk.WaitAsync(() => play.Frames > then + 30, "more frames");
        play.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        Shots.Save(play, "play-both");
        play.Close();
        string folder = Path.Combine(desk.Folder, "finished");
        desk.Studio.Shell = new Picker(desk.Window) { Folder = folder };
        await desk.Studio.ExportAsync();
        Assert.Equal(["tide-house-hardware-checklist.md", "tide-house-report.md", "tide-house.gg", "tide-house.sms"], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        desk.Shot("exported");
        string report = await File.ReadAllTextAsync(Path.Combine(folder, "tide-house-report.md"));
        foreach (string rom in new[] { "tide-house.gg", "tide-house.sms" })
            Assert.Contains(Compiler.RomWriter.Sha256(await File.ReadAllBytesAsync(Path.Combine(folder, rom))), report, StringComparison.Ordinal);
        Assert.Contains("battery-backed", report, StringComparison.Ordinal);
        Assert.Contains("Save, switch off", await File.ReadAllTextAsync(Path.Combine(folder, "tide-house-hardware-checklist.md")), StringComparison.Ordinal);
    }
}
