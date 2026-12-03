using System.Diagnostics;
using System.Windows;
using BudTune.App.Services;
using BudTune.App.Tray;

namespace BudTune.App;

public partial class App : Application
{
    private const string InstanceName = @"Local\BudTune";
    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private TrayController? _tray;

    public static AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Elevated one-shot helpers (run via UAC from the Setup view).
        if (e.Args is ["--grant-apo-config", var dir, var user])
        {
            Shutdown(ElevatedTasks.GrantFolderModify(dir, user));
            return;
        }

        _instance = new Mutex(initiallyOwned: true, InstanceName, out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first)
        {
            _showSignal.Set(); // ask the running copy to show its window
            Shutdown();
            return;
        }

        Services = new AppServices();
        _tray = new TrayController(Services);
        new Thread(() =>
        {
            while (_showSignal.WaitOne()) Dispatcher.Invoke(() => _tray?.ShowWindow());
        }) { IsBackground = true, Name = "BudTune.ShowSignal" }.Start();

        if (!e.Args.Contains("--tray")) _tray.ShowWindow();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        if (Services is not null) Services.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Re-launches this exe elevated with the given arguments and waits for it.</summary>
    public static bool RunElevated(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(' ', args.Select(a => $"\"{a}\"")),
            };
            using var p = Process.Start(psi);
            p?.WaitForExit();
            return p?.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // UAC declined
        }
    }
}
