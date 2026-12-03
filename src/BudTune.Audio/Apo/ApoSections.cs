using BudTune.Audio.Model;

namespace BudTune.Audio.Apo;

/// <summary>Equalizer APO text for each effect. Each method returns complete lines ending in '\n'.</summary>
public static class ApoSections
{
    public static string Preamp(double db) => $"Preamp: {Num.F(db)} dB\n";

    public static string Filter(EqBand b) => b.Type.HasGain()
        ? $"Filter: ON {b.Type.ApoCode()} Fc {Num.F(b.FreqHz)} Hz Gain {Num.F(b.GainDb)} dB Q {Num.F(b.Q)}\n"
        : $"Filter: ON {b.Type.ApoCode()} Fc {Num.F(b.FreqHz)} Hz Q {Num.F(b.Q)}\n";

    public static string GraphicEq(IReadOnlyList<(double Hz, double Db)> points)
        => "GraphicEQ: " + string.Join("; ", points.Select(p => $"{Num.F(p.Hz)} {Num.F(p.Db)}")) + "\n";

    public static EqBand BassShelf(BassSettings b) => new(FilterType.LowShelf, b.ShelfHz, b.ShelfDb, 0.71);

    public static string Loudness(LoudnessSettings l)
        => $"LoudnessCorrection: State 1 ReferenceLevel {l.ReferenceLevel} ReferenceOffset 0 Attenuation 1\n";

    /// <summary>Attenuates the quieter side; positive = right louder.</summary>
    public static string Balance(double balanceDb) => balanceDb > 0
        ? $"Channel: L\n{Preamp(-balanceDb)}Channel: all\n"
        : $"Channel: R\n{Preamp(balanceDb)}Channel: all\n";

    /// <summary>
    /// Headphone crossfeed: each ear also hears the other channel, low-passed and slightly delayed, as from speakers.
    /// Level is kept by a preamp of −20·log10(1 + g).
    /// </summary>
    public static string Crossfeed(CrossfeedSettings c)
    {
        var g = Math.Pow(10, c.LevelDb / 20);
        return "Copy: XL=R XR=L\n" +
               "Channel: XL XR\n" +
               $"Filter: ON LP Fc {Num.F(c.CutoffHz)} Hz\n" +
               $"Delay: {Num.F(c.DelayMs)} ms\n" +
               "Channel: all\n" +
               $"Copy: L=L+{Num.F4(g)}*XL R=R+{Num.F4(g)}*XR\n" +
               Preamp(-20 * Math.Log10(1 + g));
    }

    public static string RoomFile(RoomSize room) => $"room-{room.ToString().ToLowerInvariant()}.wav";

    /// <summary>
    /// Mid/side widening (width 0 = mono, 1 = as is, 2 = twice the side signal), then optionally a short
    /// decorrelated room impulse mixed in for depth.
    /// </summary>
    public static string Widening(WideningSettings w, string impulsesDir)
    {
        var text = "Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R\n" +
                   $"Copy: L=M+{Num.F(w.Width)}*S R=M-{Num.F(w.Width)}*S\n";
        if (w.Room == RoomSize.None || w.RoomMix <= 0) return text;
        var mix = Math.Clamp(w.RoomMix, 0, 1);
        return text +
               "Copy: RL=L RR=R\n" +
               "Channel: RL RR\n" +
               $"Convolution: {Path.Combine(impulsesDir, RoomFile(w.Room))}\n" +
               "Channel: all\n" +
               $"Copy: L={Num.F(1 - mix)}*L+{Num.F(mix)}*RL R={Num.F(1 - mix)}*R+{Num.F(mix)}*RR\n";
    }
}
