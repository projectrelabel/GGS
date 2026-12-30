using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.Tests;

public class BankTests
{
    private static DataBlock Block(string name, int size) => new(name, name, new byte[size], [(name, "unsigned char", 0)]);

    [Fact]
    public void Blocks_never_cross_a_bank_and_all_are_placed()
    {
        var random = new Random(3);
        var blocks = Enumerable.Range(0, 60).Select(i => Block($"b{i}", random.Next(1, 7000))).ToList();
        var plan = BankAllocator.Plan(blocks);
        Assert.All(plan.Banks, b => Assert.InRange(b.Blocks.Sum(x => x.Bytes.Length), 1, 16384));
        Assert.Equal(60, plan.BankOf.Count);
        Assert.Equal(Enumerable.Range(2, plan.Banks.Count), plan.Banks.Select(b => b.Number));
    }

    [Fact]
    public void Order_of_input_does_not_matter()
    {
        var blocks = Enumerable.Range(0, 20).Select(i => Block($"b{i}", 3000 + i % 3)).ToList();
        Assert.Equal(BankAllocator.Plan(blocks).BankOf.OrderBy(p => p.Key), BankAllocator.Plan(Enumerable.Reverse(blocks)).BankOf.OrderBy(p => p.Key));
    }

    [Fact]
    public void Limits()
    {
        BankAllocator.Plan([Block("exact", 16384)]);
        Assert.Equal("GGS210", Assert.Throws<ProjectException>(() => BankAllocator.Plan([Block("big", 16385)])).Diagnostic.Code);
        BankAllocator.Plan(Enumerable.Range(0, 30).Select(i => Block($"b{i}", 16384)));
        Assert.Equal("GGS211", Assert.Throws<ProjectException>(() => BankAllocator.Plan(Enumerable.Range(0, 31).Select(i => Block($"b{i}", 16384)))).Diagnostic.Code);
    }
}

public class RomTests
{
    private static string Record(int address, int type, params byte[] data)
    {
        byte[] body = [(byte)data.Length, (byte)(address >> 8), (byte)address, (byte)type, .. data];
        return ":" + Convert.ToHexString([.. body, (byte)-body.Sum(b => b)]);
    }
    private const string End = ":00000001FF";
    private static readonly ProjectSettings Settings = new()
    {
        Name = "T", Version = "1.23", Date = new(2026, 12, 30), Targets = [Target.GameGear], Player = new("p", "r", 0, 0),
    };

    [Fact]
    public void Banked_records_land_in_their_bank()
    {
        var image = LinkedImage.Parse($"{Record(0, 0, 1, 2)}\n{Record(0, 4, 0, 3)}\n{Record(0x8005, 0, 9)}\n{End}\n");
        Assert.Equal(4, image.Banks);
        Assert.Equal((1, 2, 9), (image.Bytes[0], image.Bytes[1], image.Bytes[3 * 16384 + 5]));
        Assert.Equal((2, 0, 1), (image.UsedIn(0), image.UsedIn(2), image.UsedIn(3)));
    }

    [Fact]
    public void Overflow_and_damage_are_caught()
    {
        Assert.Equal("GGS212", Assert.Throws<ProjectException>(() => LinkedImage.Parse($"{Record(0x7FFF, 0, 1, 2)}\n{End}")).Diagnostic.Code);
        Assert.Equal("GGS213", Assert.Throws<ProjectException>(() => LinkedImage.Parse($"{Record(0, 4, 0, 2)}\n{Record(0xBFFF, 0, 1, 2)}\n{End}")).Diagnostic.Code);
        Assert.Throws<InvalidDataException>(() => LinkedImage.Parse(Record(0, 0, 1)));
        Assert.Throws<InvalidDataException>(() => LinkedImage.Parse($"{Record(0, 0, 1)[..^2]}00\n{End}"));
        Assert.Equal("GGS212", Assert.Throws<ProjectException>(() =>
            RomWriter.Write(LinkedImage.Parse($"{Record(0x7FE0, 0, 1)}\n{End}"), Settings, Target.GameGear, new Dictionary<string, int>())).Diagnostic.Code);
    }

    [Theory]
    [InlineData(1, 32)] [InlineData(3, 64)] [InlineData(5, 128)] [InlineData(17, 512)]
    public void Size_is_a_power_of_two(int banks, int kilobytes)
    {
        var hex = banks == 1 ? $"{Record(0, 0, 1)}\n{End}" : $"{Record(0, 4, 0, (byte)(banks - 1))}\n{Record(0x8000, 0, 1)}\n{End}";
        Assert.Equal(kilobytes * 1024, RomWriter.Write(LinkedImage.Parse(hex), Settings, Target.GameGear, new Dictionary<string, int>()).Length);
    }

    [Theory]
    [InlineData(Target.GameGear, 0x7C)]
    [InlineData(Target.MasterSystem, 0x4C)]
    public void Headers(Target target, int region)
    {
        var rom = RomWriter.Write(LinkedImage.Parse($"{Record(0, 0, 7)}\n{End}"), Settings, target, new Dictionary<string, int> { ["_ggs_meta_name"] = 0x1234 });
        Assert.Equal("TMR SEGA"u8.ToArray(), rom[0x7FF0..0x7FF8]);
        Assert.Equal(region, rom[0x7FFF]);
        Assert.Equal(rom[..0x7FF0].Sum(b => b) & 0xFFFF, rom[0x7FFA] | rom[0x7FFB] << 8);
        Assert.Equal("SDSC"u8.ToArray(), rom[0x7FE0..0x7FE4]);
        Assert.Equal([0x01, 0x23, 0x30, 0x12, 0x26, 0x20], rom[0x7FE4..0x7FEA]);
        Assert.Equal([0xFF, 0xFF, 0x34, 0x12, 0xFF, 0xFF], rom[0x7FEA..0x7FF0]);
    }
}

public class CodeGenerationTests
{
    [Fact]
    public void Output_is_repeatable_and_readable()
    {
        var project = Support.LoadSample("first-steps");
        var files = CodeGenerator.Generate(GameData.Convert(project, Target.GameGear));
        Assert.Equal(files, CodeGenerator.Generate(GameData.Convert(project, Target.GameGear)));
        Assert.Equal(["ggs_bank2.c", "ggs_data.c", "ggs_data.h", "ggs_events.c"], files.Keys);
        Assert.Contains("#define ROOM_PUMP_HALL 1", files["ggs_data.h"]);
        Assert.Contains("/* Room \"pump-hall\" */", files["ggs_data.c"]);
        Assert.Contains("{ 19, 10, 1, 2, ROOM_PUMP_HALL, 2, 12 }", files["ggs_data.c"]);
    }

    [Fact]
    public void Consoles_get_their_own_palettes()
    {
        var project = Support.LoadSample("first-steps");
        string Palette(Target t) => CodeGenerator.Generate(GameData.Convert(project, t))["ggs_data.c"].Split('\n').Single(l => l.Contains(" palette_annex[]"));
        Assert.Equal(32, Palette(Target.GameGear).Split("0x").Length - 1);
        Assert.Equal(16, Palette(Target.MasterSystem).Split("0x").Length - 1);
    }

    [Theory]
    [InlineData("Plain", "\"Plain\"")]
    [InlineData("a\"b\\", "\"a\\042b\\134\"")]
    [InlineData("??/", "\"\\077\\077/\"")]
    [InlineData("é1", "\"\\303\\2511\"")]
    public void Text_cannot_break_out_of_its_string(string text, string expected) => Assert.Equal(expected, CodeGenerator.Text(text));

    [Fact]
    public void Too_many_tiles_is_explained()
    {
        var project = Support.LoadSample("first-steps");
        var random = new Random(4);
        project = project with
        {
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with
            {
                Tiles = [.. Enumerable.Range(0, 300).Select(_ => new Tile(null, false, [.. Enumerable.Range(0, 64).Select(_ => (byte)random.Next(16))]))],
            }),
            Rooms = project.Rooms.Clear().Add("porch", new() { Name = "Big", Tileset = "annex", Width = 32, Height = 28, Tiles = [.. Enumerable.Range(0, 896).Select(i => new Cell(i % 300))] }),
        };
        var problem = Assert.Throws<ProjectException>(() => GameData.Convert(project, Target.GameGear)).Diagnostic;
        Assert.Equal(("GGS220", "tiles/annex.json"), (problem.Code, problem.File));
    }
}

public class SdccOutputTests
{
    [Fact]
    public void Messages_become_links()
    {
        var found = SdccOutput.Parse("events/crate.json:7: error 20: Undefined identifier 'x'\n"
            + "scripts/tide.c:3: warning 85: in function f unreferenced function argument : 'a'\r\n"
            + "scripts/a.c:9:10: fatal error: nope.h: No such file or directory\n?ASlink-Warning-Undefined Global '_gone' referenced by module 'm'\nnoise\n");
        Assert.Equal([Severity.Error, Severity.Warning, Severity.Error, Severity.Error], found.Select(d => d.Severity));
        Assert.Equal(("events/crate.json", 7, "SDCC20"), (found[0].File, found[0].Line, found[0].Code));
        Assert.Equal(("scripts/a.c", 9), (found[2].File, found[2].Line));
    }

    [Fact]
    public async Task The_real_compiler_honours_line_markers()
    {
        var tools = await Support.RequireToolsAsync();
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "t.c"), "void f(void) {\n#line 7 \"events/crate.json\"\n  int a = missing;\n}\n");
        var result = await ProcessRunner.RunAsync(tools.Sdcc, ["-c", "-mz80", "t.c"], folder.Path, TestContext.Current.CancellationToken);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(SdccOutput.Parse(result.Output), d => d is { File: "events/crate.json", Line: 7, Severity: Severity.Error });
    }
}
