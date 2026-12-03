using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.App.ViewModels;

namespace BudTune.App.Views;

public partial class SpatialView : UserControl, IDisposable
{
    private readonly SpatialViewModel _vm;

    public SpatialView(AppServices services)
    {
        InitializeComponent();
        _vm = new SpatialViewModel(services.Engine, services.Surround);
        DataContext = _vm;
    }

    public void Dispose() => _vm.Dispose();

    private void OnImportHrir(object sender, System.Windows.RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "HeSuVi HRIR (14-channel WAV)|*.wav" };
        if (dlg.ShowDialog() == true) _vm.ImportHrir(dlg.FileName);
    }
}
