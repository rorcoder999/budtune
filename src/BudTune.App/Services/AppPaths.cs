namespace BudTune.App.Services;

public static class AppPaths
{
    /// <summary>%APPDATA%\BudTune — settings.json, profiles.json, calibration.json, hrir\.</summary>
    public static string DataDir { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BudTune")).FullName;

    /// <summary>assets\ next to the exe (measurements, targets, impulses, vst).</summary>
    public static string AssetsDir { get; } = Path.Combine(AppContext.BaseDirectory, "assets");
}
