namespace BudTune.Audio.Profiles;

/// <summary>"When this program is in front, use that profile."</summary>
public sealed record AppRule(string ProcessName, string ProfileName);

public static class AppRules
{
    /// <summary>The profile for <paramref name="processName"/>; case-insensitive, ".exe" optional on either side.</summary>
    public static string? Match(IReadOnlyList<AppRule> rules, string processName)
    {
        var name = Normalise(processName);
        return rules.FirstOrDefault(r => Normalise(r.ProcessName) == name)?.ProfileName;
    }

    private static string Normalise(string n)
    {
        n = n.Trim().ToLowerInvariant();
        return n.EndsWith(".exe", StringComparison.Ordinal) ? n[..^4] : n;
    }
}
