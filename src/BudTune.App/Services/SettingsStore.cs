using System.Text.Json;
using BudTune.Audio.Profiles;

namespace BudTune.App.Services;

/// <summary>App settings kept in %APPDATA%\BudTune\settings.json.</summary>
public sealed record AppSettings(
    string ActiveProfile,
    bool AutoSwitch,
    IReadOnlyList<AppRule> Rules,
    IReadOnlyDictionary<string, string> Hotkeys,
    string SurroundDeviceName = BudTune.Audio.Windows.VirtualSurroundDevice.DefaultNameMatch,
    string? SurroundRestoreDeviceId = null,
    string? SurroundFallbackDeviceId = null,
    bool EarCalibrationOn = true,
    string BudsAddress = AppSettings.DefaultBudsAddress)
{
    /// <summary>The owner's Buds Air 5 (spec §3); editable in settings.json for another pair.</summary>
    public const string DefaultBudsAddress = BudTune.Protocol.Client.BluetoothAddress.BudsAir5;

    public static AppSettings Default { get; } = new("Music", AutoSwitch: true, [], HotkeyService.DefaultBindings);
}

public static class SettingsStore
{
    private static string FilePath => Path.Combine(AppPaths.DataDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return AppSettings.Default;
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), ProfileStore.Json);
            if (s is null) return AppSettings.Default;
            // Fill anything missing from an older or hand-edited file.
            var hotkeys = new Dictionary<string, string>(HotkeyService.DefaultBindings);
            foreach (var (k, v) in s.Hotkeys ?? new Dictionary<string, string>()) hotkeys[k] = v;
            return s with
            {
                ActiveProfile = s.ActiveProfile ?? "Music", Rules = s.Rules ?? [], Hotkeys = hotkeys,
                SurroundDeviceName = s.SurroundDeviceName ?? BudTune.Audio.Windows.VirtualSurroundDevice.DefaultNameMatch,
                BudsAddress = string.IsNullOrWhiteSpace(s.BudsAddress) ? AppSettings.DefaultBudsAddress : s.BudsAddress,
            };
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return AppSettings.Default;
        }
    }

    public static void Save(AppSettings s)
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, ProfileStore.Json));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
