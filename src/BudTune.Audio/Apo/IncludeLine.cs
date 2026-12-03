namespace BudTune.Audio.Apo;

/// <summary>Adds or removes BudTune's single line in Equalizer APO's config.txt, leaving every other line untouched.</summary>
public static class IncludeLine
{
    public const string Line = "Include: budtune.txt";

    public static string Ensure(string configTxt)
    {
        if (configTxt.Split('\n').Any(IsOurs)) return configTxt;
        var nl = configTxt.Contains("\r\n") || !configTxt.Contains('\n') ? "\r\n" : "\n";
        var sep = configTxt.Length == 0 || configTxt.EndsWith('\n') ? "" : nl;
        return configTxt + sep + Line + nl;
    }

    public static string Remove(string configTxt)
        => string.Join('\n', configTxt.Split('\n').Where(l => !IsOurs(l)));

    private static bool IsOurs(string line) => line.Trim().Equals(Line, StringComparison.OrdinalIgnoreCase);
}
