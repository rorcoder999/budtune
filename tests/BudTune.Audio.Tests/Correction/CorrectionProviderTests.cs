using BudTune.Audio.Correction;
using BudTune.Audio.Model;
using BudTune.Protocol.Features;

namespace BudTune.Audio.Tests.Correction;

public class CorrectionProviderTests
{
    private static readonly FrequencyResponse Measured = new([(20, 0), (150, 0), (200, -4), (800, -4), (1000, 0), (20000, 0)]);
    private static readonly FrequencyResponse FlatTarget = new([(20, 0), (20000, 0)]);

    private static CorrectionProvider Make(StateOffsets? offsets = null) =>
        new(Measured, new Dictionary<string, FrequencyResponse> { ["flat"] = FlatTarget }, offsets ?? new StateOffsets());

    private static SoundProfile With(CorrectionSettings c) => SoundProfile.Default("t") with { Correction = c };

    [Fact]
    public void Disabled_ReturnsNull() =>
        Assert.Null(Make().For(With(new CorrectionSettings(false, "flat", 1)), null, null));

    [Fact]
    public void UnknownTarget_ReturnsNull() =>
        Assert.Null(Make().For(With(new CorrectionSettings(true, "missing", 1)), null, null));

    [Fact]
    public void Enabled_ReturnsBuiltCurve_WithProfileStrengthAndBoostCap()
    {
        var curve = Make().For(With(new CorrectionSettings(true, "flat", 0.5, MaxBoostDb: 3)), null, null)!;
        var expected = CorrectionBuilder.Build(Measured, FlatTarget, 0.5, maxBoostDb: 3);
        Assert.Equal(expected, curve);
    }

    [Fact]
    public void StateOffset_IsAddedForTheCurrentStateOnly()
    {
        var offsets = new StateOffsets();
        offsets.Set(1, NoiseMode.AncHigh, [(20, 2), (20000, 2)]);
        var p = With(new CorrectionSettings(true, "flat", 1));
        var plain = Make(offsets).For(p, 1, NoiseMode.Off)!;
        var shifted = Make(offsets).For(p, 1, NoiseMode.AncHigh)!;
        for (var i = 0; i < plain.Count; i++) Assert.Equal(plain[i].Db + 2, shifted[i].Db, 9);
    }

    [Fact]
    public void Disabled_ReturnsNull_EvenWithAStateOffset()
    {
        var offsets = new StateOffsets();
        offsets.Set(null, NoiseMode.Transparency, [(1000, -1)]);
        Assert.Null(Make(offsets).For(With(new CorrectionSettings(false, "flat", 1)), null, NoiseMode.Transparency));
    }

    [Fact]
    public void LoadAssets_ComparesBudsAndTargetRelativeToTheirOwnRigsDiffuseField()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "BudTune.sln"))) dir = Path.GetDirectoryName(dir)!;
        var provider = CorrectionProvider.LoadAssets(Path.Combine(dir, "assets"), new StateOffsets());

        Assert.Equal(["autoeq-in-ear", "harman-ie-2019"], provider.TargetIds.Order());
        var curve = provider.For(With(new CorrectionSettings(true, "harman-ie-2019", 1)), null, null)!;
        double near(double hz) => curve.MinBy(p => Math.Abs(Math.Log(p.Hz / hz))).Db;
        // Raw curves alone would ask for +6 dB at 8.5 kHz (rig mismatch); compensated, the buds are above
        // the diffuse field there and Harman is below it, so the correction cuts.
        Assert.True(near(8500) < -2, $"8.5 kHz: {near(8500):0.0}");
        // Harman's bass shelf sits well above the buds' bass relative to diffuse field.
        Assert.True(near(60) > 3, $"60 Hz: {near(60):0.0}");
    }
}
