using AwAUI;
using AwAUI.Graphics;
using AwAUI.UI;

namespace Relay;

public static class StudioArt
{
    static readonly Stroke hair = new(1.2f);
    static readonly Stroke line = new(2.2f, StrokeCap.Round);
    static readonly Stroke bar = new(3.4f, StrokeCap.Round);

    static Color Ink(StudioTheme.Rgb rgb, float alpha = 1) =>
        new(rgb.R / 255f, rgb.G / 255f, rgb.B / 255f, alpha);

    internal static PaintSurface Mark(StudioTheme theme) => new((ctx, r) =>
    {
        ReadOnlySpan<float> heights = [0.20f, 0.52f, 0.88f, 0.38f, 0.68f, 0.22f];
        for (int i = 0; i < heights.Length; i++)
        {
            float y = r.Height * 0.5f, h = y * heights[i], x = r.X + (i + .5f) * r.Width / heights.Length;
            ctx.DrawLine(new(x, r.Y + y - h), new(x, r.Y + y + h), Ink(theme.Signal), bar);
        }
    }) { Class = "brandmark" };

    internal static void Swatch(DrawingContext ctx, Rect r, StudioTheme theme, bool dark, float progress)
    {
        if (r.Width < 1 || r.Height < 1) return;
        Span<Point> points = stackalloc Point[57];
        var accent = theme.Accent(dark);
        float phase = theme.Signal.R / 95f;
        float sweep = 1.55f * progress - .26f;
        for (int j = 8; j >= 0; j--)
        {
            float layer = j / 8f;
            for (int i = 0; i < points.Length; i++)
            {
                float x = i / (points.Length - 1f);
                float d = (x - sweep) * 8;
                float pulse = progress is > 0 and < 1 ? MathF.Exp(-d * d) : 0;
                float y = MathF.Sin(8.5f * x + phase - 1.7f * layer)
                    + .46f * MathF.Cos(16 * x - phase - 2.3f * layer);
                points[i] = new(r.X + x * r.Width, r.Y + r.Height * (.47f + .18f * layer +
                    (.167f + .055f * pulse) * y - .09f * pulse));
            }
            var shade = accent.Blend(theme.Companion(dark), layer);
            ctx.DrawPolyline(points, Ink(shade, j == 0 ? .98f : .58f - .43f * layer), j == 0 ? line : hair);
        }
        if (sweep is > 0 and < 1)
        {
            var p = points[(int)MathF.Round(sweep * (points.Length - 1))];
            ctx.FillCircle(p, 7, Ink(accent, .18f));
            ctx.FillCircle(p, 3, Ink(accent));
        }
    }

    internal static void Radar(DrawingContext ctx, Rect r, float progress, StudioTheme theme, bool dark)
    {
        var center = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var accent = theme.Accent(dark);
        for (int i = 3; i > 0; i--) ctx.FillCircle(center, i * 11, Ink(accent, .08f));
        float pulse = MathF.Sin(progress * MathF.PI);
        if (pulse > 0)
        {
            ctx.FillCircle(center, 5 + 30 * progress, Ink(accent, .14f * pulse));
            float angle = progress * MathF.Tau - MathF.PI / 2;
            ctx.DrawLine(center, new Point(center.X + 32 * MathF.Cos(angle), center.Y + 32 * MathF.Sin(angle)),
                Ink(accent, .68f * pulse), hair);
        }
        ctx.FillCircle(center, 6 + 1.5f * pulse, Ink(accent));
        ctx.FillCircle(new(center.X + 22, center.Y - 13), 3 + pulse, Ink(theme.Companion(dark)));
        ctx.FillCircle(new(center.X - 17, center.Y + 10), 2 + pulse, Ink(accent,.8f));
    }

    // The slow carrier is decorative. The foreground only uses measured audio
    // peaks once connected. Interpolate between time columns at the display rate.
    internal static void DrawWave(DrawingSurfacePaintContext context, float[]? history, float fraction, float phase, StudioTheme theme)
    {
        var ctx = context.DrawingContext;
        var r = context.ContentBox;
        if (r.Width < 1 || r.Height < 1) return;
        float mid = r.Y + r.Height * .51f, top = r.Height * .39f;
        float swell = .72f * MathF.Sin(phase * 17), bend = phase * 11;
        int segments = Math.Clamp((int)(r.Width / 5), 48, 104);
        Span<Point> points = stackalloc Point[segments + 1];
        Span<float> envelope = stackalloc float[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float s = MathF.Sin(u * MathF.PI);
            envelope[i] = top * s * s;
        }
        const int layers = 13;
        for (int j = layers - 1; j >= 0; j--)
        {
            float t = j / (layers - 1f);
            var color = Ink(theme.Signal.Blend(theme.Echo, t),
                .20f + .55f * MathF.Pow(1 - t, 4));
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float offset = .76f * MathF.Sin(13 * u - 2.4f + t * 3.4f + swell)
                    + .26f * MathF.Sin(27 * u - 5 * t - bend)
                    + .10f * MathF.Cos(36 * u + t * 5 + phase * 23);
                points[i] = new(r.X + u * r.Width, mid + envelope[i] * offset);
            }
            ctx.DrawPolyline(points, color, hair);
        }
        int bars = Math.Clamp((int)(r.Width / 6), 10, 96);
        var highlight = theme.Signal.Blend(new(0xffffff), .17f);
        for (int i = 0; i < bars; i++)
        {
            float u = (i + .5f) / bars;
            float edge = MathF.Sin(MathF.PI * u);
            float amp;
            if (history == null)
                amp = edge * edge * (.17f + .66f * MathF.Abs(MathF.Sin(9.3f * u + swell) *
                    MathF.Cos(53 * u + phase * 14)) + .09f * MathF.Sin(i * 3.1f + phase * 37));
            else
            {
                float index = u * (history.Length - 2) + fraction;
                int k = (int)index;
                amp = history[k] + (history[k + 1] - history[k]) * (index - k);
            }
            float x = r.X + u * r.Width, h = .4f + top * amp * .86f;
            ctx.DrawLine(new(x, mid - h), new(x, mid + h), Ink(highlight, .38f + .6f * edge), line);
        }
    }

    internal static void DrawMeter(DrawingSurfacePaintContext context, float peak, StudioTheme theme, bool dark)
    {
        var r = context.ContentBox;
        var ctx = context.DrawingContext;
        const int count = 70;
        Span<Rect> segments = stackalloc Rect[count];
        float w = r.Width / count;
        for (int i = 0; i < count; i++)
            segments[i] = new(r.X + i * w, r.Y, Math.Max(1, w - 2), r.Height);
        int on = Math.Clamp((int)MathF.Ceiling(peak * count), 0, count);
        int normal = Math.Min(on, 55), amber = Math.Min(on, 65);
        ctx.FillRects(segments[..normal], Ink(theme.Accent(dark)));
        ctx.FillRects(segments[normal..amber], Color.FromRgb(244,194,99));
        ctx.FillRects(segments[amber..on], Color.FromRgb(250,119,102));
        ctx.FillRects(segments[on..], dark ? Color.FromRgb(56,67,81) : Color.FromRgb(205,219,224));
    }

    internal static void DrawChart(DrawingSurfacePaintContext context, float[]? queue, float[] rtt, float limit, float shift, StudioTheme theme, bool dark)
    {
        var ctx = context.DrawingContext;
        var r = context.ContentBox;
        var grid = dark ? Color.FromRgb(56,71,85) : Color.FromRgb(217,225,231);
        for (int i = 0; i <= 4; i++)
        {
            float y = r.Y + r.Height * i / 4;
            ctx.DrawLine(new(r.X, y), new(r.Right, y), grid, hair);
        }
        void Trace(float[] values, Color ink)
        {
            // Keep an extra sample on the left and interpolate the incoming
            // segment on the right. Content clipping hides the leading margin.
            Span<Point> points = stackalloc Point[values.Length];
            float dx = r.Width / (values.Length - 2);
            for (int i = 0; i < points.Length; i++)
                points[i] = new(r.X + (i - shift) * dx, r.Y + 3 + (r.Height - 6) * (1 - values[i] / limit));
            ctx.DrawPolyline(points, ink, line);
        }
        if (queue != null) Trace(queue, Ink(theme.Accent(dark)));
        Trace(rtt, Ink(theme.Companion(dark)));
    }
}
