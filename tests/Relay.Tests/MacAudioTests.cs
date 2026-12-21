using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class MacAudioTests
{
    [TestMethod]
    public void MacAudioTypesMatchThe64BitAppleAbi()
    {
        Assert.AreEqual(8, IntPtr.Size);
        Assert.AreEqual(40, Marshal.SizeOf<AudioUnit.Format>());
        Assert.AreEqual(16, Marshal.SizeOf<AudioUnit.Callback>());
        Assert.AreEqual(24, Marshal.SizeOf<AudioUnit.BufferList>());
        Assert.AreEqual((nint)8, Marshal.OffsetOf<AudioUnit.BufferList>("Channels"));
        Assert.AreEqual((nint)12, Marshal.OffsetOf<AudioUnit.BufferList>("Bytes"));
        Assert.AreEqual((nint)16, Marshal.OffsetOf<AudioUnit.BufferList>("Data"));
        var format = AudioUnit.Format.Pcm(44100, 2);
        Assert.AreEqual(44100d, format.Rate);
        Assert.AreEqual(8u, format.BytesPerFrame);
        Assert.AreEqual(9u, format.Flags);
        Assert.AreEqual(0x6c70636du, format.FormatId);
    }

    [TestMethod]
    public async Task ListeningOrSharingSystemAudioNeverLoadsMicrophonePermissions()
    {
        await MacPermissions.Prepare("off");
        await MacPermissions.Prepare("monitor");
    }

    [TestMethod]
    public void DirectCaptureDuplicatesMonoSaturatesAndRejectsNonFiniteSamples()
    {
        var converter = new MacPcm(48000, 1);
        var ring = new AudioRing();
        converter.Capture([-1.5f, -.5f, .5f, 1.2f, float.NaN, float.PositiveInfinity], ring);
        var data = new short[12];
        Assert.AreEqual(data.Length, ring.Read(data));
        CollectionAssert.AreEqual(new short[] { -32768, -32768, -16384, -16384, 16384, 16384, 32767, 32767, 0, 0, 0, 0 }, data);
    }

    [TestMethod]
    public void OutputMixesForMonoDevicesAndZeroFillsStarvation()
    {
        var ring = new AudioRing();
        ring.Write([16384, -16384, -32768, 0]);
        float[] output = [1, 1, 1];
        MacPcm.Play(output, 1, new short[6], ring);
        CollectionAssert.AreEqual(new float[] { 0, -.5f, 0 }, output);
        Assert.AreEqual(6, ring.Quantum);
        Assert.AreEqual(1L, ring.Underruns);
    }

    [TestMethod]
    [DataRow(8000)]
    [DataRow(16000)]
    [DataRow(44100)]
    [DataRow(48000)]
    [DataRow(88200)]
    [DataRow(96000)]
    [DataRow(192000)]
    public void ResamplingKeepsTheClockAndChannelsAcrossOddSizedCallbacks(int rate)
    {
        float[] signal = new float[2 * rate];
        for (int i = 0; i < rate; i++) signal[2*i] = (float)Math.Sin(2 * Math.PI * 1000 * i / rate) * 0.72f;
        var a = Convert(rate, signal, 127);
        var b = Convert(rate, signal, 512);
        CollectionAssert.AreEqual(a, b);
        Assert.AreEqual(2 * Audio.Rate, a.Length);
        int crossings = 0;
        double energy = 0;
        for (int i = 960; i < a.Length; i += 2)
        {
            if (a[i] > 0 && a[i-2] <= 0) crossings++;
            energy += (double)a[i] * a[i];
            Assert.AreEqual((short)0, a[i+1]);
        }
        Assert.AreEqual(990, crossings, 1);
        Assert.AreEqual(.72 / Math.Sqrt(2), Math.Sqrt(energy / 47520) / 32768, .005);
    }

    static short[] Convert(int rate, float[] input, int frames)
    {
        var ring = new AudioRing();
        var pcm = new MacPcm(rate, 2);
        var result = new short[2 * Audio.Rate + 8];
        int written = 0;
        for (int i = 0; i < input.Length; i += 2 * frames)
        {
            pcm.Capture(input.AsSpan(i, Math.Min(input.Length - i, 2 * frames)), ring);
            written += ring.Read(result.AsSpan(written, ring.Count));
        }
        Assert.AreEqual(0L, ring.Overruns);
        return result[..written];
    }

    [TestMethod]
    public void DownsamplingRemovesUltrasonicInputInsteadOfAliasingIntoTheAudibleBand()
    {
        float[] signal = new float[2 * 96000];
        for (int i = 0; i < 96000; i++) signal[2*i] = (float)Math.Sin(2 * Math.PI * 32000 * i / 96000);
        var data = Convert(96000, signal, 257);
        Assert.IsTrue(data.Skip(960).All(sample => Math.Abs((int)sample) < 32));
    }

    [TestMethod]
    public void SteadyStateCallbacksAllocateNoManagedMemory()
    {
        var ring = new AudioRing();
        var converter = new MacPcm(44100, 2);
        var scratch = new short[480];
        var input = new float[441 * 2];
        var output = new float[480];
        void Process()
        {
            converter.Capture(input, ring);
            MacPcm.Play(output, 2, scratch, ring);
            MacPcm.Play(output, 2, scratch, ring);
        }
        Process();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) Process();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0L, ring.Underruns + ring.Overruns);
    }
}
