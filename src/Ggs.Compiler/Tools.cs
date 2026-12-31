using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Ggs.Core;

namespace Ggs.Compiler;

public sealed record ToolResult(int ExitCode, string Output);

public static class ProcessRunner
{
    public static async Task<ToolResult> RunAsync(string program, IEnumerable<string> arguments, string? folder, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = folder ?? "",
        };
        foreach (string a in arguments) start.ArgumentList.Add(a);
        // On Windows, SDCC's preprocessor looks for its other half on the PATH, so its own folder has to be there.
        if (Path.GetDirectoryName(program) is { Length: > 0 } home)
            start.Environment["PATH"] = home + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{program} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(cancel);
        var errors = process.StandardError.ReadToEndAsync(cancel);
        try { await process.WaitForExitAsync(cancel); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            process.WaitForExit(5000); // Windows keeps its files locked until it is gone
            throw;
        }
        return new(process.ExitCode, await output + await errors);
    }
}

/// <summary>A checked SDCC installation.</summary>
public sealed record Toolchain(string BinFolder)
{
    public const string SdccVersion = "4.6.0";

    private static string Exe(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;
    public string Sdcc => Path.Combine(BinFolder, Exe("sdcc"));
    public string Assembler => Path.Combine(BinFolder, Exe("sdasz80"));
    public string Archiver => Path.Combine(BinFolder, Exe("sdar"));

    /// <summary>Per-user folder for the toolchain and compiled support libraries.</summary>
    public static string DataFolder => Environment.GetEnvironmentVariable("GGS_DATA") is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "GGS");
    private static string ManagedFolder => Path.Combine(DataFolder, "toolchains", $"sdcc-{SdccVersion}");

    private static IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable("GGS_SDCC") is { Length: > 0 } set) { yield return set; yield return Path.Combine(set, "bin"); yield break; }
        yield return Path.Combine(ManagedFolder, "bin");
        foreach (string p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) yield return p.Trim('"');
        if (OperatingSystem.IsWindows())
            foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                yield return Path.Combine(Environment.GetFolderPath(root), "SDCC", "bin");
    }

    /// <summary>Finds SDCC and checks its version. The diagnostic explains what to do when it is missing or wrong.</summary>
    public static async Task<(Toolchain? Found, Diagnostic? Problem)> LocateAsync(CancellationToken cancel = default)
    {
        string? wrong = null;
        foreach (string folder in Candidates())
        {
            var candidate = new Toolchain(folder);
            if (!File.Exists(candidate.Sdcc)) continue;
            try
            {
                var result = await ProcessRunner.RunAsync(candidate.Sdcc, ["-v"], null, cancel);
                if (result.Output.Contains($" {SdccVersion} ")) return (candidate, null);
                wrong ??= $"{candidate.Sdcc} is a different version";
            }
            catch (Win32Exception e) { wrong ??= $"{candidate.Sdcc} could not be started ({e.Message})"; }
        }
        return (null, new(Severity.Error, "GGS200",
            wrong is null ? $"The C compiler SDCC {SdccVersion} is not installed." : $"GGS needs SDCC {SdccVersion}, but {wrong}.",
            Fix: "Run \"ggs toolchain install\"."));
    }

    private sealed record Download(string Url, string Sha256);
    private static Download? ForThisComputer() =>
        RuntimeInformation.OSArchitecture != Architecture.X64 ? null
        : OperatingSystem.IsWindows() ? new($"https://downloads.sourceforge.net/project/sdcc/sdcc-win64/{SdccVersion}/sdcc-{SdccVersion}-x64-setup.exe",
            "0a165e155a052fcf7c29ea703ee77d5a8eb578eba58279e79e885618dc4b2e1a")
        : OperatingSystem.IsLinux() ? new($"https://downloads.sourceforge.net/project/sdcc/sdcc-linux-amd64/{SdccVersion}/sdcc-{SdccVersion}-amd64-unknown-linux2.5.tar.bz2",
            "f6b929c62ed3082a26087885e0f1f9bf41878602ef1f57e40b11b4a01bf4f366")
        : null;

    public static async Task InstallAsync(IProgress<string> progress, CancellationToken cancel = default)
    {
        if (ForThisComputer() is not { } download)
            throw new PlatformNotSupportedException($"GGS cannot install SDCC on this computer. Install SDCC {SdccVersion} yourself and set GGS_SDCC to its folder.");
        Directory.CreateDirectory(DataFolder);
        string file = Path.Combine(DataFolder, OperatingSystem.IsWindows() ? "sdcc-setup.exe" : "sdcc.tar.bz2");
        try
        {
            progress.Report($"Downloading SDCC {SdccVersion} from SourceForge");
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) })
            await using (var from = await http.GetStreamAsync(download.Url, cancel))
            await using (var to = File.Create(file)) await from.CopyToAsync(to, cancel);

            progress.Report("Checking the download");
            string hash;
            await using (var check = File.OpenRead(file)) hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, cancel));
            if (hash != download.Sha256) throw new InvalidDataException("The downloaded file is not the one GGS expects, so it was not installed.");

            progress.Report("Installing");
            Directory.CreateDirectory(ManagedFolder);
            if (OperatingSystem.IsWindows())
            {
                // NSIS wants /D last and unquoted. Shell execution lets Windows ask for permission if the installer needs it.
                using var setup = Process.Start(new ProcessStartInfo(file, $"/S /D={ManagedFolder}") { UseShellExecute = true })
                    ?? throw new InvalidOperationException("The SDCC installer did not start.");
                await setup.WaitForExitAsync(cancel);
                if (setup.ExitCode != 0) throw new InvalidOperationException($"The SDCC installer stopped with code {setup.ExitCode}.");
            }
            else
            {
                var result = await ProcessRunner.RunAsync("tar", ["xjf", file, "-C", ManagedFolder, "--strip-components=1"], null, cancel);
                if (result.ExitCode != 0) throw new InvalidOperationException($"SDCC could not be unpacked: {result.Output}");
            }
        }
        finally { File.Delete(file); }
        var (found, problem) = await LocateAsync(cancel);
        if (found is null) throw new InvalidOperationException(problem!.Message);
        progress.Report($"Installed in {ManagedFolder}");
    }
}
