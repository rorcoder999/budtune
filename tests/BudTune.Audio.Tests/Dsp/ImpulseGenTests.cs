using BudTune.Audio.Dsp;

namespace BudTune.Audio.Tests.Dsp;

public class ImpulseGenTests
{
    private static double EnergyDb(float[] x, int from, int to)
    {
        double e = 0;
        for (var i = from; i < to; i++) e += x[i] * (double)x[i];
        return 10 * Math.Log10(e + 1e-30);
    }

    [Fact]
    public void ImpulseGen_DecaysByRt60()
    {
        var ir = ImpulseGen.Generate(rt60: 0.5, predelayMs: 10, seed: 1);
        Assert.Equal(2, ir.Length);
        var n = ir[0].Length;
        Assert.Equal((int)(1.5 * 0.5 * ImpulseGen.SampleRate), n);
        foreach (var ch in ir)
            Assert.True(EnergyDb(ch, 0, n / 10) - EnergyDb(ch, n - n / 10, n) >= 50);
    }

    [Fact]
    public void ImpulseGen_PeakIsMinus6dBFS_AndChannelsDecorrelated()
    {
        var ir = ImpulseGen.Generate(0.25, 5, seed: 2);
        var peak = ir.Max(ch => ch.Max(v => Math.Abs(v)));
        Assert.Equal(Math.Pow(10, -6 / 20.0), peak, 3);
        double lr = 0, ll = 0, rr = 0;
        for (var i = 0; i < ir[0].Length; i++) { lr += ir[0][i] * ir[1][i]; ll += ir[0][i] * ir[0][i]; rr += ir[1][i] * ir[1][i]; }
        Assert.True(Math.Abs(lr / Math.Sqrt(ll * rr)) < 0.2, $"correlation {lr / Math.Sqrt(ll * rr):0.000}");
    }

    [Fact]
    public void ImpulseGen_PredelayIsSilent()
    {
        var ir = ImpulseGen.Generate(0.25, 5, seed: 3);
        Assert.All(ir[0].Take(5 * ImpulseGen.SampleRate / 1000), v => Assert.Equal(0, v));
    }

    [Fact]
    public void Wav_Writes24BitStereo48k()
    {
        var path = Path.Combine(Path.GetTempPath(), $"budtune-{Guid.NewGuid():N}.wav");
        try
        {
            ImpulseGen.WriteWav(path, [[0.5f, -0.5f], [0f, 1f]]);
            var b = File.ReadAllBytes(path);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
            Assert.Equal(2, BitConverter.ToInt16(b, 22));     // channels
            Assert.Equal(48000, BitConverter.ToInt32(b, 24)); // sample rate
            Assert.Equal(24, BitConverter.ToInt16(b, 34));    // bits
            Assert.Equal(44 + 2 * 2 * 3, b.Length);
        }
        finally { File.Delete(path); }
    }
}
