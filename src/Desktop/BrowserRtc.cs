using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Relay;

// libdatachannel 0.24 / 0.25 C ABI. A peer-controlled lossy, unordered DataChannel transports
// sequenced PCM or Opus packets. Signalling uses the approved same-origin WebSocket.
internal sealed partial class BrowserRtc(Meter meter, EncodingMode codec) : IDisposable
{
    const string Lib = "datachannel";
    // Bound by nominal payload over a few packets. With VBR a very small
    // silent frame must not be dropped just because the previous one was loud.
    readonly int sendLimit = Math.Max(2, 30 / codec.PacketMs()) * (4 + (codec.Kbps() * codec.PacketMs() + 7) / 8);
    [LibraryImport(Lib)] private static partial int rtcCreatePeerConnection(ref RtcConfig config);
    [LibraryImport(Lib, EntryPoint = "rtcCreatePeerConnection")]
    private static partial int CreateWithCertificateOptions(ref RtcConfig25 config);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rtcCreateDataChannel(int pc, string label);
    [LibraryImport(Lib)] private static partial int rtcDeletePeerConnection(int pc);
    [LibraryImport(Lib)] private static partial int rtcDeleteDataChannel(int ch);
    [LibraryImport(Lib)] private static partial int rtcSetGatheringStateChangeCallback(int pc,nint cb);
    [LibraryImport(Lib)] private static partial int rtcSetDataChannelCallback(int pc,nint cb);
    [LibraryImport(Lib)] private static partial int rtcSetMessageCallback(int ch,nint cb);
    [LibraryImport(Lib,StringMarshalling=StringMarshalling.Utf8)] private static partial int rtcSetRemoteDescription(int pc,string sdp,string type);
    [LibraryImport(Lib,StringMarshalling=StringMarshalling.Utf8)] private static partial int rtcSetLocalDescription(int pc,string type);
    [LibraryImport(Lib)] private static unsafe partial int rtcGetLocalDescription(int pc, byte* data,int size);
    [LibraryImport(Lib)] private static partial byte rtcIsOpen(int ch);
    [LibraryImport(Lib)] private static unsafe partial int rtcSendMessage(int ch,byte* data,int size);
    [LibraryImport(Lib)] private static partial int rtcGetBufferedAmount(int ch);
    [StructLayout(LayoutKind.Sequential)]
    struct RtcConfig
    {
        public nint Servers;
        public int Count;
        public nint Proxy, Bind;
        public int Cert, Policy;
        public byte Tcp, Mux, Manual, Media;
        public ushort Begin, End;
        public int Mtu, MaxMessage;
    }
    // 0.25 added three pointers *inside* rtcConfiguration. Reusing the 0.24
    // layout would pass our flags as a pointer. Null selects generated certificates.
    [StructLayout(LayoutKind.Sequential)]
    struct RtcConfig25
    {
        public nint Servers;
        public int Count;
        public nint Proxy, Bind;
        public int Cert;
        public nint CertificateFile, KeyFile, KeyPassword;
        public int Policy;
        public byte Tcp, Mux, Manual, Media;
        public ushort Begin, End;
        public int Mtu, MaxMessage;
        public byte DisableFingerprintVerification;
    }

    static int CreatePeer()
    {
        // rtcSetLocalDescriptionEx appeared with the extended layout. Probe the
        // library actually found by the interop loader, including on Linux.
        if (!NativeLibrary.TryLoad(Lib, typeof(BrowserRtc).Assembly, null, out var library)) return -1;
        try
        {
            if (NativeLibrary.TryGetExport(library, "rtcSetLocalDescriptionEx", out _))
            {
                var extended = new RtcConfig25 { Manual = 1, MaxMessage = 4096 };
                return CreateWithCertificateOptions(ref extended);
            }
            var legacy = new RtcConfig { Manual = 1, MaxMessage = 4096 };
            return rtcCreatePeerConnection(ref legacy);
        }
        finally { NativeLibrary.Free(library); }
    }

    internal static int CheckLibrary()
    {
        var id = CreatePeer();
        if (id < 0) throw new InvalidOperationException("Could not load libdatachannel or create a WebRTC peer");
        try
        {
            var channel = rtcCreateDataChannel(id, "audio");
            if (channel < 0) return 1;
            try
            {
                if (rtcSetLocalDescription(id, "offer") < 0) return 1;
                var sdp = Description(id);
                return sdp?.Contains("a=max-message-size:4096", StringComparison.Ordinal) == true ? 0 : 1;
            }
            finally { rtcDeleteDataChannel(channel); }
        }
        finally { rtcDeletePeerConnection(id); }
    }
    static readonly ConcurrentDictionary<int,BrowserRtc> peers = new(), channels = new();
    int pc = -1;
    volatile int dc = -1;
    readonly TaskCompletionSource gathered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public volatile bool Receiving;
    public bool Ready => dc >= 0 && rtcIsOpen(dc) != 0;

    public async Task<string?> Answer(string sdp,CancellationToken token)
    {
        try
        {
            if (!Start(sdp)) return null;
            await gathered.Task.WaitAsync(TimeSpan.FromSeconds(3), token);
            return Description(pc);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or TimeoutException or BadImageFormatException)
        { return null; }
    }
    unsafe bool Start(string sdp)
    {
        pc = CreatePeer();
        if (pc < 0) return false;
        peers[pc] = this;
        rtcSetGatheringStateChangeCallback(pc,(nint)(delegate* unmanaged[Cdecl]<int,int,nint,void>)&Gathered);
        rtcSetDataChannelCallback(pc,(nint)(delegate* unmanaged[Cdecl]<int,int,nint,void>)&Incoming);
        return rtcSetRemoteDescription(pc,sdp,"offer") >= 0 && rtcSetLocalDescription(pc,"answer") >= 0;
    }
    static unsafe string? Description(int pc)
    {
        Span<byte> buf = stackalloc byte[16384];
        fixed(byte* data = buf)
        {
            int n = rtcGetLocalDescription(pc,data,buf.Length);
            return n is > 1 and <= 16384 ? Encoding.UTF8.GetString(buf[..n]).TrimEnd('\0') : null;
        }
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void Gathered(int id,int status,nint _) { if (status == 2 && peers.TryGetValue(id,out var peer)) peer.gathered.TrySetResult(); }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static unsafe void Incoming(int id,int channel,nint ptr)
    {
        if (peers.TryGetValue(id,out var peer) && Interlocked.CompareExchange(ref peer.dc,channel,-1) == -1)
        {
            channels[channel] = peer;
            rtcSetMessageCallback(channel,(nint)(delegate* unmanaged[Cdecl]<int,byte*,int,nint,void>)&Message);
        }
        else rtcDeleteDataChannel(channel);
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static unsafe void Message(int id,byte* data,int size,nint _) 
    {
        if (size is > 4 and <= Audio.Bytes + 4 && channels.TryGetValue(id,out var peer) && peer.Receiving)
            peer.Accept(new ReadOnlySpan<byte>(data,size));
    }

    public bool Accept(ReadOnlySpan<byte> frame)
    {
        if (frame.Length is <= 4 or > Audio.Bytes + 4 ||
            codec == EncodingMode.Pcm && frame.Length != Audio.Bytes + 4) return false;
        meter.Queue.Push(BinaryPrimitives.ReadUInt32LittleEndian(frame), frame[4..]);
        meter.LastAudio = Environment.TickCount64;
        meter.Received++;
        return true;
    }
    public unsafe void Send(ReadOnlySpan<byte> frame)
    {
        if (!Ready || rtcGetBufferedAmount(dc) >= sendLimit) { meter.Errors++; return; }
        fixed (byte* data = frame) if (rtcSendMessage(dc,data,frame.Length)<0) meter.Errors++;
    }
    public void Dispose()
    {
        if (pc < 0) return;
        peers.TryRemove(pc,out _);
        rtcDeletePeerConnection(pc);
        if (dc >= 0) { channels.TryRemove(dc,out _); rtcDeleteDataChannel(dc); }
    }
}
