using System.Windows;
using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.Audio.Model;
using BudTune.Audio.Windows;

namespace BudTune.App.Views;

public partial class MainWindow : Window
{
    private readonly AppServices _s;
    private readonly Dictionary<string, Func<FrameworkElement>> _pages;

    public MainWindow(AppServices services)
    {
        InitializeComponent();
        _s = services;
        _pages = new()
        {
            ["Buds"] = () => new BudsView(_s),
            ["Setup"] = () => new SetupView(_s),
            ["Eq"] = () => new EqView(_s),
            ["Profiles"] = () => new ProfilesView(_s),
            ["Enhance"] = () => new EnhanceView(_s),
            ["Spatial"] = () => new SpatialView(_s),
            ["Calibration"] = () => new CalibrationView(_s),
        };
        _s.Engine.ProfileChanged += OnProfile;
        _s.StatusChanged += OnStatus;
        Closed += (_, _) =>
        {
            _s.Engine.ProfileChanged -= OnProfile;
            _s.StatusChanged -= OnStatus;
            if (Page.Content is IDisposable d) d.Dispose();
        };

        OnProfile(_s.Engine.Current);
        OnStatus();
        var start = _s.ApoState == ApoState.Ready ? "Buds" : "Setup";
        Nav.Children.OfType<RadioButton>().First(r => (string)r.Tag == start).IsChecked = true;
    }

    /// <summary>Opens a page by its nav tag.</summary>
    public void ShowPage(string tag)
    {
        if (Nav.Children.OfType<RadioButton>().FirstOrDefault(r => (string)r.Tag == tag) is { } r) r.IsChecked = true;
    }

    /// <summary>Registers a page factory (later tasks add Buds, Spatial, Enhance, Profiles, Calibration).</summary>
    public static readonly Dictionary<string, Func<AppServices, FrameworkElement>> ExtraPages = new();

    private void OnNav(object sender, RoutedEventArgs e)
    {
        var tag = (string)((RadioButton)sender).Tag;
        if (Page.Content is IDisposable old) old.Dispose();
        Page.Content = _pages.TryGetValue(tag, out var make) ? make()
            : ExtraPages.TryGetValue(tag, out var extra) ? extra(_s)
            : new TextBlock { Text = "Coming soon.", Style = (Style)FindResource("Note") };
    }

    private void OnBypass(object sender, RoutedEventArgs e) => _s.Engine.SetBypass(BypassBox.IsChecked == true);

    private void OnProfile(SoundProfile p) => Dispatcher.Invoke(() =>
    {
        BypassBox.IsChecked = p.Bypass;
        Subtitle.Text = $"realme Buds Air 5 · {p.Name}";
    });

    private void OnStatus() => Dispatcher.Invoke(() =>
    {
        EngineStatus.Text = _s.LastWriteError is { } err ? "Not applied: " + err
            : _s.ApoState switch
            {
                ApoState.Ready => "Sound engine active",
                ApoState.InstalledDeviceNotEnabled => "APO not enabled for the buds (see Setup)",
                _ => "Equalizer APO not installed (see Setup)",
            };
        EngineStatus.Foreground = (System.Windows.Media.Brush)FindResource(
            _s.LastWriteError is null && _s.ApoState == ApoState.Ready ? "Accent" : "Warn");
    });
}
