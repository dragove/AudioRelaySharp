using System.Runtime.InteropServices;

namespace Relay;

// CoreAudio/AudioHardware.h. AudioObjectIDs are transient. Persist the device UID instead.
internal static unsafe partial class AudioHardware
{
    internal const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const uint SystemObject = 1, Global = 0x676c6f62; // glob
    const uint Devices = 0x64657623, DefaultInput = 0x64496e20, DefaultOutput = 0x644f7574; // dev#, dIn , dOut
    const uint Streams = 0x73746d23, Input = 0x696e7074, Output = 0x6f757470; // stm#, inpt, outp
    const uint Name = 0x6c6e616d, Uid = 0x75696420, Alive = 0x6c69766e; // lnam, uid , livn
    const uint TranslatePid = 0x69643270, TapUid = 0x74756964; // id2p, tuid
    const uint Utf8 = 0x08000100;

    [StructLayout(LayoutKind.Sequential)]
    readonly struct Address(uint selector, uint scope = Global)
    {
        public readonly uint Selector = selector, Scope = scope, Element = 0;
    }

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyDataSize(uint obj, Address* property, uint qualifierSize, void* qualifier, uint* size);
    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyData(uint obj, Address* property, uint qualifierSize, void* qualifier, uint* size, void* value);
    [LibraryImport(Foundation)]
    private static partial byte CFStringGetCString(nint str, byte* text, nint capacity, uint encoding);
    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint obj);

    internal static void Check(int status, string operation)
    {
        if (status != 0) throw new IOException($"Core Audio · {operation} (OSStatus {status}, 0x{status:X8})");
    }

    static uint Size(uint obj, Address property)
    {
        uint bytes = 0;
        Check(AudioObjectGetPropertyDataSize(obj, &property, 0, null, &bytes), "property size");
        return bytes;
    }

    static T Get<T>(uint obj, uint selector, int* pid = null) where T : unmanaged
    {
        Address property = new(selector);
        T value = default;
        uint bytes = (uint)sizeof(T);
        Check(AudioObjectGetPropertyData(obj, &property, pid == null ? 0u : sizeof(int), pid, &bytes, &value), "property");
        if (bytes != sizeof(T)) throw new IOException("Core Audio · unexpected property size");
        return value;
    }

    static string Text(uint obj, uint selector)
    {
        nint str = Get<nint>(obj, selector);
        if (str == 0) throw new IOException("Core Audio · missing device name or UID");
        try
        {
            byte* buffer = stackalloc byte[4096];
            if (CFStringGetCString(str, buffer, 4096, Utf8) == 0) throw new IOException("Core Audio · invalid device name or UID");
            return Marshal.PtrToStringUTF8((nint)buffer)!;
        }
        finally { CFRelease(str); }
    }

    internal static string TapIdentifier(uint tap) => Text(tap, TapUid);
    internal static uint OwnProcess()
    {
        int pid = Environment.ProcessId;
        return Get<uint>(SystemObject, TranslatePid, &pid);
    }

    internal static uint Default(bool input) => Get<uint>(SystemObject, input ? DefaultInput : DefaultOutput);
    internal static bool IsAlive(uint device) => Get<uint>(device, Alive) != 0;

    static uint[] DeviceIds()
    {
        Address property = new(Devices);
        uint size = Size(SystemObject, property);
        if (size == 0) return [];
        var ids = new uint[size / sizeof(uint)];
        fixed (uint* data = ids)
        {
            size = (uint)ids.Length * sizeof(uint);
            Check(AudioObjectGetPropertyData(SystemObject, &property, 0, null, &size, data), "device list");
        }
        Array.Resize(ref ids, (int)size / sizeof(uint));
        return ids;
    }

    internal const string AggregatePrefix = "org.audiorelaysharp.tap.";
    static bool HasStreams(uint device, uint scope)
    {
        Address property = new(Streams, scope);
        uint bytes = 0;
        // Some single-direction drivers reject the other scope instead of returning an empty list.
        return AudioObjectGetPropertyDataSize(device, &property, 0, null, &bytes) == 0 && bytes >= sizeof(uint);
    }

    internal static List<(uint Handle, Device Device)> Endpoints()
    {
        List<(uint, Device)> result = [];
        foreach (uint id in DeviceIds())
        {
            try
            {
                var uid = Text(id, Uid);
                if (uid.StartsWith(AggregatePrefix, StringComparison.Ordinal) || uid.Length is 0 or > 1020 ||
                    uid.Any(char.IsControl)) continue;
                var name = Text(id, Name);
                if (HasStreams(id, Input)) result.Add((id, new("in:" + uid, name, true)));
                if (HasStreams(id, Output)) result.Add((id, new("out:" + uid, name, false)));
            }
            catch (IOException) { /* The device may disappear between the size and data queries. */ }
        }
        return result;
    }

    internal static uint Resolve(bool capture, string id)
    {
        uint handle = id == (capture ? "mic" : "default") ? Default(capture) :
            Endpoints().FirstOrDefault(x => x.Device.Capture == capture && x.Device.Id == id).Handle;
        // Never silently pick a different microphone, or replace an unplugged virtual cable with speakers.
        if (handle == 0) throw new IOException("音频设备已断开");
        return handle;
    }
}
