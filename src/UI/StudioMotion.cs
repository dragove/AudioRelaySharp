using System.Diagnostics;
using AwAUI.Platform;
using AwAUI.UI;

namespace Relay;

// Request the next paint from the platform frame clock. Repainting a visible
// canvas does not reconcile the page, run layout or post work to an audio thread.
public sealed class StudioMotion : IDisposable
{
    readonly List<Ref<Element>> surfaces = new();
    UIHost? host;
    Func<float>? source;
    readonly Ref<Element> wave = new();
    readonly float[] peaks = new float[74];
    const int ColumnMs = 50;
    float pendingPeak;
    long sampleAt;
    long requestedAt;
    Timer? pace;
    bool scheduled;
    bool reduced;
    internal StudioTheme Theme { get; private set; } = StudioTheme.All[0];
    internal bool Dark { get; private set; } = true;
    bool initialized;
    Ref<Element>? preview;
    long previewStarted;
    const float SweepMs = 540;
    public bool Reduced => reduced || host?.Pipeline.StyleEngine.Environment.Media.PrefersReducedMotion == true;

    public void Mount(UIHost? window)
    {
        host = window;
        if (window == null) return;
        // Overlay thumbs float above the content, widen on hover and fade out
        // when idle. Leave the width at auto to retain the larger drag target.
        window.Pipeline.ScrollbarStyle = ScrollbarStyle.Overlay;
        window.FrameCompleted += Frame;
    }

    public void Dispose()
    {
        if (host != null) host.FrameCompleted -= Frame;
        host = null;
        pace?.Dispose();
        pace = null;
        scheduled = false;
        surfaces.Clear();
        source = null;
    }

    internal void Begin(bool reduceMotion, StudioTheme theme, bool dark)
    {
        reduced = reduceMotion;
        if (Reduced) previewStarted = 0;
        else if (initialized && (theme != Theme || Dark != dark)) previewStarted = Environment.TickCount64;
        Theme = theme;
        Dark = dark;
        initialized = true;
        preview = null;
        surfaces.Clear();
    }

    // Only the newly selected tile gets a short travelling pulse. No polling
    // or continuous canvas rendering is needed on the idle settings screen.
    internal Node Preview(StudioTheme item)
    {
        if (item != Theme || previewStarted == 0 || Environment.TickCount64 - previewStarted >= SweepMs)
            return new PaintSurface((ctx, r) => StudioArt.Swatch(ctx, r, item, Dark, 1)) { Class = "swatch-art" };

        preview = new Ref<Element>();
        surfaces.Add(preview);
        return new DrawingSurface(context =>
        {
            var progress = Math.Clamp((Environment.TickCount64 - previewStarted) / SweepMs, 0, 1);
            StudioArt.Swatch(context.DrawingContext, context.ContentBox, item, Dark, progress);
            if (progress >= 1) previewStarted = 0;
        }) { Class = "swatch-art", Ref = preview };
    }

    public DrawingSurface Canvas(string cls, Action<DrawingSurfacePaintContext> draw)
    {
        var reference = new Ref<Element>();
        surfaces.Add(reference);
        return new DrawingSurface(draw) { Class = cls, Ref = reference };
    }

    public DrawingSurface Wave(Func<float>? peak)
    {
        if ((source == null) != (peak == null)) Reset();
        source = peak;
        surfaces.Add(wave);
        return new DrawingSurface(DrawWave) { Class = "wave", Ref = wave };
    }

    void Reset()
    {
        Array.Clear(peaks);
        pendingPeak = 0;
        sampleAt = 0;
    }

    void Record()
    {
        if (source == null) return;
        long now = Environment.TickCount64;
        if (sampleAt == 0 || now - sampleAt > 500)
        {
            Reset();
            sampleAt = now;
        }
        pendingPeak = Math.Max(pendingPeak, source());
        int steps = (int)((now - sampleAt) / ColumnMs);
        if (steps < 1) return;
        sampleAt += steps * ColumnMs;
        Array.Copy(peaks, steps, peaks, 0, peaks.Length - steps);
        peaks.AsSpan(^steps..).Fill(pendingPeak);
        pendingPeak = 0;
    }

    void DrawWave(DrawingSurfacePaintContext context)
    {
        long now = Environment.TickCount64;
        float phase = Reduced ? 0f : (now % 120000) * (MathF.Tau / 120000f);
        float fraction = Reduced ? 1f : Math.Clamp((now - sampleAt) / (float)ColumnMs, 0f, 1f);
        StudioArt.DrawWave(context, source == null ? null : peaks, fraction, phase, Theme);
    }

    public bool Visible => host != null && (OperatingSystem.IsAndroid() ? host.Window.IsActive :
        host.Window.IsVisible && host.Window.WindowState != WindowState.Minimized);

    void Frame(UIHost sender)
    {
        if (scheduled || surfaces.Count == 0 || Reduced || !Visible) return;
        // Normal display clocks (including 120/144 Hz) pace the next paint.
        // Software surfaces on some compositors complete as soon as we draw.
        // In that case queue one wake-up instead of spinning the UI thread.
        var elapsed = Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds;
        if (elapsed < 6.5 && sender.Dispatcher is { } dispatcher)
        {
            scheduled = true;
            pace ??= new Timer(_ => dispatcher.Post(Resume));
            pace.Change((int)Math.Round(1000d / 60 - elapsed), Timeout.Infinite);
            return;
        }
        Repaint();
    }

    void Resume()
    {
        scheduled = false;
        if (!Reduced && Visible) Repaint();
    }

    // Reduced motion keeps metering useful at the much lower UI polling rate.
    public void SlowTick()
    {
        if (Reduced && Visible) Repaint();
    }

    void Repaint()
    {
        requestedAt = Stopwatch.GetTimestamp();
        foreach (var surface in surfaces)
        {
            if (surface == preview && previewStarted == 0) continue;
            if (surface.Current is not DrawingSurfaceElement { IsAttached: true, IsVisible: true } element ||
                !element.GetBoundingClientRect().Intersects(element.GetClippingRect())) continue;
            if (surface == wave)
            {
                if (Reduced && source == null) continue;
                Record();
            }
            element.InvalidatePaint();
        }
    }
}
