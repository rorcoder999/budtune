using BudTune.Audio.Model;

namespace BudTune.Audio.Profiles;

public static class BuiltInProfiles
{
    public static IReadOnlyList<SoundProfile> All { get; } =
    [
        SoundProfile.Default("Music") with
        {
            Correction = new CorrectionSettings(true, "harman-ie-2019", 1),
            Bass = new BassSettings(true, 3),
        },
        SoundProfile.Default("Gaming") with
        {
            Correction = new CorrectionSettings(true, "harman-ie-2019", 1),
            Surround = new SurroundSettings(true, null), // applies when an HRIR set is available
            Buds = new BudSettings(Noise: null, EqPreset: null, GameMode: true),
        },
        SoundProfile.Default("Movies") with
        {
            Loudness = new LoudnessSettings(true),
            Widening = new WideningSettings(true, 1.3, RoomSize.Medium, 0.2),
        },
        // Calls use the hands-free endpoint; the engine leaves call audio untouched.
        SoundProfile.Default("Calls") with { Bypass = true },
    ];
}
