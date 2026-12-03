using System.Text.RegularExpressions;
using BudTune.Audio.Dsp;

namespace BudTune.Audio.Surround;

/// <summary>
/// A set of head-related impulse responses for virtual 7.1: one mono WAV per input speaker and ear,
/// named "&lt;speaker&gt;-&lt;ear&gt;.wav" (speaker L, R, C, SL, SR, RL, RR; ear left or right), in its own folder.
/// Sets are imported from HeSuVi-format 14-channel WAVs (HeSuVi, ASH Listening Set, Impulcifer exports).
/// </summary>
public sealed partial class HrirSet(string id, string dir)
{
    /// <summary>
    /// HeSuVi's 14-channel order: (source speaker, ear) for each channel. Sources: ASH Listening Set configuration
    /// guide (https://github.com/ShanonPearce/ASH-Listening-Set/wiki/Configuration-Guide: channel 13 = back-right
    /// source / left ear, channel 14 = centre / right ear) and kode54's HeSuVi converter tables
    /// (https://gist.github.com/kode54/2519179722432fc00be57ffb5155715f: FL-L, FL-R, SL-L, SL-R, BL-L, BL-R, FC-L, FR-R, FR-L ...).
    /// Each source's same-side ear comes first except for the right-side speakers, whose right ear comes first.
    /// </summary>
    public static readonly IReadOnlyList<(string Speaker, string Ear)> HeSuViOrder =
    [
        ("L", "left"), ("L", "right"),
        ("SL", "left"), ("SL", "right"),
        ("RL", "left"), ("RL", "right"),
        ("C", "left"),
        ("R", "right"), ("R", "left"),
        ("SR", "right"), ("SR", "left"),
        ("RR", "right"), ("RR", "left"),
        ("C", "right"),
    ];

    /// <summary>Input speakers of a 7.1 stream that get an HRIR (LFE is mixed in without one).</summary>
    public static readonly IReadOnlyList<string> Speakers = ["L", "R", "C", "SL", "SR", "RL", "RR"];

    public string Id { get; } = id;
    public string Dir { get; } = dir;

    public string FilePath(string speaker, string ear) => Path.Combine(Dir, $"{speaker}-{ear}.wav");

    public bool IsComplete => Speakers.All(s => File.Exists(FilePath(s, "left")) && File.Exists(FilePath(s, "right")));

    /// <summary>Splits a 14-channel HeSuVi WAV into <paramref name="outDir"/>\&lt;id&gt;\ (id from the file name).</summary>
    /// <exception cref="FormatException">Not a WAV, or not 14 channels.</exception>
    public static HrirSet Import(string wavPath, string outDir)
    {
        var wav = WavFile.Read(wavPath);
        if (wav.Channels.Length != HeSuViOrder.Count)
            throw new FormatException($"Expected a 14-channel HeSuVi HRIR file; this one has {wav.Channels.Length} channel(s).");
        var id = MakeId(Path.GetFileNameWithoutExtension(wavPath));
        var set = new HrirSet(id, Directory.CreateDirectory(Path.Combine(outDir, id)).FullName);
        for (var i = 0; i < HeSuViOrder.Count; i++)
        {
            var (speaker, ear) = HeSuViOrder[i];
            WavFile.WriteFloat(set.FilePath(speaker, ear), wav.SampleRate, [wav.Channels[i]]);
        }
        return set;
    }

    /// <summary>The complete sets under <paramref name="rootDir"/>, by id.</summary>
    public static IReadOnlyList<HrirSet> List(string rootDir) =>
        !Directory.Exists(rootDir) ? []
        : Directory.EnumerateDirectories(rootDir)
            .Select(d => new HrirSet(Path.GetFileName(d), d))
            .Where(s => s.IsComplete)
            .OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string MakeId(string name)
    {
        var id = NonWord().Replace(name.ToLowerInvariant(), "-").Trim('-');
        return id.Length == 0 ? "hrir" : id;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonWord();
}
