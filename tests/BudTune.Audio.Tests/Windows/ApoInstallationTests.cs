using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public class ApoInstallationTests
{
    private const string Endpoint = "{0.0.0.00000000}.{9ffc7755-be87-4eae-b713-0bc77e075b18}";
    private const string Fx = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{9ffc7755-be87-4eae-b713-0bc77e075b18}\FxProperties";

    private static FakeRegistry Installed() => new FakeRegistry()
        .Set(@"HKLM\SOFTWARE\EqualizerAPO", "ConfigPath", @"C:\Program Files\EqualizerAPO\config")
        .Set(@"HKLM\SOFTWARE\EqualizerAPO", "InstallPath", @"C:\Program Files\EqualizerAPO");

    [Fact]
    public void ApoStatus_NotInstalled_WhenKeyMissing()
        => Assert.Equal(ApoState.NotInstalled, new ApoInstallation(new FakeRegistry()).GetState(Endpoint));

    [Fact]
    public void ApoStatus_DeviceNotEnabled_IsReported()
        => Assert.Equal(ApoState.InstalledDeviceNotEnabled,
            new ApoInstallation(Installed().Set(Fx, "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},1", "{62dc1a93-ae24-464c-a43e-452f824c4250}")).GetState(Endpoint));

    [Fact]
    public void ApoStatus_Ready()
    {
        var reg = Installed().Set(Fx, "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5", "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}");
        var apo = new ApoInstallation(reg);
        Assert.Equal(ApoState.Ready, apo.GetState(Endpoint));
        Assert.Equal(@"C:\Program Files\EqualizerAPO\config", apo.ConfigDir);
    }

    [Fact]
    public void ApoStatus_ReadyViaMultiStringValue()
        => Assert.Equal(ApoState.Ready, new ApoInstallation(Installed()
            .Set(Fx, "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6", new[] { "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}" })).GetState(Endpoint));
}
