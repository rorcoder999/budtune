namespace BudTune.Audio.Calibration;

public enum Ear { Left, Right }

/// <summary>Per-ear calibration curves (Hz, dB), applied to the left and right channels.</summary>
public sealed record EarCurves(IReadOnlyList<(double Hz, double Db)> Left, IReadOnlyList<(double Hz, double Db)> Right)
{
    public double MaxBoostDb => Left.Concat(Right).Select(p => p.Db).DefaultIfEmpty(0).Max();
}

/// <summary>
/// Turns the hearing thresholds found by the tone test into a gentle per-ear correction.
/// Raw thresholds mostly show the normal shape of human hearing (everyone needs ~20 dB more at 125 Hz than at
/// 3 kHz), so the ISO 226:2003 threshold of hearing is subtracted first; what remains is how this ear differs from
/// normal. offset = (threshold − reference) − median, clamped to ±maxBoost, then a 3-point moving average.
/// </summary>
public static class ThresholdCurve
{
    public static readonly double[] TestFrequencies = [125, 250, 500, 1000, 2000, 3000, 4000, 6000, 8000, 12000];

    // ISO 226:2003, threshold of hearing T_f (dB SPL, free field, frontal incidence), at its one-third-octave frequencies.
    private static readonly (double Hz, double Db)[] Iso226Threshold =
    [
        (20, 78.5), (25, 68.7), (31.5, 59.5), (40, 51.1), (50, 44.0), (63, 37.5), (80, 31.5), (100, 26.5),
        (125, 22.1), (160, 17.9), (200, 14.4), (250, 11.4), (315, 8.6), (400, 6.2), (500, 4.4), (630, 3.0),
        (800, 2.2), (1000, 2.4), (1250, 3.5), (1600, 1.7), (2000, -1.3), (2500, -4.2), (3150, -6.0), (4000, -5.4),
        (5000, -1.5), (6300, 6.0), (8000, 12.6), (10000, 13.9), (12500, 12.3),
    ];

    /// <summary>Normal threshold of hearing at <paramref name="hz"/> (log-frequency interpolation of ISO 226:2003).</summary>
    public static double ReferenceThresholdDb(double hz)
    {
        if (hz <= Iso226Threshold[0].Hz) return Iso226Threshold[0].Db;
        for (var i = 1; i < Iso226Threshold.Length; i++)
        {
            var (f1, d1) = Iso226Threshold[i];
            if (hz > f1) continue;
            var (f0, d0) = Iso226Threshold[i - 1];
            return d0 + (d1 - d0) * Math.Log(hz / f0) / Math.Log(f1 / f0);
        }
        return Iso226Threshold[^1].Db;
    }

    /// <param name="thresholdsDbfs">Level (dBFS) at which each frequency was first heard. Pass a frequency that was
    /// never heard as a level above the test's cap; the clamp limits its boost.</param>
    public static IReadOnlyList<(double Hz, double Db)> Build(IReadOnlyDictionary<double, double> thresholdsDbfs, double maxBoostDb = 6)
    {
        var freqs = thresholdsDbfs.Keys.Order().ToArray();
        if (freqs.Length == 0) return [];
        var rel = freqs.Select(f => thresholdsDbfs[f] - ReferenceThresholdDb(f)).ToArray();
        var median = Median(rel);
        var clamped = rel.Select(r => Math.Clamp(r - median, -maxBoostDb, maxBoostDb)).ToArray();
        var smoothed = new double[clamped.Length];
        for (var i = 0; i < clamped.Length; i++)
        {
            int from = Math.Max(0, i - 1), to = Math.Min(clamped.Length - 1, i + 1);
            smoothed[i] = clamped[from..(to + 1)].Average();
        }
        return freqs.Select((f, i) => (f, smoothed[i])).ToArray();
    }

    private static double Median(double[] v)
    {
        var s = v.Order().ToArray();
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
    }
}
