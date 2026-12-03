using BudTune.Audio.Apo;

namespace BudTune.Audio.Windows;

/// <summary>
/// The only files BudTune touches in Equalizer APO's config folder: budtune.txt (replaced atomically) and one
/// Include line in config.txt.
/// </summary>
public sealed class ApoConfigFile(string configDir)
{
    public const string FileName = "budtune.txt";

    public string ConfigDir { get; } = configDir;
    private string Ours => Path.Combine(ConfigDir, FileName);
    private string Main => Path.Combine(ConfigDir, "config.txt");

    /// <summary>Writes budtune.txt and makes sure config.txt includes it. Throws UnauthorizedAccessException if not writable.</summary>
    public void Apply(string budtuneTxt)
    {
        WriteAtomic(Ours, budtuneTxt);
        var main = File.Exists(Main) ? File.ReadAllText(Main) : "";
        var updated = IncludeLine.Ensure(main);
        if (updated != main) WriteAtomic(Main, updated);
    }

    /// <summary>Removes BudTune's Include line; leaves budtune.txt in place (harmless once not included).</summary>
    public void Disable()
    {
        if (!File.Exists(Main)) return;
        var main = File.ReadAllText(Main);
        var updated = IncludeLine.Remove(main);
        if (updated != main) WriteAtomic(Main, updated);
    }

    /// <summary>True if the folder accepts writes without elevation.</summary>
    public bool IsWritable()
    {
        try
        {
            var probe = Path.Combine(ConfigDir, $".budtune-probe-{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        if (File.Exists(path)) File.Replace(tmp, path, destinationBackupFileName: null);
        else File.Move(tmp, path);
    }
}
