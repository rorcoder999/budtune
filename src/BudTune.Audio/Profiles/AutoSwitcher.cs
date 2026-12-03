namespace BudTune.Audio.Profiles;

/// <summary>
/// Decides the profile as the foreground app changes. An app with a rule gets its profile; any other app gets the
/// base profile (the one last chosen by hand). A manual choice holds until the foreground app changes.
/// </summary>
public sealed class AutoSwitcher
{
    private readonly Func<IReadOnlyList<AppRule>> _rules;
    private string? _pinnedProcess;

    public string BaseProfile { get; private set; }

    public AutoSwitcher(Func<IReadOnlyList<AppRule>> rules, string baseProfile)
    {
        _rules = rules;
        BaseProfile = baseProfile;
    }

    /// <summary>The profile that should be active now, or null to leave the current one (manual choice still pinned).</summary>
    public string? OnForeground(string processName)
    {
        if (_pinnedProcess is not null)
        {
            if (string.Equals(_pinnedProcess, processName, StringComparison.OrdinalIgnoreCase)) return null;
            _pinnedProcess = null;
        }
        return AppRules.Match(_rules(), processName) ?? BaseProfile;
    }

    /// <summary>The owner picked <paramref name="profile"/> (tray, hotkey or window) while <paramref name="foregroundProcess"/> was in front.</summary>
    public void ManualSwitch(string profile, string foregroundProcess)
    {
        BaseProfile = profile;
        _pinnedProcess = foregroundProcess;
    }
}
