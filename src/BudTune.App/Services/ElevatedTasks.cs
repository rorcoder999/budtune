using System.Diagnostics;

namespace BudTune.App.Services;

/// <summary>Tasks that run in a separate elevated copy of BudTune (one UAC prompt each).</summary>
public static class ElevatedTasks
{
    /// <summary>Grants <paramref name="user"/> Modify on Equalizer APO's config folder. Returns the exit code.</summary>
    public static int GrantFolderModify(string dir, string user)
    {
        if (!Directory.Exists(dir)) return 2;
        var psi = new ProcessStartInfo("icacls.exe")
        {
            ArgumentList = { dir, "/grant", $"{user}:(OI)(CI)M" },
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
