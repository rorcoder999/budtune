namespace BudTune.App.Services;

public static class AppPaths
{
    /// <summary>%APPDATA%\BudTune — settings.json, profiles.json, calibration.json, hrir\.</summary>
    public static string DataDir { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BudTune")).FullName;

    /// <summary>assets\ next to the exe (measurements, targets, impulses, vst).</summary>
    public static string AssetsDir { get; } = Path.Combine(AppContext.BaseDirectory, "assets");

    /// <summary>assets\vst\airwindows: the bundled effect plugins (copied into APO's config folder when used).</summary>
    public static string VstDir { get; } = Path.Combine(AssetsDir, "vst", "airwindows");

    /// <summary>assets\impulses: room impulses for 3D widening (copied into APO's config folder when used).</summary>
    public static string ImpulsesDir { get; } = Path.Combine(AssetsDir, "impulses");
}
