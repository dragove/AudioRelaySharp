namespace Relay;

// This file is also compiled into the browser player. Values are expressed in
// milliseconds on both sides of the AudioWorklet boundary. Zero means adaptive.
public enum BufferPreset { Auto, Movies, Normal, Music, Custom }

public readonly record struct PlaybackBuffer
{
    public const int Step = 5, LowLatencyMs = 10, Maximum = 200;
    public int Ms { get; }
    public BufferPreset Preset { get; }
    public bool Custom => Preset == BufferPreset.Custom;

    // 0.1 stored only the number. A previous 50 ms or 5 ms choice is still a
    // custom value. An explicit custom 10, 25 or 100 stays custom on restart.
    public PlaybackBuffer(int ms, bool custom = false)
    {
        Ms = ms;
        Preset = ms switch
        {
            0 => BufferPreset.Auto,
            LowLatencyMs when !custom => BufferPreset.Movies,
            25 when !custom => BufferPreset.Normal,
            100 when !custom => BufferPreset.Music,
            _ => BufferPreset.Custom
        };
    }

    static readonly PlaybackBuffer[] presets = [new(0), new(LowLatencyMs), new(25), new(100)];
    public static ReadOnlySpan<PlaybackBuffer> Presets => presets;

    public static PlaybackBuffer FromSlider(double position) =>
        new(Math.Clamp((int)Math.Round(position), 1, Maximum / Step) * Step, true);
}
