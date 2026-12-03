namespace BudTune.Audio.Apo;

/// <summary>
/// Copies the effect plugins (and room impulses) into a folder under Equalizer APO's config folder. The Windows audio service
/// (LocalService) loads them, and it can read APO's config folder but not necessarily the user's own folders.
/// </summary>
public static class PluginMirror
{
    public const string FolderName = "budtune-vst", ImpulsesFolderName = "budtune-impulses";

    /// <summary>Mirrors the files matching <paramref name="pattern"/> (default *.dll); returns the folder to reference, or <paramref name="sourceDir"/> if copying failed.</summary>
    public static string Sync(string sourceDir, string configDir, string folderName = FolderName, string pattern = "*.dll")
    {
        if (!Directory.Exists(sourceDir)) return sourceDir;
        try
        {
            var dest = Directory.CreateDirectory(Path.Combine(configDir, folderName)).FullName;
            foreach (var src in Directory.EnumerateFiles(sourceDir, pattern))
            {
                var target = Path.Combine(dest, Path.GetFileName(src));
                var s = new FileInfo(src);
                var t = new FileInfo(target);
                if (t.Exists && t.Length == s.Length && t.LastWriteTimeUtc >= s.LastWriteTimeUtc) continue;
                try { File.Copy(src, target, overwrite: true); }
                catch (IOException) when (t.Exists) { } // in use by the audio service: keep the loaded copy until it is free
            }
            return dest;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return sourceDir; }
    }
}
