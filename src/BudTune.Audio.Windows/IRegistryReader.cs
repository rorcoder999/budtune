using Microsoft.Win32;

namespace BudTune.Audio.Windows;

/// <summary>Read-only registry access; key paths are written "HKLM\..." or "HKCU\...".</summary>
public interface IRegistryReader
{
    object? GetValue(string keyPath, string name);
    IReadOnlyList<string> GetValueNames(string keyPath);
    IReadOnlyList<string> GetSubKeyNames(string keyPath);
}

public sealed class WindowsRegistryReader : IRegistryReader
{
    public object? GetValue(string keyPath, string name)
    {
        using var key = Open(keyPath);
        return key?.GetValue(name);
    }

    public IReadOnlyList<string> GetValueNames(string keyPath)
    {
        using var key = Open(keyPath);
        return key?.GetValueNames() ?? Array.Empty<string>();
    }

    public IReadOnlyList<string> GetSubKeyNames(string keyPath)
    {
        using var key = Open(keyPath);
        return key?.GetSubKeyNames() ?? Array.Empty<string>();
    }

    private static RegistryKey? Open(string path)
    {
        var slash = path.IndexOf('\\');
        var hive = slash < 0 ? path : path[..slash];
        var sub = slash < 0 ? "" : path[(slash + 1)..];
        var root = hive.ToUpperInvariant() switch
        {
            "HKLM" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
            "HKCU" => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
            _ => throw new ArgumentException($"unsupported hive in '{path}'", nameof(path)),
        };
        try { return sub.Length == 0 ? root : root.OpenSubKey(sub); }
        catch (System.Security.SecurityException) { return null; }
    }
}
