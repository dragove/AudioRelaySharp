using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Relay;

// Probe traffic has its own direction-specific keys and sequence space. A proxy, tethering
// gateway or Android emulator may rewrite the UDP source port even on a private network.
internal sealed class UdpMedia : IDisposable
{
    readonly DatagramCipher tx, rx;
    readonly byte[] probeTx, probeRx;
    readonly Socket socket;
    readonly long session;
    readonly bool server;
    readonly Meter meter;
    readonly byte[] wire = new byte[DatagramCipher.Max], plain = new byte[Audio.Bytes];
    readonly Lock gate = new();
    readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly IPEndPoint peer;
    volatile SocketAddress remote;
    long sent, seen, lastReply;
    bool closed;
    public bool Listening { get; set; }
    public bool Expired(long now) => ready.Task.IsCompletedSuccessfully &&
        now - Volatile.Read(ref lastReply) > 5000;

    public UdpMedia(Socket socket, IPEndPoint remote, long id, byte[] material, bool server, Meter meter)
    {
        this.socket = socket;
        peer = remote;
        this.remote = remote.Serialize();
        this.meter = meter;
        this.server = server;
        session = id;
        tx = new DatagramCipher(server ? material[..32] : material[32..], id);
        rx = new DatagramCipher(server ? material[32..] : material[..32], id);
        byte[] request = HMACSHA256.HashData(material, "ARS1 UDP probe"u8);
        byte[] reply = HMACSHA256.HashData(material, "ARS1 UDP response"u8);
        (probeTx, probeRx) = server ? (reply,request) : (request,reply);
    }

    public async Task<bool> Negotiate(Stream tls, TransportMode mode, CancellationToken token)
    {
        if (mode == TransportMode.Tcp) return false;
        byte[] result = new byte[1];
        if (server)
        {
            await tls.ReadExactlyAsync(result, token);
            result[0] = result[0] == 1 && ready.Task.IsCompletedSuccessfully ? (byte)1 : (byte)0;
            await tls.WriteAsync(result, token);
        }
        else
        {
            foreach (int ms in new[] { 35, 70, 140, 280 })
            {
                Probe();
                try { await ready.Task.WaitAsync(TimeSpan.FromMilliseconds(ms), token); break; }
                catch (TimeoutException) { }
            }
            result[0] = ready.Task.IsCompletedSuccessfully ? (byte)1 : (byte)0;
            await tls.WriteAsync(result, token);
            await tls.ReadExactlyAsync(result, token);
        }
        if (mode == TransportMode.Udp && result[0] != 1)
            throw new InvalidDataException("UDP 未连通，请检查防火墙或切换为自动传输");
        return result[0] == 1;
    }

    public void Probe()
    {
        Span<byte> packet = stackalloc byte[48];
        BinaryPrimitives.WriteInt64LittleEndian(packet, session);
        BinaryPrimitives.WriteInt64LittleEndian(packet[8..], -Interlocked.Increment(ref sent));
        HMACSHA256.HashData(probeTx, packet[..16], packet[16..]);
        try { socket.SendTo(packet, SocketFlags.None, remote); }
        catch (SocketException) { Interlocked.Increment(ref meter.Errors); }
    }

    public void Send(ReadOnlySpan<byte> packet)
    {
        int n = tx.Seal(packet, wire);
        try { socket.SendTo(wire.AsSpan(0, n), SocketFlags.None, remote); }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.NoBufferSpaceAvailable or
            SocketError.WouldBlock or SocketError.TimedOut or SocketError.ConnectionReset or SocketError.ConnectionRefused)
        { Interlocked.Increment(ref meter.Errors); }
    }

    public void Receive(SocketAddress sender, ReadOnlySpan<byte> packet)
    {
        lock (gate)
        {
            if (closed) return;
            if (packet.Length == 48 && BinaryPrimitives.ReadInt64LittleEndian(packet[8..]) < 0)
            {
                var observed = (IPEndPoint)peer.Create(sender);
                if (!peer.Address.Equals(observed.Address)) return;
                var seq = -BinaryPrimitives.ReadInt64LittleEndian(packet[8..]);
                if (seq <= seen || !server && !remote.Equals(sender)) return;
                Span<byte> mac = stackalloc byte[32];
                HMACSHA256.HashData(probeRx, packet[..16], mac);
                if (!CryptographicOperations.FixedTimeEquals(packet[16..], mac)) return;
                seen = seq;
                Volatile.Write(ref lastReply, Environment.TickCount64);
                ready.TrySetResult();
                if (server) { remote = observed.Serialize(); Probe(); }
                return;
            }
            if (!Listening || !remote.Equals(sender)) return;
            long index = rx.Open(packet, plain);
            if (index < 0) return;
            meter.Queue.Push(index, plain.AsSpan(0, packet.Length - 32));
            meter.Received++;
            meter.LastAudio = Environment.TickCount64;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            closed = true;
            rx.Dispose();
            tx.Dispose();
            CryptographicOperations.ZeroMemory(probeTx);
            CryptographicOperations.ZeroMemory(probeRx);
        }
    }
}
