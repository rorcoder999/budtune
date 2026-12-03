using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.Audio.Windows;

namespace BudTune.App.Views;

public partial class SetupView : UserControl, IDisposable
{
    private const string ApoDownload = "https://sourceforge.net/projects/equalizerapo/files/";
    private const string VbCablePage = "https://vb-audio.com/Cable/";
    private readonly AppServices _s;

    public SetupView(AppServices services)
    {
        InitializeComponent();
        _s = services;
        _s.StatusChanged += Refresh;
        _s.Surround.Changed += Refresh;
        _s.HandsFree.ActiveChanged += Refresh;
        SurroundDeviceName.Text = _s.Surround.DeviceName;
        StartWithWindows.IsChecked = StartupRegistration.IsSet();
        Refresh();
    }

    public void Dispose()
    {
        _s.StatusChanged -= Refresh;
        _s.Surround.Changed -= Refresh;
        _s.HandsFree.ActiveChanged -= Refresh;
    }

    private async void OnMusicOnly(object sender, RoutedEventArgs e)
    {
        var on = MusicOnly.IsChecked == true;
        MusicOnly.IsEnabled = false;
        var r = await _s.SetMusicOnlyAsync(on);
        MusicOnly.IsEnabled = true;
        if (r != 0)
            MessageBox.Show(r == 2 ? "The buds are not paired with this PC." : "Windows did not change the setting (the prompt was declined or it failed).",
                "BudTune");
        Refresh();
    }

    private void OnVbCable(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(VbCablePage) { UseShellExecute = true });

    private void OnSaveSurroundDevice(object sender, RoutedEventArgs e) => _s.Surround.SetDeviceName(SurroundDeviceName.Text);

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
        var virt = VirtualSurroundDevice.Find(_s.Surround.DeviceName);
        (SurroundDeviceStatus.Text, SurroundDeviceStatus.Foreground) = virt switch
        {
            null => ($"No “{_s.Surround.DeviceName}” device found", (System.Windows.Media.Brush)FindResource("Muted")),
            { Is7Point1: false } => ($"Found “{virt.Name}”, but it is set to {virt.Channels} channels (needs 7.1)", (System.Windows.Media.Brush)FindResource("Warn")),
            _ when _s.Apo.GetState(virt.Id) != ApoState.Ready => ($"Found “{virt.Name}” (7.1), but Equalizer APO is not enabled on it", (System.Windows.Media.Brush)FindResource("Warn")),
            _ => ($"✔ “{virt.Name}” ready (7.1, Equalizer APO on)", (System.Windows.Media.Brush)FindResource("Accent")),
        };
        CodecLine.Text = budsConnected ? CodecProbe.Describe(_s.Registry, _s.Endpoints.MixSampleRate(_s.Devices.StereoId)) : "buds not connected";
        var musicOnly = HandsFreeGuard.MusicOnly;
        MusicOnly.IsChecked = musicOnly == true;
        MusicOnly.IsEnabled = musicOnly is not null;
        if (_s.HandsFree.HandsFreeActive)
        {
            var apps = _s.HandsFree.AppsUsingMicrophone();
            MicStatus.Text = "⚠ Call quality right now: " + (apps.Count > 0 ? string.Join(", ", apps) : "an app") + " is using the buds' microphone.";
            MicStatus.Foreground = (System.Windows.Media.Brush)FindResource("Warn");
        }
        else
        {
            MicStatus.Text = musicOnly == true ? "Music quality (stereo); call profile off." : "Music quality (stereo).";
            MicStatus.Foreground = (System.Windows.Media.Brush)FindResource("Muted");
        }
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

    private void OnStartWithWindows(object sender, RoutedEventArgs e)
    {
        try { StartupRegistration.Set(StartWithWindows.IsChecked == true); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            MessageBox.Show("Could not change the startup setting: " + ex.Message, "BudTune");
        }
        StartWithWindows.IsChecked = StartupRegistration.IsSet();
    }

    private void OnRecheck(object sender, RoutedEventArgs e) => _s.RefreshDevices();
}
