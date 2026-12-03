using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using BudTune.App.Services;
using BudTune.App.Views;
using H.NotifyIcon;

namespace BudTune.App.Tray;

/// <summary>
/// The tray icon and its menu. The main window is created on demand and fully released when closed,
/// so BudTune stays light while it only sits in the tray.
/// </summary>
public sealed class TrayController : IDisposable
{
    private readonly AppServices _services;
    private readonly TaskbarIcon _icon;
    private readonly MenuItem _bypass;
    private readonly MenuItem _profiles = new() { Header = "Profile" };
    private MainWindow? _window;
    private string _balloonPage = "Setup"; // where clicking the last notification leads

    public TrayController(AppServices services)
    {
        _services = services;
        _bypass = new MenuItem { Header = "Bypass sound engine", IsCheckable = true };
        _bypass.Click += (_, _) => _services.Engine.SetBypass(_bypass.IsChecked);
        _services.Engine.ProfileChanged += p => _bypass.Dispatcher.Invoke(() => _bypass.IsChecked = p.Bypass);

        var open = new MenuItem { Header = "Open BudTune", FontWeight = FontWeights.SemiBold };
        open.Click += (_, _) => ShowWindow();
        var quit = new MenuItem { Header = "Quit" };
        quit.Click += (_, _) => Application.Current.Shutdown();

        var menu = new ContextMenu();
        menu.Items.Add(open);
        menu.Items.Add(new Separator());
        menu.Items.Add(_profiles);
        menu.Items.Add(_bypass);
        menu.Items.Add(new Separator());
        menu.Items.Add(quit);

        _icon = new TaskbarIcon
        {
            ToolTipText = "BudTune",
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/budtune.ico")),
            ContextMenu = menu,
            NoLeftClickDelay = true,
        };
        _icon.TrayLeftMouseUp += (_, _) => ToggleWindow();
        _services.Profiles.Changed += RebuildProfiles;
        RebuildProfiles();
        _icon.ForceCreate(enablesEfficiencyMode: false);

        _services.HandsFree.HandsFreeStarted += apps => _icon.Dispatcher.Invoke(() =>
        {
            _balloonPage = "Setup";
            var who = apps.Count > 0 ? string.Join(", ", apps) : "an app";
            _icon.ShowNotification("Music switched to call quality",
                $"Music switched to call quality because {who} is using the buds' microphone. Click for music-only mode.");
        });
        _icon.TrayBalloonTipClicked += (_, _) => ShowWindow(_balloonPage);
        if (_services.Profiles.LoadWarning is { } warning)
        {
            _balloonPage = "Profiles";
            _icon.ShowNotification("Your profiles were not loaded", warning);
        }
    }

    private void RebuildProfiles()
    {
        _profiles.Items.Clear();
        foreach (var p in _services.Profiles.Profiles)
        {
            var item = new MenuItem { Header = p.Name, IsCheckable = true, IsChecked = p.Name == _services.Profiles.Active };
            var name = p.Name;
            item.Click += (_, _) => _services.Profiles.SwitchTo(name);
            _profiles.Items.Add(item);
        }
        _icon.ToolTipText = $"BudTune · {_services.Profiles.Active}";
    }

    public void ShowWindow(string? page = null)
    {
        if (_window is null)
        {
            _window = new MainWindow(_services);
            _window.Closed += (_, _) =>
            {
                _window = null;
                // Give the window's memory back once it is gone, so the tray-only footprint stays small.
                _icon.Dispatcher.BeginInvoke(ReleaseMemory, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        if (page is not null) _window.ShowPage(page);
    }

    private void ToggleWindow()
    {
        if (_window is { IsActive: true }) _window.Close();
        else ShowWindow();
    }

    private static void ReleaseMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        SetProcessWorkingSetSize(self.Handle, -1, -1); // trims the working set; pages come back on demand
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);

    public void SetToolTip(string text) => _icon.ToolTipText = text;

    public void Dispose() => _icon.Dispose();
}
