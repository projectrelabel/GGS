using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using Ggs.App.Services;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.App.Models;

/// <summary>A place the game can be told to stop: one rule of an event, or a function in a script.</summary>
public sealed record StopPoint(string Name, string Symbol)
{
    public static ImmutableArray<StopPoint> In(Project project) =>
    [
        .. project.Events.SelectMany(e => e.Value.Rules.Select((r, i) => new StopPoint($"{e.Value.Name}, rule {i + 1}: when {EventCatalogue.Describe(r.When)}", "_" + EventCode.RuleName(e.Key, i)))),
        .. EventCatalogue.FunctionsIn(project).Select(f => new StopPoint($"{f} in a script", "_" + f)),
    ];
}

/// <summary>What the running game holds, for the panel that looks inside it.</summary>
/// <param name="Load">How much of the time for the last frame the game used, in percent.</param>
public sealed record Inside(string Room, int X, int Y, ImmutableArray<byte> Variables, int Load);

/// <summary>Runs the emulator at the console's own speed, away from the user interface thread.</summary>
public sealed class PlaySession(EmulatorSession emulator, BuildResult build, Project project, ISoundStream? sound = null, string? saveFile = null) : IAsyncDisposable
{
    private const double FramesPerSecond = 59.9227;
    private const int MostSoundWaiting = 8;
    /// <summary>In frames. A game that is busy for a frame or two, such as while saving, would miss a shorter one.</summary>
    private const int ShortestTap = 3;
    public const int FastTimes = 4;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<Func<CancellationToken, Task>> _requests = [];
    private readonly ImmutableArray<string> _rooms = [.. project.Rooms.Values.Select(r => r.Name)];
    private Task _loop = Task.CompletedTask;
    private byte[] _saved = [];
    private readonly ConcurrentQueue<Keys> _keys = [];
    private volatile bool _paused, _step;

    public Target Target => build.Target;
    public string Title => $"{project.Settings.Name} on {HardwareProfile.For(Target).DisplayName}";
    public ImmutableArray<Variable> Variables => project.Variables;
    public ImmutableArray<StopPoint> StopPoints { get; } = [.. StopPoint.In(project).Where(p => build.Symbols.ContainsKey(p.Symbol))];
    /// <summary>These are all raised on a background thread.</summary>
    public event Action<Frame>? FrameReady;
    public event Action<Inside>? Looked;
    /// <summary>Stopped at a stop point, before it runs. The session is frozen until it is told to go on.</summary>
    public event Action<StopPoint>? Stopped;
    public event Action<string>? Failed;

    /// <summary>Every change is kept and reaches the game, so a tap shorter than a frame is not lost.</summary>
    public void Hold(Keys keys) => _keys.Enqueue(keys);
    public bool Frozen { get => _paused; set { _paused = value; if (value) sound?.Clear(); } }
    public bool Muted { get; set { field = value; if (value) sound?.Clear(); } }
    /// <summary>Runs several times as fast, without sound.</summary>
    public bool Fast { get => _fast; set { _fast = value; if (value) sound?.Clear(); } }
    private volatile bool _fast;
    /// <summary>Keeps this moment of the game, in place of the last one that was kept.</summary>
    public void KeepMoment() => _requests.Enqueue(async cancel => _moment = await emulator.KeepMomentAsync(cancel));
    /// <summary>Goes back to the moment that was kept. A frozen game stays frozen there.</summary>
    public void ReturnToMoment() => _requests.Enqueue(async cancel =>
    {
        if (_moment is null) return;
        await emulator.ReturnToAsync(_moment, cancel);
        sound?.Clear();
        if (_paused) _step = true; // one frame, to see it
    });
    private byte[]? _moment;
    /// <summary>Runs one more frame, then stays frozen.</summary>
    public void Step() { _paused = true; _step = true; }
    public void Reset() => _requests.Enqueue(async cancel =>
    {
        // Switching off and on: the cartridge keeps its saved game.
        byte[] saved = await emulator.ReadSaveAsync(cancel);
        await emulator.ResetAsync(cancel);
        await emulator.RestoreSaveAsync(saved, cancel);
    });
    public void StopAt(IEnumerable<StopPoint> points)
    {
        int[] addresses = [.. points.Select(p => build.Symbols[p.Symbol])];
        _requests.Enqueue(cancel => emulator.BreakAtAsync(addresses, cancel));
    }
    public void SetVariable(int index, byte value) => _requests.Enqueue(cancel => emulator.WriteRamAsync(build.Symbols["_ggs_vars"] + index, value, cancel));
    public void Start() => _loop = Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        var cancel = _stop.Token;
        var clock = Stopwatch.StartNew();
        double due = 0;
        int sinceSave = 0, sinceKeys = ShortestTap;
        try
        {
            if (project.Saves && saveFile is not null && File.Exists(saveFile)) await emulator.RestoreSaveAsync(_saved = await File.ReadAllBytesAsync(saveFile, cancel), cancel);
            while (!cancel.IsCancellationRequested)
            {
                bool asked = false;
                while (_requests.TryDequeue(out var request)) { await request(cancel); asked = true; }
                if (_paused)
                {
                    // While frozen only the latest keys matter.
                    Keys? latest = null;
                    while (_keys.TryDequeue(out var later)) latest = later;
                    if (latest is { } last) await emulator.HoldAsync(last, cancel);
                }
                if (_paused && !_step)
                {
                    if (asked) await LookAsync(cancel);
                    await Task.Delay(30, cancel);
                    due = clock.Elapsed.TotalSeconds;
                    continue;
                }
                // After a stall, run a few frames to catch up but never race to make up a long one.
                double now = clock.Elapsed.TotalSeconds;
                if (now - due > 0.25) due = now;
                int frames = 0, times = _fast ? FastTimes : 1;
                while (due <= now && frames < 4 * times) { due += 1 / FramesPerSecond; frames += times; } // still one picture for each
                if (_step) (frames, _step) = (1, false);
                if (frames > 0)
                {
                    if ((sinceKeys += frames) >= ShortestTap && _keys.TryDequeue(out var keys)) { await emulator.HoldAsync(keys, cancel); sinceKeys = 0; }
                    int? at = await emulator.RunAsync(frames, cancel);
                    if (at is not null) Frozen = true;
                    FrameReady?.Invoke(await emulator.GetFrameAsync(cancel));
                    var heard = await emulator.GetSoundAsync(cancel);
                    // When the computer's clock runs behind the console's, sound would pile up and lag.
                    if (sound is not null && !Muted && !_paused && !_fast && sound.Waiting < MostSoundWaiting) sound.Add(heard, 2);
                    await LookAsync(cancel);
                    if (at is not null && StopPoints.FirstOrDefault(p => build.Symbols[p.Symbol] == at) is { } point) Stopped?.Invoke(point);
                    if (project.Saves && (sinceSave += frames) >= 30) { sinceSave = 0; await KeepSaveAsync(cancel); }
                }
                double wait = due - clock.Elapsed.TotalSeconds;
                if (wait > 0.001) await Task.Delay(TimeSpan.FromSeconds(wait), cancel);
            }
        }
        catch (OperationCanceledException) { }
        catch (EmulatorException e) { Failed?.Invoke(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Failed?.Invoke($"The saved game could not be kept: {e.Message}"); }
    }

    private async Task LookAsync(CancellationToken cancel)
    {
        if (Looked is null) return;
        var state = await emulator.ReadRamAsync(build.Symbols["_ggs_state"], 11, cancel);
        byte[] values = project.Variables.IsEmpty ? [] : await emulator.ReadRamAsync(build.Symbols["_ggs_vars"], project.Variables.Length, cancel);
        Looked.Invoke(new(_rooms.ElementAtOrDefault(state[1]) ?? "", state[2] + 256 * state[9], state[3], [.. values], SpeedCheck.Percent(state[10])));
    }

    private async Task KeepSaveAsync(CancellationToken cancel)
    {
        if (saveFile is null) return;
        byte[] now = await emulator.ReadSaveAsync(cancel);
        if (now.AsSpan().SequenceEqual(_saved)) return;
        // Kept a moment later than the game wrote it, so a half-written save is replaced by the next look.
        ProjectStore.WriteAtomic(saveFile, _saved = now);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        if (project.Saves)
            try { using var limit = new CancellationTokenSource(2000); await KeepSaveAsync(limit.Token); }
            catch (Exception e) when (e is EmulatorException or OperationCanceledException or IOException or UnauthorizedAccessException) { }
        await emulator.DisposeAsync();
        sound?.Dispose();
        _stop.Dispose();
    }
}
