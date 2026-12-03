using BudTune.Audio.Model;

namespace BudTune.Audio.Dsp;

public static class ResponseCurve
{
    /// <summary>240 log-spaced points from 20 Hz to 20 kHz.</summary>
    public static readonly double[] Frequencies =
        Enumerable.Range(0, 240).Select(i => 20 * Math.Pow(1000, i / 239.0)).ToArray();

    /// <summary>Summed response in dB at <see cref="Frequencies"/>, plus optional graphic-EQ points.</summary>
    public static double[] Sum(IEnumerable<EqBand> bands, IReadOnlyList<(double Hz, double Db)>? graphic = null)
    {
        var list = bands.ToList();
        var result = new double[Frequencies.Length];
        for (var i = 0; i < Frequencies.Length; i++)
        {
            var f = Frequencies[i];
            var db = 0.0;
            foreach (var b in list) db += Biquad.MagnitudeDb(b, f);
            if (graphic is { Count: > 0 }) db += Interpolate(graphic, f);
            result[i] = db;
        }
        return result;
    }

    /// <summary>Linear interpolation in log-frequency; holds the end values outside the points' range.</summary>
    public static double Interpolate(IReadOnlyList<(double Hz, double Db)> points, double hz)
    {
        if (hz <= points[0].Hz) return points[0].Db;
        if (hz >= points[^1].Hz) return points[^1].Db;
        for (var i = 1; i < points.Count; i++)
        {
            if (hz > points[i].Hz) continue;
            var (f0, d0) = points[i - 1];
            var (f1, d1) = points[i];
            var t = Math.Log(hz / f0) / Math.Log(f1 / f0);
            return d0 + t * (d1 - d0);
        }
        return points[^1].Db;
    }
}
