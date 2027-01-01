using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Ggs.Core;

namespace Ggs.Compiler;

public sealed record BuildReport(
    Target Target, string Sha256, int RomSize, int CodeUsed, int CodeLimit, IReadOnlyList<(int Bank, int Used)> DataBanks,
    int RamUsed, int BackgroundTiles, int SpriteTiles, string Mapper, string SaveType, ushort Checksum)
{
    /// <summary>The code that is kept in banks. It is not part of <see cref="CodeUsed"/>.</summary>
    public ImmutableArray<CodeSegment> Code { get; init; } = [];
    public int CodeInBanks => Code.Sum(c => c.Size);

    public string ToText()
    {
        var hw = HardwareProfile.For(Target);
        var s = new StringBuilder();
        s.Append($"{hw.DisplayName}\n");
        s.Append($"  ROM size       {RomSize / 1024} KB\n");
        s.Append($"  Code           {CodeUsed:N0} of {CodeLimit:N0} bytes, and {CodeInBanks:N0} in banks\n");
        foreach (var (bank, used) in DataBanks) s.Append($"  Data bank {bank,-4} {used:N0} of {HardwareProfile.BankSize:N0} bytes\n");
        s.Append($"  Work RAM       {RamUsed:N0} of {HardwareProfile.UsableRam:N0} bytes, plus the stack\n");
        s.Append($"  Tiles          {BackgroundTiles} of {HardwareProfile.BackgroundTiles} background, {SpriteTiles} of {HardwareProfile.SpriteTiles} sprite\n");
        s.Append($"  Mapper         {Mapper}\n  Save type      {SaveType}\n  Checksum       {Checksum:X4}\n  SHA-256        {Sha256}\n");
        if (Target == Target.MasterSystem) s.Append("  Speed          Designed for 60 Hz. It runs about 17% slower on 50 Hz consoles.\n");
        return s.ToString();
    }
}

public sealed record BuildResult(Target Target, ImmutableArray<Diagnostic> Diagnostics, byte[]? Rom, BuildReport? Report, IReadOnlyDictionary<string, int> Symbols)
{
    public bool Succeeded => Rom is not null;
}

/// <summary>Turns a project into a ROM. It works on an immutable project, so editing can carry on during a build.</summary>
public sealed partial class GameBuilder(Toolchain tools)
{
    /// <summary>Where compiled files are kept, if not in the work folder. They are named after everything that went into them, so any number of projects can share one.</summary>
    public string? CacheFolder { get; init; }

    /// <param name="workFolder">Holds generated C, objects and the compile cache. Safe to delete.</param>
    public async Task<BuildResult> BuildAsync(Project project, Target target, string workFolder, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var problems = Validator.Check(project);
        BuildResult Failed() => new(target, [.. problems], null, null, new Dictionary<string, int>());
        if (problems.HasErrors()) return Failed();
        try
        {
            var library = await SupportLibrary.EnsureBuiltAsync(tools, progress, cancel);
            progress?.Report($"Building for {HardwareProfile.For(target).DisplayName}");
            var data = await Task.Run(() => GameData.Convert(project, target), cancel);
            string folder = Path.Combine(workFolder, "build", target == Target.GameGear ? "gg" : "sms");
            Directory.CreateDirectory(folder);

            // Everything is copied in and named relatively, so spaces or accents in the user's path cannot upset the compiler.
            var support = new Dictionary<string, string>();
            foreach (string part in Directory.GetFiles(Path.Combine(SupportLibrary.SourceFolder, "engine")))
                if (Path.GetExtension(part) is ".c" or ".h") support[Path.GetFileName(part)] = await File.ReadAllTextAsync(part, cancel);
            foreach (string name in new[] { "SMSlib.h", "peep-rules.txt" })
                support[name] = await File.ReadAllTextAsync(Path.Combine(SupportLibrary.SourceFolder, "devkitSMS", "SMSlib", name), cancel);
            support["PSGlib.h"] = await File.ReadAllTextAsync(Path.Combine(SupportLibrary.SourceFolder, "devkitSMS", "PSGlib", "PSGlib.h"), cancel);
            File.Copy(library.StartUp, Path.Combine(folder, "crt0_sms.rel"), true);
            File.Copy(library.Library(target), Path.Combine(folder, "SMSlib.lib"), true);

            List<string> units = [];
            List<CodeSegment> code = [];
            var plan = CodePlan.For(project);
            while (true)
            {
                var sources = CodeGenerator.Generate(data, plan);
                foreach (var (name, text) in support) sources[name] = text;
                foreach (string old in Directory.GetFiles(folder, "ggs_*").Concat(Directory.GetFiles(folder, "script_*"))) File.Delete(old);
                foreach (var (name, text) in sources) await File.WriteAllTextAsync(Path.Combine(folder, name), text, cancel);

                units = [.. sources.Keys.Where(n => n.EndsWith(".c", StringComparison.Ordinal))];
                var perUnit = new List<Diagnostic>[units.Count];
                await Parallel.ForAsync(0, units.Count, cancel, async (i, token) =>
                    perUnit[i] = await CompileAsync(folder, CacheFolder ?? Path.Combine(workFolder, "cache"), units[i], plan.SegmentOf(units[i]), sources["peep-rules.txt"], target, token));
                problems.AddRange(perUnit.SelectMany(p => p));
                if (problems.HasErrors()) return Failed();

                code = [.. units.Where(u => plan.SegmentOf(u) is not null).GroupBy(u => plan.SegmentOf(u)!).Select(g => new CodeSegment(g.Key, g.Sum(u => SizeOf(Path.Combine(folder, Rel(u)), g.Key))))];
                // So many scripts are rare. They go where they always used to be, if there is room.
                if (plan.ScriptsInBank && code.First(c => c.Name == CodePlan.Scripts).Size > HardwareProfile.BankSize) plan = CodePlan.For(project, scriptsFit: false);
                else break;
                problems = [.. Validator.Check(project)];
            }

            var banks = data.Banks.Banks.Select(b => b.Number).ToList();
            var places = BankAllocator.Place(data.Banks, code);
            // The linker complains about a symbol that nothing asks for, such as the bank of a script that no event runs.
            bool Named(string symbol) => units.Any(u => File.ReadAllText(Path.Combine(folder, Rel(u))).Contains($"S _{symbol} Ref", StringComparison.Ordinal));
            var link = await ProcessRunner.RunAsync(tools.Sdcc, [
                "-o", "game.ihx", "-mz80", "--no-std-crt0", "--data-loc", "0xC000",
                .. banks.Select(b => $"-Wl-b_BANK{b}=0x{b:X}8000"),
                .. places.Select(p => $"-Wl-b_{p.Key}=0x{p.Value.Bank:X}{0x8000 + p.Value.Offset:X4}"),
                .. places.Where(p => Named(CodePlan.BankSymbol(p.Key))).Select(p => $"-Wl-g_{CodePlan.BankSymbol(p.Key)}=0x{p.Value.Bank:X}"),
                "crt0_sms.rel", .. units.Where(u => !BankFile().IsMatch(u)).Select(Rel), "SMSlib.lib", .. banks.Select(b => $"ggs_bank{b}.rel")], folder, cancel);
            problems.AddRange(SdccOutput.Parse(link.Output));
            if (link.ExitCode != 0 && !problems.HasErrors())
                problems.Add(new(Severity.Error, "GGS230", $"The game could not be linked: {link.Output.Trim()}"));
            if (problems.HasErrors()) return Failed();
            banks = [.. banks.Union(places.Values.Select(p => p.Bank)).Order()];

            var image = LinkedImage.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "game.ihx"), cancel));
            var symbols = LinkerSymbols.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "game.noi"), cancel));
            var rom = RomWriter.Write(image, project.Settings, target, symbols);
            int ram = symbols.GetValueOrDefault("l__DATA") + symbols.GetValueOrDefault("l__INITIALIZED") + symbols.GetValueOrDefault("l__BSS");
            var report = new BuildReport(target, RomWriter.Sha256(rom), rom.Length,
                Enumerable.Range(0, Math.Min(2, image.Banks)).Sum(image.UsedIn), RomWriter.HomebrewHeaderAddress,
                [.. banks.Select(b => (b, image.UsedIn(b)))], ram, data.BackgroundTiles, data.AllSpriteTiles,
                "Sega mapper, data in slot 2", project.Saves ? "8 KB of battery-backed RAM on the cartridge" : "None", RomWriter.Checksum(rom)) { Code = [.. code] };
            return new(target, [.. problems], rom, report, symbols);
        }
        catch (ProjectException e)
        {
            problems.Add(e.Diagnostic);
            return Failed();
        }
    }

    /// <summary>How much of a part of the cartridge a compiled file takes.</summary>
    private static int SizeOf(string file, string segment)
    {
        // "A _SCRIPTS size 1A3 flags 0 addr 0", in hexadecimal.
        string start = $"A _{segment} size ";
        return File.ReadLines(file).Where(l => l.StartsWith(start, StringComparison.Ordinal)).Sum(l => System.Convert.ToInt32(l[start.Length..].Split(' ')[0], 16));
    }

    [GeneratedRegex(@"^ggs_bank\d+\.c$")]
    private static partial Regex BankFile();
    [GeneratedRegex(@"^#(line)? *\d")]
    private static partial Regex LineMarker();
    private static string Rel(string source) => Path.ChangeExtension(source, ".rel");

    /// <summary>The parts of the engine that run for every object in every frame. More effort here makes games faster, and takes the compiler longer.</summary>
    private static readonly ImmutableHashSet<string> Busiest = ["ggs_draw.c", "ggs_move.c", "ggs_follow.c", "ggs_meet.c"];

    private async Task<List<Diagnostic>> CompileAsync(string folder, string cache, string unit, string? segment, string rules, Target target, CancellationToken cancel)
    {
        List<string> args = ["-c", "-mz80", "--peep-file", "peep-rules.txt"];
        if (target == Target.GameGear) args.Add("-DTARGET_GG");
        if (BankFile().IsMatch(unit)) args.AddRange(["--constseg", $"BANK{unit["ggs_bank".Length..^2]}"]);
        if (segment is not null) args.AddRange(["--codeseg", segment, "--constseg", segment]);
        if (Busiest.Contains(unit)) args.AddRange(["--max-allocs-per-node", "20000"]);
        // What the compiler sees once headers and conditions are worked out. A change in a header that makes no
        // difference to this file, such as one more variable or room, then needs no new compiling.
        var seen = await ProcessRunner.RunAsync(tools.Sdcc, ["-E", .. args.Skip(1), unit], folder, cancel);
        string text = string.Join('\n', seen.Output.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l) && !LineMarker().IsMatch(l)));
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', [Toolchain.SdccVersion, .. args, unit, rules, text]))));
        string saved = Path.Combine(cache, key + ".rel"), output = Path.Combine(folder, Rel(unit));
        // Builds that run at the same time, such as for both consoles, share the work instead of doing it twice.
        var turn = Turns.GetOrAdd(saved, _ => new(1));
        await turn.WaitAsync(cancel);
        try { return await CompileOnceAsync(folder, unit, args, seen.ExitCode == 0, saved, output, cancel); }
        finally { turn.Release(); }
    }

    /// <summary>One for each part that was ever compiled here, by where its result is kept.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Turns = new();

    private async Task<List<Diagnostic>> CompileOnceAsync(string folder, string unit, List<string> args, bool mayReuse, string saved, string output, CancellationToken cancel)
    {
        if (mayReuse && File.Exists(saved))
        {
            File.Copy(saved, output, true);
            return [];
        }
        var result = await ProcessRunner.RunAsync(tools.Sdcc, [.. args, unit, "-o", Rel(unit)], folder, cancel);
        var problems = SdccOutput.Parse(result.Output);
        if (result.ExitCode != 0 && !problems.HasErrors())
            problems.Add(new(Severity.Error, "GGS231", $"The compiler stopped: {result.Output.Trim()}", unit));
        if (problems.Count == 0) // warnings must appear every time
        {
            // Under a name of its own first, because another copy of GGS may be saving or reading the same file.
            // Theirs is as good as this one, and a game can be built without either.
            Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
            string temp = Path.Combine(Path.GetDirectoryName(saved)!, Path.GetRandomFileName());
            try
            {
                File.Copy(output, temp, true);
                if (!File.Exists(saved)) File.Move(temp, saved);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            try { File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return problems;
    }
}

public static partial class SdccOutput
{
    // "file:7: error 20: text", "file:7: warning 85: text" and the preprocessor's "file:7:12: fatal error: text".
    [GeneratedRegex(@"^(?<file>.+?):(?<line>\d+):(\d+:)? (?<kind>(?:fatal |syntax )?error|warning)(?: (?<number>\d+))?: (?<text>.+)$")]
    private static partial Regex Located();
    [GeneratedRegex(@"^\?ASlink-(?<kind>Warning|Error)-(?<text>.+)$")]
    private static partial Regex Linker();

    /// <summary>
    /// Turns compiler messages into diagnostics. Generated C carries #line markers, so the file
    /// and line are those of the event or script the user wrote.
    /// </summary>
    public static List<Diagnostic> Parse(string output)
    {
        var found = new List<Diagnostic>();
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.TrimEnd();
            if (Located().Match(line) is { Success: true } m)
                found.Add(new(m.Groups["kind"].Value == "warning" ? Severity.Warning : Severity.Error,
                    m.Groups["number"].Success ? $"SDCC{m.Groups["number"].Value}" : "SDCC", m.Groups["text"].Value, m.Groups["file"].Value, int.Parse(m.Groups["line"].Value)));
            else if (Linker().Match(line) is { Success: true } l)
            {
                bool missing = l.Groups["text"].Value.StartsWith("Undefined Global", StringComparison.Ordinal);
                found.Add(new(missing || l.Groups["kind"].Value == "Error" ? Severity.Error : Severity.Warning, "LINK", l.Groups["text"].Value));
            }
        }
        return found;
    }
}
