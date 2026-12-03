using BudTune.Audio.Calibration;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace BudTune.Audio.Windows;

/// <summary>Where calibration tones go (the buds, or a fake in tests).</summary>
public interface IToneSink : IDisposable
{
    /// <summary>Plays (or moves to) a sine at <paramref name="hz"/> in one ear at <paramref name="dbfs"/>, with a short fade.</summary>
    void Play(double hz, Ear ear, double dbfs);

    /// <summary>Fades the tone out.</summary>
    void Stop();
}

/// <summary>
/// Finds the quietest level at which a tone is heard: a sine in one ear starting at −60 dBFS, +2 dB every 500 ms,
/// never above −20 dBFS. While it runs the engine is in test mode (entered and left even on cancel or error).
/// </summary>
public sealed class TonePlayer : IDisposable
{
    public const double StartDbfs = -60, StepDb = 2, MaxDbfs = -20;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500), Poll = TimeSpan.FromMilliseconds(50);

    private readonly IToneSink _sink;
    private readonly Func<IDisposable> _enterTestMode;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<TimeSpan> _preSilence;

    /// <param name="preSilence">Silent wait before each tone; random by default, so the listener cannot anticipate it.</param>
    public TonePlayer(IToneSink sink, Func<IDisposable> enterTestMode, Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<TimeSpan>? preSilence = null)
    {
        _sink = sink;
        _enterTestMode = enterTestMode;
        _delay = delay ?? Task.Delay;
        _preSilence = preSilence ?? (() => TimeSpan.FromMilliseconds(Random.Shared.Next(500, 1500)));
    }

    public static TonePlayer ForDevice(string deviceId, Func<IDisposable> enterTestMode) => new(new WasapiToneSink(deviceId), enterTestMode);

    /// <param name="heard">Returns true once per press ("consumes" it). A press before the tone starts is discarded.</param>
    /// <returns>The level (dBFS) at which the tone was heard, or null if it was not heard up to −20 dBFS.</returns>
    public async Task<double?> FindThresholdAsync(double hz, Ear ear, Func<bool> heard, CancellationToken ct)
    {
        using var mode = _enterTestMode();
        try
        {
            await _delay(_preSilence(), ct);
            heard(); // a press made during the silence does not count
            for (var db = StartDbfs; db <= MaxDbfs + 1e-9; db += StepDb)
            {
                _sink.Play(hz, ear, db);
                for (var t = TimeSpan.Zero; t < Step; t += Poll)
                {
                    await _delay(Poll, ct);
                    if (heard()) return db;
                }
            }
            return null;
        }
        finally { _sink.Stop(); }
    }

    public void Dispose() => _sink.Dispose();
}

/// <summary>Tones on a playback device through WASAPI (shared mode), one ear at a time.</summary>
public sealed class WasapiToneSink(string deviceId) : IToneSink
{
    private MMDevice? _device;
    private WasapiOut? _out;
    private readonly ToneProvider _tone = new();

    public void Play(double hz, Ear ear, double dbfs)
    {
        EnsureStarted();
        _tone.Set(hz, ear, Math.Pow(10, Math.Min(dbfs, TonePlayer.MaxDbfs) / 20));
    }

    public void Stop() => _tone.Set(_tone.Hz, _tone.Ear, 0);

    private void EnsureStarted()
    {
        if (_out is not null) return;
        using var e = new MMDeviceEnumerator();
        _device = e.GetDevice(deviceId);
        _out = new WasapiOut(_device, AudioClientShareMode.Shared, useEventSync: true, latency: 50);
        _out.Init(_tone);
        _out.Play();
    }

    public void Dispose()
    {
        _out?.Dispose();
        _device?.Dispose();
    }

    /// <summary>Stereo float sine; gain glides to its target (≈ 20 ms), so level steps and start/stop never click.</summary>
    private sealed class ToneProvider : ISampleProvider
    {
        private const int Rate = 48000;
        private static readonly double Glide = 1 - Math.Exp(-1 / (0.005 * Rate)); // 5 ms time constant → settled in ~20 ms
        private double _phase, _gain;
        private volatile Snapshot _target = new(1000, Ear.Left, 0);

        private sealed record Snapshot(double Hz, Ear Ear, double Gain);

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
        public double Hz => _target.Hz;
        public Ear Ear => _target.Ear;

        public void Set(double hz, Ear ear, double gain) => _target = new Snapshot(hz, ear, gain);

        public int Read(float[] buffer, int offset, int count)
        {
            var t = _target;
            var step = 2 * Math.PI * t.Hz / Rate;
            for (var i = 0; i < count; i += 2)
            {
                _gain += (t.Gain - _gain) * Glide;
                var v = (float)(Math.Sin(_phase) * _gain);
                _phase += step;
                if (_phase > 2 * Math.PI) _phase -= 2 * Math.PI;
                buffer[offset + i] = t.Ear == Ear.Left ? v : 0;
                buffer[offset + i + 1] = t.Ear == Ear.Right ? v : 0;
            }
            return count;
        }
    }
}
