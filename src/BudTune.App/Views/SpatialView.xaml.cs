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
        _vm = new SpatialViewModel(services.Engine);
        DataContext = _vm;
    }

    public void Dispose() => _vm.Dispose();
}
