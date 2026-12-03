using System.Text;

namespace BudTune.Audio.Dsp;

/// <summary>
/// Synthetic room impulses for the widening "room": exponentially decaying, decorrelated pink noise per channel
/// (RT60 = time for a 60 dB energy drop), after a silent pre-delay, normalised to −6 dBFS peak.
/// </summary>
public static class ImpulseGen
{
    public const int SampleRate = 48000;
    private const double PeakDbfs = -6;
    private const double HighPassHz = 120;
    private static readonly double HighPassCoeff = 1 / (1 + 2 * Math.PI * HighPassHz / SampleRate);

    /// <summary>Two channels, length 1.5 × rt60.</summary>
    public static float[][] Generate(double rt60, double predelayMs, int seed)
    {
        var n = (int)(1.5 * rt60 * SampleRate);
        var pre = (int)(predelayMs / 1000 * SampleRate);
        var rng = new Random(seed);
        var channels = new float[2][];
        for (var c = 0; c < 2; c++)
        {
            var x = channels[c] = new float[n];
            var pink = new PinkNoise(rng);
            double prevIn = 0, prevOut = 0;
            for (var i = pre; i < n; i++)
            {
                var t = (i - pre) / (double)SampleRate;
                // One-pole high-pass: removes the pink noise's sub-bass drift (rooms add no reverb that low, and
                // without it two short noise bursts can still be correlated).
                var v = pink.Next();
                prevOut = HighPassCoeff * (prevOut + v - prevIn);
                prevIn = v;
                x[i] = (float)(prevOut * Math.Pow(10, -3 * t / rt60)); // amplitude −60 dB at t = rt60
            }
        }
        var peak = channels.Max(ch => ch.Max(Math.Abs));
        var scale = (float)(Math.Pow(10, PeakDbfs / 20) / peak);
        foreach (var ch in channels) for (var i = 0; i < ch.Length; i++) ch[i] *= scale;
        return channels;
    }

    /// <summary>PCM 24-bit WAV, 48 kHz, one array per channel (all the same length).</summary>
    public static void WriteWav(string path, float[][] channels)
    {
        int ch = channels.Length, n = channels[0].Length, block = ch * 3, data = n * block;
        using var w = new BinaryWriter(File.Create(path));
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)ch);
        w.Write(SampleRate); w.Write(SampleRate * block); w.Write((short)block); w.Write((short)24);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
        for (var i = 0; i < n; i++)
            for (var c = 0; c < ch; c++)
            {
                var v = (int)Math.Round(Math.Clamp(channels[c][i], -1f, 1f) * 8388607);
                w.Write((byte)v); w.Write((byte)(v >> 8)); w.Write((byte)(v >> 16));
            }
    }

    /// <summary>Paul Kellet's economy pink filter (−3 dB/octave) on white noise.</summary>
    private sealed class PinkNoise(Random rng)
    {
        private double _b0, _b1, _b2;

        public double Next()
        {
            var white = rng.NextDouble() * 2 - 1;
            _b0 = 0.99765 * _b0 + white * 0.0990460;
            _b1 = 0.96300 * _b1 + white * 0.2965164;
            _b2 = 0.57000 * _b2 + white * 1.0526913;
            return _b0 + _b1 + _b2 + white * 0.1848;
        }
    }
}
