using BudTune.Audio.Correction;
using BudTune.Protocol.Features;

namespace BudTune.Audio.Tests.Correction;

public class CorrectionTests
{
    private static FrequencyResponse Flat(double db = 0) => new([(20, db), (20000, db)]);

    /// <summary>A flat response with a dip of <paramref name="depth"/> dB spanning 200–800 Hz (wide enough to survive smoothing).</summary>
    private static FrequencyResponse WithDip(double depth) =>
        new([(20, 0), (150, 0), (200, depth), (800, depth), (1000, 0), (20000, 0)]);

    private static double ValueNear(IReadOnlyList<(double Hz, double Db)> curve, double hz) =>
        curve.MinBy(p => Math.Abs(Math.Log(p.Hz / hz))).Db;

    [Fact]
    public void Build_IdenticalCurves_IsFlat()
    {
        var curve = CorrectionBuilder.Build(WithDip(-5), WithDip(-5), strength: 1);
        Assert.Equal(64, curve.Count);
        Assert.All(curve, p => Assert.Equal(0, p.Db, 6));
    }

    [Fact]
    public void Build_ClampsBoostTo6dB()
    {
        var curve = CorrectionBuilder.Build(measured: WithDip(-15), target: Flat(), strength: 1);
        Assert.Equal(6, ValueNear(curve, 400), 6);
        Assert.True(curve.Max(p => p.Db) <= 6 + 1e-9);
    }

    [Fact]
    public void Build_ClampsCutTo12dB()
    {
        var curve = CorrectionBuilder.Build(measured: WithDip(+20), target: Flat(), strength: 1);
        Assert.Equal(-12, ValueNear(curve, 400), 6);
    }

    [Fact]
    public void Build_StrengthHalf_HalvesCurve()
    {
        var full = CorrectionBuilder.Build(WithDip(-4), Flat(), strength: 1);
        var half = CorrectionBuilder.Build(WithDip(-4), Flat(), strength: 0.5);
        for (var i = 0; i < full.Count; i++) Assert.Equal(full[i].Db / 2, half[i].Db, 9);
        Assert.True(ValueNear(full, 400) > 3);
    }

    [Fact]
    public void Build_NormalisedAt1kHz()
    {
        // Target is 5 dB above measured everywhere: a pure level offset, which correction must ignore.
        var curve = CorrectionBuilder.Build(Flat(0), Flat(5), strength: 1);
        Assert.All(curve, p => Assert.Equal(0, p.Db, 6));
        var tilted = CorrectionBuilder.Build(Flat(0), new FrequencyResponse([(20, -3), (1000, 2), (20000, 4)]), strength: 1);
        Assert.InRange(ResponseInterp(tilted, 1000), -0.1, 0.1); // read between the two samples around 1 kHz
        Assert.True(ValueNear(tilted, 20) < -2); // the shape survives
    }

    [Fact]
    public void Build_FadesCorrectionAbove10kHz_ToZeroAt16kHz()
    {
        // Target 4 dB above measured from 2 kHz up (a treble shelf), so 1 kHz normalisation leaves the treble at +4.
        var target = new FrequencyResponse([(20, 0), (1500, 0), (2000, 4), (20000, 4)]);
        var curve = CorrectionBuilder.Build(Flat(), target, strength: 1);
        Assert.Equal(4, ValueNear(curve, 8000), 6);
        var at12k = ResponseInterp(curve, 12650); // halfway (in log f) between 10 and 16 kHz
        Assert.InRange(at12k, 1.6, 2.4);
        Assert.Equal(0, ValueNear(curve, 18000), 6);
        Assert.Equal(0, curve[^1].Db, 6);
    }

    [Fact]
    public void Minus_SubtractsOnTheUnionOfBothGrids()
    {
        var a = new FrequencyResponse([(100, 10), (1000, 20)]);
        var b = new FrequencyResponse([(100, 1), (300, 5), (1000, 2)]);
        var d = a.Minus(b);
        Assert.Equal(9, d.At(100), 9);
        Assert.Equal(a.At(300) - 5, d.At(300), 9);
        Assert.Equal(18, d.At(1000), 9);
        Assert.Equal(3, d.Points.Count);
    }

    [Fact]
    public void Build_SamplesAt64LogSpacedPointsFrom20HzTo20kHz()
    {
        var curve = CorrectionBuilder.Build(Flat(), Flat(), strength: 1);
        Assert.Equal(20, curve[0].Hz, 6);
        Assert.Equal(20000, curve[^1].Hz, 3);
        Assert.Equal(curve[1].Hz / curve[0].Hz, curve[40].Hz / curve[39].Hz, 6);
    }

    [Fact]
    public void LoadCsv_SkipsCommentsAndHeader_InterpolatesInLogFrequency()
    {
        var path = Path.Combine(Path.GetTempPath(), $"budtune-fr-{Guid.NewGuid():N}.csv");
        File.WriteAllText(path, "# digitised\nfrequency,raw\n100,0\n1000,10\n");
        try
        {
            var fr = FrequencyResponse.LoadCsv(path);
            Assert.Equal(5, fr.At(Math.Sqrt(100 * 1000)), 6);
            Assert.Equal(0, fr.At(20), 6);
            Assert.Equal(10, fr.At(20000), 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void LoadCsv_BundledMeasurementAndTargets_Parse()
    {
        var root = FindRepoRoot();
        var measured = FrequencyResponse.LoadCsv(Path.Combine(root, "assets", "measurements", "realme-buds-air-5-ixbt.csv"));
        Assert.Equal(0, measured.At(1000), 0);
        foreach (var t in new[] { "harman-ie-2019", "autoeq-in-ear" })
            Assert.InRange(FrequencyResponse.LoadCsv(Path.Combine(root, "assets", "targets", t + ".csv")).At(1000), -1, 1);
    }

    [Fact]
    public void StateOffsets_UnknownState_IsFlat()
    {
        var offsets = new StateOffsets();
        Assert.Empty(offsets.For(3, NoiseMode.AncHigh));
        Assert.Empty(offsets.For(null, null));
    }

    [Fact]
    public void StateOffsets_SetThenFor_ReturnsCurveForThatStateOnly()
    {
        var offsets = new StateOffsets();
        offsets.Set(2, NoiseMode.AncNormal, [(100, -2), (1000, 0)]);
        Assert.Equal([(100.0, -2.0), (1000.0, 0.0)], offsets.For(2, NoiseMode.AncNormal));
        Assert.Empty(offsets.For(2, NoiseMode.Off));
        Assert.Empty(offsets.For(null, NoiseMode.AncNormal));
    }

    [Fact]
    public void StateOffsets_SaveLoad_RoundTripsAndKeepsOtherCalibrationKeys()
    {
        var path = Path.Combine(Path.GetTempPath(), $"budtune-cal-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{"ears":{"left":[1,2]}}""");
        try
        {
            var offsets = new StateOffsets();
            offsets.Set(null, NoiseMode.Transparency, [(3000, 1.5)]);
            offsets.Save(path);
            var loaded = StateOffsets.Load(path);
            Assert.Equal([(3000.0, 1.5)], loaded.For(null, NoiseMode.Transparency));
            Assert.Contains("\"ears\"", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StateOffsets_Load_MissingFile_IsEmpty() =>
        Assert.Empty(StateOffsets.Load(Path.Combine(Path.GetTempPath(), $"nope-{Guid.NewGuid():N}.json")).For(1, NoiseMode.Off));

    private static double ResponseInterp(IReadOnlyList<(double Hz, double Db)> curve, double hz) =>
        BudTune.Audio.Dsp.ResponseCurve.Interpolate(curve, hz);

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "BudTune.sln"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }
}
