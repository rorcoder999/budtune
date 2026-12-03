using BudTune.Audio.Correction;
using BudTune.Audio.Model;
using BudTune.Audio.Windows;
using BudTune.Bluetooth;
using BudTune.Protocol.Client;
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

    /// <summary>Warns when an app's microphone use drops the buds to call quality; music-only mode.</summary>
    public HandsFreeGuard HandsFree { get; }

    /// <summary>The live link to the buds' control channel (battery, noise control, EQ, gestures, toggles).</summary>
    public BudSession Buds { get; }

    /// <summary>How often the buds are read when the phone holds the control channel (spec §8).</summary>
    public static readonly TimeSpan BudsPollInterval = TimeSpan.FromMinutes(5);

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
        HandsFree = new HandsFreeGuard(Registry, Endpoints);

        var address = BluetoothAddress.Parse(Profiles.Settings.BudsAddress);
        Buds = new BudSession(async ct => await RfcommTransport.ConnectAsync(address, ct), BudsPollInterval,
            isChannelBusy: e => e is BudConnectionException { Reason: BudConnectionFailure.ChannelBusy });
        // The correction follows the buds' own EQ preset and noise mode; the engine is touched on the UI thread only.
        Buds.StateChanged += s => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => SetBudState(s.EqPreset, s.Noise));
        Profiles.BudSettingsRequested += b => _ = ApplyBudSettingsAsync(b);
        _ = Buds.StartAsync(CancellationToken.None);
        _ = WatchBudsLinkAsync(address);
    }

    private BudsLinkWatcher? _budsLink;

    /// <summary>Follows the buds' Bluetooth link so the control channel reconnects as soon as they are back.</summary>
    private async Task WatchBudsLinkAsync(ulong address)
    {
        try { _budsLink = await BudsLinkWatcher.StartAsync(address, Buds.NotifyLink); }
        catch (Exception) { /* without it the session still reconnects on its own backoff */ }
    }

    /// <summary>Applies a profile's buds part (noise mode, onboard EQ, game mode). Unreachable buds are skipped quietly.</summary>
    private async Task ApplyBudSettingsAsync(BudSettings b)
    {
        try
        {
            if (b.Noise is { } noise) await Buds.SendAsync(NoiseControl.Set(noise), CancellationToken.None);
            if (b.EqPreset is { } eq) await Buds.SelectEqAsync(eq, CancellationToken.None);
            if (b.GameMode is { } game) await Buds.SendAsync(MiscToggles.Set(MiscToggle.GameMode, game), CancellationToken.None);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or BudTune.Protocol.Safety.UnsafeCommandException)
        {
            // a hand-edited profile with a value the buds do not offer: leave the buds as they are
        }
    }

    /// <summary>
    /// Music-only mode (the buds' Hands-Free service off on this PC) on or off. Runs in this process first; when
    /// Windows needs admin for it, re-runs it elevated (one UAC prompt). Returns 0 when done.
    /// </summary>
    public async Task<int> SetMusicOnlyAsync(bool on)
    {
        var r = await HandsFree.SetMusicOnlyAsync(on);
        if (r == BluetoothServices.ErrorAccessDenied)
            r = await Task.Run(() => App.RunElevated("--hfp", on ? "off" : "on")) ? 0 : BluetoothServices.ErrorAccessDenied;
        RefreshDevices();
        return r;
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
        try { Buds.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3)); }
        catch (Exception) { /* the buds link failing at exit must not skip restoring the audio devices below */ }
        _budsLink?.Dispose();
        HandsFree.Dispose();
        Surround.Dispose(); // restores the default device and drops the virtual block before the engine flushes
        Profiles.Dispose();
        Engine.Dispose();
        Endpoints.Dispose();
    }
}
