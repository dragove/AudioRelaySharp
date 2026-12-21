using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Relay;

public sealed record Nearby(Target Device, bool Sends, bool Receives, long Seen);

public sealed class Discovery : IDisposable
{
    static ReadOnlySpan<byte> Probe => "AudioRelaySharp/1?"u8;
    static ReadOnlySpan<byte> Online => "AudioRelaySharp/1!"u8;
    readonly IPEndPoint endpoint;
    readonly ConcurrentDictionary<string, Nearby> peers = new();
    readonly Profile profile;
    readonly UdpClient search;
    readonly CancellationTokenSource quit = new();
    readonly Func<bool> hosting;
    readonly Action<string> warn;
    readonly SemaphoreSlim kick = new(0, 1);
    public Nearby[] Devices => peers.Values.OrderBy(p => p.Device.Name).ToArray();

    public Discovery(Profile profile, Func<bool> hosting, Action<string> warn, IPEndPoint? endpoint = null)
    {
        this.endpoint = endpoint ?? new IPEndPoint(IPAddress.Any,Config.DiscoveryPort);
        search = new UdpClient(new IPEndPoint(this.endpoint.Address,0)) { EnableBroadcast = true };
        this.profile = profile;
        this.hosting = hosting;
        this.warn = warn;
        _ = Task.Run(Announce);
        _ = Task.Run(Scan);
        _ = Task.Run(Collect);
    }

    public void Refresh()
    {
        try { kick.Release(); } catch (SemaphoreFullException) { }
    }

    IEnumerable<IPAddress> Destinations() => endpoint.Address.Equals(IPAddress.Any)
        ? Lan.Interfaces().Select(x => x.Broadcast).Append(IPAddress.Broadcast).Distinct()
        : [endpoint.Address];

    // Hosts actively announce a state change. No device name, fingerprint or audio is broadcast.
    public void HostEnabled() => _ = Task.Run(async () =>
    {
        try
        {
            using var notice = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
            foreach (var ip in Destinations())
            {
                try { await notice.SendAsync(Online.ToArray(), new IPEndPoint(ip, endpoint.Port), quit.Token); }
                catch (SocketException) { }
            }
        }
        catch (Exception) when (quit.IsCancellationRequested) { }
        catch (SocketException) { /* Periodic discovery remains active. */ }
    });

    async Task Scan()
    {
        try
        {
            int round = 0;
            var request = Probe.ToArray();
            while (!quit.IsCancellationRequested)
            {
                foreach (var entry in peers)
                    if (Environment.TickCount64 - entry.Value.Seen > 5200) peers.TryRemove(entry.Key, out _);
                foreach (var ip in Destinations())
                {
                    try { await search.SendAsync(request, new IPEndPoint(ip, endpoint.Port), quit.Token); }
                    catch (SocketException) { }
                }
                if (await kick.WaitAsync(round++ < 3 ? 260 : 1500, quit.Token)) round = 0;
            }
        }
        catch (Exception) when (quit.IsCancellationRequested) { }
    }

    async Task Announce()
    {
        try
        {
            using var responder = new UdpClient(AddressFamily.InterNetwork);
            responder.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            responder.Client.Bind(endpoint);
            long epoch = 0, lastNotice = -1000;
            int responses = 0;
            while (true)
            {
                var received = await responder.ReceiveAsync(quit.Token);
                var bytes = received.Buffer;
                var remote = received.RemoteEndPoint;
                if (bytes.AsSpan().SequenceEqual(Online))
                {
                    // Only speed up local scanning, with a rate limit to prevent a broadcast loop.
                    var now = Environment.TickCount64;
                    if (now - lastNotice > 650) { lastNotice = now; Refresh(); }
                    continue;
                }
                if (!hosting() || !bytes.AsSpan().SequenceEqual(Probe)) continue;
                if (Environment.TickCount64 - epoch >= 1000) { responses = 0; epoch = Environment.TickCount64; }
                if (++responses > 64) continue;
                var cfg = profile.Read;
                var info = new Advert(Config.Clean(cfg.Name), cfg.Port, profile.Id, cfg.HostSource != "off", cfg.HostSink != "off");
                try { await responder.SendAsync(JsonSerializer.SerializeToUtf8Bytes(info, RelayJson.Default.Advert), remote, quit.Token); }
                catch (SocketException) { }
            }
        }
        catch (Exception) when (quit.IsCancellationRequested) { }
        catch (Exception ex) { warn("设备广播不可用 · " + ex.Message); }
    }

    async Task Collect()
    {
        try
        {
            while (true)
            {
                var received = await search.ReceiveAsync(quit.Token);
                var bytes = received.Buffer;
                var remote = received.RemoteEndPoint;
                if (bytes.Length > 512 || remote.Port != endpoint.Port) continue;
                Advert? a;
                try { a = JsonSerializer.Deserialize(bytes, RelayJson.Default.Advert); }
                catch (JsonException) { continue; }
                if (a == null || !Config.Fingerprint(a.Id) || a.Id == profile.Id || a.Port is <= 0 or > 65535) continue;
                var target = new Target(remote.Address.ToString(), a.Port, Config.Clean(a.Name), a.Id);
                if (peers.Count < 128 || peers.ContainsKey(target.Key))
                    peers[target.Key] = new Nearby(target, a.Send, a.Receive, Environment.TickCount64);
            }
        }
        catch (Exception) when (quit.IsCancellationRequested) { }
        catch (SocketException e) { warn("发现服务中断 · " + e.Message); }
    }

    public void Dispose() { quit.Cancel(); search.Dispose(); }
}
