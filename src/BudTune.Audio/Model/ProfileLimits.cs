namespace BudTune.Audio.Model;

/// <summary>
/// The safe ranges for every profile value, the same as the UI's. Profiles also arrive from files (profiles.json,
/// imported profiles) that the UI never saw, so the config writer and the profile store pass every profile through
/// <see cref="Sanitize"/>: missing sections get their defaults, out-of-range values are clamped, unusable bands
/// (NaN, infinity) are dropped.
/// </summary>
public static class ProfileLimits
{
    public const double MaxBandGainDb = 24, MinQ = 0.1, MaxQ = 20, MinHz = 20, MaxHz = 20000;
    public const double MinManualPreampDb = -30, MaxBalanceDb = 12, MaxWidth = 2, MaxRoomMix = 0.6;

    public static SoundProfile Sanitize(SoundProfile p)
    {
        var name = string.IsNullOrWhiteSpace(p.Name) ? "Profile" : p.Name;
        var d = SoundProfile.Default(name);
        var bass = p.Bass ?? d.Bass;
        var cross = p.Crossfeed ?? d.Crossfeed;
        var widen = p.Widening ?? d.Widening;
        var corr = p.Correction ?? d.Correction;
        var dyn = p.Dynamics ?? d.Dynamics;
        var loud = p.Loudness ?? d.Loudness;
        var clarity = p.Clarity ?? d.Clarity;
        return p with
        {
            Name = name,
            Bands = (p.Bands ?? []).Where(b => b is not null && double.IsFinite(b.FreqHz) && double.IsFinite(b.GainDb) && double.IsFinite(b.Q)
                                               && Enum.IsDefined(b.Type))
                .Select(b => b with
                {
                    FreqHz = Math.Clamp(b.FreqHz, MinHz, MaxHz),
                    GainDb = Math.Clamp(b.GainDb, -MaxBandGainDb, MaxBandGainDb),
                    Q = Math.Clamp(b.Q, MinQ, MaxQ),
                }).ToArray(),
            ManualPreampDb = Clamp(p.ManualPreampDb, MinManualPreampDb, 0, 0),
            BalanceDb = Clamp(p.BalanceDb, -MaxBalanceDb, MaxBalanceDb, 0),
            Correction = corr with
            {
                TargetId = corr.TargetId ?? d.Correction.TargetId,
                Strength = Clamp(corr.Strength, 0, 1, 1),
                MaxBoostDb = Clamp(corr.MaxBoostDb, 0, 12, 6),
            },
            Bass = bass with
            {
                ShelfDb = Clamp(bass.ShelfDb, 0, 12, 0),
                ShelfHz = Clamp(bass.ShelfHz, 40, 250, 105),
                PsychoAmount = Clamp(bass.PsychoAmount, 0, 1, 0),
            },
            Clarity = clarity with { Amount = Clamp(clarity.Amount, 0, 1, 0) },
            Loudness = loud with { ReferenceLevel = Math.Clamp(loud.ReferenceLevel, 60, 90) },
            Dynamics = dyn with { CompressorAmount = Clamp(dyn.CompressorAmount, 0, 1, 0) },
            Crossfeed = cross with
            {
                LevelDb = Clamp(cross.LevelDb, -15, -2, -6),
                CutoffHz = Clamp(cross.CutoffHz, 300, 1500, 700),
                DelayMs = Clamp(cross.DelayMs, 0, 1, 0.3),
            },
            Widening = widen with
            {
                Width = Clamp(widen.Width, 0, MaxWidth, 1),
                Room = Enum.IsDefined(widen.Room) ? widen.Room : RoomSize.None,
                RoomMix = Clamp(widen.RoomMix, 0, MaxRoomMix, 0),
            },
            Surround = p.Surround ?? d.Surround,
        };
    }

    private static double Clamp(double v, double lo, double hi, double fallback) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;
}
