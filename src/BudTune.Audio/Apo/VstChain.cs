using BudTune.Audio.Model;

namespace BudTune.Audio.Apo;

/// <summary>
/// Equalizer APO "VSTPlugin:" lines for the effects APO has no built-in filter for. All plugins are Airwindows
/// (MIT, https://github.com/airwindows/airwindows), 64-bit VST2. Parameter names are the plugins' own
/// (getParameterName in each plugin's source); values are VST-normalised 0..1.
///
///   Psychoacoustic bass — BassKit: "Drive" (A: harmonic drive), "Voicing" (B: head-bump frequency),
///     "BassOut" (C: added bass, gain = (2C−1)·|2C−1|, 0.5 = none), "SubOut" (D: sub-octave, 0.5 = none).
///     amount a → Drive a, Voicing 0.5, BassOut 0.5 + 0.25a, SubOut 0.5.
///   Clarity — Exciter: "Freq" (A), "Excite" (B).  amount a → Freq 0.6 (plugin default), Excite a.
///   Compressor / night mode — Pressure4: "Pressure" (A: threshold = 1 − 0.95A), "Speed" (B: release),
///     "Mewiness" (C), "Output Gain" (D).  amount a → Pressure a, Speed 0.2, Mewiness 1, Output Gain 1 (defaults).
///   Limiter — ClipOnly2 (no parameters): an oversampled safety clipper at 0 dBFS, followed by
///     "Preamp: -0.5 dB" so true peaks stay below 0 dBTP.
///
/// A plugin whose DLL is not in <c>vstDir</c> is left out: APO would otherwise report the whole config as broken.
/// The parameter names were taken from source; check them in APO's Configuration Editor (manual check V1).
/// </summary>
public static class VstChain
{
    public const string BassPlugin = "BassKit", ClarityPlugin = "Exciter", CompressorPlugin = "Pressure4", LimiterPlugin = "ClipOnly2";
    public const double LimiterHeadroomDb = -0.5;

    /// <summary>Effects then limiter (limiter last). The writer puts balance between the two parts.</summary>
    public static IEnumerable<string> Lines(BassSettings b, ClaritySettings c, DynamicsSettings d, string vstDir, bool anyBoost) =>
        Effects(b, c, d, vstDir).Concat(Limiter(d, vstDir, anyBoost));

    public static IEnumerable<string> Effects(BassSettings b, ClaritySettings c, DynamicsSettings d, string vstDir)
    {
        if (b.PsychoEnabled && Plugin(vstDir, BassPlugin,
                ("Drive", b.PsychoAmount), ("Voicing", 0.5), ("BassOut", 0.5 + 0.25 * b.PsychoAmount), ("SubOut", 0.5)) is { } bass)
            yield return bass;
        if (c.Enabled && Plugin(vstDir, ClarityPlugin, ("Freq", 0.6), ("Excite", c.Amount)) is { } clarity)
            yield return clarity;
        if (d.CompressorEnabled && Plugin(vstDir, CompressorPlugin,
                ("Pressure", d.CompressorAmount), ("Speed", 0.2), ("Mewiness", 1), ("Output Gain", 1)) is { } comp)
            yield return comp;
    }

    /// <summary>The limiter, when it is switched on or anything in the chain boosts.</summary>
    public static IEnumerable<string> Limiter(DynamicsSettings d, string vstDir, bool anyBoost)
    {
        if (!(d.LimiterEnabled || anyBoost) || Plugin(vstDir, LimiterPlugin) is not { } limiter) yield break;
        yield return limiter;
        yield return $"Preamp: {Num.F(LimiterHeadroomDb)} dB";
    }

    /// <summary>Whether the plugin's DLL is present (the UI greys out effects that are not installed).</summary>
    public static bool IsInstalled(string vstDir, string plugin) => File.Exists(DllPath(vstDir, plugin));

    private static string DllPath(string vstDir, string plugin) => Path.Combine(Path.GetFullPath(vstDir), plugin + ".dll");

    private static string? Plugin(string vstDir, string plugin, params (string Name, double Value)[] parameters)
    {
        var path = DllPath(vstDir, plugin);
        if (!File.Exists(path)) return null;
        var args = string.Concat(parameters.Select(p => $" \"{p.Name}\" {Math.Round(Math.Clamp(p.Value, 0, 1), 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}"));
        return $"VSTPlugin: Library \"{path}\"{args}";
    }
}
