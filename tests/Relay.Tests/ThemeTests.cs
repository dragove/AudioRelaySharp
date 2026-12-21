using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public class ThemeTests
{
    [TestMethod]
    public void ThemesRoundTripWithoutChangingOlderAudioPreferences()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "settings.json"),
                """{"Dark":false,"Codec":9,"BufferMs":95,"CustomBuffer":true,"Volume":63}""");
            var original = new Profile(dir.FullName);
            using var certificate = original.Certificate;
            var initial = original.Read;
            Assert.AreEqual("mint", initial.Theme);
            Assert.IsFalse(initial.Dark);
            Assert.AreEqual(EncodingMode.Opus450, initial.Codec);

            foreach (var item in StudioTheme.All)
            {
                original.Update(c => c with { Theme = item.Key, ReduceMotion = true });
                var restored = new Profile(dir.FullName);
                using var copy = restored.Certificate;
                Assert.AreSame(item, StudioTheme.Find(restored.Read.Theme));
                Assert.IsFalse(restored.Read.Dark);
                Assert.IsTrue(restored.Read.ReduceMotion);
                Assert.AreEqual(initial.Defaults(false), restored.Read.Defaults(false));
                Assert.AreEqual(initial.Volume, restored.Read.Volume);
                Assert.AreEqual(original.Id, restored.Id);
            }
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void UnrecognizedThemesUseTheBuiltInDefault()
    {
        var fallback = StudioTheme.Find(new Config().Theme);
        Assert.AreEqual("mint", fallback.Key);
        Assert.AreSame(fallback, StudioTheme.Find(null));
        Assert.AreSame(fallback, StudioTheme.Find(""));
        Assert.AreSame(fallback, StudioTheme.Find("ocean light"));
    }

    [TestMethod]
    public void ThemeTextKeepsContrastInBothModes()
    {
        static double Linear(byte value)
        {
            double v = value / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Luminance(StudioTheme.Rgb c) =>
            .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        static double Ratio(StudioTheme.Rgb fg, StudioTheme.Rgb bg)
        {
            var a = Luminance(fg);
            var b = Luminance(bg);
            return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        }
        foreach (var theme in StudioTheme.All)
        foreach (bool dark in new[] { true, false })
        {
            var accent = theme.Accent(dark);
            string label = $"{theme.Key}, dark={dark}";
            Assert.IsGreaterThanOrEqualTo(4.5, Ratio(accent, theme.Active(dark)), label);
            Assert.IsGreaterThanOrEqualTo(4.5, Ratio(accent, theme.Background(dark)), label);
            Assert.IsGreaterThanOrEqualTo(4.5, Ratio(theme.Companion(dark), theme.Background(dark)), label);
        }
    }
}
