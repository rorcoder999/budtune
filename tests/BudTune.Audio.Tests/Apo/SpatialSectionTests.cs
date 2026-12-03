using BudTune.Audio.Apo;
using BudTune.Audio.Model;

namespace BudTune.Audio.Tests.Apo;

public class SpatialSectionTests
{
    // Golden outputs (Task 10 brief): crossfeed, widening, widening with a room.
    private const string CrossfeedGolden =
        "Copy: XL=R XR=L\n" +
        "Channel: XL XR\n" +
        "Filter: ON LP Fc 700 Hz\n" +
        "Delay: 0.3 ms\n" +
        "Channel: all\n" +
        "Copy: L=L+0.5012*XL R=R+0.5012*XR\n" +
        "Preamp: -3.53 dB\n"; // −20·log10(1 + 0.50119) = −3.529

    private const string WideningGolden =
        "Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R\n" +
        "Copy: L=M+1.3*S R=M-1.3*S\n";

    [Fact]
    public void Crossfeed_Golden() => Assert.Equal(CrossfeedGolden, ApoSections.Crossfeed(new CrossfeedSettings(true)));

    [Fact]
    public void Crossfeed_PreampKeepsLevel()
    {
        // g = 10^(-3/20) = 0.7079; preamp = -20·log10(1 + g) = -4.65 dB
        var text = ApoSections.Crossfeed(new CrossfeedSettings(true, LevelDb: -3, CutoffHz: 900, DelayMs: 0.25));
        Assert.Contains("Filter: ON LP Fc 900 Hz\nDelay: 0.25 ms\n", text);
        Assert.Contains("Copy: L=L+0.7079*XL R=R+0.7079*XR\n", text);
        Assert.EndsWith("Preamp: -4.65 dB\n", text);
    }

    [Fact]
    public void Widening_Golden() => Assert.Equal(WideningGolden, ApoSections.Widening(new WideningSettings(true, 1.3), "C:/imp"));

    [Fact]
    public void WideningRoom_Golden()
    {
        var text = ApoSections.Widening(new WideningSettings(true, 1.3, RoomSize.Medium, 0.2), "C:/imp");
        Assert.Equal(WideningGolden +
            "Copy: RL=L RR=R\n" +
            "Channel: RL RR\n" +
            $"Convolution: {Path.Combine("C:/imp", "room-medium.wav")}\n" +
            "Channel: all\n" +
            "Copy: L=0.8*L+0.2*RL R=0.8*R+0.2*RR\n", text);
    }

    [Fact]
    public void Writer_Order_EffectsWideningCrossfeedBalance()
    {
        var p = SoundProfile.Default("t") with
        {
            Bands = [],
            Crossfeed = new CrossfeedSettings(true),
            Widening = new WideningSettings(true, 1.3),
            BalanceDb = 1,
        };
        var text = new ApoConfigWriter("buds", "C:/assets", "C:/vst", "C:/imp").Write(p, null);
        var widen = text.IndexOf("Copy: M=", StringComparison.Ordinal);
        var cross = text.IndexOf("Copy: XL=R", StringComparison.Ordinal);
        var balance = text.IndexOf("Channel: L\n", StringComparison.Ordinal);
        Assert.True(widen > 0 && widen < cross && cross < balance, text);
    }

    [Fact]
    public void WidthAboveOne_CountsAsBoost()
    {
        var p = SoundProfile.Default("t") with { Bands = [], Bass = new BassSettings(false, 0), Correction = SoundProfile.Default("t").Correction with { Enabled = false } };
        Assert.False(ApoConfigWriter.AnyBoost(p with { Widening = new WideningSettings(true, 1.0) }, null));
        Assert.True(ApoConfigWriter.AnyBoost(p with { Widening = new WideningSettings(true, 1.5) }, null));
    }
}
