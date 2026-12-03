using BudTune.Audio.Surround;

namespace BudTune.Audio.Tests.Surround;

public class SurroundPlanTests
{
    private static SurroundPlan.Inputs Ready => new(Want: true, DeviceName: "CABLE Input", DeviceFound: true, DeviceChannels: 8,
        ApoOnDevice: true, BudsConnected: true, HrirChosen: true);

    [Fact]
    public void AllReady_Runs() => Assert.Equal(SurroundPlan.Step.Run, SurroundPlan.Decide(Ready).Step);

    [Fact]
    public void NotWanted_IsOff() => Assert.Equal(SurroundPlan.Step.Off, SurroundPlan.Decide(Ready with { Want = false }).Step);

    [Theory]
    [InlineData(false, 8, true, true, "No virtual 7.1 device")]
    [InlineData(true, 2, true, true, "set to 2 channels")]
    [InlineData(true, 8, false, true, "Configurator")]
    [InlineData(true, 8, true, false, "Connect the buds")]
    public void MissingPiece_BlocksWithReason(bool found, int channels, bool apo, bool buds, string reason)
    {
        var d = SurroundPlan.Decide(Ready with { DeviceFound = found, DeviceChannels = channels, ApoOnDevice = apo, BudsConnected = buds });
        Assert.Equal(SurroundPlan.Step.Blocked, d.Step);
        Assert.Contains(reason, d.Message);
    }

    [Fact]
    public void NoHrir_RunsWithPlainFoldDown_AndSaysSo()
    {
        var d = SurroundPlan.Decide(Ready with { HrirChosen = false });
        Assert.Equal(SurroundPlan.Step.Run, d.Step);
        Assert.Contains("HRIR", d.Message);
    }
}
