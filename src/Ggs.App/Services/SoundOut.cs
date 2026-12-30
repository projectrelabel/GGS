using Silk.NET.OpenAL;

namespace Ggs.App.Services;

/// <summary>Somewhere to send sound. Each piece is played after the one before it.</summary>
public interface ISoundStream : IDisposable
{
    /// <summary>Pieces that have not been heard to the end yet.</summary>
    int Waiting { get; }
    /// <param name="channels">1 or 2. With 2, left and right take turns.</param>
    void Add(ReadOnlySpan<short> samples, int channels);
    /// <summary>Falls silent at once.</summary>
    void Clear();
}

/// <summary>The computer's own sound output, through OpenAL Soft. Opened the first time something plays.</summary>
public static unsafe class SoundOut
{
    private const int Rate = 44100;
    private static readonly Lock Gate = new();
    private static AL? _al;
    private static bool _tried;

    /// <summary>Null when this computer has no sound output that works. Asking again tries again, because headphones come and go.</summary>
    public static ISoundStream? Open()
    {
        lock (Gate)
        {
            if (_al is null && !_tried) _al = Connect();
            // Loading the library is slow when it is missing, so that is only tried once.
            return _al is null ? null : new Stream(_al);
        }
    }

    private static AL? Connect()
    {
        try
        {
            var alc = ALContext.GetApi(soft: true);
            var device = alc.OpenDevice("");
            if (device is null) return null;
            var context = alc.CreateContext(device, null);
            if (context is null || !alc.MakeContextCurrent(context)) { alc.CloseDevice(device); return null; }
            return AL.GetApi(soft: true);
        }
        catch (Exception e) when (e is DllNotFoundException or FileNotFoundException or EntryPointNotFoundException or BadImageFormatException or Silk.NET.Core.Loader.SymbolLoadingException)
        {
            _tried = true;
            return null;
        }
    }

    private sealed class Stream(AL al) : ISoundStream
    {
        private readonly uint _source = al.GenSource();
        private readonly Stack<uint> _free = [];
        private int _queued;
        private bool _gone;

        public int Waiting { get { lock (Gate) { Collect(); return _queued; } } }

        private void Collect()
        {
            if (_gone) return;
            al.GetSourceProperty(_source, GetSourceInteger.BuffersProcessed, out int done);
            for (; done > 0; done--, _queued--)
            {
                uint buffer;
                al.SourceUnqueueBuffers(_source, 1, &buffer);
                _free.Push(buffer);
            }
        }

        public void Add(ReadOnlySpan<short> samples, int channels)
        {
            lock (Gate)
            {
                if (_gone || samples.IsEmpty) return;
                Collect();
                uint buffer = _free.Count > 0 ? _free.Pop() : al.GenBuffer();
                fixed (short* data = samples) al.BufferData(buffer, channels == 2 ? BufferFormat.Stereo16 : BufferFormat.Mono16, data, samples.Length * sizeof(short), Rate);
                al.SourceQueueBuffers(_source, 1, &buffer);
                _queued++;
                al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
                if (state != (int)SourceState.Playing) al.SourcePlay(_source);
            }
        }

        public void Clear()
        {
            lock (Gate)
            {
                if (_gone) return;
                al.SourceStop(_source); // everything queued now counts as finished
                Collect();
            }
        }

        public void Dispose()
        {
            lock (Gate)
            {
                if (_gone) return;
                Clear();
                _gone = true;
                al.DeleteSource(_source);
                foreach (uint buffer in _free) al.DeleteBuffer(buffer);
            }
        }
    }
}
