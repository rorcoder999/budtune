using BudTune.Audio.Apo;
using BudTune.Audio.Dsp;
using BudTune.Audio.Model;
using BudTune.Audio.Surround;

namespace BudTune.Audio.Tests.Surround;

public sealed class HrirSetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("budtune-hrir-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string Synthetic14(string name, int channels = 14)
    {
        // channel i = constant (i + 1) / 100
        var data = Enumerable.Range(0, channels).Select(i => Enumerable.Repeat((i + 1) / 100f, 32).ToArray()).ToArray();
        var path = Path.Combine(_dir, name);
        WavFile.WriteFloat(path, 48000, data);
        return path;
    }

    [Fact]
    public void Import_Splits14Channels_IntoNamedMonoFiles()
    {
        var set = HrirSet.Import(Synthetic14("My HRIR (48k).wav"), Path.Combine(_dir, "hrir"));
        Assert.Equal("my-hrir-48k", set.Id);
        Assert.Equal(Path.Combine(_dir, "hrir", "my-hrir-48k"), set.Dir);
        for (var i = 0; i < 14; i++)
        {
            var (speaker, ear) = HrirSet.HeSuViOrder[i];
            var wav = WavFile.Read(set.FilePath(speaker, ear));
            Assert.Equal(48000, wav.SampleRate);
            Assert.Single(wav.Channels);
            Assert.All(wav.Channels[0], v => Assert.Equal((i + 1) / 100f, v, 5));
        }
        // HeSuVi order spot checks: channel 7 (0-based) is front-right source, right ear; channel 13 is centre, right ear.
        Assert.Equal(("R", "right"), HrirSet.HeSuViOrder[7]);
        Assert.Equal(("C", "right"), HrirSet.HeSuViOrder[13]);
    }

    [Fact]
    public void Import_RejectsWrongChannelCount()
        => Assert.Throws<FormatException>(() => HrirSet.Import(Synthetic14("stereo.wav", channels: 2), Path.Combine(_dir, "hrir")));

    [Fact]
    public void Load_FindsImportedSets()
    {
        HrirSet.Import(Synthetic14("a.wav"), Path.Combine(_dir, "hrir"));
        Assert.Equal(["a"], HrirSet.List(Path.Combine(_dir, "hrir")).Select(s => s.Id));
        Assert.Empty(HrirSet.List(Path.Combine(_dir, "nothing-here")));
    }

    [Fact]
    public void Surround_SumsAllSpeakersPerEar()
    {
        var set = new HrirSet("x", "C:/h");
        string F(string s, string e) => set.FilePath(s, e);
        var expected = string.Concat(HrirSet.Speakers.Select(s =>
            $"Copy: {s}_l={s} {s}_r={s}\n" +
            $"Channel: {s}_l\n" +
            $"Convolution: {F(s, "left")}\n" +
            $"Channel: {s}_r\n" +
            $"Convolution: {F(s, "right")}\n")) +
            "Channel: all\n" +
            "Copy: L=L_l+R_l+C_l+SL_l+SR_l+RL_l+RR_l+0.5*LFE R=L_r+R_r+C_r+SL_r+SR_r+RL_r+RR_r+0.5*LFE\n" +
            "Preamp: -6 dB\n";
        Assert.Equal(expected, ApoSections.Surround(set));
    }

    [Fact]
    public void Downmix_IsPlainStereoFoldDown()
        => Assert.Equal("Copy: L=L+0.7071*C+0.7071*SL+0.7071*RL+0.5*LFE R=R+0.7071*C+0.7071*SR+0.7071*RR+0.5*LFE\nPreamp: -6 dB\n",
            ApoSections.Downmix());

    [Fact]
    public void Writer_AddsVirtualDeviceBlock_WhenSurroundActive()
    {
        var p = SoundProfile.Default("t") with { Bands = [], Surround = new SurroundSettings(true, "x") };
        var target = new SurroundTarget("{virt-guid}", new HrirSet("x", "C:/h"));
        var text = new ApoConfigWriter("buds", "C:/assets").Write(p, null, target);
        var buds = text.IndexOf("Device: buds\n", StringComparison.Ordinal);
        var virt = text.IndexOf("Device: {virt-guid}\n", StringComparison.Ordinal);
        var all = text.IndexOf("Device: all\n", StringComparison.Ordinal);
        Assert.True(buds > 0 && buds < virt && virt < all, text);
        Assert.Contains("Convolution: " + target.Hrir!.FilePath("L", "left"), text[virt..all]);
        Assert.DoesNotContain("Convolution", text[buds..virt]);
    }

    [Fact]
    public void Writer_NoTarget_NoVirtualBlock()
    {
        var p = SoundProfile.Default("t") with { Surround = new SurroundSettings(true, "x") };
        Assert.Single(new ApoConfigWriter("buds", "C:/assets").Write(p, null).Split("Device: ").Skip(1), b => !b.StartsWith("all"));
    }

    [Fact]
    public void Writer_Bypass_KeepsPlainDownmixOnVirtualDevice()
    {
        // While the relay runs, audio reaches the buds only through the virtual device: bypass must still fold 7.1 down,
        // or the centre channel (dialogue) would be lost.
        var p = SoundProfile.Default("t") with { Bypass = true, Surround = new SurroundSettings(true, "x") };
        var text = new ApoConfigWriter("buds", "C:/assets").Write(p, null, new SurroundTarget("{v}", new HrirSet("x", "C:/h")));
        Assert.Contains("Device: {v}\n" + ApoSections.Downmix() + "Device: all\n", text);
        Assert.DoesNotContain("Convolution", text);
    }

    [Fact]
    public void Writer_NoHrir_UsesPlainDownmix()
    {
        var p = SoundProfile.Default("t") with { Bands = [], Surround = new SurroundSettings(true, null) };
        var text = new ApoConfigWriter("buds", "C:/assets").Write(p, null, new SurroundTarget("{v}", null));
        Assert.Contains("Device: {v}\n" + ApoSections.Downmix(), text);
    }
}

public sealed class WavFileTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"budtune-{Guid.NewGuid():N}.wav");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Read_24BitPcm_FromImpulseGen()
    {
        ImpulseGen.WriteWav(_path, [[0.5f, -0.25f], [0f, 1f]]);
        var w = WavFile.Read(_path);
        Assert.Equal(48000, w.SampleRate);
        Assert.Equal(2, w.Channels.Length);
        Assert.Equal(0.5f, w.Channels[0][0], 4);
        Assert.Equal(-0.25f, w.Channels[0][1], 4);
        Assert.Equal(1f, w.Channels[1][1], 4);
    }

    [Fact]
    public void Read_16BitPcm()
    {
        using (var bw = new BinaryWriter(File.Create(_path)))
        {
            void S(string s) => bw.Write(System.Text.Encoding.ASCII.GetBytes(s));
            S("RIFF"); bw.Write(36 + 4); S("WAVE");
            S("fmt "); bw.Write(16); bw.Write((short)1); bw.Write((short)1); bw.Write(44100); bw.Write(88200); bw.Write((short)2); bw.Write((short)16);
            S("data"); bw.Write(4); bw.Write((short)16384); bw.Write((short)-32768);
        }
        var w = WavFile.Read(_path);
        Assert.Equal(44100, w.SampleRate);
        Assert.Equal([0.5f, -1f], w.Channels[0]);
    }

    [Fact]
    public void Read_NotAWav_Throws()
    {
        File.WriteAllText(_path, "hello");
        Assert.Throws<FormatException>(() => WavFile.Read(_path));
    }
}
