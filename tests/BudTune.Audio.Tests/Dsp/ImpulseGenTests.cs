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
    public void ImpulseGen_DoesNotClip_AndChannelsDecorrelated()
    {
        var ir = ImpulseGen.Generate(0.25, 5, seed: 2);
        var peak = ir.Max(ch => ch.Max(v => Math.Abs(v)));
        Assert.InRange(peak, 0.01, 1.0);
        double lr = 0, ll = 0, rr = 0;
        for (var i = 0; i < ir[0].Length; i++) { lr += ir[0][i] * ir[1][i]; ll += ir[0][i] * ir[0][i]; rr += ir[1][i] * ir[1][i]; }
        Assert.True(Math.Abs(lr / Math.Sqrt(ll * rr)) < 0.2, $"correlation {lr / Math.Sqrt(ll * rr):0.000}");
    }

    /// <summary>The shipped recipes (tools/ImpulseGen → assets/impulses/room-small|medium|large.wav).</summary>
    public static TheoryData<double, double, int> Recipes => new() { { 0.25, 5, 1 }, { 0.5, 10, 2 }, { 1.0, 20, 3 } };

    [Theory, MemberData(nameof(Recipes))]
    public void ImpulseGen_WetPathIsNeverLouderThanDry(double rt60, double predelayMs, int seed)
    {
        foreach (var h in ImpulseGen.Generate(rt60, predelayMs, seed)) AssertNotLouder(h, $"rt60 {rt60}");
    }

    [Theory]
    [InlineData("room-small.wav")]
    [InlineData("room-medium.wav")]
    [InlineData("room-large.wav")]
    public void ShippedImpulses_AreNeverLouderThanDry(string file)
    {
        var wav = WavFile.Read(Path.Combine(RepoRoot(), "assets", "impulses", file));
        foreach (var h in wav.Channels) AssertNotLouder(h, file);
    }

    /// <summary>
    /// Output level ≤ input level (hearing safety: the room is mixed in without any preamp) for broadband
    /// (white), pink-ish and bass-heavy (one-pole low-pass at 150 Hz) noise.
    /// </summary>
    private static void AssertNotLouder(float[] h, string what)
    {
        double whiteGain = 0;
        foreach (var v in h) whiteGain += v * (double)v;
        Assert.True(10 * Math.Log10(whiteGain) <= -3, $"{what}: white-noise gain {10 * Math.Log10(whiteGain):0.0} dB");
        Assert.True(SampledGainDb(h, lowPassHz: 150) <= 0, $"{what}: bass gain {SampledGainDb(h, 150):0.0} dB");
        Assert.True(SampledGainDb(h, lowPassHz: 1000) <= 0, $"{what}: low-mid gain {SampledGainDb(h, 1000):0.0} dB");
    }

    /// <summary>Gain in dB of h on low-passed white noise, measured on 3000 fully overlapped output samples.</summary>
    private static double SampledGainDb(float[] h, double lowPassHz)
    {
        const int outputs = 3000;
        var rng = new Random(7);
        var a = Math.Exp(-2 * Math.PI * lowPassHz / ImpulseGen.SampleRate);
        var x = new double[h.Length + outputs];
        double y = 0;
        for (var i = 0; i < x.Length; i++) x[i] = y = (1 - a) * (rng.NextDouble() * 2 - 1) + a * y;
        double inE = 0, outE = 0;
        for (var n = h.Length; n < x.Length; n++)
        {
            double acc = 0;
            for (var k = 0; k < h.Length; k++) acc += h[k] * x[n - k];
            outE += acc * acc;
            inE += x[n] * x[n];
        }
        return 10 * Math.Log10(outE / inE);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "BudTune.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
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
