using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Relay.ObjC;

namespace Relay;

internal static partial class MacPermissions
{
    internal const string Denied = "请在系统设置的隐私与安全性中允许麦克风访问，然后重新连接";
    internal const string TapDenied = "请在系统设置的隐私与安全性中允许系统音频录制，然后重新连接";
    const string AVFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    static readonly Lock Gate = new();
    static TaskCompletionSource<bool>? pending;

    // Resolve AVFoundation only for a microphone route. Listing devices or listening needs no capture consent.
    static unsafe class Microphone
    {
        static readonly nint Framework = NativeLibrary.Load(AVFoundation);
        static readonly nint Audio = *(nint*)NativeLibrary.GetExport(Framework, "AVMediaTypeAudio");
        static readonly nint Device = Class("AVCaptureDevice");
        static readonly nint Completion = CreateBlock();

        internal static nint Status => Send(Device, Sel("authorizationStatusForMediaType:"), Audio);

        // A capture-free global Objective-C block. The OS can call it after the requesting method returns.
        [StructLayout(LayoutKind.Sequential)]
        struct Block
        {
            internal nint Isa;
            internal int Flags, Reserved;
            internal delegate* unmanaged<nint, byte, void> Invoke;
            internal nuint* Descriptor;
        }

        static nint CreateBlock()
        {
            var block = (Block*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Microphone),
                sizeof(Block) + 2 * sizeof(nuint));
            var system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
            block->Isa = NativeLibrary.GetExport(system, "_NSConcreteGlobalBlock");
            block->Flags = 1 << 28; // BLOCK_IS_GLOBAL
            block->Reserved = 0;
            block->Invoke = &Completed;
            block->Descriptor = (nuint*)(block + 1);
            block->Descriptor[0] = 0;
            block->Descriptor[1] = (nuint)sizeof(Block);
            return (nint)block;
        }

        [UnmanagedCallersOnly]
        static void Completed(nint block, byte granted)
        {
            Interlocked.Exchange(ref pending, null)?.TrySetResult(granted != 0);
        }

        internal static Task<bool> Request()
        {
            lock (Gate)
            {
                if (Volatile.Read(ref pending) is { } request) return request.Task;
                nint status = Status;
                if (status != 0) return Task.FromResult(status == 3);
                var next = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref pending, next);
                try { Invoke(Device, Sel("requestAccessForMediaType:completionHandler:"), Audio, Completion); }
                catch { Interlocked.CompareExchange(ref pending, null, next); throw; }
                return next.Task;
            }
        }
    }

    internal static async Task Prepare(string source)
    {
        if (source != "mic" && !source.StartsWith("in:", StringComparison.Ordinal)) return;
        if (!await Microphone.Request().ConfigureAwait(false)) throw new IOException(Denied);
    }

    // Auto reconnects and changes to stored peer routes can bypass the connection sheet.
    internal static void RequireInput()
    {
        if (Microphone.Status == 3) return;
        _ = Microphone.Request();
        throw new IOException(Denied);
    }
}
