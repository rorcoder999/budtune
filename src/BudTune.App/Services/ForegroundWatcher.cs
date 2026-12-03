using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BudTune.App.Services;

/// <summary>Raises <see cref="Changed"/> with the process name of each newly focused window. Create on the UI thread.</summary>
public sealed class ForegroundWatcher : IDisposable
{
    private const uint EventSystemForeground = 3, WinEventOutOfContext = 0;
    private readonly WinEventProc _proc; // kept alive while the hook exists
    private readonly IntPtr _hook;
    private string? _last;

    public event Action<string>? Changed;

    public ForegroundWatcher()
    {
        _proc = OnEvent;
        _hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _proc, 0, 0, WinEventOutOfContext);
    }

    /// <summary>Process name of the window in front now ("" if unknown).</summary>
    public string Current => NameOf(GetForegroundWindow());

    private void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        var name = NameOf(hwnd);
        if (name.Length == 0 || name == _last) return;
        _last = name;
        Changed?.Invoke(name);
    }

    private static string NameOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        GetWindowThreadProcessId(hwnd, out var pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (ArgumentException) { return ""; } // exited
        catch (InvalidOperationException) { return ""; }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
    }

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
