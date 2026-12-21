namespace Relay;

// Android can silence the second AudioRecord client. A single physical capture also avoids
// running a second resampler on the desktop. Each route still owns its own queue and codec.
public sealed class SharedCapture(IAudioBackend backend) : IAudioBackend
{
    readonly Lock gate = new();
    readonly Dictionary<string, Source> sources = new();

    sealed class Source
    {
        public volatile Tap[] Taps = [];
        public IDisposable? Handle;
        public bool Write(ReadOnlySpan<short> block)
        {
            // The callback is lock-free. A lagging receiver can only overrun its own ring.
            foreach (var tap in Taps) tap.Ring.Write(block);
            return true;
        }
        public void Failed(string message)
        {
            foreach (var tap in Taps) tap.Fail(message);
        }
    }

    sealed class Tap(SharedCapture parent, string id, AudioRing ring, Action<string> fail) : IDisposable
    {
        public AudioRing Ring => ring;
        public Action<string> Fail => fail;
        int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed,1) != 0) return;
            lock (parent.gate)
            {
                if (!parent.sources.TryGetValue(id, out var source)) return;
                source.Taps = source.Taps.Where(t => t != this).ToArray();
                if (source.Taps.Length != 0) return;
                parent.sources.Remove(id);
                source.Handle?.Dispose();
            }
        }
    }

    public IReadOnlyList<Device> Devices() => backend.Devices();

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
    {
        if (!capture || id == "virtual") return backend.Open(capture,id,peer,ring,fail);
        var tap = new Tap(this,id,ring,fail);
        lock (gate)
        {
            if (!sources.TryGetValue(id, out var source))
            {
                source = new Source { Taps = [tap] };
                source.Handle = backend.Open(true,id,"共享输入",new AudioRing(source.Write),source.Failed);
                sources[id] = source;
            }
            else source.Taps = [..source.Taps,tap];
        }
        return tap;
    }
}
