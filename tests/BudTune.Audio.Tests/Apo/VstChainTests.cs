using BudTune.Audio.Apo;
using BudTune.Audio.Model;

namespace BudTune.Audio.Tests.Apo;

public sealed class VstChainTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("budtune-vst-").FullName;

    public VstChainTests()
    {
        foreach (var name in new[] { VstChain.BassPlugin, VstChain.ClarityPlugin, VstChain.CompressorPlugin, VstChain.LimiterPlugin })
            File.WriteAllBytes(Path.Combine(_dir, name + ".dll"), [0]);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly BassSettings PsychoOn = new(false, 0, PsychoEnabled: true, PsychoAmount: 0.5);
    private static readonly ClaritySettings ClarityOff = new(false, 0);
    private static readonly DynamicsSettings NoDynamics = new(false, 0, LimiterEnabled: false);

    private static List<string> VstLines(IEnumerable<string> lines) => lines.Where(l => l.StartsWith("VSTPlugin:")).ToList();

    [Fact]
    public void LimiterLast_WheneverAnyBoost()
    {
        var lines = VstChain.Lines(PsychoOn, new ClaritySettings(true, 0.4), new DynamicsSettings(true, 0.3, LimiterEnabled: false), _dir, anyBoost: true).ToList();
        var vst = VstLines(lines);
        Assert.Equal(4, vst.Count);
        Assert.Contains(VstChain.LimiterPlugin + ".dll", vst[^1]);
        Assert.Equal("Preamp: -0.5 dB", lines[^1]); // headroom after the clipper so true peaks stay below 0 dBTP
    }

    [Fact]
    public void NoBoost_NoLimiterUnlessEnabled()
    {
        Assert.Empty(VstChain.Lines(new BassSettings(false, 0), ClarityOff, NoDynamics, _dir, anyBoost: false));
        var withLimiter = VstChain.Lines(new BassSettings(false, 0), ClarityOff, NoDynamics with { LimiterEnabled = true }, _dir, anyBoost: false);
        Assert.Contains(VstChain.LimiterPlugin + ".dll", Assert.Single(VstLines(withLimiter)));
    }

    [Fact]
    public void PsychoBassAmount_MapsToParam()
    {
        var line = Assert.Single(VstLines(VstChain.Effects(PsychoOn, ClarityOff, NoDynamics, _dir)));
        // BassKit: Drive = amount, Voicing 0.5, BassOut = 0.5 + 0.25 × amount (4 decimals: VST params are fine-grained), SubOut 0.5 (centre = no sub-octave)
        Assert.EndsWith("\"Drive\" 0.5 \"Voicing\" 0.5 \"BassOut\" 0.625 \"SubOut\" 0.5", line);
    }

    [Fact]
    public void ClarityAndCompressor_MapToParams()
    {
        var lines = VstLines(VstChain.Effects(new BassSettings(false, 0), new ClaritySettings(true, 0.4), new DynamicsSettings(true, 0.3), _dir));
        Assert.Equal(2, lines.Count);
        Assert.EndsWith("\"Freq\" 0.6 \"Excite\" 0.4", lines[0]);
        Assert.EndsWith("\"Pressure\" 0.3 \"Speed\" 0.2 \"Mewiness\" 1 \"Output Gain\" 1", lines[1]);
    }

    [Fact]
    public void PathsAreQuotedAndAbsolute()
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _dir);
        var line = Assert.Single(VstLines(VstChain.Effects(PsychoOn, ClarityOff, NoDynamics, relative)));
        var expected = Path.Combine(Path.GetFullPath(_dir), VstChain.BassPlugin + ".dll");
        Assert.StartsWith($"VSTPlugin: Library \"{expected}\" ", line);
    }

    [Fact]
    public void MissingDll_IsSkipped()
    {
        File.Delete(Path.Combine(_dir, VstChain.BassPlugin + ".dll"));
        Assert.Empty(VstChain.Effects(PsychoOn, ClarityOff, NoDynamics, _dir));
    }

    [Fact]
    public void Writer_PutsEffectsBeforeBalanceAndLimiterLast()
    {
        var p = SoundProfile.Default("t") with { Bass = PsychoOn, BalanceDb = 2, Dynamics = new DynamicsSettings(false, 0, LimiterEnabled: true) };
        var text = new ApoConfigWriter("buds", assetsDir: "unused", vstDir: _dir).Write(p, null);
        var bass = text.IndexOf(VstChain.BassPlugin + ".dll", StringComparison.Ordinal);
        var balance = text.IndexOf("Channel: L", StringComparison.Ordinal);
        var limiter = text.IndexOf(VstChain.LimiterPlugin + ".dll", StringComparison.Ordinal);
        Assert.True(bass > 0 && bass < balance && balance < limiter, text);
    }

    [Fact]
    public void Writer_PositiveEqBoost_ForcesLimiterOn()
    {
        var p = SoundProfile.Default("t") with
        {
            Bands = [new EqBand(FilterType.Peak, 1000, 6, 1)],
            Dynamics = new DynamicsSettings(false, 0, LimiterEnabled: false),
        };
        Assert.Contains(VstChain.LimiterPlugin + ".dll", new ApoConfigWriter("buds", "unused", _dir).Write(p, null));
        var cut = p with { Bands = [new EqBand(FilterType.Peak, 1000, -6, 1)] };
        Assert.DoesNotContain("VSTPlugin", new ApoConfigWriter("buds", "unused", _dir).Write(cut, null));
    }
}

public sealed class AnyBoostTests
{
    [Fact]
    public void BassShelfBoost_CountsAsBoost_ButNotWhenBypassed()
    {
        var p = SoundProfile.Default("t") with { Bass = new BassSettings(true, 3) };
        Assert.True(ApoConfigWriter.AnyBoost(p, null));
        Assert.False(ApoConfigWriter.AnyBoost(p with { Bypass = true }, null));
    }

    [Fact]
    public void PositiveCorrection_CountsOnlyWhenCorrectionOn()
    {
        var p = SoundProfile.Default("t") with { Bands = [] };
        (double, double)[] curve = [(100, 2.0)];
        Assert.True(ApoConfigWriter.AnyBoost(p with { Correction = p.Correction with { Enabled = true } }, curve));
        Assert.False(ApoConfigWriter.AnyBoost(p with { Correction = p.Correction with { Enabled = false } }, curve));
    }
}
