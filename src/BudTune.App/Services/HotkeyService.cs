using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace BudTune.App.Services;

/// <summary>System-wide hotkeys (work while a game or any other app is in front). Create on the UI thread.</summary>
public sealed class HotkeyService : IDisposable
{
    public const string Bypass = "bypass";
    public static string ProfileAction(int n) => $"profile{n}";

    public static IReadOnlyDictionary<string, string> DefaultBindings { get; } = new Dictionary<string, string>
    {
        [ProfileAction(1)] = "Ctrl+Alt+1",
        [ProfileAction(2)] = "Ctrl+Alt+2",
        [ProfileAction(3)] = "Ctrl+Alt+3",
        [ProfileAction(4)] = "Ctrl+Alt+4",
        [Bypass] = "Ctrl+Alt+B",
    };

    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 1, ModControl = 2, ModShift = 4, ModWin = 8, ModNoRepeat = 0x4000;
    private readonly HwndSource _window;
    private readonly Dictionary<int, string> _ids = new();
    private int _nextId = 1;

    public event Action<string>? Pressed;

    public HotkeyService()
    {
        _window = new HwndSource(new HwndSourceParameters("BudTune hotkeys") { WindowStyle = 0, ParentWindow = new IntPtr(-3) });
        _window.AddHook(WndProc);
    }

    /// <summary>Replaces all bindings. Returns the gestures that could not be registered (bad text or taken by another app).</summary>
    public IReadOnlyList<string> Register(IReadOnlyDictionary<string, string> bindings)
    {
        foreach (var id in _ids.Keys) UnregisterHotKey(_window.Handle, id);
        _ids.Clear();
        var failed = new List<string>();
        foreach (var (action, gesture) in bindings)
        {
            if (string.IsNullOrWhiteSpace(gesture)) continue;
            if (!TryParse(gesture, out var mods, out var vk)) { failed.Add(gesture); continue; }
            var id = _nextId++;
            if (RegisterHotKey(_window.Handle, id, mods | ModNoRepeat, vk)) _ids[id] = action;
            else failed.Add(gesture);
        }
        return failed;
    }

    /// <summary>"Ctrl+Alt+1", "Ctrl+Shift+F9", "Win+Alt+B" …</summary>
    public static bool TryParse(string gesture, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        var parts = gesture.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false; // a bare key would steal normal typing
        foreach (var part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModControl; break;
                case "alt": modifiers |= ModAlt; break;
                case "shift": modifiers |= ModShift; break;
                case "win" or "windows": modifiers |= ModWin; break;
                default: return false;
            }
        }
        var keyText = parts[^1];
        if (keyText.Length == 1 && char.IsDigit(keyText[0])) keyText = "D" + keyText;
        if (!Enum.TryParse<Key>(keyText, ignoreCase: true, out var key) || key == Key.None) return false;
        virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        return virtualKey != 0 && modifiers != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _ids.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            Pressed?.Invoke(action);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _ids.Keys) UnregisterHotKey(_window.Handle, id);
        _window.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
