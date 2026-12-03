using BudTune.Protocol.Messages;
using BudTune.Protocol.State;

namespace BudTune.Protocol.Tests.State;

public class LowBatteryAlertTests
{
    private static BudState With(int? left, int? right, bool charging = false) => BudState.Empty with
    {
        Connected = true,
        Battery = new BatteryReport(
            left is null ? null : new BatteryLevel(left.Value, charging),
            right is null ? null : new BatteryLevel(right.Value, charging),
            null),
    };

    [Fact]
    public void FiresOnce_WhenABudReaches15Percent()
    {
        var alert = new LowBatteryAlert();
        Assert.Null(alert.Check(With(40, 16)));
        Assert.Equal("Right bud at 15 %", alert.Check(With(40, 15)));
        Assert.Null(alert.Check(With(39, 14)));
        Assert.Null(alert.Check(With(38, 10)));
    }

    [Fact]
    public void NamesTheLowerBud_OrBoth()
    {
        Assert.Equal("Left bud at 12 %", new LowBatteryAlert().Check(With(12, 40)));
        Assert.Equal("Both buds low (L 12 %, R 15 %)", new LowBatteryAlert().Check(With(12, 15)));
    }

    [Fact]
    public void ReArms_AfterCharging()
    {
        var alert = new LowBatteryAlert();
        Assert.NotNull(alert.Check(With(40, 15)));
        Assert.Null(alert.Check(With(40, 20, charging: true)));
        Assert.Null(alert.Check(With(60, 60)));
        Assert.NotNull(alert.Check(With(60, 15)));
    }

    [Fact]
    public void NoAlert_WhileCharging_OrWithoutReadings()
    {
        var alert = new LowBatteryAlert();
        Assert.Null(alert.Check(With(10, 10, charging: true)));
        Assert.Null(alert.Check(BudState.Empty));
        Assert.Null(alert.Check(With(null, null)));
    }

    [Fact]
    public void AMissingBud_DoesNotBlockTheOther() => Assert.Equal("Left bud at 9 %", new LowBatteryAlert().Check(With(9, null)));
}
