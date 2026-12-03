using System.Globalization;

namespace BudTune.Audio.Apo;

internal static class Num
{
    /// <summary>Invariant culture, at most 2 decimals ("1000", "0.71", "-2.25").</summary>
    public static string F(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
}
