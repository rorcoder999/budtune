using BudTune.Audio.Dsp;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace BudTune.Audio.Windows;

/// <summary>
/// Plays what is sent to the virtual 7.1 device on the buds: loopback capture of the virtual device → buffer →
/// shared-mode output to the buds. APO has already rendered the 7.1 stream to two binaural channels on the
/// virtual device, so only channels 1–2 are relayed. The buffer is kept short (drift is trimmed) so latency stays low.
/// </summary>
public sealed class SurroundRelay : IDisposable
{
    private const int OutputLatencyMs = 30, TargetBufferMs = 20, MaxBufferMs = 80;

    private readonly string _virtualId, _budsId;
    private MMDevice? _virtual, _buds;
    private WasapiLoopbackCapture? _capture;
    private WasapiOut? _out;
    private BufferedWaveProvider? _buffer;
    private byte[] _scratch = [];
    private int _channels;

    public SurroundRelay(string virtualDeviceId, string budsDeviceId)
    {
        _virtualId = virtualDeviceId;
        _budsId = budsDeviceId;
    }

    /// <summary>Raised (on an audio thread) when the relay stops by itself, e.g. the buds disconnected.</summary>
    public event Action<Exception?>? Stopped;

    public bool IsRunning { get; private set; }

    /// <summary>Estimated end-to-end delay added by the relay: capture period + buffered audio + output latency.</summary>
    public int LatencyMs => _buffer is null ? 0 : (int)Math.Round(10 + _buffer.BufferedDuration.TotalMilliseconds + OutputLatencyMs);

    public void Start()
    {
        if (IsRunning) return;
        using var enumerator = new MMDeviceEnumerator();
        _virtual = enumerator.GetDevice(_virtualId);
        _buds = enumerator.GetDevice(_budsId);
        _capture = new WasapiLoopbackCapture(_virtual);
        var fmt = _capture.WaveFormat;
        if (fmt.Encoding is not (WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible) || fmt.BitsPerSample != 32)
            throw new NotSupportedException($"The virtual device's format ({fmt}) is not 32-bit float.");
        _channels = fmt.Channels;
        _buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(fmt.SampleRate, 2))
        {
            BufferDuration = TimeSpan.FromMilliseconds(500),
            DiscardOnBufferOverflow = true,
            ReadFully = true, // silence while nothing plays
        };
        _capture.DataAvailable += OnData;
        _capture.RecordingStopped += (_, e) => Fail(e.Exception);
        _out = new WasapiOut(_buds, AudioClientShareMode.Shared, useEventSync: true, latency: OutputLatencyMs);
        _out.PlaybackStopped += (_, e) => Fail(e.Exception);
        _out.Init(_buffer);
        _out.Play();
        _capture.StartRecording();
        IsRunning = true;
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var need = e.BytesRecorded / (_channels * 4) * 8;
        if (_scratch.Length < need) _scratch = new byte[need];
        var n = ChannelPick.FirstTwoFloat(e.Buffer.AsSpan(0, e.BytesRecorded), _channels, _scratch);
        var buffer = _buffer!;
        buffer.AddSamples(_scratch, 0, n);
        // Clocks of the two devices drift apart; drop the excess instead of letting the delay grow.
        if (buffer.BufferedDuration.TotalMilliseconds > MaxBufferMs)
        {
            var drop = buffer.BufferedBytes - buffer.WaveFormat.AverageBytesPerSecond * TargetBufferMs / 1000 / 8 * 8;
            var trash = new byte[drop];
            buffer.Read(trash, 0, drop);
        }
    }

    private void Fail(Exception? e)
    {
        if (!IsRunning) return;
        Stop();
        Stopped?.Invoke(e);
    }

    public void Stop()
    {
        if (!IsRunning && _capture is null) return;
        IsRunning = false;
        try { _capture?.StopRecording(); } catch (Exception) { /* already stopped */ }
        try { _out?.Stop(); } catch (Exception) { /* already stopped */ }
        _capture?.Dispose(); _capture = null;
        _out?.Dispose(); _out = null;
        _virtual?.Dispose(); _virtual = null;
        _buds?.Dispose(); _buds = null;
        _buffer = null;
    }

    public void Dispose() => Stop();
}
