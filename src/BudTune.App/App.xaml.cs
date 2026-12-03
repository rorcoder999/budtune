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
        if (e.Args is ["--hfp", var hfp and ("on" or "off")])
        {
            Shutdown(ElevatedTasks.SetHandsFree(hfp == "on"));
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

        // A UI error is written to %APPDATA%\BudTune\error.log and shown; the app keeps running (the sound engine
        // config on disk is unaffected).
        DispatcherUnhandledException += (_, ex) =>
        {
            try { File.AppendAllText(Path.Combine(AppPaths.DataDir, "error.log"), $"{DateTime.Now:O}\n{ex.Exception}\n\n"); }
            catch (IOException) { /* nothing more to do */ }
            MessageBox.Show("Something went wrong: " + ex.Exception.Message + "\n\nDetails are in %APPDATA%\\BudTune\\error.log.",
                "BudTune", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };

        // A failure here would otherwise leave a process with no window and no tray icon that still holds the
        // single-instance lock (every relaunch would only signal it): log it, say so, and exit.
        try
        {
            Services = new AppServices();
            _tray = new TrayController(Services);
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(AppPaths.DataDir, "error.log"), $"{DateTime.Now:O} startup\n{ex}\n\n"); }
            catch (IOException) { }
            MessageBox.Show("BudTune could not start: " + ex.Message + "\n\nDetails are in %APPDATA%\\BudTune\\error.log.",
                "BudTune", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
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
