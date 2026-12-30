using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

/// <summary>Frames, ornaments and colours on the screens, and the chapter screens that events show.</summary>
public class DecorationTests
{
    private static ScreenLook Look(FrameKind frame, params Ornament[] ornaments) => new() { Frame = frame, Ornaments = [.. ornaments] };

    /// <summary>A crate to push and a tile that changes, so that a chapter screen has something to put back.</summary>
    private static Project Chapters(string? behind, ScreenLook look)
    {
        var p = CharacterTests.With(new("Crate", "crate", Pushable: true), 7, 9, (4, 9));
        var list = Screen.List([new("Chapter 1", Done: "coins"), new("The far hall", EntryGoes.Room, "pump-hall", 4, 9, Needs: "keys"), new("Chapter 3", Needs: "health"), new("Quit", EntryGoes.Title)]);
        return p with
        {
            Screens = ImmutableSortedDictionary<ScreenKind, Screen>.Empty
                .Add(ScreenKind.Title, Screen.Ready(ScreenKind.Title, "Annex") with { Room = behind, Look = look })
                .Add(ScreenKind.GameOver, Screen.Ready(ScreenKind.GameOver, "") with { Room = behind, Look = look with { Box = false } })
                .Add(ScreenKind.Ending, Screen.Ready(ScreenKind.Ending, "") with { Words = "You found the way out before the tide came in.\nThank you for playing.", Room = behind, Look = look with { Box = false } }),
            Cards = ImmutableSortedDictionary<string, Screen>.Empty
                .Add("list", list with { Room = behind, Look = look })
                .Add("list-bare", list with { Heading = "Where to", Words = "Choose", Room = behind, Look = look with { Box = false } })
                .Add("plain", list with { Heading = "Plain", Look = ScreenLook.None, Room = behind })
                .Add("story", Screen.Story(1) with { Words = "The pump has stopped, and the water in the cellar is rising. Somebody has to go down.", Room = behind, Look = look }),
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty.Add("all", new("All", "porch", [
                new(Of("button", ("button", "2")), [Of("variable-is", ("variable", "coins"), ("compare", "equal to"), ("value", "0"))],
                    [Of("set-tile", ("x", "3"), ("y", "4"), ("tile", "#1")), Of("set", ("variable", "coins"), ("value", "1")), Of("show-screen", ("screen", "story")), Of("show-screen", ("screen", "list")), Of("set", ("variable", "keys"), ("value", "1"))]),
                new(Of("button", ("button", "2")), [Of("variable-is", ("variable", "keys"), ("compare", "equal to"), ("value", "1"))], [Of("show-screen", ("screen", "list-bare"))])])),
        };
    }

    private static async Task TapAsync(Game game, Keys key, int rest = 50)
    {
        await game.Emulator.PressAsync(key, 3);
        await game.Emulator.RunAsync(rest);
    }
    private static async Task<int> ScreenAsync(Game game) => (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8))[7];

    private static async Task ShotAsync(Game game, string name)
    {
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        var f = await game.Emulator.GetFrameAsync();
        await File.WriteAllBytesAsync(Path.Combine(folder, name + ".png"), PngImage.EncodeRgba(f.Width, f.Height, f.Rgba));
    }

    [Theory]
    [InlineData(Target.GameGear, null, FrameKind.Stipple)]
    [InlineData(Target.GameGear, "porch", FrameKind.Leaves)]
    [InlineData(Target.MasterSystem, null, FrameKind.Gears)]
    [InlineData(Target.MasterSystem, "porch", FrameKind.Rope)]
    public async Task Decorated_screens_look_like_their_preview(Target target, string? behind, FrameKind frame)
    {
        var look = Look(frame, new(OrnamentPicture.Skull, 1, 1), new(OrnamentPicture.Moon, 17, 15, Flip: true), new(OrnamentPicture.Star, 2, 7), new(OrnamentPicture.Star, 16, 4, Sprite: "crate"));
        var p = Chapters(behind, behind is null ? look with { Paper = 3, Line = 5 } : look);
        Assert.DoesNotContain(Validator.Check(p), d => d.Severity == Severity.Error);
        await using var game = await Game.StartAsync(p, target);
        string name = $"deco-{(target == Target.GameGear ? "gg" : "sms")}-{behind ?? "plain"}";
        async Task SeenAsync(int screen, string key, Project now)
        {
            Assert.Equal(screen, await ScreenAsync(game));
            await ShotAsync(game, $"{name}-{key[3..]}");
            await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(now, key, target, saved: false));
        }
        Project With(int health, int coins, int keys) => p with { Variables = [new("health", (byte)health), new("coins", (byte)coins), new("keys", (byte)keys)] };

        await SeenAsync(1, "~1-title", p);
        await TapAsync(game, Keys.One);
        Assert.Equal(0, await ScreenAsync(game));

        // Push the crate, then have an event change a tile and show two screens one after the other.
        await game.Emulator.PressAsync(Keys.Right, 30);
        await game.Emulator.RunAsync(20);
        async Task<byte[]> ThingsAsync() => [.. (await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 5))[1..], .. await game.Emulator.ReadRamAsync(game.Symbol("_ggs_objects"), 6)];
        var before = await ThingsAsync();
        Assert.NotEqual(7 * 8, before[4]);
        var room = await game.Emulator.GetFrameAsync();
        int walls = game.Symbol("_ggs_walls") + 4 * p.Rooms["porch"].Width + 3;
        await TapAsync(game, Keys.Two);
        await SeenAsync(7, "~2-story", With(3, 1, 0));
        await TapAsync(game, Keys.One);
        await SeenAsync(4, "~2-list", With(3, 1, 0));
        await TapAsync(game, Keys.Up); // goes round to the last one, and back
        await TapAsync(game, Keys.Down);
        await TapAsync(game, Keys.One);

        // The first entry goes on with the game: everything is where it was, but for the tile that the event had changed.
        Assert.Equal(0, await ScreenAsync(game));
        Assert.Equal(before, await ThingsAsync());
        Assert.Equal(p.Tilesets[p.Rooms["porch"].Tileset].Tiles[1].Solid ? 1 : 0, (await game.Emulator.ReadRamAsync(walls, 1))[0]);
        await ShotAsync(game, name + "-back");
        var after = await game.Emulator.GetFrameAsync();
        int left = 3 * 8 + (target == Target.GameGear ? 0 : 48), top = 4 * 8 + (target == Target.GameGear ? 0 : 24), changed = 0;
        for (int i = 0; i < room.Width * room.Height; i++)
            if (room[i % room.Width, i / room.Width] != after[i % room.Width, i / room.Width]) { changed++; Assert.True(i % room.Width - left is >= 0 and < 8 && i / room.Width - top is >= 0 and < 8, $"{i % room.Width}, {i / room.Width} changed"); }
        Assert.True(changed > 0);

        // With the key, the second entry is open, and goes to its room.
        await TapAsync(game, Keys.Two);
        await SeenAsync(5, "~2-list-bare", With(3, 1, 1));
        await TapAsync(game, Keys.One);
        var state = await game.StateAsync();
        Assert.Equal((p.Rooms.Keys.ToList().IndexOf("pump-hall"), 32, 72), (state.Room, state.X, state.Y));
    }

    [Theory]
    [InlineData(Target.GameGear, null)]
    [InlineData(Target.MasterSystem, "pump-hall")]
    public async Task Game_over_and_the_ending_are_decorated_too(Target target, string? behind)
    {
        var p = Chapters(behind, Look(FrameKind.Double, new Ornament(OrnamentPicture.Candle, 1, 9), new Ornament(OrnamentPicture.Candle, 17, 9)));
        p = p with { Screens = p.Screens.Remove(ScreenKind.Title), Events = p.Events.SetItem("all", new("All", null, [new(Of("button", ("button", "2")), [], [Of("game-over")]), new(Of("button", ("button", "1")), [], [Of("show-screen", ("screen", "plain")), Of("ending")])])) };
        await using var game = await Game.StartAsync(p, target);
        string name = $"deco-end-{(target == Target.GameGear ? "gg" : "sms")}";
        await TapAsync(game, Keys.Two);
        await ShotAsync(game, name + "-over");
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.GameOver, target, false));
        await TapAsync(game, Keys.One);
        await TapAsync(game, Keys.One);
        await ShotAsync(game, name + "-list");
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, "~2-plain", target, false));
        await TapAsync(game, Keys.One);
        await ShotAsync(game, name + "-ending");
        await ScreenTests.LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.Ending, target, false));
    }

    [Fact]
    public void Decorations_are_saved_and_leave_other_games_as_they_were()
    {
        var p = Chapters("porch", Look(FrameKind.Waves, new Ornament(OrnamentPicture.Bell, 3, 4, true), new Ornament(OrnamentPicture.Star, 1, 2, Sprite: "crate")) with { Ink = 4, Paper = 2, Line = 7, Box = false });
        string folder = Path.Combine(Path.GetTempPath(), "ggs-deco-" + Guid.NewGuid().ToString("n"));
        try
        {
            ProjectStore.Save(folder, p);
            var back = ProjectStore.Load(folder);
            Assert.Empty(back.Diagnostics);
            var (a, b) = (ProjectStore.ToFiles(p), ProjectStore.ToFiles(back.Project!));
            Assert.Equal(a[ProjectStore.ProjectFile], b[ProjectStore.ProjectFile]);
            Assert.Equal(p.Cards.Keys, back.Project!.Cards.Keys);
            Assert.Equal(ScreenPicture.Draw(p, "~2-list-bare", Target.GameGear, false), ScreenPicture.Draw(back.Project, "~2-list-bare", Target.GameGear, false));
        }
        finally { Directory.Delete(folder, true); }

        // The rooms made for screens keep out of the way of the others, so numbers and saved games still fit.
        var plain = Screen.Change(p, s => s with { Look = ScreenLook.None });
        string Mark(Project x) => CodeGenerator.Generate(GameData.Convert(x, Target.GameGear))["ggs_data.h"].Split('\n').First(l => l.Contains("ggs_save_mark"));
        Assert.Equal(Mark(plain), Mark(p));
        Assert.Same(plain, ScreenStage.Set(plain, Target.GameGear));
        Assert.Equal(p.Rooms.Keys, GameData.Convert(p, Target.GameGear).RoomIds.Take(p.Rooms.Count));
    }

    [Fact]
    public void Ornaments_stay_in_the_corners_on_the_larger_picture()
    {
        Assert.Equal((0, 0), Ornament.On(Target.MasterSystem, 0, 0));
        Assert.Equal((30, 22), Ornament.On(Target.MasterSystem, 18, 16));
        Assert.Equal((8, 11), Ornament.On(Target.MasterSystem, 2, 8));
        for (int y = 0; y <= Ornament.Bottom; y++)
            for (int x = 0; x <= Ornament.Right; x++)
                Assert.Equal((x, y), Ornament.On(Target.MasterSystem, x, y) is var on ? Ornament.From(Target.MasterSystem, on.X, on.Y) : default);
        // Anywhere it is dropped, there is a place for it.
        for (int y = -1; y < 25; y++) for (int x = -1; x < 33; x++) Assert.True(Ornament.From(Target.MasterSystem, x, y) is { X: >= 0 and <= Ornament.Right, Y: >= 0 and <= Ornament.Bottom });
    }

    [Fact]
    public void Chapter_screens_are_laid_out_and_mistakes_are_found()
    {
        var p = Chapters(null, ScreenLook.None);
        string[] Codes(Screen s) => [.. Validator.Check(p with { Events = p.Events.Clear(), Cards = p.Cards.Clear().Add("one", s) }).Select(d => d.Code)];
        var story = Screen.Story(1);
        Assert.Empty(Codes(story));
        Assert.Equal(11, story.MostWords(null));
        Assert.Equal(14, (story with { Heading = "" }).MostWords(null));
        Assert.Empty(Codes(story with { Heading = "", Words = string.Join('\n', Enumerable.Range(1, 14)) }));
        Assert.Equal(["GGS181"], Codes(story with { Heading = "", Words = string.Join('\n', Enumerable.Range(1, 15)) }));
        Assert.Equal(["GGS181"], Codes(story with { Heading = "A\nB", Words = "Three", Entries = [.. Enumerable.Repeat(new ScreenEntry("One"), 8)] }));
        Assert.Equal(["GGS190"], Codes(story with { Look = new() { Palette = "none" } }));
        Assert.Equal(["GGS191"], Codes(story with { Look = new() { Paper = 16 } }));
        Assert.Equal(["GGS191"], Codes(story with { Look = new() { Paper = 2, Ink = 2 } }));
        Assert.Equal(["GGS192"], Codes(story with { Look = new() { Ornaments = [.. Enumerable.Repeat(new Ornament(0, 1, 1), 13)] } }));
        Assert.Equal(["GGS193", "GGS194"], Codes(story with { Look = new() { Ornaments = [new(0, 1, 1, Sprite: "gone"), new(0, 19, 1)] } }));
        Assert.Equal(["GGS195"], Codes(story with { Heading = "Chapter 10" }));
        Assert.Equal(["GGS196"], Codes(story with { Heading = "", Words = "", Entries = [.. Enumerable.Repeat(new ScreenEntry("One"), 9)] }));
        Assert.Equal(["GGS197", "GGS197"], Codes(story with { Entries = [new(""), new("Seventeen letters")] }));
        Assert.Equal(["GGS198", "GGS198"], Codes(story with { Entries = [new("One", Done: "gone"), new("Two", EntryGoes.Room, "attic")] }));
        Assert.Equal(["GGS199"], Codes(story with { Entries = [new("One", Needs: "keys")] }));
        Assert.Equal(["GGS180"], Codes(story with { Entries = [new("Café")] }));
        var wrong = Validator.Check(p with { Cards = p.Cards.Remove("story") });
        Assert.Equal(["GGS157"], wrong.Select(d => d.Code));

        // "Locked" stands beside a name if there is space, and otherwise in its place.
        var list = Screen.List([new("Hall", Needs: "keys"), new("Attic")]);
        Assert.Equal(("Hall       ", "Hall Locked"), (list.EntryText(list.Entries[0], false), list.EntryText(list.Entries[0], true)));
        list = Screen.List([new("The pumping hall", Needs: "keys"), new("Attic")]);
        Assert.Equal("Locked          ", list.EntryText(list.Entries[0], true));
    }

    [Fact]
    public void Screens_follow_changes_to_what_they_use()
    {
        var p = Chapters("pump-hall", Look(FrameKind.None, new Ornament(0, 1, 1, Sprite: "crate")));
        Assert.Equal("Game over", ArtEdit.UserOf(p with { Objects = p.Objects.Clear(), Screens = p.Screens.Remove(ScreenKind.Title) }, "crate"));
        Assert.True(ProjectEdit.CountVariableUses(p, "keys") >= 4);
        var renamed = ProjectEdit.RenameVariable(p, "keys", "badges");
        Assert.Equal("badges", renamed.Cards["list"].Entries[1].Needs);
        Assert.Empty(Validator.Check(renamed));
        var without = ProjectEdit.DeleteRoom(p, "pump-hall");
        Assert.All(Screen.All(without), s => Assert.Null(s.Screen.Room));
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_budget_counts_decorations_and_too_many_tiles_are_explained(Target target)
    {
        var p = Chapters("porch", Look(FrameKind.Stones, [.. Enum.GetValues<OrnamentPicture>().Take(12).Select((o, i) => new Ornament(o, 2 + i % 4 * 4, 2 + i / 4 * 3))]) with { Box = false });
        await using var game = await Game.StartAsync(p, target);
        var line = Budget.Measure(p, target, game.Build.Report, true).First(l => l.Name == "Background tiles");
        Assert.Equal(game.Build.Report!.BackgroundTiles, line.Used);
        Assert.Equal(line.Used, Screen.All(p).Max(s => ScreenStage.Tiles(p, s.Key, target)));

        // A picture with nothing alike in it leaves no space for words that are drawn over it.
        var random = new Random(1);
        var set = new Tileset("noise.png", p.Tilesets[p.Rooms["porch"].Tileset].Palette, 16, [.. Enumerable.Range(0, 200).Select(_ => new Tile(null, false, [.. Enumerable.Range(0, 64).Select(_ => (byte)random.Next(1, 16))]))]);
        var noise = p with
        {
            Tilesets = p.Tilesets.Add("noise", set),
            Rooms = p.Rooms.Add("noise", new() { Name = "Noise", Tileset = "noise", Width = 20, Height = 18, Tiles = [.. Enumerable.Range(0, 360).Select(i => new Cell(i % 200))] }),
            Cards = p.Cards.SetItem("story", p.Cards["story"] with { Room = "noise", Look = new() { Box = false } }),
        };
        var problem = Assert.Throws<ProjectException>(() => GameData.Convert(noise, target)).Diagnostic;
        Assert.Equal("GGS222", problem.Code);
        Assert.StartsWith("Chapter screen \"Chapter 1\":", problem.Message);
    }

    /// <summary>Every frame and ornament side by side, to look at.</summary>
    [Fact]
    public async Task Every_frame_and_ornament_is_drawn()
    {
        var p = Support.LoadSample("tidewick-annex");
        var all = Enum.GetValues<OrnamentPicture>();
        foreach (var (i, frame) in Enum.GetValues<FrameKind>().Skip(1).Index())
        {
            var q = p with { Screens = p.Screens.Clear().Add(ScreenKind.Ending, new("The end") { Look = Look(frame, [.. all.Skip(i * 7 % 14).Take(7).Select((o, n) => new Ornament(o, 2 + n % 4 * 4, n < 4 ? 8 : 11))]) }) };
            var pixels = ScreenPicture.Draw(q, ScreenKind.Ending, Target.GameGear, false);
            Assert.True(pixels.Distinct().Count() > 3);
            if (Environment.GetEnvironmentVariable("GGS_SHOTS") is { Length: > 0 } folder)
                await File.WriteAllBytesAsync(Path.Combine(folder, $"frame-{i}.png"), PngImage.EncodeRgba(160, 144, [.. pixels.SelectMany(c => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255 })]));
        }
    }
}
