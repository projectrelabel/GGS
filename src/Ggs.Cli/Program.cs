using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

const string Usage = """
    GGS: make Game Gear and Master System games

      ggs build <project> [--target gg|sms|all] [--out <folder>]
      ggs export <project> [--target gg|sms|all] [--out <folder>]
      ggs check <project>
      ggs migrate <project>
      ggs shot <project> <picture.png> [--target gg|sms] [--frames <n>]
      ggs toolchain [status|install]
    """;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
var progress = new Lines();

try
{
    var (words, options) = Parse(args);
    switch (words)
    {
        case ["build", var folder]: return await Build(folder, options);
        case ["export", var folder]: return await Export(folder, options);
        case ["check", var folder]:
        {
            if (Open(folder) is not { } project) return 1;
            Print(Validator.Check(project), out bool failed);
            if (!failed) Console.WriteLine("No problems found.");
            return failed ? 1 : 0;
        }
        case ["migrate", var folder]: return Migrate(folder);
        case ["shot", var folder, var picture]: return await Shot(folder, picture, options);
        case ["toolchain"] or ["toolchain", "status"]:
        {
            var (found, problem) = await Toolchain.LocateAsync(stop.Token);
            Console.WriteLine(found is null ? problem : $"SDCC {Toolchain.SdccVersion}: {found.BinFolder}");
            Console.WriteLine($"Emulator helper: {EmulatorSession.FindHost() ?? "not found"}");
            return found is null ? 1 : 0;
        }
        case ["toolchain", "install"]: await Toolchain.InstallAsync(progress, stop.Token); return 0;
        case [] or ["help"]: Console.WriteLine(Usage); return 0;
        default: throw new ArgumentException("That command was not understood.");
    }
}
catch (ArgumentException e) { Console.Error.WriteLine($"{e.Message}\n\n{Usage}"); return 2; }
catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
catch (Exception e) when (e is ProjectException or EmulatorException or IOException or UnauthorizedAccessException or HttpRequestException
    or InvalidDataException or InvalidOperationException or PlatformNotSupportedException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static (string[] Words, Dictionary<string, string> Options) Parse(string[] args)
{
    var words = new List<string>();
    var options = new Dictionary<string, string>();
    for (int i = 0; i < args.Length; i++)
        if (args[i] is "--target" or "--out" or "--frames")
            options[args[i]] = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value.");
        else if (args[i] is "--help" or "-h") return ([], []);
        else if (args[i].StartsWith('-')) throw new ArgumentException($"There is no option {args[i]}.");
        else words.Add(args[i]);
    return ([.. words], options);
}

static Target[] Targets(Dictionary<string, string> options, Project project) => options.GetValueOrDefault("--target", "all") switch
{
    "all" => [.. project.Settings.Targets],
    "gg" => [Target.GameGear],
    "sms" => [Target.MasterSystem],
    var other => throw new ArgumentException($"\"{other}\" is not a console. Use gg, sms or all."),
};

static void Print(IEnumerable<Diagnostic> problems, out bool failed)
{
    failed = false;
    foreach (var p in problems)
    {
        failed |= p.Severity == Severity.Error;
        Console.Error.WriteLine(p);
    }
}

static Project? Open(string folder)
{
    var result = ProjectStore.Load(folder);
    Print(result.Diagnostics, out _);
    if (result.NeedsMigration) Console.Error.WriteLine("This project uses an older format. It still builds; run \"ggs migrate\" to update its files.");
    return result.Project;
}

static int Migrate(string folder)
{
    var result = ProjectStore.Load(folder);
    Print(result.Diagnostics, out _);
    if (result.Project is null) return 1;
    if (!result.NeedsMigration) { Console.WriteLine("The project is already up to date."); return 0; }
    string backup = ProjectStore.BackUp(folder, DateTime.Now);
    ProjectStore.Save(folder, result.Project);
    Console.WriteLine($"Updated. The old files are in {backup}");
    return 0;
}

async Task<(Project Project, BuildResult[] Results)?> Compile(string folder, Dictionary<string, string> options)
{
    if (Open(folder) is not { } project) return null;
    var (tools, problem) = await Toolchain.LocateAsync(stop.Token);
    if (tools is null) { Console.Error.WriteLine(problem); return null; }
    var results = new List<BuildResult>();
    foreach (var target in Targets(options, project))
    {
        var result = await new GameBuilder(tools).BuildAsync(project, target, Path.Combine(folder, ProjectStore.WorkFolder), progress, stop.Token);
        Print(result.Diagnostics, out _);
        results.Add(result);
    }
    return (project, [.. results]);
}

async Task<int> Build(string folder, Dictionary<string, string> options)
{
    if (await Compile(folder, options) is not var (project, results)) return 1;
    string output = options.GetValueOrDefault("--out") ?? Path.Combine(folder, ProjectStore.WorkFolder, "out");
    foreach (var result in results.Where(r => r.Succeeded))
    {
        string rom = Path.Combine(output, GameExport.FileName(project.Settings) + HardwareProfile.For(result.Target).Extension);
        ProjectStore.WriteAtomic(rom, result.Rom);
        Console.WriteLine($"\n{rom}\n{result.Report!.ToText()}");
    }
    return results.All(r => r.Succeeded) ? 0 : 1;
}

async Task<int> Export(string folder, Dictionary<string, string> options)
{
    if (await Compile(folder, options) is not var (project, results) || !results.All(r => r.Succeeded)) return 1;
    foreach (string file in GameExport.Write(project, results, options.GetValueOrDefault("--out") ?? Path.Combine(folder, "export"))) Console.WriteLine(file);
    return 0;
}

async Task<int> Shot(string folder, string picture, Dictionary<string, string> options)
{
    if (!int.TryParse(options.GetValueOrDefault("--frames", "60"), out int frames) || frames < 1) throw new ArgumentException("--frames needs a whole number.");
    if (await Compile(folder, options) is not var (_, results) || results is not [{ Rom: { } rom } first, ..]) return 1;
    await using var emulator = await EmulatorSession.StartAsync(rom, first.Target, stop.Token);
    await emulator.RunAsync(frames, stop.Token);
    var frame = await emulator.GetFrameAsync(stop.Token);
    ProjectStore.WriteAtomic(picture, PngImage.EncodeRgba(frame.Width, frame.Height, frame.Rgba));
    Console.WriteLine($"{picture}: {frame.Width}x{frame.Height} after {frames} frames");
    return 0;
}

/// <summary>Progress that prints in order; Progress&lt;T&gt; would post to other threads.</summary>
file sealed class Lines : IProgress<string>
{
    public void Report(string value) => Console.WriteLine(value);
}
