using System.Numerics;
using BudTune.Audio.Model;

namespace BudTune.Audio.Dsp;

/// <summary>Magnitude response of RBJ "Audio EQ Cookbook" biquads — the same filters Equalizer APO runs.</summary>
public static class Biquad
{
    public static double MagnitudeDb(EqBand b, double freqHz, double sampleRate = 48000)
    {
        if (!b.Enabled) return 0;
        var (b0, b1, b2, a0, a1, a2) = Coefficients(b, sampleRate);
        var w = 2 * Math.PI * freqHz / sampleRate;
        var z1 = Complex.FromPolarCoordinates(1, -w);
        var z2 = Complex.FromPolarCoordinates(1, -2 * w);
        var h = (b0 + b1 * z1 + b2 * z2) / (a0 + a1 * z1 + a2 * z2);
        return 20 * Math.Log10(Math.Max(h.Magnitude, 1e-12));
    }

    private static (double, double, double, double, double, double) Coefficients(EqBand b, double fs)
    {
        var a = Math.Pow(10, b.GainDb / 40);
        var w0 = 2 * Math.PI * b.FreqHz / fs;
        var cos = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2 * b.Q);
        var sa = 2 * Math.Sqrt(a) * alpha;
        return b.Type switch
        {
            FilterType.Peak => (1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a),
            FilterType.LowShelf => (
                a * ((a + 1) - (a - 1) * cos + sa), 2 * a * ((a - 1) - (a + 1) * cos), a * ((a + 1) - (a - 1) * cos - sa),
                (a + 1) + (a - 1) * cos + sa, -2 * ((a - 1) + (a + 1) * cos), (a + 1) + (a - 1) * cos - sa),
            FilterType.HighShelf => (
                a * ((a + 1) + (a - 1) * cos + sa), -2 * a * ((a - 1) + (a + 1) * cos), a * ((a + 1) + (a - 1) * cos - sa),
                (a + 1) - (a - 1) * cos + sa, 2 * ((a - 1) - (a + 1) * cos), (a + 1) - (a - 1) * cos - sa),
            FilterType.LowPass => ((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha),
            FilterType.HighPass => ((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha),
            FilterType.Notch => (1, -2 * cos, 1, 1 + alpha, -2 * cos, 1 - alpha),
            FilterType.AllPass => (1 - alpha, -2 * cos, 1 + alpha, 1 + alpha, -2 * cos, 1 - alpha),
            _ => throw new ArgumentOutOfRangeException(nameof(b)),
        };
    }
}
