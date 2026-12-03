using BudTune.Audio.Dsp;
using BudTune.Audio.Model;

namespace BudTune.Audio.Tests.Dsp;

public class BiquadTests
{
    [Fact]
    public void Peak_AtCenter_EqualsGain()
        => Assert.InRange(Biquad.MagnitudeDb(new EqBand(FilterType.Peak, 1000, 6, 1), 1000), 5.95, 6.05);

    [Fact]
    public void Peak_FarAway_IsFlat()
        => Assert.InRange(Biquad.MagnitudeDb(new EqBand(FilterType.Peak, 1000, 6, 1), 20), -0.1, 0.1);

    [Fact]
    public void LowShelf_BelowCorner_ApproachesGain()
        => Assert.InRange(Biquad.MagnitudeDb(new EqBand(FilterType.LowShelf, 100, 8, 0.71), 20), 7.5, 8.5);

    [Fact]
    public void HighPass_HalfCorner_IsBelowMinus10()
        => Assert.True(Biquad.MagnitudeDb(new EqBand(FilterType.HighPass, 200, 0, 0.71), 100) < -10);

    [Fact]
    public void DisabledBand_IsFlat()
        => Assert.Equal(0, Biquad.MagnitudeDb(new EqBand(FilterType.Peak, 1000, 12, 1, Enabled: false), 1000));

    [Theory]
    [InlineData(FilterType.Peak, "PK")]
    [InlineData(FilterType.LowShelf, "LSC")]
    [InlineData(FilterType.HighShelf, "HSC")]
    [InlineData(FilterType.LowPass, "LPQ")]
    [InlineData(FilterType.HighPass, "HPQ")]
    [InlineData(FilterType.Notch, "NO")]
    [InlineData(FilterType.AllPass, "AP")]
    public void ApoCodes(FilterType t, string code) => Assert.Equal(code, t.ApoCode());
}

public class ResponseCurveTests
{
    [Fact]
    public void Frequencies_Are240LogSpaced_20To20k()
    {
        Assert.Equal(240, ResponseCurve.Frequencies.Length);
        Assert.Equal(20, ResponseCurve.Frequencies[0], 6);
        Assert.Equal(20000, ResponseCurve.Frequencies[^1], 6);
    }

    [Fact]
    public void Sum_AddsGraphicPoints_InterpolatedInLogFrequency()
    {
        var sum = ResponseCurve.Sum(Array.Empty<EqBand>(), new[] { (100.0, 0.0), (400.0, 6.0) });
        var i = Array.FindIndex(ResponseCurve.Frequencies, f => f >= 200);
        var f = ResponseCurve.Frequencies[i];
        var expected = 6.0 * Math.Log(f / 100) / Math.Log(4);
        Assert.Equal(expected, sum[i], 3);
        Assert.Equal(0, sum[0], 6);     // below the first point: hold the end value
        Assert.Equal(6, sum[^1], 6);    // above the last point: hold the end value
    }
}

public class AutoPreampTests
{
    [Fact]
    public void AutoPreamp_ExtremeBoosts_PeakAtOrBelowZero()
    {
        var bands = Enumerable.Range(0, 10).Select(i => new EqBand(FilterType.Peak, 50 * Math.Pow(2, i), 20, 1.4)).ToList();
        var sum = ResponseCurve.Sum(bands);
        var pre = AutoPreamp.Compute(sum);
        Assert.True(sum.Max() + pre <= 0.001);
        Assert.True(pre < -20);
    }

    [Fact]
    public void AutoPreamp_AllCuts_IsZero()
        => Assert.Equal(0, AutoPreamp.Compute(ResponseCurve.Sum(new[] { new EqBand(FilterType.Peak, 1000, -6, 1) })));

    [Fact]
    public void AutoPreamp_NarrowPeakBetweenGridPoints_StillCaught()
    {
        var f = Math.Sqrt(ResponseCurve.Frequencies[100] * ResponseCurve.Frequencies[101]); // midway in log terms
        var bands = new[] { new EqBand(FilterType.Peak, f, 12, 30) };
        Assert.True(AutoPreamp.Compute(bands) <= -11.95);
    }
}
