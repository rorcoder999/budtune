using BudTune.App.Services;
using BudTune.Audio.Apo;
using BudTune.Audio.Model;

namespace BudTune.App.ViewModels;

/// <summary>Bass, clarity, loudness and dynamics of the active profile. Every change is applied at once.</summary>
public sealed class EnhanceViewModel : Observable, IDisposable
{
    private readonly EngineService _engine;
    private readonly Func<string, bool> _installed;

    public EnhanceViewModel(EngineService engine, Func<string, bool> pluginInstalled)
    {
        _engine = engine;
        _installed = pluginInstalled;
        _engine.ProfileChanged += OnProfile;
    }

    public void Dispose() => _engine.ProfileChanged -= OnProfile;

    private SoundProfile P => _engine.Current;
    private void OnProfile(SoundProfile _) => Raise(string.Empty); // refresh every binding

    // Bass shelf (built into APO)
    public bool ShelfOn { get => P.Bass.ShelfEnabled; set => Bass(P.Bass with { ShelfEnabled = value }); }
    public double ShelfDb { get => P.Bass.ShelfDb; set => Bass(P.Bass with { ShelfDb = Math.Clamp(Math.Round(value * 2) / 2, 0, 12) }); }
    public double ShelfHz { get => P.Bass.ShelfHz; set => Bass(P.Bass with { ShelfHz = Math.Clamp(Math.Round(value / 5) * 5, 40, 250) }); }
    public string ShelfText => $"+{P.Bass.ShelfDb:0.#} dB below {P.Bass.ShelfHz:0} Hz";

    // Psychoacoustic bass (BassKit)
    public bool BassPluginInstalled => _installed(VstChain.BassPlugin);
    public bool PsychoOn { get => P.Bass.PsychoEnabled; set => Bass(P.Bass with { PsychoEnabled = value }); }
    public double PsychoPercent { get => P.Bass.PsychoAmount * 100; set => Bass(P.Bass with { PsychoAmount = Pct(value) }); }

    // Clarity (Exciter)
    public bool ClarityPluginInstalled => _installed(VstChain.ClarityPlugin);
    public bool ClarityOn { get => P.Clarity.Enabled; set => Apply(P with { Clarity = P.Clarity with { Enabled = value } }); }
    public double ClarityPercent { get => P.Clarity.Amount * 100; set => Apply(P with { Clarity = P.Clarity with { Amount = Pct(value) } }); }

    // Loudness compensation (built into APO)
    public bool LoudnessOn { get => P.Loudness.Enabled; set => Apply(P with { Loudness = P.Loudness with { Enabled = value } }); }
    public double LoudnessReference
    {
        get => P.Loudness.ReferenceLevel;
        set => Apply(P with { Loudness = P.Loudness with { ReferenceLevel = (int)Math.Clamp(Math.Round(value), 60, 90) } });
    }

    // Compressor / night mode (Pressure4)
    public bool CompressorPluginInstalled => _installed(VstChain.CompressorPlugin);
    public bool CompressorOn { get => P.Dynamics.CompressorEnabled; set => Dyn(P.Dynamics with { CompressorEnabled = value }); }
    public double CompressorPercent { get => P.Dynamics.CompressorAmount * 100; set => Dyn(P.Dynamics with { CompressorAmount = Pct(value) }); }

    // Limiter (ClipOnly2): forced on whenever anything boosts.
    public bool LimiterPluginInstalled => _installed(VstChain.LimiterPlugin);
    public bool LimiterForced => ApoConfigWriter.AnyBoost(P, _engine.CorrectionFor(P));
    public bool LimiterOn { get => LimiterPluginInstalled && (P.Dynamics.LimiterEnabled || LimiterForced); set => Dyn(P.Dynamics with { LimiterEnabled = value }); }
    public bool LimiterEditable => LimiterPluginInstalled && !LimiterForced;
    public string LimiterNote => !LimiterPluginInstalled ? "Effect plugins not installed: no limiter. Keep boosts small."
        : LimiterForced ? "Always on while something boosts the level, to protect your ears and avoid clipping."
        : "Stops sudden peaks above 0 dB.";

    public bool AllPluginsInstalled => BassPluginInstalled && ClarityPluginInstalled && CompressorPluginInstalled && LimiterPluginInstalled;
    public string PluginsNote => AllPluginsInstalled ? ""
        : "Some effects need the Airwindows plugins (free, MIT), which are not installed yet. Those effects are greyed out.";

    private static double Pct(double percent) => Math.Clamp(Math.Round(percent / 5) * 5, 0, 100) / 100;
    private void Bass(BassSettings b) => Apply(P with { Bass = b });
    private void Dyn(DynamicsSettings d) => Apply(P with { Dynamics = d });

    private void Apply(SoundProfile p)
    {
        if (p == P) return;
        _engine.Apply(p); // raises ProfileChanged → every binding refreshes (ShelfText, LimiterForced, ...)
    }
}
