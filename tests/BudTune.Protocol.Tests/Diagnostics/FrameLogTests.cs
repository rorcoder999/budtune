using BudTune.Protocol.Diagnostics;
using BudTune.Protocol.Framing;

namespace BudTune.Protocol.Tests.Diagnostics;

public class FrameLogTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ToJson_WritesFieldsInOrder()
    {
        var f = new OppoFrame(4, 0x8106, 2, new byte[] { 0x00, 0x01 });
        Assert.Equal(
            "{\"t\":\"2026-12-03T20:00:00.000+00:00\",\"dir\":\"buds->pc\",\"flags\":4,\"code\":\"0x8106\",\"name\":\"BatteryRet\",\"seq\":2,\"payload\":\"0001\",\"raw\":\"aa0904000681020200" + "0001\"}",
            FrameLog.ToJson(T, "buds->pc", f));
    }

    [Fact]
    public void ToJson_UnknownCode_NullName_AndBurst()
        => Assert.Contains("\"name\":null,\"seq\":0,\"payload\":\"\",\"raw\":\"aa0700003412000000\",\"burst\":3}",
                           FrameLog.ToJson(T, "phone->buds", new OppoFrame(0, 0x1234, 0, Array.Empty<byte>()), burst: 3));

    [Fact]
    public void Parse_RoundTrips()
    {
        var f = new OppoFrame(4, 0x8106, 2, new byte[] { 0x00, 0x01 });
        var line = FrameLog.Parse(FrameLog.ToJson(T, "buds->pc", f, burst: 1));
        Assert.Equal(T, line.Time);
        Assert.Equal("buds->pc", line.Dir);
        Assert.Equal(f.Code, line.Frame.Code);
        Assert.Equal(f.Payload, line.Frame.Payload);
        Assert.Equal(FrameCodec.EncodeFrame(f), line.Raw);
        Assert.Equal(1, line.Burst);
    }
}
