namespace Relay;

// One source of truth for the AwAUI styles and the custom-painted audio surfaces.
// Color IDs are stable across languages. Never interpolate a stored value into CSS.
internal sealed class StudioTheme
{
    static readonly StudioTheme[] themes =
    [
        // ID       Name         Dark ink   Light ink  Companion colors       Hero end
        new("mint",  "薄荷青", 0x56e2c2, 0x006e60, 0x78adff, 0x315fb5, 0x121d31),
        new("ocean", "海湾蓝", 0x6cbaff, 0x145eb6, 0x68e9d2, 0x007467, 0x102c35),
        new("iris",  "暮光紫", 0xbea0ff, 0x7041bb, 0xff96bf, 0xad346b, 0x301a39),
        new("rose",  "樱花粉", 0xff91bb, 0xb32964, 0xbba3ff, 0x7040bb, 0x271b39),
        new("amber", "暖阳橙", 0xffb564, 0x9c4900, 0xff8caa, 0xae365e, 0x321c29),
        new("lime",  "青柠绿", 0xb2df67, 0x4a6a0c, 0x68c8ff, 0x0f639b, 0x102d30)
    ];

    public static ReadOnlySpan<StudioTheme> All => themes;
    public static StudioTheme Find(string? key)
    {
        foreach (var theme in themes)
            if (theme.Key == key) return theme;
        return themes[0];
    }

    public string Key { get; }
    public string Name { get; }
    public Rgb Signal { get; }
    public Rgb Echo { get; }
    public Rgb Edge { get; }
    readonly Rgb lightSignal, lightEcho;
    public Rgb Accent(bool dark) => dark ? Signal : lightSignal;
    public Rgb Companion(bool dark) => dark ? Echo : lightEcho;
    public Rgb Background(bool dark) => dark
        ? new Rgb(0x090d16).Blend(Signal, .028f)
        : new Rgb(0xf5f7fa).Blend(Signal, .048f);
    public Rgb Active(bool dark) => dark
        ? new Rgb(0x090d16).Blend(Signal, .19f)
        : new Rgb(0xffffff).Blend(Signal, .21f);

    StudioTheme(string key, string name, int bright, int deep, int echo, int deepEcho, int edge)
    {
        Key = key;
        Name = name;
        Signal = new(bright);
        lightSignal = new(deep);
        Echo = new(echo);
        lightEcho = new(deepEcho);
        Edge = new(edge);
    }

    public readonly record struct Rgb(byte R, byte G, byte B)
    {
        public Rgb(int hex) : this((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex) { }
        public string Hex => $"#{R:x2}{G:x2}{B:x2}";
        public Rgb Blend(Rgb to, float t) => new(
            (byte)MathF.Round(R + (to.R - R) * t),
            (byte)MathF.Round(G + (to.G - G) * t),
            (byte)MathF.Round(B + (to.B - B) * t));
    }
}
