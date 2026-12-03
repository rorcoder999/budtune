using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.Audio.Windows;

namespace BudTune.App.Views;

public partial class SetupView : UserControl, IDisposable
{
    private const string ApoDownload = "https://sourceforge.net/projects/equalizerapo/files/";
    private readonly AppServices _s;

    public SetupView(AppServices services)
    {
        InitializeComponent();
        _s = services;
        _s.StatusChanged += Refresh;
        Refresh();
    }

    public void Dispose() => _s.StatusChanged -= Refresh;

    private void Refresh() => Dispatcher.Invoke(() =>
    {
        var state = _s.ApoState;
        var budsConnected = _s.Devices.StereoId is not null;
        (ApoStatus.Text, ApoHelp.Text) = state switch
        {
            ApoState.Ready => ("✔ Active on the buds", "Everything is set up. Changes you make are applied instantly."),
            ApoState.InstalledDeviceNotEnabled when !budsConnected => ("Installed — buds not connected",
                "Connect the buds to check whether Equalizer APO is enabled for them."),
            ApoState.InstalledDeviceNotEnabled => ("Installed, but not enabled for the buds",
                "Open the Configurator, tick “Headphones (realme Buds Air 5)” on the Playback devices tab, click OK, then restart Windows."),
            _ => ("Not installed",
                "BudTune uses Equalizer APO, a free open-source system-wide equalizer, as its sound engine. Download and run its installer; " +
                "in its Configurator tick “Headphones (realme Buds Air 5)”, then restart Windows."),
        };
        ApoStatus.Foreground = (System.Windows.Media.Brush)FindResource(state == ApoState.Ready ? "Accent" : "Warn");
        DownloadApo.Visibility = state == ApoState.NotInstalled ? Visibility.Visible : Visibility.Collapsed;
        OpenConfigurator.Visibility = state == ApoState.NotInstalled ? Visibility.Collapsed : Visibility.Visible;
        FixPermissions.Visibility = _s.LastWriteError is not null ? Visibility.Visible : Visibility.Collapsed;
        WriteError.Text = _s.LastWriteError is { } e ? "Could not write the settings: " + e : "";
        BudsStatus.Text = budsConnected ? "Connected (music mode)" + (_s.Devices.HandsFreeId is not null ? " · call mode available" : "")
                                        : "Not connected to this PC";
    });

    private void OnDownload(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(ApoDownload) { UseShellExecute = true });

    private void OnConfigurator(object sender, RoutedEventArgs e)
    {
        var install = _s.Registry.GetValue(@"HKLM\SOFTWARE\EqualizerAPO", "InstallPath") as string;
        var exe = install is null ? null : System.IO.Path.Combine(install, "Configurator.exe");
        if (exe is null || !System.IO.File.Exists(exe)) { MessageBox.Show("Configurator.exe not found."); return; }
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" }); }
        catch (System.ComponentModel.Win32Exception) { /* UAC declined */ }
    }

    private void OnFixPermissions(object sender, RoutedEventArgs e)
    {
        if (_s.Apo.ConfigDir is not { } dir) return;
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        if (App.RunElevated("--grant-apo-config", dir, user)) _s.Engine.Reapply();
        else MessageBox.Show("Permissions were not changed (the Windows prompt was declined or failed).", "BudTune");
    }

    private void OnRecheck(object sender, RoutedEventArgs e) => _s.RefreshDevices();
}
