namespace BudTune.Audio.Windows;

/// <summary>
/// Which apps are using a microphone right now, from Windows' privacy "consent store": every app that opened a
/// microphone has a key with LastUsedTimeStart / LastUsedTimeStop (FILETIME); a running capture has a start and a
/// stop of 0. Desktop apps sit under NonPackaged (key = exe path with '#' for '\'), Store apps directly under the
/// capability key (key = package family name). This is the list Windows itself shows in Settings → Privacy →
/// Microphone; it covers every microphone, so the caller pairs it with "the buds are in hands-free".
/// </summary>
public static class MicrophoneUse
{
    public const string ConsentKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    public static IReadOnlyList<string> ActiveApps(IRegistryReader reg)
    {
        var keys = reg.GetSubKeyNames(ConsentKey).Where(k => !k.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
            .Select(k => $@"{ConsentKey}\{k}")
            .Concat(reg.GetSubKeyNames($@"{ConsentKey}\NonPackaged").Select(k => $@"{ConsentKey}\NonPackaged\{k}"));
        return keys.Where(k => IsActive(reg, k))
            .Select(k => FriendlyName(k[(k.LastIndexOf('\\') + 1)..]))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsActive(IRegistryReader reg, string key) =>
        reg.GetValue(key, "LastUsedTimeStart") is long start && start != 0
        && reg.GetValue(key, "LastUsedTimeStop") is long stop && stop == 0;

    /// <summary>"C:#Program Files#Zoom#bin#Zoom.exe" → "Zoom"; "Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe" → "WindowsSoundRecorder".</summary>
    public static string FriendlyName(string keyName)
    {
        if (keyName.Contains('#')) return Path.GetFileNameWithoutExtension(keyName.Replace('#', '\\'));
        var family = keyName.Split('_')[0];
        return family[(family.LastIndexOf('.') + 1)..];
    }
}
