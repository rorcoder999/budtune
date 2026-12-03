using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BudTune.App.Services;
using BudTune.App.ViewModels;

namespace BudTune.App.Views;

public partial class CalibrationView : UserControl, IDisposable
{
    private readonly CalibrationViewModel _vm;

    public CalibrationView(AppServices services)
    {
        InitializeComponent();
        _vm = new CalibrationViewModel(services);
        DataContext = _vm;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Space || !_vm.Testing) return;
            _vm.Heard();
            e.Handled = true; // Space must not also press a focused button
        };
    }

    public void Dispose() => _vm.Dispose();

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        Focus();
        await _vm.StartAsync();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _vm.Cancel();
    private void OnHeard(object sender, RoutedEventArgs e) => _vm.Heard();

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Remove your ear calibration for the current buds state?", "BudTune", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
            _vm.Clear();
    }
}
