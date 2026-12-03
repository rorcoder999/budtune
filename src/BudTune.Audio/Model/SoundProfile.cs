namespace BudTune.Audio.Model;

/// <summary>Everything the sound engine does for one profile. BalanceDb &gt; 0 makes the right side louder.</summary>
public sealed record SoundProfile(
    string Name,
    bool Bypass,
    IReadOnlyList<EqBand> Bands,
    bool AutoPreamp,
    double ManualPreampDb,
    double BalanceDb,
    CorrectionSettings Correction,
    BassSettings Bass,
    ClaritySettings Clarity,
    LoudnessSettings Loudness,
    DynamicsSettings Dynamics,
    CrossfeedSettings Crossfeed,
    WideningSettings Widening,
    SurroundSettings Surround,
    BudSettings? Buds)
{
    public static SoundProfile Default(string name) => new(
        name, Bypass: false, Bands: Array.Empty<EqBand>(), AutoPreamp: true, ManualPreampDb: 0, BalanceDb: 0,
        new CorrectionSettings(false, "harman-ie-2019", 1),
        new BassSettings(false, 0),
        new ClaritySettings(false, 0),
        new LoudnessSettings(false),
        new DynamicsSettings(false, 0, LimiterEnabled: true),
        new CrossfeedSettings(false),
        new WideningSettings(false),
        new SurroundSettings(false, null),
        Buds: null);
}
