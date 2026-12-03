using System.Windows;
using System.Windows.Controls;
using BudTune.App.Services;
using BudTune.App.ViewModels;
using Microsoft.Win32;

namespace BudTune.App.Views;

public partial class ProfilesView : UserControl, IDisposable
{
    private readonly ProfilesViewModel _vm;

    public ProfilesView(AppServices services)
    {
        InitializeComponent();
        _vm = new ProfilesViewModel(services.Profiles);
        DataContext = _vm;
        List.SelectionChanged += (_, _) => RenameBox.Text = _vm.Selected?.Name ?? "";
        RenameBox.Text = _vm.Selected?.Name ?? "";
    }

    public void Dispose() => _vm.Dispose();

    private void OnUse(object sender, RoutedEventArgs e) => _vm.Use();
    private void OnNew(object sender, RoutedEventArgs e) => _vm.NewFromActive();
    private void OnRename(object sender, RoutedEventArgs e) => _vm.Rename(RenameBox.Text);
    private void OnAddRule(object sender, RoutedEventArgs e) => _vm.AddRule();
    private void OnRemoveRule(object sender, RoutedEventArgs e) => _vm.RemoveRule((RuleRow)((Button)sender).Tag);
    private void OnSaveHotkeys(object sender, RoutedEventArgs e) => _vm.ApplyHotkeys();

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { } s) return;
        if (MessageBox.Show($"Delete the profile “{s.Name}”?", "BudTune", MessageBoxButton.OKCancel) == MessageBoxResult.OK) _vm.Delete();
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Profiles and EQ files|*.json;*.txt|All files|*.*" };
        if (dlg.ShowDialog() == true) _vm.Import(dlg.FileName);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { } s) return;
        var dlg = new SaveFileDialog { FileName = s.Name + ".budtune.json", Filter = "BudTune profile|*.json" };
        if (dlg.ShowDialog() == true) _vm.Export(dlg.FileName);
    }
}
