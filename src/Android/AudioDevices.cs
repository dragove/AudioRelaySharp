using Android.Content;
using Android.Media;
using Android.Media.Projection;
using Android.Media.Audiofx;
using Encoding = Android.Media.Encoding;
using AudioSource = Android.Media.AudioSource;

namespace Relay;

internal sealed class AndroidAudio(Context context, Profile profile) : IAudioBackend
{
    internal volatile MediaProjection? Projection;
    readonly Lock gate = new();
    int players;
    readonly Focus listener = new();
    AudioFocusRequestClass? request;
    Config Options => profile.Read;
    AudioManager Manager => (AudioManager)context.GetSystemService(Context.AudioService)!;

    sealed class Focus : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
    {
        internal volatile int Level = 100;
        public void OnAudioFocusChange(AudioFocus change) => Level = change switch
        {
            AudioFocus.LossTransientCanDuck => 20,
            AudioFocus.Loss or AudioFocus.LossTransient => 0,
            _ => 100
        };
    }

    void StartPlayer(AudioAttributes attributes)
    {
        lock (gate)
        {
            if (players == 0 && Options.AudioFocus)
            {
                using var builder = new AudioFocusRequestClass.Builder(AudioFocus.Gain);
                request = builder.SetAudioAttributes(attributes)!.SetOnAudioFocusChangeListener(listener)!.Build()!;
                listener.Level = 100;
                if (Manager.RequestAudioFocus(request) != AudioFocusRequest.Granted)
                {
                    request.Dispose();
                    request = null;
                    throw new InvalidOperationException("未获得音频焦点，请关闭其他播放器后重试");
                }
            }
            players++;
        }
    }

    public void ResumeFocus()
    {
        lock (gate)
            if (request != null && Manager.RequestAudioFocus(request) == AudioFocusRequest.Granted) listener.Level = 100;
    }

    void StopPlayer()
    {
        lock (gate)
        {
            if (--players > 0 || request == null) return;
            Manager.AbandonAudioFocusRequest(request);
            request.Dispose();
            request = null;
            listener.Level = 100;
        }
    }

    public IReadOnlyList<Device> Devices()
    {
        List<Device> result = [new("mic","默认麦克风",true),new("default","默认扬声器",false)];
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) result.Add(new("monitor","应用播放声音 · 系统授权",true));
        foreach (var d in Manager.GetDevices(GetDevicesTargets.All) ?? [])
        {
            string label = d.ProductNameFormatted + " · " + d.Type;
            if (d.IsSink) result.Add(new("out:" + d.Id, label, false));
            if (d.IsSource) result.Add(new("in:" + d.Id, label, true));
        }
        return result;
    }

    public IDisposable Open(bool capture, string id, string peer, AudioRing ring, Action<string> fail)
    {
        var device = id.Contains(':') ? Manager.GetDevices(capture ? GetDevicesTargets.Inputs : GetDevicesTargets.Outputs)!
            .FirstOrDefault(d => d.Id.ToString() == id.Split(':')[1]) ?? throw new IOException("音频设备已断开") : null;
        return new AndroidWorker(this,capture,id,ring,device,fail);
    }

    sealed class AndroidWorker : IDisposable
    {
        readonly Thread thread;
        volatile bool stop;
        public AndroidWorker(AndroidAudio backend, bool capture, string id, AudioRing ring, AudioDeviceInfo? device, Action<string> fail)
        {
            thread = new Thread(() =>
            {
                try
                {
                    Android.OS.Process.SetThreadPriority(Android.OS.ThreadPriority.Audio);
                    if (capture) Record(backend,id,ring,device);
                    else Play(backend,ring,device);
                }
                catch (Exception ex) { if (!stop) fail("Android 音频 · " + ex.Message); }
            }) { IsBackground=true, Name = capture ? "ARS AudioRecord" : "ARS AudioTrack" };
            thread.Start();
        }

        void Record(AndroidAudio backend,string id,AudioRing ring,AudioDeviceInfo? device)
        {
            bool stereo = id == "monitor";
            var channels = stereo ? ChannelIn.Stereo : ChannelIn.Mono;
            using var format = new AudioFormat.Builder()!.SetEncoding(Encoding.Pcm16bit)!.SetSampleRate(Audio.Rate)!
                .SetChannelMask((ChannelOut)channels)!.Build();
            using var builder = new AudioRecord.Builder();
            builder.SetAudioFormat(format!);
            builder.SetBufferSizeInBytes(Math.Max(Audio.Bytes*3,AudioRecord.GetMinBufferSize(Audio.Rate,channels,Encoding.Pcm16bit)));
            if (stereo && OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                var projection = backend.Projection ?? throw new InvalidOperationException("需要重新授权应用音频");
                using var config = new AudioPlaybackCaptureConfiguration.Builder(projection)
                    .ExcludeUid(Android.OS.Process.MyUid())!
                    .AddMatchingUsage(AudioUsageKind.Media)!.AddMatchingUsage(AudioUsageKind.Game)!
                    .AddMatchingUsage(AudioUsageKind.Unknown)!.Build();
                builder.SetAudioPlaybackCaptureConfig(config!);
            }
            else builder.SetAudioSource(backend.Options.VoiceProcessing ? AudioSource.VoiceCommunication : AudioSource.Mic);
            using var source = builder.Build() ?? throw new IOException("无法打开麦克风");
            if (device != null && !source.SetPreferredDevice(device)) throw new IOException("输入设备不可用");
            bool voice = !stereo && backend.Options.VoiceProcessing;
            using var canceller = voice && AcousticEchoCanceler.IsAvailable ? AcousticEchoCanceler.Create(source.AudioSessionId) : null;
            using var suppressor = voice && NoiseSuppressor.IsAvailable ? NoiseSuppressor.Create(source.AudioSessionId) : null;
            canceller?.SetEnabled(true);
            suppressor?.SetEnabled(true);
            var raw = new short[stereo ? Audio.Samples : Audio.Frames];
            var samples = new short[Audio.Samples];
            source.StartRecording();
            try
            {
                while (!stop)
                {
                    int n = source.Read(raw,0,raw.Length,0);
                    if (n < 0) throw new IOException("录音中断 " + n);
                    if (n == 0) { Thread.Sleep(1); continue; }
                    if (stereo) ring.Write(raw.AsSpan(0,n & ~1));
                    else
                    {
                        for (int i=0;i<n;i++) samples[i*2]=samples[i*2+1]=raw[i];
                        ring.Write(samples.AsSpan(0,n*2));
                    }
                }
            }
            finally { source.Stop(); source.Release(); }
        }

        void Play(AndroidAudio backend, AudioRing ring, AudioDeviceInfo? device)
        {
            using var fmt = new AudioFormat.Builder()!.SetSampleRate(Audio.Rate)!.SetEncoding(Encoding.Pcm16bit)!
                .SetChannelMask(ChannelOut.Stereo)!.Build();
            using var attributes = new AudioAttributes.Builder()!.SetContentType(AudioContentType.Music)!
                .SetUsage(AudioUsageKind.Media)!.Build();
            int min = AudioTrack.GetMinBufferSize(Audio.Rate,ChannelOut.Stereo,Encoding.Pcm16bit);
            using var track = new AudioTrack.Builder()!.SetAudioFormat(fmt!)!.SetAudioAttributes(attributes!)!
                .SetTransferMode(AudioTrackMode.Stream)!.SetPerformanceMode(backend.Options.LowLatency ? AudioTrackPerformanceMode.LowLatency : AudioTrackPerformanceMode.None)!
                .SetBufferSizeInBytes(Math.Max(min,Audio.Bytes*(backend.Options.LowLatency ? 3 : 8)))!.Build()!;
            if (device != null && !track.SetPreferredDevice(device)) throw new IOException("输出设备不可用");
            bool fast = backend.Options.LowLatency;
            int burst = int.TryParse(backend.Manager.GetProperty(AudioManager.PropertyOutputFramesPerBuffer),out int quantum)
                ? Math.Clamp(quantum,96,4096) : Math.Clamp(min / 16,Audio.Frames,2048);
            int capacity = track.BufferCapacityInFrames;
            if (fast)
            {
                // Large, mixer-backed outputs can drain two quanta on wakeup.
                // Leave an extra one for those devices only.
                int requested = Math.Min(capacity,Math.Max(Audio.Frames*2,burst*(burst >= 768 ? 3 : 2)));
                track.SetBufferSizeInFrames(requested);
                if (OperatingSystem.IsAndroidVersionAtLeast(31))
                    track.SetStartThresholdInFrames(Math.Min(track.BufferSizeInFrames,requested));
            }
            int blockFrames = Math.Min(Math.Max(Audio.Frames, burst), Math.Max(1, track.BufferSizeInFrames / 2));
            var block = new short[blockFrames * Audio.Channels];
            ring.Quantum = block.Length;
            int underruns = track.UnderrunCount, iterations = 0;
            // Start with actual samples queued. Some HALs consume multiple 5 ms blocks
            // immediately after play(), before the first network packet can arrive.
            int prefill = Math.Max(1,track.BufferSizeInFrames / blockFrames - 1);
            int waitMs = blockFrames * 1000 / Audio.Rate + 7;
            int reportEvery = Math.Max(1,Audio.Rate / blockFrames);
            uint writtenFrames = 0;
            bool playing = false;
            backend.StartPlayer(attributes!);
            try
            {
                while (!stop)
                {
                    // AudioTrack can release a full hardware burst (e.g. 1,088 frames) in
                    // one go. Never fill the rest of that burst with silence merely because
                    // the media worker has not yet decoded the next 5 ms packet.
                    var deadline = System.Environment.TickCount64 + waitMs;
                    while (!stop && ring.Count < block.Length && System.Environment.TickCount64 < deadline)
                        Thread.Sleep(1);
                    if (stop) break;
                    if (ring.Count < block.Length)
                    {
                        if (!playing) continue;
                        // A full AudioTrack can still have more than one block
                        // queued. Check only on timeout, before inserting silence.
                        int extra = PlaybackClock.ExtraWaitMs(writtenFrames,
                            unchecked((uint)track.PlaybackHeadPosition), capacity, blockFrames);
                        deadline = System.Environment.TickCount64 + extra;
                        while (!stop && ring.Count < block.Length && System.Environment.TickCount64 < deadline)
                            Thread.Sleep(1);
                        if (stop) break;
                    }
                    ring.ReadPlayback(block);
                    if (!playing && iterations >= prefill)
                    {
                        track.Play();
                        playing = true;
                    }
                    if (++iterations % reportEvery == 0)
                    {
                        int current = track.UnderrunCount;
                        if (fast && current > underruns && track.BufferSizeInFrames < capacity)
                            track.SetBufferSizeInFrames(Math.Min(capacity,track.BufferSizeInFrames+burst));
                        underruns = current;
                        ring.HardwareUnderruns = current;
                    }
                    Audio.Gain(block,backend.listener.Level);
                    for (int pos=0;pos<block.Length && !stop;)
                    {
                        int n = track.Write(block,pos,block.Length-pos);
                        if (n <= 0) throw new IOException("播放中断 " + n);
                        pos+=n;
                    }
                    writtenFrames = unchecked(writtenFrames + (uint)blockFrames);
                }
            }
            finally
            {
                try { if (playing) track.Stop(); track.Release(); }
                finally { backend.StopPlayer(); }
            }
        }
        public void Dispose() { stop=true; thread.Join(1200); }
    }
}
