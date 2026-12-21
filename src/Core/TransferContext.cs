namespace Relay;

// The studio can host and initiate at the same time. Derive control availability
// from the union of the current routes, falling back to the next route when idle.
public readonly record struct TransferContext(
    bool CanReceive, bool UsesMic, bool HasNative, bool CanChooseQuality,
    bool HasDefaultQuality, bool HasDefaultBuffer)
{
    public static TransferContext For(Config config, bool hosting, ReadOnlySpan<Link> links)
    {
        static bool Mic(string source) => source == "mic" || source.StartsWith("in:", StringComparison.Ordinal);
        bool live = false, receive = false, mic = false, native = false, client = false;
        bool defaultQuality = false, defaultBuffer = false;
        foreach (var link in links)
        {
            if (!link.Connected || link.Route is not { } route) continue;
            live = true;
            bool defaults = !config.Routes.ContainsKey(link.Identity);
            native |= !link.Browser;
            receive |= route.Receive;
            mic |= Mic(route.Source);
            client |= !link.Incoming;
            defaultQuality |= !link.Incoming && defaults;
            defaultBuffer |= route.Receive && defaults;
        }
        if (live) return new(receive, mic, native, client, defaultQuality, defaultBuffer);

        var next = config.Defaults(hosting);
        return new(next.Receive, Mic(next.Source), true, !hosting, !hosting, next.Receive);
    }
}
