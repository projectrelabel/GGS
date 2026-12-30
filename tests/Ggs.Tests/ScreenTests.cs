using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

/// <summary>The title, game over and ending.</summary>
public class ScreenTests
{
    /// <summary>A game where button 2 takes one health, and going into the second room saves.</summary>
    private static Project WithScreens(string? backdrop)
    {
        var p = CharacterTests.With(new("Coin", "crate", Solid: false) { Touch = TouchAction.Collect, Counter = "coins" }, 8, 9, (4, 9));
        return p with
        {
            Hud = [new("health", HudIcon.Heart), new("coins", HudIcon.Coin), new("keys", HudIcon.Key)],
            Screens = ImmutableSortedDictionary<ScreenKind, Screen>.Empty
                .Add(ScreenKind.Title, Screen.Ready(ScreenKind.Title, "Tidewick annex") with { Room = backdrop, Words = "A night at the pump house" })
                .Add(ScreenKind.GameOver, Screen.Ready(ScreenKind.GameOver, ""))
                .Add(ScreenKind.Ending, Screen.Ready(ScreenKind.Ending, "")),
            Events = ImmutableSortedDictionary<string, EventSheet>.Empty
                .Add("all", new("All", null, [new(Of("button", ("button", "2")), [], [Of("subtract", ("variable", "health"), ("value", "1"))]), new(Of("variable-becomes", ("variable", "keys"), ("compare", "at least"), ("value", "1")), [], [Of("ending")])]))
                .Add("hall", new("Hall", "pump-hall", [new(Of("room-starts"), [], [Of("save")]), new(Of("button", ("button", "1")), [], [Of("add", ("variable", "keys"), ("value", "1"))])])),
        };
    }

    private static async Task<(int Screen, int Room, int X, byte[] Vars)> WhereAsync(Game game)
    {
        var b = await game.Emulator.ReadRamAsync(game.Symbol("_ggs_state"), 8);
        return (b[7], b[1], b[2], await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 3));
    }

    private static async Task TapAsync(Game game, Keys key, int rest = 50)
    {
        await game.Emulator.PressAsync(key, 3);
        await game.Emulator.RunAsync(rest);
    }

    private static async Task ShotAsync(Game game, string name)
    {
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        var f = await game.Emulator.GetFrameAsync();
        await File.WriteAllBytesAsync(Path.Combine(folder, name + ".png"), PngImage.EncodeRgba(f.Width, f.Height, f.Rgba));
    }

    /// <summary>The preview in the editor and the emulator agree on every pixel, except where the player stands.</summary>
    internal static async Task LooksLikeAsync(Game game, uint[] preview, (int X, int Y)? player = null)
    {
        var f = await game.Emulator.GetFrameAsync();
        Assert.Equal(f.Width * f.Height, preview.Length);
        for (int i = 0; i < preview.Length; i++)
        {
            int x = i % f.Width, y = i / f.Width;
            if (player is { } at && x >= at.X && x < at.X + 16 && y >= at.Y - 8 && y < at.Y + 16) continue;
            var wanted = new Rgb((byte)(preview[i] >> 16), (byte)(preview[i] >> 8), (byte)preview[i]);
            var seen = f[x, y];
            // The emulator rounds colours a little differently.
            Assert.True(Math.Abs(wanted.R - seen.R) < 4 && Math.Abs(wanted.G - seen.G) < 4 && Math.Abs(wanted.B - seen.B) < 4, $"At {x}, {y} the preview has {wanted} and the game {f[x, y]}.");
        }
    }

    [Theory]
    [InlineData(Target.GameGear, null)]
    [InlineData(Target.GameGear, "porch")]
    [InlineData(Target.MasterSystem, null)]
    [InlineData(Target.MasterSystem, "pump-hall")]
    public async Task A_game_runs_from_title_to_ending(Target target, string? backdrop)
    {
        var p = WithScreens(backdrop);
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        string name = $"screen-{(target == Target.GameGear ? "gg" : "sms")}-{backdrop ?? "plain"}";
        Assert.Equal(1, (await WhereAsync(game)).Screen);
        await ShotAsync(game, name + "-title");
        await LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.Title, target, saved: false));

        // Nothing is saved yet, so there is only a new game to choose.
        await TapAsync(game, Keys.Down);
        await TapAsync(game, Keys.One);
        var at = await WhereAsync(game);
        Assert.Equal((0, 0, 32), (at.Screen, at.Room, at.X));
        Assert.Equal(new byte[] { 3, 0, 0 }, at.Vars);
        await ShotAsync(game, name + "-play");
        await LooksLikeAsync(game, ScreenPicture.DrawPlay(p, target), (32 + (target == Target.GameGear ? 0 : 48), 72 + (target == Target.GameGear ? 0 : 24)));

        // Take the coin, then lose. Trying again puts the coin back.
        await game.Emulator.PressAsync(Keys.Right, 40);
        Assert.Equal(1, (await WhereAsync(game)).Vars[1]);
        for (int i = 0; i < 3; i++) await TapAsync(game, Keys.Two);
        Assert.Equal(2, (await WhereAsync(game)).Screen);
        await ShotAsync(game, name + "-over");
        await LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.GameOver, target, saved: false));
        await TapAsync(game, Keys.One);
        at = await WhereAsync(game);
        Assert.Equal((0, 0, 32), (at.Screen, at.Room, at.X));
        Assert.Equal(new byte[] { 3, 0, 0 }, at.Vars);

        // This time with the coin into the next room, which saves, and then give up there.
        await game.Emulator.PressAsync(Keys.Right, 140);
        await game.Emulator.RunAsync(30);
        Assert.Equal(1, (await WhereAsync(game)).Room);
        for (int i = 0; i < 3; i++) await TapAsync(game, Keys.Two);
        await TapAsync(game, Keys.Down);
        await TapAsync(game, Keys.One);
        Assert.Equal(1, (await WhereAsync(game)).Screen);
        await ShotAsync(game, name + "-continue");
        if (backdrop != "porch") await LooksLikeAsync(game, ScreenPicture.Draw(p, ScreenKind.Title, target, saved: true)); // the coin that was taken is not there

        // Continue is there now, and already chosen. The coin is still counted, and still gone.
        await TapAsync(game, Keys.One);
        at = await WhereAsync(game);
        Assert.Equal((0, 1), (at.Screen, at.Room));
        Assert.Equal(new byte[] { 3, 1, 0 }, at.Vars);

        await TapAsync(game, Keys.One);
        Assert.Equal(3, (await WhereAsync(game)).Screen);
        await ShotAsync(game, name + "-ending");
        await TapAsync(game, Keys.One);
        Assert.Equal(1, (await WhereAsync(game)).Screen);

        // A new game forgets all of it.
        await TapAsync(game, Keys.Up);
        await TapAsync(game, Keys.One);
        at = await WhereAsync(game);
        Assert.Equal((0, 0), (at.Screen, at.Room));
        Assert.Equal(new byte[] { 3, 0, 0 }, at.Vars);
        await game.Emulator.PressAsync(Keys.Right, 40);
        Assert.Equal(1, (await WhereAsync(game)).Vars[1]);
    }

    [Fact]
    public async Task The_budget_counts_letters_and_counts()
    {
        var p = WithScreens("porch");
        await using var game = await Game.StartAsync(p, Target.GameGear);
        var lines = Budget.Measure(p, Target.GameGear, game.Build.Report, true).ToDictionary(l => l.Name);
        Assert.Equal(game.Build.Report!.BackgroundTiles, lines["Background tiles"].Used);
        Assert.Equal(game.Build.Report.SpriteTiles, lines["Sprite tiles"].Used);
        var plain = p with { Screens = p.Screens.Clear(), Hud = [] };
        var before = Budget.Measure(plain, Target.GameGear).ToDictionary(l => l.Name);
        Assert.Equal(12, lines["Sprite tiles"].Used - before["Sprite tiles"].Used);
        Assert.True(lines["Background tiles"].Used - before["Background tiles"].Used >= "Tidewckanx".Length * 4);
        // Counts are at the top of the picture, so they add to the rows there and not to a full row further down.
        var empty = p.Rooms["porch"] with { Objects = [] };
        Assert.Equal(2, Budget.SpritesOnALine(plain, empty));
        Assert.Equal(6, Budget.SpritesOnALine(p, empty));
        Assert.Equal(8, Budget.SpritesOnALine(p, empty, tens: true));
    }

    [Fact]
    public void Words_wrap_and_mistakes_are_found()
    {
        Assert.Equal(["Tidewick", "annex"], Screen.Wrap("Tidewick annex", 10));
        Assert.Equal(["a", "", "b"], Screen.Wrap("a\n\nb\n", 10));
        Assert.Empty(Screen.Wrap(" ", 10));
        Assert.Equal("My game", Screen.Ready(ScreenKind.Title, "Extraordinarily long").Heading);
        string[] Codes(Screen s, ScreenKind kind = ScreenKind.Title) => [.. Validator.Check(Support.LoadSample("first-steps") with { Screens = ImmutableSortedDictionary<ScreenKind, Screen>.Empty.Add(kind, s) }).Select(d => d.Code)];
        var good = Screen.Ready(ScreenKind.Title, "Annex");
        Assert.Empty(Codes(good));
        Assert.Empty(Codes(Screen.Ready(ScreenKind.Ending, ""), ScreenKind.Ending));
        Assert.Equal(["GGS180"], Codes(good with { Heading = "Café" }));
        Assert.Equal(["GGS181"], Codes(good with { Heading = "Extraordinary" }));
        Assert.Equal(["GGS182"], Codes(good with { Second = "" }));
        Assert.Equal(["GGS183"], Codes(good with { Room = "attic" }));
        Assert.Equal(["GGS184"], Codes(good with { Music = "waltz" }));

        var p = WithScreens("pump-hall");
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, p);
        var loaded = ProjectStore.Load(folder.Path).Project!;
        Assert.Equal(p.Screens.AsEnumerable(), loaded.Screens);
        Assert.Null(ProjectEdit.DeleteRoom(loaded, "pump-hall").Screens[ScreenKind.Title].Room);
    }
}
