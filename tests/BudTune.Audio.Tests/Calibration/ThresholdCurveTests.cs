using BudTune.Audio.Apo;
using BudTune.Audio.Calibration;
using BudTune.Audio.Correction;
using BudTune.Audio.Model;
using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Calibration;

public class ThresholdCurveTests
{
    /// <summary>Thresholds of a listener with textbook hearing: the reference shape plus any constant.</summary>
    private static Dictionary<double, double> Normal(double offset = -50) =>
        ThresholdCurve.TestFrequencies.ToDictionary(f => f, f => ThresholdCurve.ReferenceThresholdDb(f) + offset);

    [Fact]
    public void Build_EqualThresholds_IsFlat()
    {
        // "Equal" relative to normal hearing: the same distance from the reference threshold at every frequency.
        var curve = ThresholdCurve.Build(Normal());
        Assert.Equal(ThresholdCurve.TestFrequencies.Length, curve.Count);
        Assert.All(curve, p => Assert.Equal(0, p.Db, 6));
    }

    [Fact]
    public void Build_RawEqualDbfs_IsNotTakenAsFlat()
    {
        // Equal dBFS everywhere means *better* than normal bass hearing: the curve must cut the bass, not boost it.
        var curve = ThresholdCurve.Build(ThresholdCurve.TestFrequencies.ToDictionary(f => f, _ => -50.0));
        Assert.True(curve.First(p => p.Hz == 125).Db < 0);
    }

    [Fact]
    public void Build_ClampsTo6dB()
    {
        var t = Normal();
        t[4000] += 30; // much worse at 4 kHz
        t[250] -= 30;
        var curve = ThresholdCurve.Build(t);
        Assert.All(curve, p => Assert.InRange(p.Db, -6, 6));
        Assert.Equal(2, curve.First(p => p.Hz == 4000).Db, 6); // clamped to +6, then averaged with two flat neighbours
    }

    [Fact]
    public void Build_Smooths3Point()
    {
        var t = Normal();
        t[2000] += 6; // one bump of 6 dB → 2 dB at the bump and its neighbours after a 3-point average
        var curve = ThresholdCurve.Build(t).ToDictionary(p => p.Hz, p => p.Db);
        Assert.Equal(2, curve[2000], 6);
        Assert.Equal(2, curve[1000], 6);
        Assert.Equal(2, curve[3000], 6);
        Assert.Equal(0, curve[500], 6);
    }

    [Fact]
    public void Writer_EarCurves_PerChannel_WithPreampAndLimiter()
    {
        var p = SoundProfile.Default("t") with { Bands = [], Correction = SoundProfile.Default("t").Correction with { Enabled = false },
            Dynamics = new DynamicsSettings(false, 0, LimiterEnabled: false) };
        var ears = new EarCurves([(1000, 3.0)], [(1000, -2.0)]);
        var text = new ApoConfigWriter("buds", "C:/assets").Write(p, null, ears: ears);
        Assert.Contains("Preamp: -3 dB\n", text);
        Assert.Contains("Channel: L\nGraphicEQ: 1000 3\nChannel: R\nGraphicEQ: 1000 -2\nChannel: all\n", text);
        Assert.True(ApoConfigWriter.AnyBoost(p, null, ears));
        Assert.False(ApoConfigWriter.AnyBoost(p, null, new EarCurves([(1000, -1.0)], [(1000, -2.0)])));
    }

    [Fact]
    public void Ears_SavedPerState_AndKeepOtherSections()
    {
        var path = Path.Combine(Path.GetTempPath(), $"budtune-cal-{Guid.NewGuid():N}.json");
        try
        {
            var o = new StateOffsets();
            o.Set(1, null, [(100, 1.0)]);
            o.SetEars(1, null, new EarCurves([(1000, 2.0)], [(1000, -1.0)]));
            o.Save(path);
            var back = StateOffsets.Load(path);
            Assert.Equal([(100, 1.0)], back.For(1, null));
            var ears = back.EarsFor(1, null)!;
            Assert.Equal([(1000, 2.0)], ears.Left);
            Assert.Equal([(1000, -1.0)], ears.Right);
            Assert.Null(back.EarsFor(2, null));
            back.ClearEars(1, null);
            Assert.Null(back.EarsFor(1, null));
        }
        finally { File.Delete(path); }
    }
}

public class TonePlayerTests
{
    private sealed class FakeSink : IToneSink
    {
        public List<double> Levels { get; } = [];
        public int Stops { get; private set; }
        public void Play(double hz, Ear ear, double dbfs) => Levels.Add(dbfs);
        public void Stop() => Stops++;
        public void Dispose() { }
    }

    private sealed class TestMode : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    private static Task NoWait(TimeSpan _, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }

    [Fact]
    public async Task TonePlayer_NeverExceedsMinus20dBFS()
    {
        var sink = new FakeSink();
        var mode = new TestMode();
        using var player = new TonePlayer(sink, () => mode, NoWait, preSilence: () => TimeSpan.Zero);
        var result = await player.FindThresholdAsync(1000, Ear.Left, () => false, CancellationToken.None);
        Assert.Null(result);
        Assert.Equal(-60, sink.Levels.First());
        Assert.Equal(-20, sink.Levels.Max());
        Assert.Equal(21, sink.Levels.Distinct().Count()); // -60, -58, ..., -20
        Assert.True(sink.Stops >= 1);
        Assert.True(mode.Disposed);
    }

    [Fact]
    public async Task TonePlayer_ReturnsLevelWhenHeard_IgnoringEarlyPress()
    {
        var sink = new FakeSink();
        var polls = 0;
        // The first call (before the tone starts) consumes an early press; then heard on the 3rd level.
        bool Heard() => polls++ == 0 || sink.Levels.Count >= 3;
        using var player = new TonePlayer(sink, () => new TestMode(), NoWait, preSilence: () => TimeSpan.Zero);
        Assert.Equal(-56, await player.FindThresholdAsync(1000, Ear.Right, Heard, CancellationToken.None));
    }

    [Fact]
    public async Task TonePlayer_RestoresBypass_OnCancel()
    {
        var sink = new FakeSink();
        var mode = new TestMode();
        using var cts = new CancellationTokenSource();
        using var player = new TonePlayer(sink, () => mode, (t, ct) => { if (sink.Levels.Count == 4) cts.Cancel(); return NoWait(t, ct); },
            preSilence: () => TimeSpan.Zero);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => player.FindThresholdAsync(1000, Ear.Left, () => false, cts.Token));
        Assert.True(mode.Disposed);
        Assert.True(sink.Stops >= 1);
    }
}
