using BudTune.Audio.Correction;
using BudTune.Audio.Windows;
using BudTune.Protocol.Features;

namespace BudTune.App.Services;

/// <summary>The app's long-lived services, created once at startup.</summary>
public sealed class AppServices : IDisposable
{
    public IRegistryReader Registry { get; } = new WindowsRegistryReader();
    public ApoInstallation Apo { get; }
    public BudsEndpoints Endpoints { get; } = new();
    public EngineService Engine { get; }

    /// <summary>Profiles, per-app switching and hotkeys.</summary>
    public ProfileService Profiles { get; }

    /// <summary>Virtual 7.1: relay, default device, virtual device block.</summary>
    public SurroundController Surround { get; }

    /// <summary>Per-state correction offsets and the personal ear calibration (calibration.json).</summary>
    public StateOffsets Offsets { get; }

    /// <summary>Buds correction (null when the bundled assets could not be read).</summary>
    public CorrectionProvider? Correction { get; }

    /// <summary>The buds' current onboard EQ preset and noise mode (null = unknown); the correction follows it.</summary>
    public (int? EqPreset, NoiseMode? Noise) BudState { get; private set; }

    public static string CalibrationPath => Path.Combine(AppPaths.DataDir, "calibration.json");

    /// <summary>Last write error, shown by the Setup view; null when the last write worked.</summary>
    public string? LastWriteError { get; private set; }

    public event Action? StatusChanged;

    public AppServices()
    {
        Apo = new ApoInstallation(Registry);
        try { Offsets = StateOffsets.Load(CalibrationPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            Offsets = new StateOffsets(); // unreadable calibration: start clean (the file is overwritten on the next save)
        }
        try { Correction = CorrectionProvider.LoadAssets(AppPaths.AssetsDir, Offsets); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            Correction = null; // the app still works; the correction panel says it is unavailable
        }
        Engine = new EngineService(Apo, p => Correction?.For(p, BudState.EqPreset, BudState.Noise),
            () => Profiles?.Settings.EarCalibrationOn == true ? Offsets.EarsFor(BudState.EqPreset, BudState.Noise) : null);
        Engine.WriteFailed += e => { LastWriteError = e.Message; StatusChanged?.Invoke(); };
        Engine.Written += () => { if (LastWriteError is null) return; LastWriteError = null; StatusChanged?.Invoke(); };
        Endpoints.Changed += RefreshDevices;
        RefreshDevices();
        Profiles = new ProfileService(Engine);
        Surround = new SurroundController(Engine, Apo, Profiles, () => Devices.StereoId);
    }

    public (string? StereoId, string? HandsFreeId) Devices { get; private set; }

    public ApoState ApoState => Devices.StereoId is { } id ? Apo.GetState(id) :
        string.IsNullOrEmpty(Apo.ConfigDir) ? ApoState.NotInstalled : ApoState.InstalledDeviceNotEnabled;

    /// <summary>Called when the buds report a new onboard EQ preset or noise mode.</summary>
    public void SetBudState(int? eqPreset, NoiseMode? noise)
    {
        if (BudState == (eqPreset, noise)) return;
        BudState = (eqPreset, noise);
        Engine.Reapply();
    }

    public void RefreshDevices()
    {
        Devices = Endpoints.Find();
        Engine.SetDevices(Devices.StereoId, Devices.HandsFreeId);
        Surround?.Evaluate();
        StatusChanged?.Invoke();
    }

    public void Dispose()
    {
        Surround.Dispose(); // restores the default device and drops the virtual block before the engine flushes
        Profiles.Dispose();
        Engine.Dispose();
        Endpoints.Dispose();
    }
}
