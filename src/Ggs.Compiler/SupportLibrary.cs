using System.Security.Cryptography;
using System.Text;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>
/// SMSlib, PSGlib and the start-up code, compiled once per user with the pinned compiler. The ready-made
/// library that devkitSMS ships was built with other options and makes the linker complain.
/// </summary>
public sealed record SupportLibrary(string Folder)
{
    public static string SourceFolder => Path.Combine(AppContext.BaseDirectory, "support");
    private static string SmsLib => Path.Combine(SourceFolder, "devkitSMS", "SMSlib");

    private static string PsgLib => Path.Combine(SourceFolder, "devkitSMS", "PSGlib");

    public string StartUp => Path.Combine(Folder, "crt0_sms.rel");
    public string Library(Target target) => Path.Combine(Folder, target == Target.GameGear ? "gg" : "sms", "SMSlib.lib");

    // From SMSlib's Makefile: these are built without the extra peephole rules.
    private static readonly HashSet<string> NoPeephole = ["SMSlib_zx7", "SMSlib_aPLib", "SMSlib_paddle"];
    // Not part of the library: included by other files, or optional variants that clash with them.
    private static readonly HashSet<string> Skip = ["SMSlib_common", "SMSlib_deprecated"];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<SupportLibrary> EnsureBuiltAsync(Toolchain tools, IProgress<string>? progress, CancellationToken cancel)
    {
        await Gate.WaitAsync(cancel);
        try
        {
            string folder = Path.Combine(Toolchain.DataFolder, "support", Fingerprint());
            var library = new SupportLibrary(folder);
            if (File.Exists(Path.Combine(folder, "complete"))) return library;

            progress?.Report("Preparing the SMSlib library (first build only)");
            // Built in a private folder, then moved into place, so two GGS processes cannot disturb each other.
            string work = $"{folder}.{Environment.ProcessId}.tmp";
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            foreach (string file in Directory.GetFiles(SmsLib).Concat(Directory.GetFiles(PsgLib))) File.Copy(file, Path.Combine(work, Path.GetFileName(file)));
            File.Copy(Path.Combine(SourceFolder, "devkitSMS", "crt0", "crt0_sms.s"), Path.Combine(work, "crt0_sms.s"));
            await Require(tools.Assembler, ["-g", "-o", "crt0_sms.rel", "crt0_sms.s"], work, cancel);

            var sources = Directory.GetFiles(work, "SMSlib*.c").Select(f => Path.GetFileNameWithoutExtension(f)!)
                .Where(n => !Skip.Contains(n)).Order(StringComparer.Ordinal).ToArray();
            // PSGlib is the same for both consoles.
            var player = Directory.GetFiles(work, "PSG*.c").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal).ToArray();
            var jobs = from target in new[] { "gg", "sms" } from name in sources select (target, name);
            foreach (string target in new[] { "gg", "sms" }) Directory.CreateDirectory(Path.Combine(work, target));
            await Parallel.ForEachAsync(jobs, cancel, async (job, token) =>
            {
                List<string> args = ["-c", "-mz80", "--max-allocs-per-node", "100000"];
                if (!NoPeephole.Contains(job.name)) args.AddRange(["--peep-file", "peep-rules.txt"]);
                if (job.target == "gg") args.Add("-DTARGET_GG");
                await Require(tools.Sdcc, [.. args, $"{job.name}.c", "-o", $"{job.target}/{job.name}.rel"], work, token);
            });
            // Its hot parts are assembly already, so the slowest optimiser setting would only cost time.
            await Parallel.ForEachAsync(player, cancel, async (name, token) =>
                await Require(tools.Sdcc, ["-c", "-mz80", "--max-allocs-per-node", "10000", $"{name}.c", "-o", $"{name}.rel"], work, token));
            foreach (string target in new[] { "gg", "sms" })
                await Require(tools.Archiver, ["-rc", $"{target}/SMSlib.lib", .. player.Select(p => $"{p}.rel"), .. sources.Select(s => $"{target}/{s}.rel")], work, cancel);
            await File.WriteAllTextAsync(Path.Combine(work, "complete"), "", cancel);
            try { Directory.Move(work, folder); }
            catch (IOException) when (File.Exists(Path.Combine(folder, "complete"))) { Directory.Delete(work, true); }
            return library;
        }
        finally { Gate.Release(); }
    }

    private static async Task Require(string program, IEnumerable<string> args, string folder, CancellationToken cancel)
    {
        var result = await ProcessRunner.RunAsync(program, args, folder, cancel);
        if (result.ExitCode != 0)
            throw new ProjectException(new(Severity.Error, "GGS201", $"The support library could not be built: {result.Output.Trim()}"));
    }

    private static string Fingerprint()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"4|{Toolchain.SdccVersion}"));
        foreach (string file in Directory.GetFiles(Path.Combine(SourceFolder, "devkitSMS"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(file)));
            hash.AppendData(File.ReadAllBytes(file));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }
}
