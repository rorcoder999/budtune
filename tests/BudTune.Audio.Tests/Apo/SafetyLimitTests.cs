using System.Globalization;
using System.Text.RegularExpressions;
using BudTune.Audio.Apo;
using BudTune.Audio.Model;

namespace BudTune.Audio.Tests.Apo;

/// <summary>
/// Hearing and clipping safety that must hold whatever the profile says (imported or hand-edited files bypass the
/// UI's limits) and whether or not the limiter plugin is installed.
/// </summary>
public class SafetyLimitTests
{
    // No vst folder → the limiter plugin is missing, as in the shipped state.
    private static readonly ApoConfigWriter NoLimiter = new("buds", "C:/no-assets");

    private static SoundProfile Flat() => SoundProfile.Default("T") with
    {
        Dynamics = new DynamicsSettings(false, 0, LimiterEnabled: false),
    };

    private static double FirstPreamp(string text)
    {
        var m = Regex.Match(text, @"Preamp: (-?[\d.]+) dB");
        return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }

    [Fact]
    public void Write_ClampsOutOfRangeValuesFromFiles()
    {
        var p = Flat() with
        {
            AutoPreamp = false, ManualPreampDb = 20,
            Bands = [new EqBand(FilterType.Peak, 5, 60, 500), new EqBand(FilterType.Peak, double.NaN, 3, 1)],
            Widening = new WideningSettings(true, Width: 10),
        };
        var text = NoLimiter.Write(p, null);

        Assert.DoesNotContain("NaN", text);
        Assert.Contains("Filter: ON PK Fc 20 Hz Gain 24 dB Q 20\n", text);
        Assert.Contains("Copy: L=M+2*S R=M-2*S\n", text);
        Assert.True(FirstPreamp(text) <= -24, text);
    }

    [Fact]
    public void Write_ManualPreamp_NeverPositive()
    {
        var text = NoLimiter.Write(Flat() with { AutoPreamp = false, ManualPreampDb = 6 }, null);
        Assert.True(FirstPreamp(text) <= 0, text);
    }

    [Fact]
    public void Write_NoLimiter_ManualPreampStillCoversTheBoost()
    {
        // Auto preamp off, manual 0 dB and a +12 dB band: without a limiter that would clip by 12 dB.
        var p = Flat() with { AutoPreamp = false, ManualPreampDb = 0, Bands = [new EqBand(FilterType.Peak, 1000, 12, 1)] };
        Assert.True(FirstPreamp(NoLimiter.Write(p, null)) <= -12);
    }

    [Fact]
    public void Write_WideningAboveOne_TakesItsGainOffThePreamp()
    {
        var p = Flat() with { Widening = new WideningSettings(true, Width: 2) };
        Assert.True(FirstPreamp(NoLimiter.Write(p, null)) <= -6.0, NoLimiter.Write(p, null));
    }
}
