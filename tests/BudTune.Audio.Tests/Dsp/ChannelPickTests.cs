using BudTune.Audio.Dsp;

namespace BudTune.Audio.Tests.Dsp;

public class ChannelPickTests
{
    [Fact]
    public void FirstTwo_From8ChannelFloat()
    {
        // two frames of 8 channels: frame f, channel c = f * 10 + c
        var src = new float[16];
        for (var f = 0; f < 2; f++) for (var c = 0; c < 8; c++) src[f * 8 + c] = f * 10 + c;
        var bytes = new byte[src.Length * 4];
        Buffer.BlockCopy(src, 0, bytes, 0, bytes.Length);
        var dst = new byte[2 * 2 * 4];
        var written = ChannelPick.FirstTwoFloat(bytes, channels: 8, dst);
        Assert.Equal(16, written);
        var outF = new float[4];
        Buffer.BlockCopy(dst, 0, outF, 0, 16);
        Assert.Equal([0f, 1f, 10f, 11f], outF);
    }

    [Fact]
    public void PartialFrame_IsIgnored()
        => Assert.Equal(0, ChannelPick.FirstTwoFloat(new byte[8 * 4 - 1], 8, new byte[64]));

    [Fact]
    public void Stereo_PassesThrough()
    {
        var bytes = new byte[16];
        bytes[3] = 0x3f;
        var dst = new byte[16];
        Assert.Equal(16, ChannelPick.FirstTwoFloat(bytes, 2, dst));
        Assert.Equal(bytes, dst);
    }
}
