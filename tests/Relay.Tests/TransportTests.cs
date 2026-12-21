using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public class TransportTests
{
    [TestMethod]
    public async Task MissingUdpReplyNegotiatesTcpAtBothEnds()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        using var listen = new TcpListener(IPAddress.Loopback,0);
        listen.Start();
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync((IPEndPoint)listen.LocalEndpoint,limit.Token);
        using var host = await listen.AcceptTcpClientAsync(limit.Token);
        using var s1 = new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        using var s2 = new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        s1.Bind(new IPEndPoint(IPAddress.Loopback,0));
        s2.Bind(new IPEndPoint(IPAddress.Loopback,0));
        var keys = RandomNumberGenerator.GetBytes(64);
        using var a = new UdpMedia(s1,(IPEndPoint)s2.LocalEndPoint!,1,keys,false,new Meter());
        using var b = new UdpMedia(s2,(IPEndPoint)s1.LocalEndPoint!,1,keys,true,new Meter());
        // Both sockets exist, but a one-way filter prevents delivery.
        var results = await Task.WhenAll(a.Negotiate(client.GetStream(),TransportMode.Auto,limit.Token),
            b.Negotiate(host.GetStream(),TransportMode.Auto,limit.Token));
        CollectionAssert.AreEqual(new[] {false,false},results);
    }

    [TestMethod]
    public async Task AuthenticatedProbeFindsTranslatedPortWithoutConsumingAudioSequences()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        using var host = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        var keys = RandomNumberGenerator.GetBytes(64);
        var receiver = new Meter();
        using var a = new UdpMedia(client.Client,(IPEndPoint)host.Client.LocalEndPoint!,78,keys,false,receiver) {Listening=true};
        using var b = new UdpMedia(host.Client,new IPEndPoint(IPAddress.Loopback,1),78,keys,true,new Meter());
        a.Probe();
        var frame = await host.ReceiveAsync(limit.Token);
        b.Receive(frame.RemoteEndPoint.Serialize(),frame.Buffer);
        var reply = await client.ReceiveAsync(limit.Token);
        a.Receive(reply.RemoteEndPoint.Serialize(),reply.Buffer);
        long now = Environment.TickCount64;
        Assert.IsFalse(a.Expired(now));
        Assert.IsTrue(a.Expired(now + 5500));
        Assert.AreEqual(0, receiver.Queue.QueuedMs);
        b.Send(new byte[Audio.Bytes]);
        var sound = await client.ReceiveAsync(limit.Token);
        a.Receive(sound.RemoteEndPoint.Serialize(),sound.Buffer);
        Assert.AreEqual(1L,receiver.Received);
        Assert.AreEqual(5,receiver.Queue.QueuedMs);
        Assert.AreEqual(0L,receiver.Queue.Missing);
    }

    [TestMethod]
    public async Task DiscoveryRespondsOnlyToValidProbeWhileSharing()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var p = new Profile(dir.FullName);
            using var cert = p.Certificate;
            p.Update(c=>c with { Name="Desk",Port=25044,HostSource="mic",HostSink="off" });
            var endpoint = FreeEndpoint();
            int enabled = 0;
            var errors = new List<string>();
            using var radar = new Discovery(p,()=>Volatile.Read(ref enabled)==1,errors.Add,endpoint);
            using var peer = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
            var probe = "AudioRelaySharp/1?"u8.ToArray();
            await peer.SendAsync(probe,endpoint,limit.Token);
            await Task.Delay(80,limit.Token);
            Assert.AreEqual(0,peer.Available);
            Volatile.Write(ref enabled,1);
            await peer.SendAsync("invalid"u8.ToArray(),endpoint,limit.Token);
            await Task.Delay(40,limit.Token);
            Assert.AreEqual(0,peer.Available);
            while (peer.Available == 0)
            {
                await peer.SendAsync(probe,endpoint,limit.Token);
                await Task.Delay(25,limit.Token);
            }
            var response = await peer.ReceiveAsync(limit.Token);
            var advert = JsonSerializer.Deserialize(response.Buffer,RelayJson.Default.Advert)!;
            Assert.AreEqual("Desk",advert.Name);
            Assert.AreEqual(25044,advert.Port);
            Assert.AreEqual(p.Id,advert.Id);
            Assert.IsTrue(advert.Send && !advert.Receive);
            Assert.AreEqual(0,radar.Devices.Length);
            Assert.AreEqual(0,errors.Count);
        }
        finally { dir.Delete(true); }
    }

    static IPEndPoint FreeEndpoint()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        return (IPEndPoint)udp.Client.LocalEndPoint!;
    }

    [TestMethod]
    public void InvalidProfilesNeverStartSharingAndIdentitySurvivesRestart()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var p = new Profile(dir.FullName);
            using var cert = p.Certificate;
            p.Update(c => c with { Name="Saved", Dark=false, Host=true, Port=25123 });
            var reload = new Profile(dir.FullName);
            using var loadedCert = reload.Certificate;
            Assert.AreEqual(p.Id,reload.Id);
            Assert.AreEqual("Saved",reload.Read.Name);
            Assert.IsTrue(reload.Read.Host);
            if (!OperatingSystem.IsWindows())
                Assert.AreEqual(UnixFileMode.UserRead|UnixFileMode.UserWrite,
                    File.GetUnixFileMode(Path.Combine(dir.FullName,"identity.pfx")));
            string file=Path.Combine(dir.FullName,"settings.json");
            foreach (var json in new[]{"{", """{"Host":true,"Saved":[null]}""", """{"Host":true,"Routes":null}""",
                """{"Host":true,"Port":-1}""", """{"Host":true,"BufferMs":1234567}"""})
            {
                File.WriteAllText(file,json);
                var invalid=new Profile(dir.FullName);
                using var invalidCert=invalid.Certificate;
                Assert.IsFalse(invalid.Read.Host);
                Assert.AreEqual(p.Id,invalid.Id);
            }
        }
        finally { dir.Delete(true); }
    }
}
