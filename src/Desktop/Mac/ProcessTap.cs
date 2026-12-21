using System.Runtime.InteropServices;
using static Relay.ObjC;

namespace Relay;

// Keep objc_msgSend signatures fixed. arm64 uses a different calling convention for variadic arguments.
internal static unsafe partial class ObjC
{
    const string Library = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Library, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetClass(string name);
    [LibraryImport(Library, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Sel(string name);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint obj, nint sel);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint obj, nint sel, nint arg);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    internal static partial void Set(nint obj, nint sel, byte value);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    internal static partial void Set(nint obj, nint sel, nint value);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    internal static partial void Invoke(nint obj, nint sel, nint arg, nint block);
    [LibraryImport(Library, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint String(nint obj, nint sel, string value);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint Number(nint obj, nint sel, uint value);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint Map(nint obj, nint sel, nint* values, nint* keys, nuint count);
    [LibraryImport(Library, EntryPoint = "objc_release")]
    internal static partial void Release(nint obj);
    [LibraryImport(Library)]
    internal static partial nint objc_autoreleasePoolPush();
    [LibraryImport(Library)]
    internal static partial void objc_autoreleasePoolPop(nint pool);

    internal static nint Required(nint value, string name) =>
        value != 0 ? value : throw new IOException("Core Audio · " + name);
    internal static nint Class(string name) => Required(GetClass(name), name);
    internal static nint Str(string text) => Required(String(Class("NSString"), Sel("stringWithUTF8String:"), text), "NSString");
    internal static nint Num(uint value) => Required(Number(Class("NSNumber"), Sel("numberWithUnsignedInt:"), value), "NSNumber");
    internal static nint Single(nint obj) => Required(Send(Class("NSArray"), Sel("arrayWithObject:"), obj), "NSArray");

    internal static nint Dictionary(params ReadOnlySpan<(string Key, nint Value)> items)
    {
        nint* keys = stackalloc nint[items.Length];
        nint* values = stackalloc nint[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            keys[i] = Str(items[i].Key);
            values[i] = items[i].Value;
        }
        return Required(Map(Class("NSDictionary"), Sel("dictionaryWithObjects:forKeys:count:"),
            values, keys, (nuint)items.Length), "NSDictionary");
    }
}

// A process-private, tap-only aggregate. Do not change the system's default device or mute local speakers.
internal sealed partial class ProcessTap : IDisposable
{
    [LibraryImport(AudioHardware.CoreAudio)]
    private static partial int AudioHardwareCreateProcessTap(nint description, out uint tap);
    [LibraryImport(AudioHardware.CoreAudio)]
    private static partial int AudioHardwareDestroyProcessTap(uint tap);
    [LibraryImport(AudioHardware.CoreAudio)]
    private static partial int AudioHardwareCreateAggregateDevice(nint properties, out uint device);
    [LibraryImport(AudioHardware.CoreAudio)]
    private static partial int AudioHardwareDestroyAggregateDevice(uint device);

    uint tap, aggregate;
    internal uint Device => aggregate;

    internal ProcessTap()
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            uint self = AudioHardware.OwnProcess();
            if (self == 0) throw new IOException("无法排除本机回放，请重新连接");
            var excluded = Single(Num(self));
            var description = Required(Send(Send(Class("CATapDescription"), Sel("alloc")),
                Sel("initStereoGlobalTapButExcludeProcesses:"), excluded), "CATapDescription");
            try
            {
                Set(description, Sel("setPrivate:"), (byte)1);
                Set(description, Sel("setMuteBehavior:"), (nint)0); // CATapUnmuted
                Set(description, Sel("setName:"), Str("AudioRelaySharp"));
                AudioHardware.Check(AudioHardwareCreateProcessTap(description, out uint handle), "create system tap");
                tap = handle;
            }
            finally { Release(description); }

            nint subTap = Dictionary(("uid", Str(AudioHardware.TapIdentifier(tap))), ("drift", Num(1)));
            // Keep physical input devices out of this aggregate. AUHAL explicitly starts the tap
            // even when no other process is playing audio at the time of connection.
            nint empty = Required(Send(Class("NSArray"), Sel("array")), "NSArray");
            nint properties = Dictionary(("uid", Str(AudioHardware.AggregatePrefix + Guid.NewGuid().ToString("N"))),
                ("name", Str("AudioRelaySharp")), ("private", Num(1)), ("subdevices", empty),
                ("tapautostart", Num(0)), ("taps", Single(subTap)));
            AudioHardware.Check(AudioHardwareCreateAggregateDevice(properties, out uint device), "create tap device");
            aggregate = device;
        }
        catch { Dispose(); throw; }
        finally { objc_autoreleasePoolPop(pool); }
    }

    public void Dispose()
    {
        if (aggregate != 0) { AudioHardwareDestroyAggregateDevice(aggregate); aggregate = 0; }
        if (tap != 0) { AudioHardwareDestroyProcessTap(tap); tap = 0; }
    }
}
