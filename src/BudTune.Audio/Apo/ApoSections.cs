using BudTune.Audio.Model;

namespace BudTune.Audio.Apo;

/// <summary>Equalizer APO text for each effect. Each method returns complete lines ending in '\n'.</summary>
public static class ApoSections
{
    public static string Preamp(double db) => $"Preamp: {Num.F(db)} dB\n";

    public static string Filter(EqBand b) => b.Type.HasGain()
        ? $"Filter: ON {b.Type.ApoCode()} Fc {Num.F(b.FreqHz)} Hz Gain {Num.F(b.GainDb)} dB Q {Num.F(b.Q)}\n"
        : $"Filter: ON {b.Type.ApoCode()} Fc {Num.F(b.FreqHz)} Hz Q {Num.F(b.Q)}\n";

    public static string GraphicEq(IReadOnlyList<(double Hz, double Db)> points)
        => "GraphicEQ: " + string.Join("; ", points.Select(p => $"{Num.F(p.Hz)} {Num.F(p.Db)}")) + "\n";

    public static EqBand BassShelf(BassSettings b) => new(FilterType.LowShelf, b.ShelfHz, b.ShelfDb, 0.71);

    public static string Loudness(LoudnessSettings l)
        => $"LoudnessCorrection: State 1 ReferenceLevel {l.ReferenceLevel} ReferenceOffset 0 Attenuation 1\n";

    /// <summary>Attenuates the quieter side; positive = right louder.</summary>
    public static string Balance(double balanceDb) => balanceDb > 0
        ? $"Channel: L\n{Preamp(-balanceDb)}Channel: all\n"
        : $"Channel: R\n{Preamp(balanceDb)}Channel: all\n";
}
