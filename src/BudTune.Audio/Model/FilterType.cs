namespace BudTune.Audio.Model;

public enum FilterType { Peak, LowShelf, HighShelf, LowPass, HighPass, Notch, AllPass }

public static class FilterTypeExtensions
{
    /// <summary>Equalizer APO filter code (Q-based variants for shelves and passes).</summary>
    public static string ApoCode(this FilterType t) => t switch
    {
        FilterType.Peak => "PK",
        FilterType.LowShelf => "LSC",
        FilterType.HighShelf => "HSC",
        FilterType.LowPass => "LPQ",
        FilterType.HighPass => "HPQ",
        FilterType.Notch => "NO",
        FilterType.AllPass => "AP",
        _ => throw new ArgumentOutOfRangeException(nameof(t)),
    };

    /// <summary>Whether the filter type uses the gain value.</summary>
    public static bool HasGain(this FilterType t) => t is FilterType.Peak or FilterType.LowShelf or FilterType.HighShelf;
}
