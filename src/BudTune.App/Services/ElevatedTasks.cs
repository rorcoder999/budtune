using System.Diagnostics;
using BudTune.Audio.Windows;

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

    /// <summary>Turns the buds' Hands-Free service on or off on this PC. Returns the Win32 result (0 = done).</summary>
    public static int SetHandsFree(bool on) => BluetoothServices.SetEnabled(BudsEndpoints.NameMatch, BluetoothServices.HandsFree, on);
}
