namespace BudTune.Audio.Correction;

/// <summary>Builds a correction curve that moves a measured response toward a target.</summary>
public static class CorrectionBuilder
{
    public const int OutputPoints = 64;
    private const int GridPoints = 480;          // ≈ 48 points per octave
    private const double SmoothingOctaves = 1.0 / 6;

    /// <summary>
    /// In-ear measurements above ~10 kHz depend on insertion depth and the rig, so the correction fades
    /// (linearly in log frequency) from full at <see cref="FadeStartHz"/> to none at <see cref="FadeEndHz"/>.
    /// </summary>
    public const double FadeStartHz = 10000, FadeEndHz = 16000;

    /// <summary>
    /// target − measured, smoothed to 1/6 octave, shifted so 1 kHz is 0 dB, clamped to [−maxCut, +maxBoost],
    /// faded out above 10 kHz, scaled by <paramref name="strength"/> (0–1), sampled at 64 log-spaced points from 20 Hz to 20 kHz.
    /// </summary>
    public static IReadOnlyList<(double Hz, double Db)> Build(
        FrequencyResponse measured, FrequencyResponse target, double strength, double maxBoostDb = 6, double maxCutDb = 12)
    {
        strength = Math.Clamp(strength, 0, 1);
        var grid = LogSpaced(GridPoints);
        var diff = grid.Select(f => target.At(f) - measured.At(f)).ToArray();
        var smooth = Smooth(grid, diff, SmoothingOctaves);

        var curve = grid.Zip(smooth, (f, d) => (f, d)).ToArray();
        var at1k = Dsp.ResponseCurve.Interpolate(curve, 1000);

        return LogSpaced(OutputPoints)
            .Select(f => (f, Math.Clamp(Dsp.ResponseCurve.Interpolate(curve, f) - at1k, -maxCutDb, maxBoostDb) * Fade(f) * strength))
            .ToArray();
    }

    private static double Fade(double hz) =>
        Math.Clamp(Math.Log(FadeEndHz / hz) / Math.Log(FadeEndHz / FadeStartHz), 0, 1);

    private static double[] LogSpaced(int n) =>
        Enumerable.Range(0, n).Select(i => 20 * Math.Pow(1000, i / (double)(n - 1))).ToArray();

    /// <summary>Moving average over a window <paramref name="octaves"/> wide, centred on each point.</summary>
    private static double[] Smooth(double[] f, double[] v, double octaves)
    {
        var half = Math.Pow(2, octaves / 2);
        var result = new double[v.Length];
        for (var i = 0; i < v.Length; i++)
        {
            double sum = 0;
            var n = 0;
            for (var j = 0; j < v.Length; j++)
            {
                if (f[j] < f[i] / half || f[j] > f[i] * half) continue;
                sum += v[j];
                n++;
            }
            result[i] = sum / n;
        }
        return result;
    }
}
