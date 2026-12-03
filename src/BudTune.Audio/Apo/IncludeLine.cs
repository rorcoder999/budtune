namespace BudTune.Audio.Apo;

/// <summary>Adds or removes BudTune's single line in Equalizer APO's config.txt, leaving every other line untouched.</summary>
public static class IncludeLine
{
    public const string Line = "Include: budtune.txt";

    public static string Ensure(string configTxt)
    {
        if (Lines(configTxt).Any(IsOurs)) return configTxt;
        var nl = configTxt.Contains("\r\n") || !configTxt.Contains('\n') ? "\r\n" : "\n";
        var sep = configTxt.Length == 0 || configTxt.EndsWith('\n') ? "" : nl;
        return configTxt + sep + Line + nl;
    }

    public static string Remove(string configTxt)
    {
        var parts = configTxt.Split('\n');
        var kept = parts.Where((l, i) => !(IsOurs(l) && i < parts.Length - 1) && !(IsOurs(l) && i == parts.Length - 1));
        return string.Join('\n', kept);
    }

    private static IEnumerable<string> Lines(string s) => s.Split('\n');

    private static bool IsOurs(string line) => line.Trim().Equals(Line, StringComparison.OrdinalIgnoreCase);
}
