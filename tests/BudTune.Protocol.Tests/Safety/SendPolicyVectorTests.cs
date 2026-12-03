using BudTune.Protocol.Features;
using BudTune.Protocol.Safety;
using BudTune.Protocol.Tests.Vectors;

namespace BudTune.Protocol.Tests.Safety;

/// <summary>The brick-safety rule: only commands realme Link was seen sending, and only in the shapes it sent them.</summary>
public class SendPolicyVectorTests
{
    private static byte[] FromHex(string hex) => Convert.FromHexString(hex);

    [Fact]
    public void EveryAllowedCode_HasACapturedSentVector()
    {
        var sentCodes = CapturedVectors.All.Where(v => v.Line.Dir.EndsWith("->buds", StringComparison.Ordinal))
            .Select(v => v.Line.Frame.Code).ToHashSet();
        foreach (var code in SendPolicy.AllowedCodes)
            Assert.True(sentCodes.Contains(code), $"0x{code:x4} is allowed but never seen sent");
    }

    [Fact]
    public void EveryAllowedCapturedFrame_PassesThePolicy_ExceptTheUnconfirmedCustomEqOps()
    {
        var sent = CapturedVectors.All.Select(v => v.Line)
            .Where(l => l.Dir.EndsWith("->buds", StringComparison.Ordinal) && SendPolicy.AllowedCodes.Contains(l.Frame.Code));
        foreach (var l in sent)
        {
            var isCustomEqCreateOrOp3 = l.Frame.Code == 0x0418 && l.Frame.Payload[0] != 0x02;
            if (isCustomEqCreateOrOp3)
                Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(l.Frame.Code, l.Frame.Payload));
            else
                SendPolicy.EnsureAllowed(l.Frame.Code, l.Frame.Payload);
        }
    }

    [Theory]
    [InlineData((ushort)0x0400, "01")]            // find buds: not offered for the Air 5
    [InlineData((ushort)0x0205, "0901")]          // subscription set: never sent by realme Link
    [InlineData((ushort)0x0404, "010103")]        // noise value not in the confirmed set
    [InlineData((ushort)0x0404, "02010b")]        // another ANC key
    [InlineData((ushort)0x0403, "1101")]          // a misc key realme Link never wrote
    [InlineData((ushort)0x0403, "0602")]          // toggle value other than 0/1
    [InlineData((ushort)0x041B, "fb0506")]        // bass level above +5
    [InlineData((ushort)0x041B, "fa0600")]        // a different range header
    [InlineData((ushort)0x0406, "04")]            // preset id that is a custom slot
    [InlineData((ushort)0x0401, "0101010301")]    // triple tap: not captured as a write
    [InlineData((ushort)0x0401, "0101010204")]    // an action code not captured
    [InlineData((ushort)0x0407, "02")]
    [InlineData((ushort)0x0106, "00")]            // reads take no payload
    public void UnconfirmedShape_IsRefused(ushort code, string payload) =>
        Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(code, FromHex(payload)));

    [Fact]
    public void CustomEqGainOutsideRange_IsRefused()
    {
        var ok = OnboardEq.ApplyCustom(new CustomEq(4, "Custom1", OnboardEq.Bands.Select(hz => (hz, 6)).ToList()));
        SendPolicy.EnsureAllowed(ok.Code, ok.Payload);
        var bad = (byte[])ok.Payload.Clone();
        bad[^1] = 7; // 16 kHz +7 dB
        Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(ok.Code, bad));
    }

    [Fact]
    public void OutOfRangeValue_ThrowsBeforeEncoding()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BassLevel.Set(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => BassLevel.Set(-6));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnboardEq.SetPreset(4));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OnboardEq.ApplyCustom(new CustomEq(4, "Custom1", OnboardEq.Bands.Select(hz => (hz, 7)).ToList())));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OnboardEq.ApplyCustom(new CustomEq(4, "Custom1", [(62, 0), (250, 0)])));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnboardEq.ApplyCustom(new CustomEq(2, "x", OnboardEq.Bands.Select(hz => (hz, 0)).ToList())));
        Assert.Throws<ArgumentOutOfRangeException>(() => Touch.Set(TouchSide.Left, TouchGesture.TripleTap, TouchAction.PlayPause));
        Assert.Throws<ArgumentOutOfRangeException>(() => Touch.Set(TouchSide.Left, TouchGesture.DoubleTap, TouchAction.NoiseControl));
        Assert.Throws<ArgumentOutOfRangeException>(() => NoiseControl.Set((NoiseMode)99));
    }

    [Theory]
    [InlineData("06040608091a1d")] // a subset BudTune used to send; realme Link never did
    [InlineData("0104")]
    [InlineData("021d1a")]
    public void MiscRead_RealmeLinkNeverSent_IsRefused(string payload) =>
        Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(0x010D, Convert.FromHexString(payload)));

    [Theory]
    [InlineData("10070604050b08111318091a0c1d1b3626")]
    [InlineData("0106")]
    [InlineData("011b")]
    [InlineData("0126")]
    public void MiscRead_RealmeLinksOwnRequests_AreAllowed(string payload) =>
        SendPolicy.EnsureAllowed(0x010D, Convert.FromHexString(payload));

    [Fact]
    public void EveryEncoderOutput_PassesThePolicy()
    {
        var all = new List<(ushort Code, byte[] Payload)>
        {
            NoiseControl.Request(), MiscToggles.Request(), BassLevel.Request(),
            OnboardEq.Request(), OnboardEq.RequestCustom(), Touch.Request(),
        };
        all.AddRange(Enum.GetValues<NoiseMode>().Select(NoiseControl.Set));
        all.AddRange(Enum.GetValues<MiscToggle>().SelectMany(t => new[] { MiscToggles.Set(t, true), MiscToggles.Set(t, false) }));
        all.AddRange(Enumerable.Range(-5, 11).Select(BassLevel.Set));
        all.AddRange(Enumerable.Range(0, 4).Select(OnboardEq.SetPreset));
        all.Add(VolumeEnhancer.Set(true));
        all.Add(VolumeEnhancer.Set(false));
        foreach (var side in new[] { TouchSide.Left, TouchSide.Right })
        foreach (var action in new[] { TouchAction.PlayPause, TouchAction.NextTrack })
            all.Add(Touch.Set(side, TouchGesture.DoubleTap, action));
        foreach (var (code, payload) in all) SendPolicy.EnsureAllowed(code, payload);
    }
}
