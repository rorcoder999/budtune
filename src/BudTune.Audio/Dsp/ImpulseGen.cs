using System.Text;

namespace BudTune.Audio.Dsp;

/// <summary>
/// Synthetic room impulses for the widening "room": exponentially decaying, decorrelated noise per channel
/// (RT60 = time for a 60 dB energy drop), after a silent pre-delay.
/// Level: the impulse is mixed in with no preamp, so it must never make anything louder. White noise (flat
/// spectrum, so no band is favoured), high-passed at 120 Hz and gently low-passed at 8 kHz (air absorption), scaled
/// to a total energy of −3.5 dB: the wet path is about −3.5 dB at every frequency, and dry + wet (uncorrelated, mix m)
/// sums to at most (1−m)² + m²/2 ≤ 1 in power. A peak-normalised noise burst would instead be 15–20 dB louder.
/// </summary>
public static class ImpulseGen
{
    public const int SampleRate = 48000;
    /// <summary>Total energy Σh² per channel: −3.5 dB (−3 dB with a margin for rounding and 24-bit quantisation).</summary>
    public const double EnergyDb = -3.5;
    private const double HighPassHz = 120, LowPassHz = 8000;
    private static readonly double HighPassCoeff = 1 / (1 + 2 * Math.PI * HighPassHz / SampleRate);
    private static readonly double LowPassCoeff = Math.Exp(-2 * Math.PI * LowPassHz / SampleRate);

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
            double prevIn = 0, prevOut = 0, lp = 0;
            for (var i = pre; i < n; i++)
            {
                var t = (i - pre) / (double)SampleRate;
                // One-pole high-pass (rooms add little reverb that low, and it keeps short bursts decorrelated),
                // then a one-pole low-pass (air absorbs treble).
                var v = rng.NextDouble() * 2 - 1;
                prevOut = HighPassCoeff * (prevOut + v - prevIn);
                prevIn = v;
                lp = (1 - LowPassCoeff) * prevOut + LowPassCoeff * lp;
                x[i] = (float)(lp * Math.Pow(10, -3 * t / rt60)); // amplitude −60 dB at t = rt60
            }
        }
        foreach (var ch in channels)
        {
            double energy = 0;
            foreach (var v in ch) energy += v * (double)v;
            var scale = (float)Math.Sqrt(Math.Pow(10, EnergyDb / 10) / energy);
            for (var i = 0; i < ch.Length; i++) ch[i] *= scale;
        }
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
}
