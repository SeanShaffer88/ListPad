using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ListPad.Core.ViewModels;
namespace ListPad.Views;

/// <summary>The desk top bar. Search focus and the Settings request are
/// the shell's business; this control only raises them.</summary>
public partial class DeskToolbar : UserControl
{
    public event Action? SettingsRequested;
    public DeskToolbar() { InitializeComponent(); }
    private MainViewModel Vm => (MainViewModel)DataContext;
    public void FocusSearch() { SearchBox.Focus(); SearchBox.SelectAll(); }
    private void SearchBox_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Vm.ApplyFilter(); }
    private void Settings_Click(object s, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Rail_Click(object s, RoutedEventArgs e)
    {
        // Wide mode: collapse/expand the rail column. Compact mode: the
        // rail lives in a flyout the main window hosts.
        if (Vm.Layout.IsCompact) Vm.Layout.RailFlyoutOpen = !Vm.Layout.RailFlyoutOpen;
        else Vm.Layout.RailCollapsed = !Vm.Layout.RailCollapsed;
    }
}
