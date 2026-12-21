namespace Relay;

// AUHAL capture runs at the hardware clock. Keep both the filter and the exact fractional
// position across callbacks. With a 48 kHz device there is no resampler or filter delay.
internal sealed class MacPcm
{
    const int BatchFrames = 2048;
    readonly int channels, rate, taps, phases;
    readonly float[] kernel = [], historyL = [], historyR = [];
    readonly short[] samples = new short[BatchFrames * 2];
    int head, next;

    internal MacPcm(int rate, int channels)
    {
        if (channels is < 1 or > 2 || rate is < 8000 or > 384000)
            throw new IOException("Core Audio · unsupported device format");
        this.channels = channels;
        this.rate = rate;
        if (rate == Audio.Rate) return;

        // Windowed sinc. The cutoff follows the lower Nyquist frequency when downsampling.
        // 44.1 kHz uses 160 exact phases. Bound the table for unusual clock rates.
        int gcd = rate, rest = Audio.Rate;
        while (rest != 0) (gcd, rest) = (rest, gcd % rest);
        phases = Math.Min(1024, Audio.Rate / gcd);
        taps = 64 * Math.Max(1, (int)Math.Ceiling((double)rate / Audio.Rate));
        kernel = new float[phases * taps];
        historyL = new float[taps * 2];
        historyR = new float[taps * 2];
        double cutoff = 0.94 * Math.Min(1, (double)Audio.Rate / rate);
        for (int p = 0; p < phases; p++)
        {
            double sum = 0;
            for (int i = 0; i < taps; i++)
            {
                double angle = 2 * Math.PI * i / (taps - 1);
                double window = 0.42 - 0.5 * Math.Cos(angle) + 0.08 * Math.Cos(2 * angle);
                double x = Math.PI * cutoff * (i + (double)p / phases - taps / 2);
                double value = window * (Math.Abs(x) < 1e-12 ? 1 : Math.Sin(x) / x);
                kernel[p * taps + i] = (float)value;
                sum += value;
            }
            for (int i = 0; i < taps; i++) kernel[p * taps + i] /= (float)sum;
        }
    }

    static short Quantize(float value) => float.IsFinite(value)
        ? (short)Math.Clamp(MathF.Round(value * 32768f), short.MinValue, short.MaxValue) : (short)0;

    internal void Capture(ReadOnlySpan<float> input, AudioRing ring)
    {
        int n = 0;
        for (int i = 0; i < input.Length; i += channels)
        {
            float left = input[i], right = input[i + channels - 1];
            if (rate == Audio.Rate)
            {
                samples[n++] = Quantize(left);
                samples[n++] = Quantize(right);
                if (n == samples.Length) { ring.Write(samples); n = 0; }
                continue;
            }
            if (--head < 0) head = taps - 1;
            historyL[head] = historyL[head + taps] = float.IsFinite(left) ? left : 0;
            historyR[head] = historyR[head + taps] = float.IsFinite(right) ? right : 0;
            for (; next < Audio.Rate; next += rate)
            {
                int offset = next * phases / Audio.Rate * taps;
                float l = 0, r = 0;
                for (int k = 0; k < taps; k++)
                {
                    float coefficient = kernel[offset + k];
                    l += historyL[head + k] * coefficient;
                    r += historyR[head + k] * coefficient;
                }
                samples[n++] = Quantize(l);
                samples[n++] = Quantize(r);
                if (n == samples.Length) { ring.Write(samples); n = 0; }
            }
            next -= Audio.Rate;
        }
        if (n != 0) ring.Write(samples.AsSpan(0, n));
    }

    // AUHAL converts our 48 kHz output to the active hardware rate. Underruns are zero-filled by AudioRing.
    internal static void Play(Span<float> output, int channels, Span<short> scratch, AudioRing ring)
    {
        scratch = scratch[..(output.Length / channels * 2)];
        ring.ReadPlayback(scratch);
        if (channels == 2)
        {
            for (int i = 0; i < output.Length; i++) output[i] = scratch[i] * (1f / 32768);
        }
        else
        {
            for (int i = 0; i < output.Length; i++) output[i] = (scratch[2*i] + scratch[2*i + 1]) * (1f / 65536);
        }
    }
}
