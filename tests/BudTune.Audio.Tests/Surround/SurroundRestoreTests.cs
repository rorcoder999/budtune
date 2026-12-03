using BudTune.Audio.Surround;

namespace BudTune.Audio.Tests.Surround;

public class SurroundRestoreTests
{
    private const string Buds = "buds", Cable = "cable", Speakers = "speakers", Usb = "usb-dac";

    [Fact]
    public void Restores_AndForgets_WhenItWorks()
    {
        var set = new List<string>();
        var r = SurroundRestore.Run(Buds, current: Cable, Cable, fallback: null, id => { set.Add(id); return true; }, () => Speakers);
        Assert.Equal([Buds], set);
        Assert.False(r.KeepRestoreId);
        Assert.Null(r.Fallback);
    }

    [Fact]
    public void RestoreFails_SwitchesToAnotherOutput_AndKeepsTheId()
    {
        // Buds in the case: their endpoint is gone. The PC must not stay on the silent virtual cable.
        var set = new List<string>();
        var r = SurroundRestore.Run(Buds, current: Cable, Cable, fallback: null, id => { set.Add(id); return id != Buds; }, () => Speakers);
        Assert.Equal([Buds, Speakers], set);
        Assert.True(r.KeepRestoreId);
        Assert.Equal(Speakers, r.Fallback);
    }

    [Fact]
    public void LaterRun_FromTheFallback_RestoresTheOriginal()
    {
        var set = new List<string>();
        var r = SurroundRestore.Run(Buds, current: Speakers, Cable, fallback: Speakers, id => { set.Add(id); return true; }, () => Usb);
        Assert.Equal([Buds], set);
        Assert.False(r.KeepRestoreId);
    }

    [Fact]
    public void UserPickedAnotherDevice_IsLeftAlone()
    {
        var set = new List<string>();
        var r = SurroundRestore.Run(Buds, current: Usb, Cable, fallback: Speakers, id => { set.Add(id); return true; }, () => Speakers);
        Assert.Empty(set);
        Assert.False(r.KeepRestoreId);
    }

    [Fact]
    public void RestoreFails_NoOtherOutput_KeepsTheId()
    {
        var r = SurroundRestore.Run(Buds, current: Cable, Cable, fallback: null, _ => false, () => null);
        Assert.True(r.KeepRestoreId);
        Assert.Null(r.Fallback);
    }

    [Fact]
    public void NothingSaved_DoesNothing()
    {
        var r = SurroundRestore.Run(null, current: Cable, Cable, fallback: null, _ => throw new InvalidOperationException(), () => null);
        Assert.False(r.KeepRestoreId);
    }
}
