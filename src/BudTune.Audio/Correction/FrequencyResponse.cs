using System.Globalization;
using BudTune.Audio.Dsp;

namespace BudTune.Audio.Correction;

/// <summary>A measured or target frequency response: (Hz, dB) points, read in log frequency.</summary>
public sealed class FrequencyResponse
{
    public IReadOnlyList<(double Hz, double Db)> Points { get; }

    public FrequencyResponse(IReadOnlyList<(double Hz, double Db)> points)
    {
        if (points.Count == 0) throw new ArgumentException("A response needs at least one point.", nameof(points));
        Points = points.OrderBy(p => p.Hz).ToArray();
    }

    /// <summary>Reads a "frequency,raw" CSV (AutoEq format). Lines starting with '#' and the header are skipped.</summary>
    public static FrequencyResponse LoadCsv(string path)
    {
        var points = new List<(double, double)>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split(',');
            if (parts.Length < 2
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var hz)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var db))
                continue; // header or malformed line
            if (hz > 0) points.Add((hz, db));
        }
        return new FrequencyResponse(points);
    }

    /// <summary>this − other, evaluated at every frequency either response has a point at.</summary>
    public FrequencyResponse Minus(FrequencyResponse other) =>
        new(Points.Select(p => p.Hz).Union(other.Points.Select(p => p.Hz)).Distinct()
            .Select(hz => (hz, At(hz) - other.At(hz))).ToArray());

    /// <summary>Level at <paramref name="hz"/>, linear in log frequency, holding the end values outside the range.</summary>
    public double At(double hz) => ResponseCurve.Interpolate(Points, hz);
}
