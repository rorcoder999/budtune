using BudTune.Audio.Apo;

namespace BudTune.Audio.Tests.Apo;

public sealed class PluginMirrorTests : IDisposable
{
    private readonly string _src = Directory.CreateTempSubdirectory("budtune-src-").FullName;
    private readonly string _cfg = Directory.CreateTempSubdirectory("budtune-cfg-").FullName;

    public void Dispose()
    {
        Directory.Delete(_src, true);
        Directory.Delete(_cfg, true);
    }

    [Fact]
    public void Sync_CopiesDllsIntoConfigSubfolder_AndReturnsIt()
    {
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1, 2]);
        File.WriteAllText(Path.Combine(_src, "LICENSE"), "MIT");
        var dir = PluginMirror.Sync(_src, _cfg);
        Assert.Equal(Path.Combine(_cfg, PluginMirror.FolderName), dir);
        Assert.Equal([1, 2], File.ReadAllBytes(Path.Combine(dir, "BassKit.dll")));
    }

    [Fact]
    public void Sync_ReplacesChangedDll()
    {
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1]);
        var dir = PluginMirror.Sync(_src, _cfg);
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1, 2, 3]);
        PluginMirror.Sync(_src, _cfg);
        Assert.Equal(3, new FileInfo(Path.Combine(dir, "BassKit.dll")).Length);
    }

    [Fact]
    public void Sync_NoSourceFolder_FallsBackToSource()
    {
        var missing = Path.Combine(_src, "nope");
        Assert.Equal(missing, PluginMirror.Sync(missing, _cfg));
    }

    [Fact]
    public void Sync_UnwritableConfig_FallsBackToSource()
    {
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1]);
        var blocked = Path.Combine(_cfg, "file-not-dir");
        File.WriteAllText(blocked, "x"); // a file where the folder would go: CreateDirectory fails
        Assert.Equal(_src, PluginMirror.Sync(_src, blocked));
    }

    [Fact]
    public void Sync_LockedTarget_KeepsMirror()
    {
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1]);
        var dir = PluginMirror.Sync(_src, _cfg);
        File.WriteAllBytes(Path.Combine(_src, "BassKit.dll"), [1, 2]);
        using (File.Open(Path.Combine(dir, "BassKit.dll"), FileMode.Open, FileAccess.Read, FileShare.None)) // loaded by the audio service
            Assert.Equal(dir, PluginMirror.Sync(_src, _cfg));
    }
}

public sealed class ImpulseMirrorTests : IDisposable
{
    private readonly string _src = Directory.CreateTempSubdirectory("budtune-imp-").FullName;
    private readonly string _cfg = Directory.CreateTempSubdirectory("budtune-cfg-").FullName;

    public void Dispose()
    {
        Directory.Delete(_src, true);
        Directory.Delete(_cfg, true);
    }

    [Fact]
    public void Sync_WithFolderAndPattern_MirrorsImpulses()
    {
        File.WriteAllBytes(Path.Combine(_src, "room-small.wav"), [1]);
        File.WriteAllBytes(Path.Combine(_src, "notes.txt"), [1]);
        var dir = PluginMirror.Sync(_src, _cfg, PluginMirror.ImpulsesFolderName, "*.wav");
        Assert.Equal(Path.Combine(_cfg, "budtune-impulses"), dir);
        Assert.True(File.Exists(Path.Combine(dir, "room-small.wav")));
        Assert.False(File.Exists(Path.Combine(dir, "notes.txt")));
    }
}
