namespace Relay;

internal static class PlaybackClock
{
    // AudioTrack exposes a wrapping 32-bit frame counter. Ignore impossible
    // differences after a route change or device reset. Keep one whole
    // playback block and 2 ms for scheduling and the subsequent write.
    internal static int ExtraWaitMs(uint written, uint played, int capacity, int blockFrames)
    {
        uint queued = unchecked(written - played);
        if (queued > capacity || queued <= blockFrames) return 0;
        int spare = Math.Min(blockFrames, (int)queued - blockFrames);
        return Math.Max(0, spare * 1000 / Audio.Rate - 2);
    }
}
