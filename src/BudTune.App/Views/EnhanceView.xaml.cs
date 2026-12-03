using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.App.ViewModels;
using BudTune.Audio.Apo;

namespace BudTune.App.Views;

public partial class EnhanceView : UserControl, IDisposable
{
    private readonly EnhanceViewModel _vm;

    public EnhanceView(AppServices services)
    {
        InitializeComponent();
        _vm = new EnhanceViewModel(services.Engine, plugin => VstChain.IsInstalled(AppPaths.VstDir, plugin));
        DataContext = _vm;
    }

    public void Dispose() => _vm.Dispose();
}
