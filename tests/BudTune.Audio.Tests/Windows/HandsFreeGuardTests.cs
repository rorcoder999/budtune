using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public class HandsFreeGuardTests
{
    private const string Mic = MicrophoneUse.ConsentKey;

    [Fact]
    public void AppsUsingMicrophone_ListsOnlyActive()
    {
        var reg = new FakeRegistry()
            .Set($@"{Mic}\NonPackaged\C:#Program Files#Zoom#bin#Zoom.exe", "LastUsedTimeStart", 134_000_000_000_000_000L)
            .Set($@"{Mic}\NonPackaged\C:#Program Files#Zoom#bin#Zoom.exe", "LastUsedTimeStop", 0L)
            .Set($@"{Mic}\NonPackaged\C:#Program Files#Google#Chrome#Application#chrome.exe", "LastUsedTimeStart", 134_000_000_000_000_000L)
            .Set($@"{Mic}\NonPackaged\C:#Program Files#Google#Chrome#Application#chrome.exe", "LastUsedTimeStop", 134_000_000_100_000_000L);

        Assert.Equal(["Zoom"], MicrophoneUse.ActiveApps(reg));
    }

    [Fact]
    public void AppsUsingMicrophone_IncludesPackagedApps()
    {
        var reg = new FakeRegistry()
            .Set($@"{Mic}\Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", "LastUsedTimeStart", 134_000_000_000_000_000L)
            .Set($@"{Mic}\Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", "LastUsedTimeStop", 0L)
            .Set($@"{Mic}\AppleInc.AppleMusicWin_nzyj5cx40ttqa", "LastUsedTimeStart", 134_000_000_000_000_000L)
            .Set($@"{Mic}\AppleInc.AppleMusicWin_nzyj5cx40ttqa", "LastUsedTimeStop", 134_000_000_100_000_000L);

        Assert.Equal(["WindowsSoundRecorder"], MicrophoneUse.ActiveApps(reg));
    }

    [Fact]
    public void AppsUsingMicrophone_HandlesMissingKeys()
    {
        var reg = new FakeRegistry()
            // never used: no values at all
            .Set($@"{Mic}\5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "Value", "Allow")
            // a stop of 0 without a start is not a running app
            .Set($@"{Mic}\NonPackaged\C:#x#y.exe", "LastUsedTimeStop", 0L)
            // a value of an unexpected type
            .Set($@"{Mic}\NonPackaged\C:#x#z.exe", "LastUsedTimeStart", "garbage");

        Assert.Empty(MicrophoneUse.ActiveApps(reg));
        Assert.Empty(MicrophoneUse.ActiveApps(new FakeRegistry()));
    }

    [Theory]
    [InlineData(@"C:#Program Files#Zoom#bin#Zoom.exe", "Zoom")]
    [InlineData("Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", "WindowsSoundRecorder")]
    [InlineData("Claude_pzs8sxrjxfjjc", "Claude")]
    public void FriendlyName(string key, string expected) => Assert.Equal(expected, MicrophoneUse.FriendlyName(key));
}

public class CodecProbeTests
{
    [Fact]
    public void AacDisabledInRegistry_IsSbc()
    {
        var reg = new FakeRegistry().Set(CodecProbe.A2dpParametersKey, "BluetoothAacEnable", 0);
        Assert.Equal("SBC", CodecProbe.Describe(reg, sampleRateHz: null));
    }

    [Fact]
    public void AacAllowed_IsUnknownNotGuessed()
    {
        Assert.Equal("unknown (AAC expected)", CodecProbe.Describe(new FakeRegistry(), sampleRateHz: null));
        var on = new FakeRegistry().Set(CodecProbe.A2dpParametersKey, "BluetoothAacEnable", 1);
        Assert.Equal("unknown (AAC expected) · 48 kHz", CodecProbe.Describe(on, sampleRateHz: 48000));
    }

    [Fact]
    public void SampleRate_IsFormattedInKhz()
    {
        var reg = new FakeRegistry().Set(CodecProbe.A2dpParametersKey, "BluetoothAacEnable", 0);
        Assert.Equal("SBC · 44.1 kHz", CodecProbe.Describe(reg, sampleRateHz: 44100));
    }
}
