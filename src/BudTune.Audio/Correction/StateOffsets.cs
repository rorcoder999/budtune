using System.Text.Json;
using System.Text.Json.Nodes;
using BudTune.Audio.Calibration;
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

    private const string EarsSection = "ears";
    private readonly Dictionary<string, EarCurves> _ears = new();

    /// <summary>The personal ear calibration made in this buds state, or null.</summary>
    public EarCurves? EarsFor(int? eqPreset, NoiseMode? noise) => _ears.GetValueOrDefault(Key(eqPreset, noise));

    public void SetEars(int? eqPreset, NoiseMode? noise, EarCurves ears) => _ears[Key(eqPreset, noise)] = ears;

    public void ClearEars(int? eqPreset, NoiseMode? noise) => _ears.Remove(Key(eqPreset, noise));

    private static string Key(int? eqPreset, NoiseMode? noise) => $"{eqPreset}|{noise}";

    private static IReadOnlyList<(double Hz, double Db)> ReadCurve(JsonNode? node) =>
        node is JsonArray points
            ? points.OfType<JsonArray>().Where(p => p.Count >= 2).Select(p => (p[0]!.GetValue<double>(), p[1]!.GetValue<double>())).ToArray()
            : [];

    private static JsonArray WriteCurve(IReadOnlyList<(double Hz, double Db)> curve) =>
        new(curve.Select(p => (JsonNode)new JsonArray(p.Hz, p.Db)).ToArray());

    public static StateOffsets Load(string path)
    {
        var result = new StateOffsets();
        if (!File.Exists(path)) return result;
        var root = JsonNode.Parse(File.ReadAllText(path));
        if (root?[Section] is JsonObject section)
            foreach (var (key, value) in section)
                if (value is JsonArray) result._curves[key] = ReadCurve(value);
        if (root?[EarsSection] is JsonObject ears)
            foreach (var (key, value) in ears)
                if (value is JsonObject e) result._ears[key] = new EarCurves(ReadCurve(e["left"]), ReadCurve(e["right"]));
        return result;
    }

    public void Save(string path)
    {
        var root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject() : new JsonObject();
        var section = new JsonObject();
        foreach (var (key, curve) in _curves) section[key] = WriteCurve(curve);
        root[Section] = section;
        var ears = new JsonObject();
        foreach (var (key, e) in _ears) ears[key] = new JsonObject { ["left"] = WriteCurve(e.Left), ["right"] = WriteCurve(e.Right) };
        root[EarsSection] = ears;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }
}
