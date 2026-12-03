using System.Globalization;

namespace BudTune.Audio.Apo;

internal static class Num
{
    /// <summary>Invariant culture, at most 2 decimals ("1000", "0.71", "-2.25").</summary>
    public static string F(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Invariant culture, at most 4 decimals: mixing gains and plugin values ("0.5012").</summary>
    public static string F4(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
