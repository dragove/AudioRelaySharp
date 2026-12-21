namespace Relay;

// These identifiers are persisted in settings.json and sent in the native handshake.
// Keep the original four values stable even though the picker orders them by rate.
public enum EncodingMode
{
    Pcm = 0, Opus96 = 1, Opus160 = 2, Opus256 = 3,
    Opus10 = 4, Opus24 = 5, Opus32 = 6, Opus64 = 7, Opus128 = 8, Opus450 = 9
}

public static class AudioQuality
{
    public const EncodingMode Default = EncodingMode.Opus128;
    public static ReadOnlySpan<EncodingMode> Choices =>
    [
        EncodingMode.Opus10, EncodingMode.Opus24, EncodingMode.Opus32, EncodingMode.Opus64,
        EncodingMode.Opus96, EncodingMode.Opus128, EncodingMode.Opus160, EncodingMode.Opus256,
        EncodingMode.Opus450, EncodingMode.Pcm
    ];

    public static int Kbps(this EncodingMode mode) => mode switch
    {
        EncodingMode.Opus10 => 10, EncodingMode.Opus24 => 24, EncodingMode.Opus32 => 32,
        EncodingMode.Opus64 => 64, EncodingMode.Opus96 => 96, EncodingMode.Opus128 => 128,
        EncodingMode.Opus160 => 160, EncodingMode.Opus256 => 256, EncodingMode.Opus450 => 450,
        EncodingMode.Pcm => Audio.Bytes * 8 / Audio.PeriodMs,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public static string Label(this EncodingMode mode) =>
        mode == EncodingMode.Pcm ? "PCM 16 bit" : $"Opus {mode.Kbps()} kbps";

    public static bool TryFromKbps(int kbps, out EncodingMode mode)
    {
        foreach (var entry in Choices)
        {
            if (entry.Kbps() != kbps) continue;
            mode = entry;
            return true;
        }
        mode = Default;
        return false;
    }

    // At 10 kbps a 5 ms packet has only six bytes. Accumulate four device
    // blocks for the speech encoder, leaving the low-delay tiers untouched.
    public static int PacketMs(this EncodingMode mode) => mode == EncodingMode.Opus10 ? 20 : Audio.PeriodMs;
    public static int PacketSamples(this EncodingMode mode) => mode.PacketMs() * (Audio.Rate / 1000) * Audio.Channels;
}

public static class Audio
{
    public const int Rate = 48_000, Channels = 2, PeriodMs = 5, Frames = 240;
    public const int Samples = Frames * Channels, Bytes = Samples * sizeof(short);
    public static float Peak(ReadOnlySpan<short> data)
    {
        int peak = 0;
        foreach (int s in data) peak = Math.Max(peak, Math.Abs(s));
        return peak / 32768f;
    }
    public static void Gain(Span<short> data, int percent)
    {
        if (percent == 100) return;
        if (percent == 0) { data.Clear(); return; }
        var gain = Math.Clamp(percent, 0, 200) / 100f;
        for (int i = 0; i < data.Length; i++)
            data[i] = (short)Math.Clamp((int)(data[i] * gain), short.MinValue, short.MaxValue);
    }
}
