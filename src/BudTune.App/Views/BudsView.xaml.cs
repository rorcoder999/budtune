using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.App.ViewModels;

namespace BudTune.App.Views;

public partial class BudsView : UserControl, IDisposable
{
    private readonly BudsViewModel _vm;

    public BudsView(AppServices services)
    {
        InitializeComponent();
        _vm = new BudsViewModel(services);
        DataContext = _vm;
    }

    public void Dispose() => _vm.Dispose();
}
