using System.Windows;
using System.Windows.Controls;
using ListPad.Core.ViewModels;
using ListPad.Services;
namespace ListPad.Views;

/// <summary>The navigation rail. Filter buttons drive the same
/// MainViewModel state the old sidebar drove; the category dialog is the
/// shell's, reached through the window that owns this rail.</summary>
public partial class DeskRail : UserControl
{
    public DeskRail() { InitializeComponent(); }
    private MainViewModel Vm => (MainViewModel)DataContext;
    private void FilterAll_Click(object s, RoutedEventArgs e) => Vm.SetFilter("All");
    private void FilterPinned_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Pinned");
    private void FilterToday_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Today");
    private void FilterArchived_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Archived");
    private void ToggleCategories_Click(object s, RoutedEventArgs e) =>
        CategoriesSection.Visibility = CategoriesSection.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void ToggleTags_Click(object s, RoutedEventArgs e) =>
        TagsSection.Visibility = TagsSection.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private async void AddCategory_Click(object s, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var c = DialogService.PromptCategory(owner);
        if (c == null) return;
        await App.DataService.SaveCategoryAsync(c);
        await Vm.LoadAsync();
    }
}
