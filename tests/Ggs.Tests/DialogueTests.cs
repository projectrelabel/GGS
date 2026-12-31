using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;
using static Ggs.Core.EventPart;

namespace Ggs.Tests;

public class DialogueTests
{
    private static EventRule Rule(EventPart when, params EventPart[] then) => new(when, [], [.. then]);

    /// <summary>The porch without anything that moves, with two people and three variables.</summary>
    private static Project Porch(params EventPart[] then)
    {
        var p = Support.LoadSample("first-steps");
        p = p with
        {
            Rooms = p.Rooms.SetItem("porch", p.Rooms["porch"] with { Objects = [] }),
            Variables = [new("answer"), new("after"), new("inner")],
            Sounds = p.Sounds.SetItem("voice", Core.Sound.SoundEffect.Starters[0]),
            WordPace = WordPace.Steady,
            Events = System.Collections.Immutable.ImmutableSortedDictionary<string, EventSheet>.Empty.Add("talk", new("Talk", "porch", [Rule(Of("button", ("button", "2")), then)])),
        };
        return p with { Speakers = p.Speakers.Add("nan", new("Nan Tully", p.Settings.Player.Sprite, "voice")).Add("bell", new("The bell")) };
    }
    private static EventPart Set(string variable, int value) => Of("set", ("variable", variable), ("value", value.ToString()));
    private static EventPart If(int answer) => Of(EventCatalogue.IfAnswer, ("answer", answer.ToString()));
    private static async Task<byte[]> VariablesAsync(Game game) => await game.Emulator.ReadRamAsync(game.Symbol("_ggs_vars"), 3);

    private static async Task ShotAsync(Game game, string name)
    {
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        var f = await game.Emulator.GetFrameAsync();
        await File.WriteAllBytesAsync(Path.Combine(folder, $"talk-{name}.png"), PngImage.EncodeRgba(f.Width, f.Height, f.Rgba));
    }

    /// <summary>Compares all but the player, who stands on the left, and the corner where a mark blinks.</summary>
    private static async Task LooksLikeAsync(Game game, Project p, uint[] wanted, Target target)
    {
        var frame = await game.Emulator.GetFrameAsync();
        var (w, h) = ScreenPicture.Size(target);
        var state = await game.StateAsync();
        int left = Math.Max(0, (w - 160) / 2), top = Math.Max(0, (h - 144) / 2), wrong = 0;
        for (int i = 0; i < w * h; i++)
        {
            int x = i % w, y = i / w;
            if (x >= left + state.X && x < left + state.X + 16 && y >= top + state.Y && y < top + state.Y + 16 && y < h - 48) continue;
            if (y >= h - 8 && x >= w / 2 + 60 && x < w / 2 + 80) continue;
            if (Game.Shown(frame[x, y]) != Game.Shown(new Rgb((byte)(wanted[i] >> 16), (byte)(wanted[i] >> 8), (byte)wanted[i]))) wrong++;
        }
        Assert.Equal(0, wrong);
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task Someone_speaks_asks_and_hears_the_answer(Target target)
    {
        const string words = "You look cold, love. Have you walked all the way from the tide house?";
        string[] answers = ["Yes", "No", "Not telling"];
        var p = Porch(
            Of("ask", ("text", words), ("who", "nan"), ("first", answers[0]), ("second", answers[1]), ("third", answers[2]), ("fourth", "")),
            If(1), Set("answer", 1),
            If(3), Set("answer", 3), Of("ask", ("text", "Sure?"), ("who", "bell"), ("first", "Yes"), ("second", "No")), If(2), Set("inner", 2),
            Of(EventCatalogue.AfterAnswer), Set("after", 9));
        Assert.Empty(Validator.Check(p));
        await using var game = await Game.StartAsync(p, target);
        var before = (await game.Emulator.GetFrameAsync()).Rgba.ToArray();
        async Task TapAsync(Keys key, int rest) { await game.Emulator.PressAsync(key, 2); await game.Emulator.RunAsync(rest); }

        await TapAsync(Keys.Two, 20);
        await ShotAsync(game, $"begun-{target}");
        await game.Emulator.RunAsync(100);
        var pages = Dialogue.Pages(words, portrait: true);
        Assert.True(pages.Length > 1);
        await ShotAsync(game, $"page-{target}");
        await LooksLikeAsync(game, p, ScreenPicture.DrawWords(p, "porch", target, "nan", words, 0, answers), target);
        for (int i = 1; i < pages.Length; i++) await TapAsync(Keys.One, 130);
        await ShotAsync(game, $"ask-{target}");
        await LooksLikeAsync(game, p, ScreenPicture.DrawWords(p, "porch", target, "nan", words, 9, answers), target);

        // Up from the first is the last. It leads to another question, which nobody hears after the others.
        await TapAsync(Keys.Up, 4);
        await TapAsync(Keys.One, 60);
        Assert.Equal([3, 0, 0], await VariablesAsync(game));
        await ShotAsync(game, $"bell-{target}");
        await LooksLikeAsync(game, p, ScreenPicture.DrawWords(p, "porch", target, "bell", "Sure?", 9, ["Yes", "No"]), target);
        await TapAsync(Keys.Down, 4);
        await TapAsync(Keys.One, 10);
        Assert.Equal([3, 9, 2], await VariablesAsync(game));
        Assert.Equal(before, (await game.Emulator.GetFrameAsync()).Rgba.ToArray());

        // The first answer does its own steps only. Button 1 writes the rest of a page at once.
        await TapAsync(Keys.Two, 8);
        for (int i = 0; i < pages.Length; i++) { await TapAsync(Keys.One, 6); if (i < pages.Length - 1) await TapAsync(Keys.One, 6); }
        await game.Emulator.RunAsync(20);
        await LooksLikeAsync(game, p, ScreenPicture.DrawWords(p, "porch", target, "nan", words, 9, answers), target);
        await TapAsync(Keys.One, 10);
        Assert.Equal([1, 9, 2], await VariablesAsync(game));
        Assert.Equal(before, (await game.Emulator.GetFrameAsync()).Rgba.ToArray());
    }

    [Theory]
    [InlineData(Target.GameGear)]
    [InlineData(Target.MasterSystem)]
    public async Task The_picture_fades_between_rooms_unless_it_should_not(Target target)
    {
        var p = Porch(Of("go-to", ("room", "pump-hall"), ("x", "4"), ("y", "12")));
        async Task<List<int>> BrightnessAsync(bool fades)
        {
            await using var game = await Game.StartAsync(p with { Fades = fades }, target);
            var seen = new List<int>();
            async Task LookAsync() { var f = await game.Emulator.GetFrameAsync(); long sum = 0; for (int i = 0; i < f.Rgba.Length; i++) if (i % 4 != 3) sum += f.Rgba[i]; seen.Add((int)(sum / (f.Rgba.Length / 4))); }
            await LookAsync();
            await game.Emulator.PressAsync(Keys.Two, 1);
            for (int i = 0; i < 40; i++) { await game.Emulator.RunAsync(1); await LookAsync(); }
            Assert.Equal(1, (await game.StateAsync()).Room);
            return seen;
        }
        var fading = await BrightnessAsync(true);
        int darkest = fading.IndexOf(fading.Min());
        Assert.InRange(fading[darkest], 0, 2);
        int steps = target == Target.GameGear ? 4 : 2;
        Assert.InRange(fading[..darkest].Distinct().Count(), steps, 12);
        Assert.InRange(fading[darkest..].Distinct().Count(), steps, 12);
        Assert.InRange(fading[^1], 20, 255);
        Assert.InRange((await BrightnessAsync(false)).Distinct().Count(), 2, 3);
    }

    [Fact]
    public void People_and_answers_are_saved_and_mistakes_are_found()
    {
        var p = Porch(Of("say", ("text", "Hello."), ("who", "nan"))) with { Fades = false };
        using var folder = new TempFolder();
        ProjectStore.Save(folder.Path, p);
        var back = ProjectStore.Load(folder.Path).Project!;
        Assert.Equal(p.Speakers.ToArray(), back.Speakers.ToArray());
        Assert.Equal((WordPace.Steady, false), (back.WordPace, back.Fades));
        string file = Path.Combine(folder.Path, ProjectStore.ProjectFile);
        string kept = File.ReadAllText(file);
        File.WriteAllText(file, kept.Replace("\"people\": {", "\"people\": { \"shade\": {},"));
        Assert.Contains("name", Assert.Single(ProjectStore.Load(folder.Path).Diagnostics).Message);
        File.WriteAllText(file, kept.Replace("\"people\": {", "\"people\": { \"ghost\": null,"));
        Assert.Equal("GGS163", Assert.Single(Validator.Check(ProjectStore.Load(folder.Path).Project!)).Code);

        string Code(params EventPart[] then) => string.Join(" ", Validator.Check(Porch(then)).Select(d => d.Code));
        var ask = Of("ask", ("text", "Well?"), ("who", ""), ("first", "Yes"), ("second", "No"), ("third", ""), ("fourth", ""));
        Assert.Equal("", Code(ask, If(2)));
        Assert.Equal("GGS165", Code(ask, If(3)));
        Assert.Equal("GGS165", Code(If(1), ask));
        Assert.Equal("GGS165", Code(ask.With("fourth", "Maybe")));
        Assert.Equal("GGS153", Code(ask.With("second", "")));
        Assert.Equal("GGS155", Code(ask.With("first", "Not on your life")));
        Assert.Equal("GGS157", Code(Of("say", ("text", "Hello."), ("who", "nobody"))));
        Assert.Equal("GGS163", string.Join(" ", Validator.Check(p with { Speakers = p.Speakers.SetItem("nan", new("A very long name")) }).Select(d => d.Code)));
        Assert.Equal("GGS164 GGS164", string.Join(" ", Validator.Check(p with { Speakers = p.Speakers.SetItem("nan", new("Nan", "gone", "gone")) }).Select(d => d.Code)));
        Assert.Equal("ask \"Well?\" with the answers \"Yes\" and \"No\"", EventCatalogue.Describe(ask));
        Assert.Equal("say \"Hello.\" spoken by nan", EventCatalogue.Describe(Of("say", ("text", "Hello."), ("who", "nan"))));
    }

    [Fact]
    public async Task Scripts_can_speak_and_ask()
    {
        // A question whose answers do nothing is allowed, and builds without a warning.
        var p = Porch(Of("ask", ("text", "Well?"), ("who", ""), ("first", "Yes"), ("second", "No"), ("third", ""), ("fourth", "")), Of("script", ("function", "talk")));
        p = p with { Scripts = p.Scripts.Add("talk", "#include \"ggs.h\"\nvoid talk(void) {\n  ggs_speak(SPEAKER_NAN, \"Hi!\");\n  VAR_ANSWER = ggs_ask(GGS_NOBODY, \"Left?\", \"Left\\nRight\");\n}\n") };
        await using var game = await Game.StartAsync(p, Target.GameGear);
        await game.Emulator.PressAsync(Keys.Two, 2);
        await game.Emulator.RunAsync(50);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(20);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(50);
        await game.Emulator.PressAsync(Keys.Down, 2);
        await game.Emulator.PressAsync(Keys.One, 2);
        await game.Emulator.RunAsync(5);
        Assert.Equal(2, (await VariablesAsync(game))[0]);
    }

    /// <summary>The engine takes many seconds to compile, and is compiled again whenever this header changes.</summary>
    [Fact]
    public void Other_words_do_not_compile_the_engine_again()
    {
        var p = Support.LoadSample("tidewick-annex");
        var sheet = p.Events.First(e => e.Value.Rules.Any(r => r.Then.Any(t => t.Is == "say")));
        var again = p with { Events = p.Events.SetItem(sheet.Key, sheet.Value with { Rules = [.. sheet.Value.Rules.Select(r => r with { Then = [.. r.Then.Select(t => t.Is == "say" ? t.With("text", "Eet it. " + t["text"][..Math.Min(20, t["text"].Length)]) : t)] })] }) };
        static string Header(Project p) => CodeGenerator.Generate(GameData.Convert(p, Target.GameGear))["ggs_data.h"];
        // Only the number of different letters may differ.
        static IEnumerable<string> Lines(Project p) => Header(p).Split('\n').Where(l => !l.Contains("ggs_letter_count"));
        Assert.Equal(Lines(p), Lines(again));
    }
}
