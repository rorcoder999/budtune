using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Tests.Messages;

public class BatteryReportTests
{
    [Fact]
    public void Parse_LeftRightCase()
    {
        var r = BatteryReport.Parse(new byte[] { 0x00, 0x03, 0x01, 0x50, 0x02, 0xE4, 0x03, 0x3C });
        Assert.Equal(new BatteryLevel(80, false), r.Left);
        Assert.Equal(new BatteryLevel(100, true), r.Right);
        Assert.Equal(new BatteryLevel(60, false), r.Case);
    }

    [Fact]
    public void Parse_FFSlot_And_CaseZero_AreNull()
    {
        var r = BatteryReport.Parse(new byte[] { 0x00, 0x03, 0x01, 0x50, 0xFF, 0xFF, 0x03, 0x00 });
        Assert.Null(r.Right);
        Assert.Null(r.Case);
    }

    [Fact]
    public void Parse_NonZeroStatus_Throws()
        => Assert.Throws<ProtocolException>(() => BatteryReport.Parse(new byte[] { 0x01, 0x00 }));

    [Fact]
    public void Parse_LevelOver100_IsNull()
        => Assert.Null(BatteryReport.Parse(new byte[] { 0x00, 0x01, 0x01, 0x7F }).Left);
}
