using BudTune.Audio.Apo;
using BudTune.Audio.Calibration;
using BudTune.Audio.Model;
using BudTune.Audio.Surround;
using BudTune.Audio.Windows;

namespace BudTune.App.Services;

/// <summary>
/// Owns the active <see cref="SoundProfile"/> and writes it to Equalizer APO (throttled to ≤ 10 writes/s).
/// </summary>
public sealed class EngineService : IDisposable
{
    private readonly ApoInstallation _apo;
    private readonly Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?> _correction;
    private readonly Func<EarCurves?> _ears;
    private volatile SoundProfile? _testOverride; // ear calibration test: written instead of the profile, never saved
    private readonly Throttle<SoundProfile> _throttle;
    private string _deviceMatch = BudsEndpoints.NameMatch;
    private string? _pluginsFor, _pluginsDir, _impulsesDir; // mirrored once per APO config folder (see PluginMirror)

    public SoundProfile Current { get; private set; } = SoundProfile.Default("Music");

    /// <summary>Raised on the caller's thread whenever the profile changes.</summary>
    public event Action<SoundProfile>? ProfileChanged;

    /// <summary>Raised (on a worker thread) when writing the config fails, e.g. the folder is not writable.</summary>
    public event Action<Exception>? WriteFailed;

    /// <summary>Raised (on a worker thread) after each successful write.</summary>
    public event Action? Written;

    public EngineService(ApoInstallation apo, Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?> correction,
        Func<EarCurves?>? ears = null)
    {
        _apo = apo;
        _correction = correction;
        _ears = ears ?? (() => null);
        _throttle = new Throttle<SoundProfile>(Write, TimeSpan.FromMilliseconds(100), e => WriteFailed?.Invoke(e));
    }

    /// <summary>APO "Device:" selector: the buds' endpoint GUIDs (stereo and hands-free), or their name as fallback.</summary>
    public void SetDevices(string? stereoId, string? handsFreeId)
    {
        var guids = new[] { stereoId, handsFreeId }.Where(id => id is not null).Select(id => ApoInstallation.EndpointGuid(id!)).ToList();
        _deviceMatch = guids.Count > 0 ? string.Join("; ", guids) : BudsEndpoints.NameMatch;
        Reapply();
    }

    public void Apply(SoundProfile profile)
    {
        Current = profile;
        ProfileChanged?.Invoke(profile);
        _throttle.Submit(profile);
    }

    public void SetBypass(bool on) => Apply(Current with { Bypass = on });

    /// <summary>Rewrites the config for the current profile (after APO install, device change or correction change).</summary>
    public void Reapply() => _throttle.Submit(Current);

    /// <summary>
    /// Ear calibration test mode: only the buds correction stays (so the buds' own response is not measured as
    /// hearing), every effect and the ear calibration itself are off. The profile is not changed or saved;
    /// disposing the result restores normal processing.
    /// </summary>
    public IDisposable BeginCalibrationTest()
    {
        var p = Current;
        _testOverride = SoundProfile.Default(p.Name) with { Correction = p.Correction, AutoPreamp = true, Bands = [],
            Dynamics = new DynamicsSettings(false, 0, LimiterEnabled: false) };
        Reapply();
        return new Restore(() => { _testOverride = null; Reapply(); });
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) undo(); }
    }

    /// <summary>The correction curve a profile gets (null when correction is off or unavailable).</summary>
    public IReadOnlyList<(double Hz, double Db)>? CorrectionFor(SoundProfile p) => _correction(p);

    private void Write(SoundProfile profile)
    {
        var dir = _apo.ConfigDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
        if (_pluginsFor != dir)
        {
            _pluginsDir = PluginMirror.Sync(AppPaths.VstDir, dir);
            _impulsesDir = PluginMirror.Sync(AppPaths.ImpulsesDir, dir, PluginMirror.ImpulsesFolderName, "*.wav");
            _pluginsFor = dir;
        }
        var writer = new ApoConfigWriter(_deviceMatch, AppPaths.AssetsDir, _pluginsDir, _impulsesDir);
        var p = _testOverride ?? profile;
        var ears = _testOverride is null ? _ears() : null; // the test measures the ears without their own calibration
        new ApoConfigFile(dir).Apply(writer.Write(p, _correction(p), SurroundTargetFor(dir), ears));
        Written?.Invoke();
    }

    private sealed record SurroundState(string DeviceId, HrirSet? Hrir);
    private volatile SurroundState? _surround; // set on the UI thread, read by the writer thread
    private (string Id, string Dir)? _hrirMirror; // the HRIR set as copied into APO's config folder

    /// <summary>
    /// While the surround relay runs: the virtual 7.1 device and the HRIR set to render it with. Null = surround off
    /// (no virtual device block).
    /// </summary>
    public void SetSurround(string? virtualDeviceId, HrirSet? hrir)
    {
        _surround = virtualDeviceId is null ? null : new SurroundState(virtualDeviceId, hrir);
        Reapply();
    }

    private SurroundTarget? SurroundTargetFor(string configDir)
    {
        if (_surround is not { } s) return null;
        HrirSet? hrir = null;
        if (s.Hrir is { } set)
        {
            if (_hrirMirror?.Id != set.Id)
                _hrirMirror = (set.Id, PluginMirror.Sync(set.Dir, configDir, Path.Combine("budtune-hrir", set.Id), "*.wav"));
            hrir = new HrirSet(set.Id, _hrirMirror.Value.Dir);
        }
        return new SurroundTarget(ApoInstallation.EndpointGuid(s.DeviceId), hrir);
    }

    public void Dispose() => _throttle.Dispose();
}
