using BudTune.Protocol.Features;
using BudTune.Protocol.Tests.Vectors;
using static BudTune.Protocol.Tests.Vectors.CapturedVectors;

namespace BudTune.Protocol.Tests.Features;

/// <summary>Every encoder must produce exactly the bytes realme Link sent; every parser must read the buds' real replies.</summary>
public class FeatureVectorTests
{
    private static byte[] FromHex(string hex) => Convert.FromHexString(hex);

    private static void AssertCaptured((ushort Code, byte[] Payload) cmd)
    {
        var sent = SentPayloads(cmd.Code);
        Assert.True(sent.Contains(Hex(cmd.Payload)),
            $"0x{cmd.Code:x4} {Hex(cmd.Payload)} was never sent by realme Link (seen: {string.Join(", ", sent.Take(8))})");
    }

    // ---------- noise control ----------

    [Theory]
    [InlineData(NoiseMode.Off, "010101")]
    [InlineData(NoiseMode.Transparency, "010102")]
    [InlineData(NoiseMode.AncLow, "010104")]
    [InlineData(NoiseMode.AncNormal, "010110")]
    [InlineData(NoiseMode.AncHigh, "010108")]
    [InlineData(NoiseMode.AncAdaptive, "010120")]
    public void Encode_NoiseControl_MatchesCapturedVector(NoiseMode mode, string payload)
    {
        var cmd = NoiseControl.Set(mode);
        Assert.Equal((ushort)0x0404, cmd.Code);
        Assert.Equal(payload, Hex(cmd.Payload));
        AssertCaptured(cmd);
    }

    [Fact]
    public void Encode_NoiseRequest_MatchesCapturedVector() => AssertCaptured(NoiseControl.Request());

    [Fact]
    public void Parse_NoiseControl_FromCapturedRet()
    {
        var ret = Received(0x810C).First(l => Hex(l.Frame.Payload).StartsWith("000101", StringComparison.Ordinal));
        Assert.Equal(NoiseMode.Off, NoiseControl.Parse(ret.Frame.Payload));
    }

    [Fact]
    public void Parse_NoiseControl_UnknownValue_IsNull() => Assert.Null(NoiseControl.Parse(FromHex("00010103")));

    // ---------- toggles ----------

    [Theory]
    [InlineData(MiscToggle.GameMode, "06")]
    [InlineData(MiscToggle.AutoPlayPause, "04")]
    [InlineData(MiscToggle.AutoAnswer, "08")]
    [InlineData(MiscToggle.EnhanceVoices, "09")]
    [InlineData(MiscToggle.WindNoiseReduction, "1a")]
    [InlineData(MiscToggle.DynamicBass, "1d")]
    public void Encode_MiscToggle_MatchesCapturedVector(MiscToggle toggle, string key)
    {
        foreach (var on in new[] { false, true })
        {
            var cmd = MiscToggles.Set(toggle, on);
            Assert.Equal((ushort)0x0403, cmd.Code);
            Assert.Equal(key + (on ? "01" : "00"), Hex(cmd.Payload));
            AssertCaptured(cmd);
        }
    }

    [Fact]
    public void Encode_MiscRequest_MatchesCapturedVector()
    {
        var cmd = MiscToggles.Request(); // realme Link's own 16-key read, byte for byte
        Assert.Equal("10070604050b08111318091a0c1d1b3626", Hex(cmd.Payload).ToLowerInvariant());
        AssertCaptured(cmd);
    }

    [Fact]
    public void Parse_MiscToggles_FromCapturedRet_IgnoresTheUnknownTail()
    {
        var ret = Received(0x810D).Select(l => l.Frame.Payload).First(p => p.Length > 20);
        var toggles = MiscToggles.Parse(ret);
        Assert.False(toggles[MiscToggle.GameMode]);
        Assert.True(toggles[MiscToggle.AutoPlayPause]);
        Assert.False(toggles[MiscToggle.AutoAnswer]);
        Assert.True(toggles[MiscToggle.WindNoiseReduction]);
        Assert.True(toggles[MiscToggle.DynamicBass]);
        Assert.Equal(6, toggles.Count);
    }

    [Fact]
    public void Parse_MiscToggles_SingleKeyRet() =>
        Assert.Equal(new Dictionary<MiscToggle, bool> { [MiscToggle.GameMode] = false }, MiscToggles.Parse(FromHex("00010600")));

    // ---------- dynamic bass level, volume enhancer ----------

    [Theory]
    [InlineData(-5, "fb05fb")]
    [InlineData(-4, "fb05fc")]
    [InlineData(0, "fb0500")]
    [InlineData(4, "fb0504")]
    [InlineData(5, "fb0505")]
    public void Encode_BassLevel_MatchesCapturedVector(int level, string payload)
    {
        var cmd = BassLevel.Set(level);
        Assert.Equal((ushort)0x041B, cmd.Code);
        Assert.Equal(payload, Hex(cmd.Payload));
        AssertCaptured(cmd);
    }

    [Fact]
    public void Parse_BassLevel_FromCapturedRet()
    {
        AssertCaptured(BassLevel.Request());
        Assert.Equal(4, BassLevel.Parse(Received(0x8124).First().Frame.Payload));
    }

    [Theory]
    [InlineData(false, "00")]
    [InlineData(true, "01")]
    public void Encode_VolumeEnhancer_MatchesCapturedVector(bool on, string payload)
    {
        var cmd = VolumeEnhancer.Set(on);
        Assert.Equal((ushort)0x0407, cmd.Code);
        Assert.Equal(payload, Hex(cmd.Payload));
        AssertCaptured(cmd);
    }

    // ---------- onboard EQ ----------

    [Theory]
    [InlineData(OnboardEq.OriginalSound, "00")]
    [InlineData(OnboardEq.DeepBass, "01")]
    [InlineData(OnboardEq.Serenade, "02")]
    [InlineData(OnboardEq.ClearBass, "03")]
    public void Encode_EqPreset_MatchesCapturedVector(int id, string payload)
    {
        var cmd = OnboardEq.SetPreset(id);
        Assert.Equal((ushort)0x0406, cmd.Code);
        Assert.Equal(payload, Hex(cmd.Payload));
        AssertCaptured(cmd);
    }

    [Fact]
    public void Parse_EqCurrent_FromCapturedRet()
    {
        AssertCaptured(OnboardEq.Request());
        Assert.Equal(4, OnboardEq.ParseCurrent(Received(0x810F).First().Frame.Payload));
    }

    [Fact]
    public void Parse_CustomEq_FromCapturedRet_AndApplyReEncodesByteExact()
    {
        AssertCaptured(OnboardEq.RequestCustom());
        var list = OnboardEq.ParseCustom(Received(0x8122).First().Frame.Payload);
        var custom1 = Assert.Single(list);
        Assert.Equal(4, custom1.Id);
        Assert.Equal("Custom1", custom1.Name);
        Assert.Equal(new[] { 62, 250, 1000, 4000, 8000, 16000 }, custom1.Bands.Select(b => b.Hz));
        Assert.Equal(new[] { 0, 0, 4, 6, 6, 6 }, custom1.Bands.Select(b => b.GainDb));
        AssertCaptured(OnboardEq.ApplyCustom(custom1));
    }

    [Fact]
    public void Encode_CustomEqLiveEdit_MatchesCapturedVector()
    {
        var custom2 = new CustomEq(5, "Custom2", OnboardEq.Bands.Select(hz => (hz, 0)).ToList());
        var cmd = OnboardEq.ApplyCustom(custom2 with { Bands = [(62, -6), (250, 0), (1000, 0), (4000, 0), (8000, 0), (16000, 0)] });
        Assert.Equal((ushort)0x0418, cmd.Code);
        AssertCaptured(cmd);
    }

    // ---------- gestures ----------

    [Theory]
    [InlineData(TouchSide.Left, TouchAction.NextTrack, "0101010206")]
    [InlineData(TouchSide.Left, TouchAction.PlayPause, "0101010201")]
    [InlineData(TouchSide.Right, TouchAction.NextTrack, "0102010206")]
    [InlineData(TouchSide.Right, TouchAction.PlayPause, "0102010201")]
    public void Encode_Touch_MatchesCapturedVector(TouchSide side, TouchAction action, string payload)
    {
        var cmd = Touch.Set(side, TouchGesture.DoubleTap, action);
        Assert.Equal((ushort)0x0401, cmd.Code);
        Assert.Equal(payload, Hex(cmd.Payload));
        AssertCaptured(cmd);
    }

    [Fact]
    public void Parse_Touch_FromCapturedRet()
    {
        AssertCaptured(Touch.Request());
        var map = Touch.Parse(Received(0x8108).First().Frame.Payload);
        foreach (var side in new[] { TouchSide.Left, TouchSide.Right })
        {
            Assert.Equal(TouchAction.PlayPause, map[(side, TouchGesture.DoubleTap)]);
            Assert.Equal(TouchAction.NextTrack, map[(side, TouchGesture.TripleTap)]);
            Assert.Equal(TouchAction.NoiseControl, map[(side, TouchGesture.Hold)]);
        }
        Assert.Equal(6, map.Count); // the single-tap slot (gesture 01) is not a setting
    }

    // ---------- pushes ----------

    [Fact]
    public void Parse_Pushes_FromCapturedFrames()
    {
        var pushes = Received(0x0204).Concat(Received(0x050E)).Select(l => BudPush.Parse(l.Frame)).ToList();
        Assert.Contains(pushes, p => p is BatteryPush { Report.Left.Percent: 90 });
        Assert.Contains(pushes, p => p is NoiseModePush { Mode: NoiseMode.AncAdaptive });
        Assert.Contains(pushes, p => p is NoiseModePush { Mode: NoiseMode.Transparency });
        Assert.Contains(pushes, p => p is GameModePush { On: true });
        Assert.Contains(pushes, p => p is GameModePush { On: false });
        Assert.Contains(pushes, p => p is ListeningTimePush { LeftMinutes: 13684, RightMinutes: 13665 });
    }

    [Fact]
    public void Parse_UnknownPush_IsNull() =>
        Assert.Null(BudPush.Parse(new BudTune.Protocol.Framing.OppoFrame(0, 0x0204, 0, FromHex("0203010302010304"))));

    // "Café" stored by the phone as UTF-8: 43 61 66 c3 a9
    private const string CafeList = "000101fa060405436166c3a9063e0000fa0000e80304a00f06401f06803e06";

    [Fact]
    public void ApplyCustom_SendsTheNameBytesTheBudsReported_Unchanged()
    {
        var eq = Assert.Single(OnboardEq.ParseCustom(FromHex(CafeList)));
        Assert.Equal("Café", eq.Name);
        var cmd = OnboardEq.ApplyCustom(eq);
        Assert.Equal("02fa060405436166c3a9", Convert.ToHexString(cmd.Payload).ToLowerInvariant()[..20]);
        BudTune.Protocol.Safety.SendPolicy.EnsureAllowed(cmd.Code, cmd.Payload);
    }

    [Fact]
    public void ApplyCustom_NameBytesWithControlCharacter_IsRefused()
    {
        var eq = new CustomEq(4, "x", OnboardEq.Bands.Select(hz => (hz, 0)).ToList()) { NameBytes = [0x41, 0x0a] };
        Assert.Throws<ArgumentOutOfRangeException>(() => OnboardEq.ApplyCustom(eq));
    }

    [Fact]
    public void Parse_BassLevelReply_IsABassPush()
    {
        var push = BudPush.Parse(new BudTune.Protocol.Framing.OppoFrame(0, 0x8124, 0x17, FromHex("00fb05ff")));
        Assert.Equal(-1, Assert.IsType<BassLevelPush>(push).Level);
    }
}
