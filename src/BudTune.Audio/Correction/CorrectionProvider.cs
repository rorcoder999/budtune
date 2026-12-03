using BudTune.Audio.Dsp;
using BudTune.Audio.Model;
using BudTune.Protocol.Features;

namespace BudTune.Audio.Correction;

/// <summary>
/// The correction curve the sound engine applies: the buds' measurement corrected toward the profile's target,
/// plus the offset stored for the buds' current state (onboard EQ preset × noise mode).
/// </summary>
public sealed class CorrectionProvider
{
    private readonly FrequencyResponse _measured;
    private readonly IReadOnlyDictionary<string, FrequencyResponse> _targets;
    private readonly Dictionary<(string, double, double), IReadOnlyList<(double Hz, double Db)>> _cache = new();
    private readonly object _gate = new();

    public StateOffsets Offsets { get; }

    /// <summary>Target ids available to pick from (e.g. "harman-ie-2019").</summary>
    public IReadOnlyCollection<string> TargetIds => _targets.Keys.ToArray();

    public CorrectionProvider(FrequencyResponse measured, IReadOnlyDictionary<string, FrequencyResponse> targets, StateOffsets offsets)
    {
        _measured = measured;
        _targets = targets;
        Offsets = offsets;
    }

    /// <summary>
    /// Loads the buds' measurement and every assets/targets/*.csv (id = file name). Each side is taken relative to
    /// the diffuse field of the rig it was made on (iXBT's own compensation curve for the buds, ISO 11904-1 for the
    /// AutoEq targets), so the difference between two rigs does not end up in the correction.
    /// </summary>
    public static CorrectionProvider LoadAssets(string assetsDir, StateOffsets offsets)
    {
        var m = Path.Combine(assetsDir, "measurements");
        var measured = FrequencyResponse.LoadCsv(Path.Combine(m, "realme-buds-air-5-ixbt.csv"))
            .Minus(FrequencyResponse.LoadCsv(Path.Combine(m, "ixbt-rig-diffuse-field.csv")));
        var t = Path.Combine(assetsDir, "targets");
        var targetDf = FrequencyResponse.LoadCsv(Path.Combine(t, "reference", "diffuse-field-iso-11904-1.csv"));
        var targets = Directory.EnumerateFiles(t, "*.csv")
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => FrequencyResponse.LoadCsv(f).Minus(targetDf));
        return new CorrectionProvider(measured, targets, offsets);
    }

    /// <summary>Null when correction is off or the target is unknown.</summary>
    public IReadOnlyList<(double Hz, double Db)>? For(SoundProfile p, int? eqPreset, NoiseMode? noise)
    {
        var c = p.Correction;
        if (!c.Enabled || !_targets.TryGetValue(c.TargetId, out var target)) return null;

        IReadOnlyList<(double Hz, double Db)> curve;
        lock (_gate)
        {
            var key = (c.TargetId, c.Strength, c.MaxBoostDb);
            if (!_cache.TryGetValue(key, out curve!))
                _cache[key] = curve = CorrectionBuilder.Build(_measured, target, c.Strength, c.MaxBoostDb);
        }

        var offset = Offsets.For(eqPreset, noise);
        return offset.Count == 0 ? curve : curve.Select(pt => (pt.Hz, pt.Db + ResponseCurve.Interpolate(offset, pt.Hz))).ToArray();
    }
}
