using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Relay;

// AwAUI 0.3 sends one _NET_WM_STATE message per axis. Xfwm4 can undo the
// first maximization when the second arrives. EWMH §5.7 permits both atoms
// in one message. Let the WM report the resulting state back through AwAUI.
internal sealed partial class X11Caption(Window window) : ICaptionActions
{
    TimeSpan? lastPress;
    Point lastPosition;
    long? pendingDrag;

    public void Bind(Div titleBar)
    {
        titleBar.OnPointerDown = PointerDown;
        titleBar.OnPointerMove = PointerMove;
        titleBar.OnPointerUp = EndPress;
        titleBar.OnPointerCancel = EndPress;
    }

    void PointerDown(PointerEvent e)
    {
        if (e.Button != PointerButtons.Left || !e.IsPrimary || e.DefaultPrevented) return;
        for (var node = e.Target; node != null && node != e.CurrentTarget; node = node.Parent)
        {
            if (!node.IsFocusable && node.Tag != "button") continue;
            lastPress = null;
            return;
        }

        e.PreventDefault();
        var settings = window.PlatformSettings;
        double slop = e.PointerType == PointerType.Touch ? settings?.TouchDoubleClickDistance ?? 16
            : settings?.DoubleClickDistance ?? 4;
        if (lastPress is { } previous && e.Timestamp >= previous &&
            e.Timestamp - previous <= (settings?.DoubleClickTime ?? TimeSpan.FromMilliseconds(400)) &&
            Math.Abs(e.Position.X - lastPosition.X) <= slop && Math.Abs(e.Position.Y - lastPosition.Y) <= slop)
        {
            lastPress = null;
            ToggleMaximize();
            return;
        }
        lastPress = e.Timestamp;
        lastPosition = e.Position;
        pendingDrag = e.PointerId;
        e.CurrentTarget?.SetPointerCapture(e.PointerId);
    }

    // A move request on press can grab the second click when both button
    // events are already queued. Wait for movement before handing off to X11.
    void PointerMove(PointerEvent e)
    {
        if (pendingDrag != e.PointerId) return;
        if (Math.Abs(e.Position.X - lastPosition.X) < 2 && Math.Abs(e.Position.Y - lastPosition.Y) < 2) return;
        EndPress(e);
        lastPress = null;
        window.BeginDragMove();
    }

    void EndPress(PointerEvent e)
    {
        if (pendingDrag != e.PointerId) return;
        pendingDrag = null;
        e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
    }

    public void ToggleMaximize()
    {
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "XID", DisplayHandle: not 0 } handle)
            return;

        // Borrow the UI thread's display and XID for this call only.
        var display = handle.DisplayHandle;
        var message = new XEvent
        {
            Type = 33, // ClientMessage
            Display = display,
            Window = (nuint)handle.Handle,
            MessageType = XInternAtom(display, "_NET_WM_STATE", 0),
            Format = 32,
            Action = window.IsMaximized ? 0 : 1, // REMOVE or ADD
            First = XInternAtom(display, "_NET_WM_STATE_MAXIMIZED_VERT", 0),
            Second = XInternAtom(display, "_NET_WM_STATE_MAXIMIZED_HORZ", 0),
            Source = 1 // normal application
        };
        const int mask = (1 << 19) | (1 << 20); // SubstructureNotify | SubstructureRedirect
        if (XSendEvent(display, XDefaultRootWindow(display), 0, mask, ref message) != 0)
            XFlush(display);
        else
            window.ToggleMaximize();
    }

    // XEvent is a union padded to 24 native longs. Xlib uses native longs
    // for the five data slots even with the 32-bit wire format.
    [StructLayout(LayoutKind.Sequential, Size = 24 * sizeof(long))]
    struct XEvent
    {
        public int Type;
        public nuint Serial;
        public int SendEvent;
        public nint Display;
        public nuint Window, MessageType;
        public int Format;
        public nint Action;
        public nuint First, Second;
        public nint Source, Reserved;
    }

    const string Xlib = "libX11.so.6";
    [LibraryImport(Xlib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport(Xlib)]
    private static partial nuint XDefaultRootWindow(nint display);
    [LibraryImport(Xlib)]
    private static partial int XSendEvent(nint display, nuint root, int propagate, nint mask, ref XEvent message);
    [LibraryImport(Xlib)]
    private static partial int XFlush(nint display);
}
