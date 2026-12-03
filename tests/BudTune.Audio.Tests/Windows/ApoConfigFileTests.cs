using BudTune.Audio.Apo;
using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public sealed class ApoConfigFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("budtune-apo-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Apply_WritesBudtuneTxt_AndAddsIncludeOnce()
    {
        File.WriteAllText(Path.Combine(_dir, "config.txt"), "Preamp: -3 dB\r\n");
        var file = new ApoConfigFile(_dir);

        file.Apply("Device: all\n");
        file.Apply("Device: all\n# second\n");

        Assert.Equal("Device: all\n# second\n", File.ReadAllText(Path.Combine(_dir, "budtune.txt")));
        Assert.Equal("Preamp: -3 dB\r\n" + IncludeLine.Line + "\r\n", File.ReadAllText(Path.Combine(_dir, "config.txt")));
    }

    [Fact]
    public void Apply_CreatesConfigTxt_WhenMissing()
    {
        new ApoConfigFile(_dir).Apply("x\n");
        Assert.Equal(IncludeLine.Line + "\r\n", File.ReadAllText(Path.Combine(_dir, "config.txt")));
    }

    [Fact]
    public void Disable_RemovesOnlyOurLine()
    {
        var user = "Preamp: -3 dB\r\nInclude: mine.txt\r\n";
        File.WriteAllText(Path.Combine(_dir, "config.txt"), user);
        var file = new ApoConfigFile(_dir);
        file.Apply("x\n");

        file.Disable();

        Assert.Equal(user, File.ReadAllText(Path.Combine(_dir, "config.txt")));
    }

    [Fact]
    public void Apply_LeavesNoTempFiles()
    {
        new ApoConfigFile(_dir).Apply("x\n");
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }
}
