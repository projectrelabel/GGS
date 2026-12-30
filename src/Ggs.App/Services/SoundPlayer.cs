using Ggs.Core.Sound;

namespace Ggs.App.Services;

/// <summary>Plays music and effects while they are being made, without building the game.</summary>
public sealed class SoundPlayer(Func<ISoundStream?> open) : IDisposable
{
    /// <summary>A tenth of a second ahead: soon enough to feel instant, and enough to ride out a busy moment.</summary>
    private const int Ahead = 6;
    private ISoundStream? _out;
    private CancellationTokenSource? _stop;
    private Task _playing = Task.CompletedTask;
    private volatile int _position = -1;

    /// <summary>The frame being heard now, or -1 when nothing plays.</summary>
    public int Position => _position;
    public bool IsPlaying => _position >= 0;

    /// <returns>False if there is no sound output.</returns>
    public bool Play(PsgStream tune, int from = 0)
    {
        Stop();
        if (tune.Frames.IsEmpty) return true;
        if ((_out ??= open()) is not { } sound) return false;
        var stop = _stop = new();
        _position = from = Math.Clamp(from, 0, tune.Frames.Length - 1);
        _playing = Task.Run(async () =>
        {
            var synth = new PsgSynth();
            var sent = new Queue<int>();
            int next = from;
            while (!stop.IsCancellationRequested)
            {
                int waiting = sound.Waiting;
                while (sent.Count > Math.Max(1, waiting)) sent.Dequeue();
                if (sent.Count > 0) _position = sent.Peek();
                while (waiting < Ahead && next < tune.Frames.Length)
                {
                    sound.Add(synth.Render(tune.Frames[next]), 1);
                    sent.Enqueue(next);
                    waiting++;
                    if (++next == tune.Frames.Length && tune.LoopFrom is { } back) next = back;
                }
                if (next >= tune.Frames.Length && waiting == 0) break;
                try { await Task.Delay(8, stop.Token); } catch (OperationCanceledException) { return; }
            }
            if (!stop.IsCancellationRequested) _position = -1;
        });
        return true;
    }

    public void Stop()
    {
        _stop?.Cancel();
        _playing.Wait(); // it only ever waits for a few milliseconds
        _stop = null;
        _out?.Clear();
        _position = -1;
    }

    public void Dispose()
    {
        Stop();
        _out?.Dispose();
    }
}
