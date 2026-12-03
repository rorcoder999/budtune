using BudTune.Audio.Apo;
using BudTune.Audio.Model;
using BudTune.Audio.Windows;

namespace BudTune.App.Services;

/// <summary>
/// Owns the active <see cref="SoundProfile"/> and writes it to Equalizer APO (throttled to ≤ 10 writes/s).
/// </summary>
public sealed class EngineService : IDisposable
{
    private readonly ApoInstallation _apo;
    private readonly Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?> _correction;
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

    public EngineService(ApoInstallation apo, Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?> correction)
    {
        _apo = apo;
        _correction = correction;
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

    /// <summary>The correction curve a profile gets (null when correction is off or unavailable).</summary>
    public IReadOnlyList<(double Hz, double Db)>? CorrectionFor(SoundProfile p) => _correction(p);

    private void Write(SoundProfile p)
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
        new ApoConfigFile(dir).Apply(writer.Write(p, _correction(p)));
        Written?.Invoke();
    }

    public void Dispose() => _throttle.Dispose();
}
