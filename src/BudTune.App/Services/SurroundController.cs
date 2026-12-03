using System.Windows.Threading;
using BudTune.Audio.Surround;
using BudTune.Audio.Windows;

namespace BudTune.App.Services;

/// <summary>
/// Turns virtual 7.1 on and off with the active profile: makes the virtual device the default playback device,
/// runs the relay to the buds and tells the engine to render the virtual device. Off (or quitting) reverses it and
/// restores the previous default device. The previous default is saved in settings first, so a crash cannot strand
/// the user on the virtual device: the next start restores it.
/// </summary>
public sealed class SurroundController : IDisposable
{
    private readonly EngineService _engine;
    private readonly ApoInstallation _apo;
    private readonly ProfileService _profiles;
    private readonly Func<string?> _budsId;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _tick;
    private SurroundRelay? _relay;
    private string? _relayKey, _failedKey;
    private (string Device, string? Hrir)? _engineState;

    public SurroundController(EngineService engine, ApoInstallation apo, ProfileService profiles, Func<string?> budsId)
    {
        _engine = engine;
        _apo = apo;
        _profiles = profiles;
        _budsId = budsId;
        _tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Changed?.Invoke(), _ui);
        _engine.ProfileChanged += _ => Evaluate();
        Sets = HrirSet.List(HrirRoot);
        Evaluate();
    }

    public static string HrirRoot => Path.Combine(AppPaths.DataDir, "hrir");

    public IReadOnlyList<HrirSet> Sets { get; private set; }
    public bool Running => _relay?.IsRunning == true;
    public int LatencyMs => _relay?.LatencyMs ?? 0;
    public string Status { get; private set; } = "";
    public string DeviceName => _profiles.Settings.SurroundDeviceName;

    /// <summary>Raised on the UI thread when status, sets or latency change.</summary>
    public event Action? Changed;

    /// <exception cref="FormatException">Not a 14-channel HeSuVi WAV.</exception>
    public HrirSet Import(string wavPath)
    {
        var set = HrirSet.Import(wavPath, HrirRoot);
        Sets = HrirSet.List(HrirRoot);
        Evaluate();
        return set;
    }

    public void SetDeviceName(string name)
    {
        _profiles.EditSettings(s => s with { SurroundDeviceName = name.Trim() });
        _failedKey = null;
        Evaluate();
    }

    /// <summary>Re-checks devices and the profile (safe from any thread).</summary>
    public void Evaluate()
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(Evaluate); return; }

        var p = _engine.Current.Surround;
        var dev = p.Enabled ? VirtualSurroundDevice.Find(DeviceName) : null;
        var buds = _budsId();
        var hrir = Sets.FirstOrDefault(s => s.Id == p.HrirId);
        var d = SurroundPlan.Decide(new SurroundPlan.Inputs(p.Enabled, DeviceName, dev is not null, dev?.Channels ?? 0,
            dev is not null && _apo.GetState(dev.Id) == ApoState.Ready, buds is not null, hrir is not null));

        if (d.Step != SurroundPlan.Step.Run) { _failedKey = null; Stop(); Show(d.Message); return; }

        var key = dev!.Id + "|" + buds;
        if (_relayKey != key)
        {
            Stop();
            if (_failedKey == key) return; // it failed for these devices: wait for a change instead of retrying in a loop
            try { Start(dev.Id, buds!); _relayKey = key; }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or NotSupportedException or InvalidOperationException)
            {
                _failedKey = key;
                Stop();
                Show("Could not start surround: " + e.Message);
                return;
            }
        }
        if (_engineState != (dev.Id, hrir?.Id)) { _engineState = (dev.Id, hrir?.Id); _engine.SetSurround(dev.Id, hrir); }
        Show(d.Message);
    }

    private void Start(string virtualId, string budsId)
    {
        var current = DefaultDevice.Get();
        if (_profiles.Settings.SurroundRestoreDeviceId is null && current is not null && current != virtualId)
            _profiles.EditSettings(s => s with { SurroundRestoreDeviceId = current });
        DefaultDevice.Set(virtualId);
        _relay = new SurroundRelay(virtualId, budsId);
        _relay.Stopped += e => _ui.BeginInvoke(() =>
        {
            _failedKey = _relayKey;
            Stop();
            Show("Surround stopped" + (e is null ? "." : ": " + e.Message));
        });
        _relay.Start();
        _tick.Start();
    }

    private void Stop()
    {
        _tick.Stop();
        var hadRelay = _relay is not null;
        _relay?.Dispose();
        _relay = null;
        _relayKey = null;
        if (_engineState is not null) { _engineState = null; _engine.SetSurround(null, null); }
        // Restore the default device saved when surround started (also after a crash in an earlier run).
        // Only if the virtual device is still the default: a device the user picked meanwhile stays.
        // If the saved device is gone (buds in the case), switch to another real output and keep the id, so the
        // PC never stays on the silent virtual cable and the saved device still comes back later.
        var settings = _profiles.Settings;
        if (settings.SurroundRestoreDeviceId is { } restore)
        {
            var virtualId = VirtualSurroundDevice.Find(DeviceName)?.Id;
            var r = BudTune.Audio.Surround.SurroundRestore.Run(restore, DefaultDevice.Get(), virtualId, settings.SurroundFallbackDeviceId,
                DefaultDevice.SetAndCheck, () => DefaultDevice.FirstActiveRender(virtualId, restore));
            if (!r.KeepRestoreId || r.Fallback != settings.SurroundFallbackDeviceId)
                _profiles.EditSettings(s => s with
                {
                    SurroundRestoreDeviceId = r.KeepRestoreId ? restore : null,
                    SurroundFallbackDeviceId = r.KeepRestoreId ? r.Fallback : null,
                });
        }
        if (hadRelay) Changed?.Invoke();
    }

    private void Show(string status)
    {
        Status = status;
        Changed?.Invoke();
    }

    public void Dispose() => Stop();
}
