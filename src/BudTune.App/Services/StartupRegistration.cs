using Microsoft.Win32;

namespace BudTune.App.Services;

/// <summary>
/// "Start with Windows" (opt-in): a value under HKCU\...\Run that starts BudTune in the tray at sign-in. The state is
/// read back from the registry, so the toggle always shows what Windows will actually do.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BudTune";

    public static string CommandLine(string exePath) => $"\"{exePath}\" --tray";

    /// <summary>True when the Run entry exists and points at this exe.</summary>
    public static bool IsSet()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string v && Environment.ProcessPath is { } exe
               && string.Equals(v, CommandLine(exe), StringComparison.OrdinalIgnoreCase);
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on && Environment.ProcessPath is { } exe) key.SetValue(ValueName, CommandLine(exe));
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
