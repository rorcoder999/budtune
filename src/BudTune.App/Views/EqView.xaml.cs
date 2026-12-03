using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BudTune.App.Services;
using BudTune.App.ViewModels;

namespace BudTune.App.Views;

public partial class EqView : UserControl, IDisposable
{
    private readonly EqViewModel _vm;

    public EqView(AppServices services)
    {
        InitializeComponent();
        _vm = new EqViewModel(services.Engine, services.Correction?.TargetIds,
            p => services.Correction?.For(p, services.BudState.EqPreset, services.BudState.Noise));
        DataContext = _vm;
        Graph.BandEdited += _vm.EditBand;
        Graph.AddRequested += (hz, db) => _vm.AddBand(hz, db);
        Graph.SelectionRequested += i => _vm.SelectedIndex = i;
        // Enter commits a table cell at once.
        AddHandler(KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key == Key.Enter && e.OriginalSource is TextBox tb)
                tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }), handledEventsToo: true);
    }

    public void Dispose() => _vm.Dispose();

    private void OnAdd(object sender, RoutedEventArgs e) => _vm.AddBand();

    private void OnRemove(object sender, RoutedEventArgs e) => _vm.RemoveSelected();

    private void OnPreset(object sender, SelectionChangedEventArgs e)
    {
        if (PresetBox.SelectedItem is not EqPreset p) return;
        _vm.ApplyPreset(p);
        PresetBox.SelectedItem = null;
    }
}
