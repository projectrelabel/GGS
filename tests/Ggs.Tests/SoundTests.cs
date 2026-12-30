using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO.Compression;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Core.Sound;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

public class SoundTests
{
    /// <summary>A4 on the first channel for a second, then a chord with a drum, going back to the chord.</summary>
    internal static Song Tune() => new("Theme")
    {
        Speed = 15, LoopTo = 1, Order = [0, 1],
        Instruments = [new("Organ", [15]), new("Pluck", [15, 13, 11, 9, 7, 5, 3, 1, 0]) { Arpeggio = [0, 4, 7], Vibrato = 2 }],
        Patterns =
        [
            Pattern.Blank(4).With(0, 0, new(69, 0)),
            Pattern.Blank(4).With(0, 0, new(NoteCell.Stop)).With(0, 1, new(60, 1)).With(2, 1, new(67, 1, 9)).With(1, 3, new(NoteCell.FirstNoise + 5, 1)).With(3, 2, new(52, 0, 6)),
        ],
    };

    internal static double PitchOf(ReadOnlySpan<short> mono, int rate = 44100)
    {
        int first = -1, last = 0, crossings = 0;
        for (int i = 1; i < mono.Length; i++)
            if (mono[i - 1] < 0 && mono[i] >= 0) { if (first < 0) first = i; else crossings++; last = i; }
        return crossings == 0 ? 0 : (double)crossings * rate / (last - first);
    }

    /// <summary>What would be heard: tones and noise settings of silent channels do not count.</summary>
    private static string Heard(PsgFrame f) => string.Join(' ', Enumerable.Range(0, 3).Select(c => $"{(f.Hears(c) ? f.Tone(c) : 0)}/{f.Loud(c)}")) + (f.Loud3 == 0 ? "" : $" {f.Noise}/{f.Loud3}{(f.Strike ? "!" : "")}");

    [Fact]
    public void A_tune_comes_back_from_the_console_format_unchanged()
    {
        var tune = Tune().Play();
        Assert.Equal((120, 60), (tune.Frames.Length, tune.LoopFrom));
        var bytes = PsgCode.Encode(tune);
        var back = PsgCode.Decode(bytes);
        Assert.Equal(tune.LoopFrom, back.LoopFrom);
        Assert.Equal(tune.Frames.Select(Heard), back.Frames.Select(Heard));
        Assert.Equal(1017, Pitch.ToPeriod(45)); // 110 Hz
        // A long tune that repeats itself packs well, and still comes back whole.
        var longer = (Tune() with { Order = [0, 1, 1, 0, 1, 1, 0, 1], LoopTo = 0 }).Play();
        var packed = PsgCode.Encode(longer);
        Assert.Equal(longer.Frames.Select(Heard), PsgCode.Decode(packed).Frames.Select(Heard));
        Assert.True(packed.Length < bytes.Length * 2, $"{bytes.Length} bytes grew to {packed.Length}");
    }

    [Fact]
    public void Random_sound_survives_the_console_format()
    {
        var random = new Random(7);
        for (int n = 0; n < 40; n++)
        {
            var frames = Enumerable.Range(0, random.Next(1, 300)).Select(i => random.Next(3) == 0
                ? new PsgFrame { Tone0 = (ushort)random.Next(1, 1024), Tone1 = (ushort)random.Next(1, 4), Tone2 = (ushort)random.Next(1, 40), Noise = (byte)random.Next(8), Loud0 = (byte)random.Next(16), Loud1 = (byte)random.Next(3), Loud2 = (byte)random.Next(2), Loud3 = (byte)random.Next(2) }
                : new PsgFrame { Tone0 = 300, Loud0 = (byte)(i % 6) }).ToImmutableArray();
            // A restart that only repeats a change of noise is not told apart from the change.
            var stream = new PsgStream(frames, n % 2 == 0 ? random.Next(frames.Length) : null);
            var back = PsgCode.Decode(PsgCode.Encode(stream));
            Assert.Equal(stream.LoopFrom, back.LoopFrom);
            Assert.Equal(stream.Frames.Select(f => Heard(f)), back.Frames.Select(f => Heard(f with { Strike = false })));
        }
        Assert.Throws<InvalidDataException>(() => PsgCode.Decode([0x90, 0x38]));
        Assert.Throws<InvalidDataException>(() => PsgCode.Decode([0x02, 0x00]));
    }

    [Fact]
    public void An_effect_only_touches_the_channels_it_needs()
    {
        foreach (var sound in SoundEffect.Starters)
        {
            var stream = sound.Play();
            Assert.Equal(sound.Kind == SoundKind.Tone ? 4 : 12, stream.Channels);
            Assert.Equal(sound.Length * sound.Times, stream.Frames.Length);
            Assert.All(PsgCode.Encode(stream, stream.Channels).Where(b => b >= 0x80), b => Assert.True((b >> 5 & 3) >= 2));
            // Noise takes fifteen steps to get going on the real chip, so a low one can be over before it is heard.
            var synth = new PsgSynth();
            var samples = stream.Frames.SelectMany(synth.Render).ToArray();
            Assert.Contains(samples.Take(samples.Length / 2), s => Math.Abs((int)s) > 100);
        }
    }

    [Fact]
    public void Notes_read_and_write_as_text()
    {
        for (int c = 0; c < 4; c++)
            foreach (byte n in c == 3 ? Enumerable.Range(0, 10) : Enumerable.Range(0, 2).Concat(Enumerable.Range(45, 52)))
                foreach (sbyte i in new sbyte[] { -1, 0, 15 }) Assert.Equal(new NoteCell(n, i, 9), NoteCell.Parse(new NoteCell(n, i, 9).ToString(), c));
        Assert.Equal("C-4 1 F", new NoteCell(60, 1, 15).ToString());
        Assert.Null(NoteCell.Parse("C-1 0 F", 0));
        Assert.Null(NoteCell.Parse("W-H 0 F", 0));
        Assert.Null(NoteCell.Parse("C-4 0", 0));
    }

    [Fact]
    public void Music_and_sounds_are_saved_as_readable_files()
    {
        using var folder = new TempFolder();
        var p = Support.LoadSample("first-steps") with
        {
            Songs = ImmutableSortedDictionary<string, Song>.Empty.Add("theme", Tune()).Add("tape", new("Tape") { Recording = [.. PsgCode.Encode(Tune().Play())], LoopTo = null }),
            Sounds = ImmutableSortedDictionary<string, SoundEffect>.Empty.Add("door", SoundEffect.Starters[4]).Add("taped", new("Taped") { Recording = [.. PsgCode.Encode(SoundEffect.Starters[0].Play(), 4)] }),
        };
        p = p with { Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Music = "theme" }) };
        Assert.Empty(Validator.Check(p));
        ProjectStore.Save(folder.Path, p);
        Assert.Contains("\"A-4 0 . | ... . . | ... . . | ... . .\"", File.ReadAllText(Path.Combine(folder.Path, "music", "theme.json")));
        var back = ProjectStore.Load(folder.Path);
        Assert.Empty(back.Diagnostics);
        Assert.Equal(ProjectStore.ToFiles(p).Select(f => (f.Key, Convert.ToHexString(f.Value))), ProjectStore.ToFiles(back.Project!).Select(f => (f.Key, Convert.ToHexString(f.Value))));
        Assert.Null(back.Project!.Songs["tape"].Play().LoopFrom);
        File.WriteAllBytes(Path.Combine(folder.Path, "music", "tape.psg"), [1, 2, 3]);
        Assert.Contains(ProjectStore.Load(folder.Path).Diagnostics, d => d.Code == "GGS071" && d.File == "music/tape.psg");
        Assert.Contains(Validator.Check(p with { Songs = p.Songs.Remove("theme") }), d => d.Code == "GGS125");
        Assert.Contains(Validator.Check(p with { Songs = p.Songs.SetItem("theme", Tune() with { Order = [0, 9] }) }), d => d.Code == "GGS173");
    }

    /// <summary>A recording of one note for ten frames, then another for ten, repeating the second.</summary>
    internal static byte[] Vgm(int clock = HardwareProfile.CpuClockNtsc, params byte[] extra)
    {
        List<byte> body = [.. extra];
        void Write(params byte[] all) { foreach (byte b in all) body.AddRange([0x50, b]); }
        Write(0x80 | 14, 254 >> 4, 0x90, 0xBF, 0xDF, 0xFF); // period 254 is 440 Hz
        body.AddRange([0x61, 7350 & 255, 7350 >> 8]);
        int loop = body.Count;
        Write(0x80 | 15, 127 >> 4, 0x92);
        for (int i = 0; i < 10; i++) body.Add(0x62);
        body.Add(0x66);
        var head = new byte[0x40];
        "Vgm "u8.CopyTo(head);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(8), 0x150);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0x0C), clock);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0x1C), 0x40 + loop - 0x1C);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0x34), 0x0C);
        return [.. head, .. body];
    }

    [Fact]
    public void Recordings_come_in_with_their_loop()
    {
        var tune = VgmImport.Read("a.vgm", Vgm());
        Assert.Empty(tune.Notes);
        Assert.Equal((20, 10), (tune.Stream.Frames.Length, tune.Stream.LoopFrom));
        Assert.Equal((254, 15), (tune.Stream.Frames[0].Tone0, tune.Stream.Frames[9].Loud0));
        Assert.Equal((127, 13), (tune.Stream.Frames[10].Tone0, tune.Stream.Frames[19].Loud0));

        var zipped = new MemoryStream();
        using (var gzip = new GZipStream(zipped, CompressionLevel.Fastest)) gzip.Write(Vgm());
        Assert.Equal(20, VgmImport.Read("a.vgz", zipped.ToArray()).Stream.Frames.Length);

        // The same notes on a chip at half speed, plus a left-right setting and another chip's command.
        var slow = VgmImport.Read("a.vgm", Vgm(HardwareProfile.CpuClockNtsc / 2, 0x4F, 0x0F, 0x52, 1, 2));
        Assert.Equal(508, slow.Stream.Frames[0].Tone0);
        Assert.Equal(3, slow.Notes.Length);

        Assert.Throws<InvalidDataException>(() => VgmImport.Read("a.vgm", [1, 2, 3]));
        Assert.Throws<InvalidDataException>(() => VgmImport.Read("a.vgm", Vgm()[..70]));
        Assert.Throws<InvalidDataException>(() => VgmImport.Read("a.vgm", Vgm(0)));
        for (int cut = 0x40; cut < Vgm().Length - 1; cut++) Assert.ThrowsAny<InvalidDataException>(() => VgmImport.Read("a.vgm", Vgm()[..cut]));
    }

}

/// <summary>Music and effects as the emulated consoles play them.</summary>
public class MusicTests
{
    private static short[] Left(short[] stereo) => [.. stereo.Where((_, i) => i % 2 == 0)];
    private static double Loudness(IEnumerable<short> samples) => samples.Average(s => Math.Abs((double)s));

    internal static Project WithSound(params EventRule[] rules)
    {
        var p = ObjectTests.WithCrates(4, 10);
        return p with
        {
            Songs = ImmutableSortedDictionary<string, Song>.Empty.Add("theme", SoundTests.Tune()),
            Sounds = ImmutableSortedDictionary<string, SoundEffect>.Empty.Add("beep", new("Beep") { Length = 60, From = 81, To = 81, Fade = 0, Volume = 15 }),
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Music = "theme" }),
            Events = rules.Length == 0 ? p.Events : p.Events.SetItem("porch", new("Porch", "porch", [.. rules])),
        };
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Music_plays_effects_cut_in_and_pause_is_silent(Target target)
    {
        var project = WithSound(new EventRule(Of("button", ("button", "2")), [], [Of("play-sound", ("sound", "beep"))]), new EventRule(Of("button", ("button", "1")), [], [Of("stop-music")]));
        await using var game = await Game.StartAsync(project, target);
        await game.Emulator.ResetAsync();
        await game.Emulator.RunAsync(25);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.RunAsync(12);
        Assert.InRange(SoundTests.PitchOf(Left(await game.Emulator.GetSoundAsync())), 435, 445);
        await game.Emulator.RunAsync(60); // now in the second pattern, where the first channel is silent

        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.RunAsync(20);
        // The effect is by far the highest, and the music goes on under it.
        var both = Left(await game.Emulator.GetSoundAsync());
        Assert.InRange(SoundTests.PitchOf(both), 600, 1000);
        await game.Emulator.RunAsync(60);

        await game.Emulator.PressAsync(Keys.Start, 2);
        await game.Emulator.RunAsync(20);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.RunAsync(10);
        var paused = Left(await game.Emulator.GetSoundAsync());
        Assert.True(paused.Max() - paused.Min() < 200, $"Still {paused.Max() - paused.Min()} loud while paused");
        await game.Emulator.PressAsync(Keys.Start, 2);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.RunAsync(60);
        Assert.True(Loudness(Left(await game.Emulator.GetSoundAsync())) > 100);

        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(20);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.RunAsync(20);
        var stopped = Left(await game.Emulator.GetSoundAsync());
        Assert.True(stopped.Max() - stopped.Min() < 200);
    }

    [Fact]
    public async Task The_preview_sounds_like_the_console()
    {
        await using var game = await Game.StartAsync(WithSound(), Target.MasterSystem);
        await game.Emulator.GetSoundAsync();
        await game.Emulator.ResetAsync();
        var real = new List<short>();
        for (int i = 0; i < 4; i++) { await game.Emulator.RunAsync(50); real.AddRange(Left(await game.Emulator.GetSoundAsync())); }
        var synth = new PsgSynth();
        var tune = SoundTests.Tune().Play();
        var ours = tune.Frames.Concat(tune.Frames.Skip(60)).SelectMany(synth.Render).ToArray();
        // Line them up on the first loud moment, then compare loudness from one frame to the next.
        int At(IReadOnlyList<short> s) => Enumerable.Range(0, s.Count).First(i => Math.Abs((int)s[i]) > 800);
        double[] Shape(IReadOnlyList<short> s) => [.. Enumerable.Range(0, 170).Select(f => Loudness(s.Skip(At(s) + f * 735).Take(735)))];
        double[] a = Shape(real), b = Shape(ours);
        double meanA = a.Average(), meanB = b.Average();
        double same = a.Zip(b, (x, y) => (x - meanA) * (y - meanB)).Sum() / Math.Sqrt(a.Sum(x => (x - meanA) * (x - meanA)) * b.Sum(y => (y - meanB) * (y - meanB)));
        Assert.True(same > 0.95, $"The loudness only matches {same:0.00}\n{string.Join(' ', a.Select(v => $"{v:0}"))}\n{string.Join(' ', b.Select(v => $"{v:0}"))}");
    }

    [Fact]
    public async Task Music_keeps_time_while_a_room_loads()
    {
        var p = WithSound(new EventRule(Of("button", ("button", "2")), [], [Of("restart-room")]));
        p = p with { Songs = p.Songs.SetItem("theme", new Song("Beat") { Speed = 10, Order = [0], LoopTo = 0, Instruments = [new("Tick", [15, 0])], Patterns = [Pattern.Blank(1).With(0, 0, new(69, 0))] }) };
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.RunAsync(7);
        await game.Emulator.GetSoundAsync();
        var frames = new List<double>();
        for (int i = 0; i < 80; i++)
        {
            await game.Emulator.HoldAsync(i % 20 == 5 ? Keys.Two : Keys.None);
            await game.Emulator.RunAsync(1);
            var s = await game.Emulator.GetSoundAsync();
            frames.Add(s.Length == 0 ? 0 : s.Max() - s.Min());
        }
        double loud = frames.Max();
        var ticks = frames.Select((v, i) => (v, i)).Where(f => f.v > loud * 0.6).Select(f => f.i).ToList();
        ticks.RemoveAll(t => ticks.Contains(t - 1));
        Assert.All(ticks.Zip(ticks.Skip(1), (x, y) => y - x), gap => Assert.Equal(10, gap));
    }

}

/// <summary>Saved games and breakpoints.</summary>
public class SaveTests
{
    private static Project WithSaves()
    {
        var p = MusicTests.WithSound(
            new EventRule(Of("room-starts"), [Of("has-save"), Of("variable-is", ("variable", "loaded"), ("compare", "equal to"), ("value", "0"))], [Of("load")]),
            new EventRule(Of("button", ("button", "1")), [], [Of("add", ("variable", "coins"), ("value", "5")), Of("set", ("variable", "loaded"), ("value", "1")), Of("save")]),
            new EventRule(Of("button", ("button", "2")), [], [Of("erase-save")]));
        return p with { Variables = [new("coins", 1), new("loaded")] };
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task A_saved_game_survives_switching_off_even_half_way_through_a_save(Target target)
    {
        var project = WithSaves();
        Assert.True(project.Saves);
        async Task<byte> CoinsAsync(Game g) => (await g.Emulator.ReadRamAsync(g.Symbol("_ggs_vars"), 1))[0];
        byte[] first, second;
        await using (var game = await Game.StartAsync(project, target))
        {
            Assert.Contains("battery", game.Build.Report!.SaveType);
            Assert.Equal(1, await CoinsAsync(game));
            await game.Emulator.PressAsync(Keys.One, 2);
            await game.Emulator.RunAsync(3);
            first = await game.Emulator.ReadSaveAsync();
            await game.Emulator.PressAsync(Keys.One, 2);
            await game.Emulator.RunAsync(3);
            second = await game.Emulator.ReadSaveAsync();
            // Reset, as with the console's own button.
            await game.Emulator.ResetAsync();
            await game.Emulator.RestoreSaveAsync(second);
            await game.Emulator.RunAsync(60);
            Assert.Equal(11, await CoinsAsync(game));
        }
        Assert.NotEqual(first, second);
        // Power lost during the second save: every way it could be cut short goes back to the first.
        for (int cut = 0; cut < 8; cut++)
        {
            var torn = first.ToArray();
            int at = 512; // the second save went to the other copy
            for (int i = 0; i < cut + 4; i++) torn[at + i] = second[at + i];
            torn[at + 9] ^= 0x55;
            await using var game = await Game.StartAsync(project, target, torn);
            Assert.Equal(6, await CoinsAsync(game));
        }
        await using (var game = await Game.StartAsync(project, target, second))
        {
            Assert.Equal(11, await CoinsAsync(game));
            await game.Emulator.PressAsync(Keys.Two, 2);
            await game.Emulator.RunAsync(3);
            second = await game.Emulator.ReadSaveAsync();
        }
        await using (var game = await Game.StartAsync(project, target, second)) Assert.Equal(1, await CoinsAsync(game));
        // A cartridge full of rubbish, as a new one can be, holds no save.
        await using (var game = await Game.StartAsync(project, target, [.. Enumerable.Repeat((byte)0xFF, 8192)])) Assert.Equal(1, await CoinsAsync(game));
    }

    [Fact]
    public async Task The_game_stops_at_a_breakpoint_and_goes_on()
    {
        await using var game = await Game.StartAsync(WithSaves(), Target.GameGear);
        int rule = game.Symbol("_" + EventCode.RuleName("porch", 1));
        await game.Emulator.BreakAtAsync([rule]);
        Assert.Null(await game.Emulator.RunAsync(30));
        await game.Emulator.HoldAsync(Keys.One);
        Assert.Equal(rule, await game.Emulator.RunAsync(30));
        Assert.Equal(1, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 1))[0]); // it has not run yet
        await game.Emulator.WriteRamAsync(game.Symbol("_ggs_vars"), 100);
        Assert.Null(await game.Emulator.RunAsync(5));
        Assert.Equal(105, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 1))[0]);
        await game.Emulator.BreakAtAsync([]);
        await game.Emulator.HoldAsync(Keys.None);
        await game.Emulator.RunAsync(2);
        await game.Emulator.PressAsync(Keys.One, 2);
        Assert.Equal(110, (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 1))[0]);
    }
}

public class SongEditTests
{
    [Fact]
    public void The_order_keeps_its_loop_and_drops_patterns_nobody_plays()
    {
        var song = SongEdit.New("x") with { Patterns = [Pattern.Blank(4), Pattern.Blank(8), Pattern.Blank(2)], Order = [0, 1, 2], LoopTo = 1, Speed = 3 };
        var longer = SongEdit.AddStep(song, 0, Pattern.Blank(1));
        Assert.Equal([0, 3, 1, 2], longer.Order);
        Assert.Equal(2, longer.LoopTo);
        Assert.Equal((2, 5), SongEdit.PlaceOf(longer, SongEdit.FrameOf(longer, 2, 5)));
        var shorter = SongEdit.RemoveStep(longer, 2);
        Assert.Equal((3, 2), (shorter.Patterns.Length, shorter.LoopTo));
        Assert.Equal([4, 1, 2], shorter.Order.Select(o => shorter.Patterns[o].Rows));
        // The loop may never point past the end.
        var last = SongEdit.RemoveStep(song with { LoopTo = 2 }, 2);
        Assert.Equal(1, last.LoopTo);
        Assert.Same(song.Patterns[0], SongEdit.MoveStep(song, 0, 1).Patterns[0]);
        Assert.Equal([1, 0, 2], SongEdit.MoveStep(song, 0, 1).Order);
    }

    [Fact]
    public void Patterns_stretch_and_notes_stay_in_range()
    {
        var song = SongEdit.New("x").EditPattern(0, p => p.With(3, 0, new(NoteCell.Highest)).With(3, 3, new(5)));
        var small = SongEdit.Resize(song, 0, 4);
        Assert.Equal((4, NoteCell.Highest), (small.Patterns[0].Rows, small.Patterns[0][3, 0].Note));
        Assert.Equal(64, SongEdit.Resize(small, 0, 64).Patterns[0].Rows);
        Assert.Equal(NoteCell.Highest, SongEdit.Transpose(small.Patterns[0][3, 0], 1).Note);
        Assert.Equal(5, SongEdit.Transpose(small.Patterns[0][3, 3], 12).Note);
    }
}
