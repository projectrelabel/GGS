using System.Diagnostics;
using System.Globalization;
using System.Text;
using Ggs.Core;

namespace Ggs.Emulation;

/// <summary>Values match the emulator's own key bits. Start is Pause on a Master System.</summary>
[Flags]
public enum Keys { None = 0, Up = 1, Down = 2, Left = 4, Right = 8, One = 0x10, Two = 0x20, Start = 0x80 }

public sealed record Frame(int Width, int Height, byte[] Rgba)
{
    public Rgb this[int x, int y] => new(Rgba[(y * Width + x) * 4], Rgba[(y * Width + x) * 4 + 1], Rgba[(y * Width + x) * 4 + 2]);
}

public sealed class EmulatorException(string message) : Exception(message);

/// <summary>One running copy of the ggs-emuhost helper. A crash there surfaces here as an EmulatorException.</summary>
public sealed class EmulatorSession : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private readonly Process _process;
    private readonly Stream _in, _out;
    private readonly SemaphoreSlim _turn = new(1, 1);

    private EmulatorSession(Process process)
    {
        _process = process;
        _in = process.StandardInput.BaseStream;
        _out = new BufferedStream(process.StandardOutput.BaseStream, 1 << 16);
    }

    /// <summary>GGS_EMUHOST, then beside the app, then this repository's build folder.</summary>
    public static string? FindHost()
    {
        string name = OperatingSystem.IsWindows() ? "ggs-emuhost.exe" : "ggs-emuhost";
        if (Environment.GetEnvironmentVariable("GGS_EMUHOST") is { Length: > 0 } set) return File.Exists(set) ? set : null;
        string beside = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(beside)) return beside;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string built = Path.Combine(folder.FullName, "native", "emuhost", "build", "bin", name);
            if (File.Exists(built)) return built;
        }
        return null;
    }

    public static async Task<EmulatorSession> StartAsync(byte[] rom, Target target, CancellationToken cancel = default)
    {
        string host = FindHost() ?? throw new EmulatorException("The emulator helper (ggs-emuhost) is missing. See README.md for how to build it.");
        var process = Process.Start(new ProcessStartInfo(host)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        }) ?? throw new EmulatorException("The emulator helper did not start.");
        var session = new EmulatorSession(process);
        try
        {
            if (await session.SendAsync("hello", null, cancel) is not ("ok ggs-emuhost 4", _)) throw new EmulatorException("The emulator helper is a different version.");
            await session.SendAsync($"rom {HardwareProfile.For(target).Extension[1..]} {rom.Length}", rom, cancel);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    public Task HoldAsync(Keys keys, CancellationToken cancel = default) => SendAsync($"keys {(int)keys:x}", null, cancel);
    /// <returns>The address of the breakpoint it stopped at, with its bank in front if it is in one, or null if it ran every frame.</returns>
    public async Task<int?> RunAsync(int frames, CancellationToken cancel = default) =>
        (await SendAsync($"run {frames}", null, cancel)).Reply is var reply && reply.StartsWith("ok break ", StringComparison.Ordinal)
            ? int.Parse(reply.AsSpan(9), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) : null;
    public Task BreakAtAsync(IEnumerable<int> addresses, CancellationToken cancel = default) => SendAsync(string.Join(' ', ["break", .. addresses.Select(a => a.ToString("x", CultureInfo.InvariantCulture))]), null, cancel);
    public Task WriteRamAsync(int address, byte value, CancellationToken cancel = default) => SendAsync($"write {address:x} {value:x}", null, cancel);
    /// <summary>The cartridge's save memory.</summary>
    public async Task<byte[]> ReadSaveAsync(CancellationToken cancel = default) => (await SendAsync("saved", null, cancel)).Data;
    public Task RestoreSaveAsync(byte[] saved, CancellationToken cancel = default) => SendAsync($"restore {saved.Length}", saved, cancel);
    /// <summary>Everything the console holds at this moment.</summary>
    public async Task<byte[]> KeepMomentAsync(CancellationToken cancel = default) => (await SendAsync("moment", null, cancel)).Data;
    /// <summary>Goes back to a moment of the same ROM. The keys that are held stay held, and the picture is the old one until a frame is run.</summary>
    public Task ReturnToAsync(byte[] moment, CancellationToken cancel = default) => SendAsync($"return {moment.Length}", moment, cancel);
    /// <summary>What was heard since the last call, left and right in turn at 44100 Hz. At most the last second.</summary>
    public async Task<short[]> GetSoundAsync(CancellationToken cancel = default) =>
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>((await SendAsync("sound", null, cancel)).Data).ToArray();
    public Task ResetAsync(CancellationToken cancel = default) => SendAsync("reset", null, cancel);
    public async Task<byte[]> ReadRamAsync(int address, int count, CancellationToken cancel = default) =>
        (await SendAsync($"read {address:x} {count}", null, cancel)).Data;

    public async Task<Frame> GetFrameAsync(CancellationToken cancel = default)
    {
        var (reply, data) = await SendAsync("frame", null, cancel);
        var parts = reply.Split(' ');
        return new(int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture), data);
    }

    /// <summary>Holds keys for some frames, then lets go for one.</summary>
    public async Task PressAsync(Keys keys, int frames, CancellationToken cancel = default)
    {
        await HoldAsync(keys, cancel);
        await RunAsync(frames, cancel);
        await HoldAsync(Keys.None, cancel);
        await RunAsync(1, cancel);
    }

    private async Task<(string Reply, byte[] Data)> SendAsync(string command, byte[]? payload, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Patience);
        try
        {
            await _in.WriteAsync(Encoding.ASCII.GetBytes(command + "\n"), limit.Token);
            if (payload is not null) await _in.WriteAsync(payload, limit.Token);
            await _in.FlushAsync(limit.Token);
            string reply = await ReadLineAsync(limit.Token);
            byte[] data = [];
            if (reply.StartsWith("data ", StringComparison.Ordinal) || reply.StartsWith("frame ", StringComparison.Ordinal))
            {
                data = new byte[int.Parse(reply.AsSpan(reply.LastIndexOf(' ') + 1), CultureInfo.InvariantCulture)];
                await _out.ReadExactlyAsync(data, limit.Token);
            }
            else if (!reply.StartsWith("ok", StringComparison.Ordinal)) throw new EmulatorException($"The emulator reported: {reply}");
            return (reply, data);
        }
        catch (Exception e) when (e is IOException or EndOfStreamException) { throw new EmulatorException("The emulator stopped unexpectedly."); }
        catch (OperationCanceledException)
        {
            // A half-finished exchange leaves the pipe out of step, so this session cannot be used again.
            Kill();
            if (cancel.IsCancellationRequested) throw;
            throw new EmulatorException("The emulator stopped responding.");
        }
        finally { _turn.Release(); }
    }

    private async Task<string> ReadLineAsync(CancellationToken cancel)
    {
        var line = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            await _out.ReadExactlyAsync(one, cancel);
            if (one[0] == '\n') return line.ToString().TrimEnd('\r');
            line.Append((char)one[0]);
        }
    }

    private void Kill()
    {
        try { _process.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    public async ValueTask DisposeAsync()
    {
        try { _in.Close(); } catch (IOException) { }
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await _process.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { Kill(); }
        _process.Dispose();
    }
}
