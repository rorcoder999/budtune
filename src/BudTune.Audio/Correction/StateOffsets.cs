using System.Text.Json;
using System.Text.Json.Nodes;
using BudTune.Protocol.Features;

namespace BudTune.Audio.Correction;

/// <summary>
/// Extra correction per buds state (onboard EQ preset × noise mode). A state without a curve is flat.
/// Stored under "stateOffsets" in calibration.json; other keys in that file are kept.
/// </summary>
public sealed class StateOffsets
{
    private const string Section = "stateOffsets";
    private readonly Dictionary<string, IReadOnlyList<(double Hz, double Db)>> _curves = new();

    public IReadOnlyList<(double Hz, double Db)> For(int? eqPreset, NoiseMode? noise) =>
        _curves.TryGetValue(Key(eqPreset, noise), out var c) ? c : Array.Empty<(double, double)>();

    public void Set(int? eqPreset, NoiseMode? noise, IReadOnlyList<(double Hz, double Db)> curve) =>
        _curves[Key(eqPreset, noise)] = curve.ToArray();

    private static string Key(int? eqPreset, NoiseMode? noise) => $"{eqPreset}|{noise}";

    public static StateOffsets Load(string path)
    {
        var result = new StateOffsets();
        if (!File.Exists(path)) return result;
        if (JsonNode.Parse(File.ReadAllText(path))?[Section] is not JsonObject section) return result;
        foreach (var (key, value) in section)
        {
            if (value is not JsonArray points) continue;
            result._curves[key] = points.OfType<JsonArray>()
                .Where(p => p.Count >= 2)
                .Select(p => (p[0]!.GetValue<double>(), p[1]!.GetValue<double>()))
                .ToArray();
        }
        return result;
    }

    public void Save(string path)
    {
        var root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject() : new JsonObject();
        var section = new JsonObject();
        foreach (var (key, curve) in _curves)
            section[key] = new JsonArray(curve.Select(p => (JsonNode)new JsonArray(p.Hz, p.Db)).ToArray());
        root[Section] = section;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }
}
