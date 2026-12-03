using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using BudTune.Audio.Model;

namespace BudTune.Audio.Profiles;

/// <summary>Reads and writes profiles.json; imports and exports single profiles (ours or AutoEq's ParametricEQ.txt).</summary>
public sealed partial class ProfileStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed record ProfilesFile(int Version, IReadOnlyList<SoundProfile> Profiles);

    private readonly string _path;

    public ProfileStore(string dir)
    {
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "profiles.json");
    }

    /// <summary>
    /// The saved profiles, or the built-ins when there are none. A file that cannot be read is kept as
    /// profiles.json.bad, the built-ins are returned and <paramref name="warning"/> says what happened.
    /// </summary>
    public IReadOnlyList<SoundProfile> Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(_path)) return BuiltInProfiles.All;
        try
        {
            var file = JsonSerializer.Deserialize<ProfilesFile>(File.ReadAllText(_path), Json);
            // Hand-edited or older files can leave sections out: Sanitize gives them their defaults.
            if (file?.Profiles is { Count: > 0 } list && list.All(p => p is not null)) return list.Select(ProfileLimits.Sanitize).ToList();
            throw new JsonException("No profiles in the file.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warning = $"Your profiles file could not be opened ({e.Message}); the built-in profiles are loaded for now. " +
                      "Your file was not changed.";
            return BuiltInProfiles.All;
        }
        catch (JsonException e)
        {
            File.Copy(_path, _path + ".bad", overwrite: true);
            warning = $"Your profiles file could not be read ({e.Message}); the built-in profiles are loaded. " +
                      $"The old file was kept as {Path.GetFileName(_path)}.bad.";
            return BuiltInProfiles.All;
        }
    }

    public void Save(IReadOnlyList<SoundProfile> profiles) =>
        WriteAtomic(_path, JsonSerializer.Serialize(new ProfilesFile(1, profiles), Json));

    public void Export(SoundProfile p, string path) => WriteAtomic(path, JsonSerializer.Serialize(p, Json));

    /// <summary>Our profile JSON, or an AutoEq / Equalizer APO parametric EQ text file ("Filter n: ON PK Fc … Hz Gain … dB Q …").</summary>
    /// <exception cref="FormatException">The file is neither.</exception>
    public SoundProfile Import(string path)
    {
        var text = File.ReadAllText(path);
        if (text.TrimStart().StartsWith('{'))
        {
            try
            {
                return ProfileLimits.Sanitize(JsonSerializer.Deserialize<SoundProfile>(text, Json) ?? throw new FormatException("Empty profile file."));
            }
            catch (JsonException e) { throw new FormatException("Not a BudTune profile: " + e.Message, e); }
        }

        var bands = new List<EqBand>();
        foreach (Match m in FilterLine().Matches(text))
        {
            var type = m.Groups["type"].Value.ToUpperInvariant() switch
            {
                "PK" or "PEQ" => FilterType.Peak,
                "LS" or "LSC" => FilterType.LowShelf,
                "HS" or "HSC" => FilterType.HighShelf,
                "LP" or "LPQ" => FilterType.LowPass,
                "HP" or "HPQ" => FilterType.HighPass,
                "NO" => FilterType.Notch,
                "AP" => FilterType.AllPass,
                _ => (FilterType?)null,
            };
            if (type is null) continue;
            bands.Add(new EqBand(type.Value, Num(m, "fc"), m.Groups["gain"].Success ? Num(m, "gain") : 0,
                m.Groups["q"].Success ? Num(m, "q") : 0.71, Enabled: m.Groups["on"].Value.Equals("ON", StringComparison.OrdinalIgnoreCase)));
        }
        if (bands.Count == 0) throw new FormatException("No EQ filters found. Expected a BudTune profile or a ParametricEQ.txt file.");

        return SoundProfile.Default(Path.GetFileNameWithoutExtension(path)) with { Bands = bands, AutoPreamp = true };
    }

    private static double Num(Match m, string group) => double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\s*Filter\s*\d*\s*:\s*(?<on>ON|OFF)\s+(?<type>[A-Z]+)\s+Fc\s+(?<fc>[\d.]+)\s*Hz(?:\s+Gain\s+(?<gain>-?[\d.]+)\s*dB)?(?:\s+Q\s+(?<q>[\d.]+))?",
        RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex FilterLine();

    private static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
