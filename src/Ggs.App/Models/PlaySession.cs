using System.Diagnostics;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.App.Models;

/// <summary>Runs the emulator at the console's own speed, away from the user interface thread.</summary>
public sealed class PlaySession(EmulatorSession emulator, Target target, string name) : IAsyncDisposable
{
    private const double FramesPerSecond = 59.9227;
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private volatile int _keys;
    private volatile bool _paused, _reset;

    public Target Target => target;
    public string Title => $"{name} on {HardwareProfile.For(target).DisplayName}";
    /// <summary>Both are raised on a background thread.</summary>
    public event Action<Frame>? FrameReady;
    public event Action<string>? Failed;

    public void Hold(Keys keys) => _keys = (int)keys;
    public bool Paused { get => _paused; set => _paused = value; }
    public void Reset() => _reset = true;
    public void Start() => _loop = Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        var cancel = _stop.Token;
        var clock = Stopwatch.StartNew();
        double due = 0;
        int sent = 0;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                if (_paused)
                {
                    await Task.Delay(30, cancel);
                    due = clock.Elapsed.TotalSeconds;
                    continue;
                }
                if (_reset) { _reset = false; await emulator.ResetAsync(cancel); }
                if (_keys is var keys && keys != sent) { await emulator.HoldAsync((Keys)keys, cancel); sent = keys; }
                // After a stall, run a few frames to catch up but never race to make up a long one.
                double now = clock.Elapsed.TotalSeconds;
                if (now - due > 0.25) due = now;
                int frames = 0;
                while (due <= now && frames < 4) { due += 1 / FramesPerSecond; frames++; }
                if (frames > 0)
                {
                    await emulator.RunAsync(frames, cancel);
                    FrameReady?.Invoke(await emulator.GetFrameAsync(cancel));
                }
                double wait = due - clock.Elapsed.TotalSeconds;
                if (wait > 0.001) await Task.Delay(TimeSpan.FromSeconds(wait), cancel);
            }
        }
        catch (OperationCanceledException) { }
        catch (EmulatorException e) { Failed?.Invoke(e.Message); }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        await emulator.DisposeAsync();
        _stop.Dispose();
    }
}
