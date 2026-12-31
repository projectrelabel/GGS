using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.Tests;

internal static class Support
{
    public static string Repository { get; } = FindRepository();
    /// <summary>Compiling the engine takes many seconds, and most tests need the same one.</summary>
    public static string CompileCache { get; } = Path.Combine(Path.GetTempPath(), "ggs-test-cache");
    public static string Sample(string name) => Path.Combine(Repository, "samples", name);

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "global.json"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("The tests must run inside the repository.");
    }

    public static Project LoadSample(string name)
    {
        var result = ProjectStore.Load(Sample(name));
        Assert.Empty(result.Diagnostics);
        return result.Project!;
    }

    /// <summary>Skips when SDCC is missing, unless GGS_REQUIRE_TOOLS says that must count as a failure.</summary>
    public static async Task<Toolchain> RequireToolsAsync()
    {
        var (tools, problem) = await Toolchain.LocateAsync();
        if (tools is null) Missing(problem!.ToString());
        return tools!;
    }

    public static void RequireEmulator() { if (EmulatorSession.FindHost() is null) Missing("ggs-emuhost is not built."); }

    private static void Missing(string why)
    {
        if (Environment.GetEnvironmentVariable("GGS_REQUIRE_TOOLS") == "1") Assert.Fail(why);
        Assert.Skip(why);
    }

    public static ImmutableArray<byte> Pixels(params string[] rows) => [.. string.Concat(rows).Select(c => Convert.ToByte(c.ToString(), 16))];
}

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("ggs test ").FullName; // the space is deliberate
    public void Dispose() => Directory.Delete(Path, true);
}
