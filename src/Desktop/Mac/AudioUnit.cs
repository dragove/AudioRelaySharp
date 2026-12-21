using System.Runtime.InteropServices;
using static Relay.AudioHardware;

namespace Relay;

// AUHAL (AudioToolbox/AudioUnit.h). Bus 1 is input, bus 0 is output. Each unit opens
// one direction so playing to a duplex device does not also open its microphone.
internal static unsafe partial class AudioUnit
{
    const string Toolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    internal const uint Global = 0, Input = 1, Output = 2;
    internal const uint StreamFormat = 8, MaxFrames = 14, RenderCallback = 23;
    internal const uint CurrentDevice = 2000, EnableIo = 2003, InputCallback = 2005;

    [StructLayout(LayoutKind.Sequential)]
    struct ComponentDescription
    {
        internal uint Type, SubType, Manufacturer, Flags, Mask;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Format
    {
        internal double Rate;
        internal uint FormatId, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, Bits, Reserved;

        internal static Format Pcm(double rate, uint channels) => new()
        {
            Rate = rate, FormatId = 0x6c70636d, Flags = 1 | 8, // lpcm, native Float32 packed
            FramesPerPacket = 1, BytesPerFrame = channels * sizeof(float), BytesPerPacket = channels * sizeof(float),
            Channels = channels, Bits = 32
        };
    }

    // AudioBufferList with a single interleaved AudioBuffer. On both Mac ABIs the buffer starts at offset 8.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct BufferList
    {
        [FieldOffset(0)] internal uint Count;
        [FieldOffset(8)] internal uint Channels;
        [FieldOffset(12)] internal uint Bytes;
        [FieldOffset(16)] internal float* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Callback
    {
        internal delegate* unmanaged<nint, uint*, nint, uint, uint, BufferList*, int> Function;
        internal nint Context;
    }

    [LibraryImport(Toolbox)]
    private static partial nint AudioComponentFindNext(nint previous, ComponentDescription* description);
    [LibraryImport(Toolbox)]
    private static partial int AudioComponentInstanceNew(nint component, out nint unit);
    [LibraryImport(Toolbox)]
    internal static partial int AudioComponentInstanceDispose(nint unit);
    [LibraryImport(Toolbox)]
    private static partial int AudioUnitSetProperty(nint unit, uint key, uint scope, uint bus, void* value, uint bytes);
    [LibraryImport(Toolbox)]
    private static partial int AudioUnitGetProperty(nint unit, uint key, uint scope, uint bus, void* value, uint* bytes);
    [LibraryImport(Toolbox)]
    internal static partial int AudioUnitInitialize(nint unit);
    [LibraryImport(Toolbox)]
    internal static partial int AudioUnitUninitialize(nint unit);
    [LibraryImport(Toolbox)]
    internal static partial int AudioOutputUnitStart(nint unit);
    [LibraryImport(Toolbox)]
    internal static partial int AudioOutputUnitStop(nint unit);
    [LibraryImport(Toolbox)]
    internal static partial int AudioUnitRender(nint unit, uint* flags, nint timestamp, uint bus, uint frames, BufferList* buffers);

    internal static nint Create()
    {
        ComponentDescription description = new() { Type = 0x61756f75, SubType = 0x6168616c, Manufacturer = 0x6170706c }; // auou/ahal/appl
        var component = AudioComponentFindNext(0, &description);
        if (component == 0) throw new IOException("Core Audio · AUHAL missing");
        Check(AudioComponentInstanceNew(component, out var unit), "open AUHAL");
        return unit;
    }

    internal static void Set<T>(nint unit, uint key, uint scope, uint bus, T value) where T : unmanaged
    {
        int status = AudioUnitSetProperty(unit, key, scope, bus, &value, (uint)sizeof(T));
        if (status != 0) Check(status, $"set AUHAL property {key}");
    }

    internal static T Get<T>(nint unit, uint key, uint scope, uint bus) where T : unmanaged
    {
        T value = default;
        uint bytes = (uint)sizeof(T);
        int status = AudioUnitGetProperty(unit, key, scope, bus, &value, &bytes);
        if (status != 0) Check(status, $"get AUHAL property {key}");
        if (bytes != sizeof(T)) throw new IOException("Core Audio · invalid AUHAL property size");
        return value;
    }
}
