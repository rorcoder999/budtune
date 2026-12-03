using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public sealed class FakeRegistry : IRegistryReader
{
    public Dictionary<string, Dictionary<string, object>> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FakeRegistry Set(string key, string name, object value)
    {
        if (!Keys.TryGetValue(key, out var v)) Keys[key] = v = new(StringComparer.OrdinalIgnoreCase);
        v[name] = value;
        return this;
    }

    public object? GetValue(string keyPath, string name)
        => Keys.TryGetValue(keyPath, out var v) && v.TryGetValue(name, out var o) ? o : null;

    public IReadOnlyList<string> GetValueNames(string keyPath)
        => Keys.TryGetValue(keyPath, out var v) ? v.Keys.ToList() : Array.Empty<string>();

    public IReadOnlyList<string> GetSubKeyNames(string keyPath)
    {
        var prefix = keyPath.TrimEnd('\\') + "\\";
        return Keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[prefix.Length..].Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
