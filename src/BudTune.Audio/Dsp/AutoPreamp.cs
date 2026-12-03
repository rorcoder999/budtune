using BudTune.Audio.Model;

namespace BudTune.Audio.Dsp;

public static class AutoPreamp
{
    /// <summary>Preamp (dB, ≤ 0) that brings the curve's highest point to 0 dB.</summary>
    public static double Compute(double[] summedDb) => -Math.Max(0, summedDb.Max());

    /// <summary>
    /// Preamp for a band set (plus optional graphic points), evaluated on the grid AND at every band's centre,
    /// so narrow boosts that fall between grid points are not missed.
    /// </summary>
    public static double Compute(IReadOnlyList<EqBand> bands, IReadOnlyList<(double Hz, double Db)>? graphic = null)
    {
        var max = ResponseCurve.Sum(bands, graphic).Max();
        foreach (var centre in bands.Where(b => b.Enabled).Select(b => b.FreqHz))
        {
            var db = bands.Sum(b => Biquad.MagnitudeDb(b, centre));
            if (graphic is { Count: > 0 }) db += ResponseCurve.Interpolate(graphic, centre);
            max = Math.Max(max, db);
        }
        return -Math.Max(0, max);
    }
}
